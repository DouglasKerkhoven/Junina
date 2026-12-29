using System.Net.Http.Headers;
using System.Net.Http.Json;
using Junina.OfflineSecurity;

namespace Junina.OfflineEdge;

// Only the disposable lab can change this file. The monotonic timestamp remains the OS clock.
public sealed class LabTimeProvider(string offsetFile) : TimeProvider
{
    public override DateTimeOffset GetUtcNow()
    {
        var seconds = File.Exists(offsetFile) ? long.Parse(File.ReadAllText(offsetFile).Trim()) : 0;
        return DateTimeOffset.UtcNow.AddSeconds(seconds);
    }
}

public sealed class LabAudit(ILogger<LabAudit> logger) : IOfflineAudit
{
    public void Write(string eventName, string correlation, string? reason = null)
        => logger.LogInformation("OfflineSecurity {Event} {Correlation} {Reason}", eventName, correlation, reason);
}

public sealed class CloudConnection(IConfiguration config, HttpClient http, ITrustedStateStore store,
    TrustedTime clock, IOfflineSessionStore sessions, IOfflineAudit audit)
{
    private static Uri Https(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.UserInfo.Length != 0)
            throw new InvalidOperationException("A trusted HTTPS endpoint is required.");
        return uri;
    }

    public async Task Sync(CancellationToken ct)
    {
        try
        {
            var authority = Https(config["OfflineLab:Authority"]);
            var cloud = Https(config["OfflineLab:Cloud"]);
            var secret = (await File.ReadAllTextAsync(config["OfflineLab:SecretFile"]!, ct)).Trim();
            using var response = await http.PostAsync(new Uri(authority.AbsoluteUri.TrimEnd('/') + "/protocol/openid-connect/token"),
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials", ["client_id"] = "junina-edge-b", ["client_secret"] = secret
                }), ct);
            if (response.StatusCode is System.Net.HttpStatusCode.BadRequest or
                System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
                throw new OfflineDenied("device-denied");
            response.EnsureSuccessStatusCode();
            var token = (await response.Content.ReadFromJsonAsync<TokenResponse>(ct))?.AccessToken
                ?? throw new OfflineDenied("token-unavailable");
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(cloud, "/lab/trust"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var result = await http.SendAsync(request, ct);
            result.EnsureSuccessStatusCode();
            var state = await result.Content.ReadFromJsonAsync<TrustedState>(ct) ?? throw new OfflineDenied("invalid-trust");
            if (state.EdgeId != Guid.Parse(config["OfflineLab:EdgeId"]!)) throw new OfflineDenied("wrong-edge");
            var previous = store.Read();
            store.Apply(state);
            clock.Anchor(state.CloudUtc);
            if (previous is not null && state.Version > previous.Version)
            {
                if (state.RevokedGrants.Except(previous.RevokedGrants).Any() || !state.EdgeActive ||
                    state.Operators.Any(o => o.Revoked))
                    audit.Write("revocation.received", Guid.NewGuid().ToString("N"));
                if (!state.Keys.Select(k => k.Kid).SequenceEqual(previous.Keys.Select(k => k.Kid)))
                    audit.Write("key.rotated", Guid.NewGuid().ToString("N"));
            }
            audit.Write("connection.synced", Guid.NewGuid().ToString("N"));
        }
        catch (HttpRequestException e) when (e.StatusCode is null &&
            e.HttpRequestError is HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError)
        {
            audit.Write("connection.unavailable", Guid.NewGuid().ToString("N"));
            throw;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            audit.Write("connection.unavailable", Guid.NewGuid().ToString("N"));
            throw;
        }
        catch
        {
            sessions.Clear();
            clock.Invalidate();
            audit.Write("connection.denied", Guid.NewGuid().ToString("N"), "sync-failed");
            throw;
        }
    }

    public async Task<object> Connectivity(CancellationToken ct)
    {
        async Task<bool> Reachable(Uri uri)
        {
            try { using var response = await http.GetAsync(uri, ct); return response.IsSuccessStatusCode; }
            catch (HttpRequestException) { return false; }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return false; }
        }
        var cloud = await Reachable(new Uri(Https(config["OfflineLab:Cloud"]), "/health"));
        var authority = Https(config["OfflineLab:Authority"]).AbsoluteUri.TrimEnd('/');
        var oidc = await Reachable(new Uri(authority + "/.well-known/openid-configuration"));
        return new { cloud, oidc };
    }
    private sealed record TokenResponse([property: System.Text.Json.Serialization.JsonPropertyName("access_token")] string AccessToken);
}

public static class EdgeProgram
{
    private sealed record ChallengeRequest(string Grant);
    private sealed record ProofRequest(string ChallengeId, string Signature);
    private static string Session(HttpContext context)
    {
        var value = context.Request.Headers.Authorization.ToString();
        if (!value.StartsWith("OfflineSession ", StringComparison.Ordinal)) throw new OfflineDenied("missing-session");
        return value["OfflineSession ".Length..];
    }

    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        if (!builder.Environment.IsEnvironment("Homologation") || builder.Configuration["OfflineLab:Enabled"] != "true")
            throw new InvalidOperationException("Offline laboratory is disabled.");
        var edge = Guid.Parse(builder.Configuration["OfflineLab:EdgeId"]!);
        builder.Services.AddSingleton<TimeProvider>(new LabTimeProvider(builder.Configuration["OfflineLab:ClockOffsetFile"]!));
        builder.Services.AddSingleton((builder.Configuration.GetSection("OfflineLimits").Get<OfflineLimits>() ?? new OfflineLimits()).Checked());
        builder.Services.AddSingleton<TrustedTime>();
        builder.Services.AddSingleton<MemoryOfflineStore>();
        builder.Services.AddSingleton<ITrustedStateStore>(s => s.GetRequiredService<MemoryOfflineStore>());
        builder.Services.AddSingleton<IOfflineSessionStore>(s => s.GetRequiredService<MemoryOfflineStore>());
        builder.Services.AddSingleton<IOfflineGrantStore>(s => s.GetRequiredService<MemoryOfflineStore>());
        builder.Services.AddSingleton<IOfflineAudit, LabAudit>();
        builder.Services.AddSingleton(s => new GrantValidator(s.GetRequiredService<ITrustedStateStore>(),
            s.GetRequiredService<TrustedTime>(), s.GetRequiredService<OfflineLimits>(), edge));
        builder.Services.AddSingleton<OfflineRuntime>();
        builder.Services.AddSingleton<ILocalOperatorVerifier>(s => s.GetRequiredService<OfflineRuntime>());
        builder.Services.AddSingleton(new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            { Timeout = TimeSpan.FromSeconds(5) });
        builder.Services.AddSingleton<CloudConnection>();
        builder.Services.AddAuthentication(OfflineSessionAuthentication.SchemeName)
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, OfflineSessionAuthentication>(
                OfflineSessionAuthentication.SchemeName, _ => { });
        builder.Services.AddAuthorization(options => options.AddPolicy("local",
            policy => policy.AddAuthenticationSchemes(OfflineSessionAuthentication.SchemeName).RequireAuthenticatedUser()));
        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            try { await next(); }
            catch (OfflineDenied) { context.Response.StatusCode = 403; }
            catch (HttpRequestException e) when (e.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden) { context.Response.StatusCode = 403; }
            catch (HttpRequestException) { context.Response.StatusCode = 503; }
            catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested) { context.Response.StatusCode = 503; }
        });
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/health", () => Results.Ok());
        app.MapPost("/lab/sync", async (CloudConnection cloud, CancellationToken ct) =>
        { await cloud.Sync(ct); return Results.Ok(); });
        app.MapGet("/lab/connectivity", (CloudConnection cloud, CancellationToken ct) => cloud.Connectivity(ct));
        app.MapPost("/lab/challenge", (ChallengeRequest request, ILocalOperatorVerifier verifier)
            => Results.Json(verifier.Create(request.Grant)));
        app.MapPost("/lab/session", (ProofRequest request, ILocalOperatorVerifier verifier)
            => Results.Json(new { session = verifier.Complete(request.ChallengeId, request.Signature) }));
        app.MapGet("/lab/identity", (HttpContext ctx, OfflineRuntime runtime) =>
        {
            var grant = runtime.Authorize(Session(ctx), OfflineFormat.Read);
            return Results.Json(new { grant.Operator, grant.EdgeId, grant.GrantId });
        }).RequireAuthorization("local");
        app.MapGet("/lab/permissions", (HttpContext ctx, OfflineRuntime runtime) =>
            Results.Json(runtime.Authorize(Session(ctx), OfflineFormat.Read).Permissions));
        app.MapPost("/lab/operation/{permission}", (string permission, HttpContext ctx, OfflineRuntime runtime) =>
        {
            runtime.Authorize(Session(ctx), permission);
            return Results.Ok(new { authorized = true });
        }).RequireAuthorization("local");
        app.MapPost("/lab/end", (HttpContext ctx, OfflineRuntime runtime) =>
        { runtime.End(Session(ctx)); return Results.Ok(); }).RequireAuthorization("local");
        // No issuance route exists in the Edge process.
        app.Run();
    }
}
