using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Junina.OfflineCloud;
using Junina.OfflineEdge;
using Junina.OfflineSecurity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Junina.Tests;

public sealed class OfflineSessionPolicyTests
{
    [Theory]
    [InlineData(OfflineFormat.Read, 200, 403)]
    [InlineData(OfflineFormat.Write, 403, 200)]
    public async Task SessionAuthenticationDoesNotRequireAResourcePermission(string permission, int read, int write)
    {
        var time = TimeProvider.System;
        var limits = new OfflineLimits();
        var issuer = new OfflineGrantIssuer(limits, time);
        using var rsa = RSA.Create(2048);
        var edge = Guid.NewGuid();
        var identity = new OperatorId("https://issuer.test", "synthetic");
        var state = new TrustedState(1, time.GetUtcNow(), edge, true, issuer.Rotate(1, false),
            [new(identity, "credential", Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo()), 1, [permission], false)], [], []);
        var store = new MemoryOfflineStore();
        store.Apply(state);
        var clock = new TrustedTime(time, limits);
        clock.Anchor(state.CloudUtc);
        var runtime = new OfflineRuntime(new(store, clock, limits, edge), store, store, store, clock, limits, new NullOfflineAudit());
        var challenge = runtime.Create(issuer.Issue(identity, state));
        var signature = Base64UrlEncoder.Encode(rsa.SignData(Base64UrlEncoder.DecodeBytes(challenge.Message),
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        var session = runtime.Complete(challenge.Id, signature);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton(runtime);
        builder.Services.AddAuthentication(OfflineSessionAuthentication.SchemeName)
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, OfflineSessionAuthentication>(
                OfflineSessionAuthentication.SchemeName, _ => { });
        builder.Services.AddAuthorization();
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/identity", () => Results.Ok()).RequireAuthorization();
        app.MapGet("/{permission}", (string permission, OfflineRuntime local, HttpContext ctx) =>
        {
            try
            {
                local.Authorize(ctx.Request.Headers.Authorization.ToString()["OfflineSession ".Length..], permission);
                return Results.Ok();
            }
            catch (OfflineDenied) { return Results.StatusCode(403); }
        }).RequireAuthorization();
        await app.StartAsync();
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("OfflineSession", session);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/identity")).StatusCode);
        Assert.Equal(read, (int)(await client.GetAsync("/" + OfflineFormat.Read)).StatusCode);
        Assert.Equal(write, (int)(await client.GetAsync("/" + OfflineFormat.Write)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/unknown.permission")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/identity")).StatusCode);
    }
}
