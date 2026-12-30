using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace curitibano.microservico.junina.Security;

public static class ApiSecurity
{
    public static Task ValidateHumanClient(TokenValidatedContext context)
    {
        var clients = context.HttpContext.RequestServices.GetRequiredService<HumanClientPolicy>();
        if (context.Principal is null || !clients.Allows(TokenClient.From(context.Principal)))
        {
            RequestAudit.RejectedToken(context.HttpContext, false);
            context.Fail("Client is not authorized for human authentication.");
        }
        else if (AuthenticatedIdentity.From(context.Principal) is { } identity)
        {
            var recorder = context.HttpContext.RequestServices.GetRequiredService<Junina.SecurityAudit.SecurityAuditRecorder>();
            var audit = RequestAudit.Context(context.HttpContext,
                Junina.SecurityAudit.AuditActor.Human(identity.Issuer, identity.Subject));
            recorder.TryWrite(Junina.SecurityAudit.SecurityAuditEventType.TokenValidated, audit);
        }
        return Task.CompletedTask;
    }

    public static Task ValidateEdgeClient(TokenValidatedContext context)
    {
        var clients = context.HttpContext.RequestServices.GetRequiredService<HumanClientPolicy>();
        var identity = context.Principal is null ? null : EdgeIdentity.From(context.Principal);
        if (identity is null || clients.Allows(identity.ClientId))
        {
            RequestAudit.RejectedToken(context.HttpContext, true);
            context.Fail("A distinct registered device identity is required.");
        }
        return Task.CompletedTask;
    }

    public static IServiceCollection AddApiSecurity(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var authority = configuration["Authentication:Authority"];
        var audience = configuration["Authentication:Audience"];
        var edgeAudience = configuration["Authentication:EdgeAudience"];
        var allowHttp = environment.IsDevelopment() && configuration.GetValue<bool>("Authentication:AllowHttpMetadata");

        if (string.IsNullOrWhiteSpace(authority) != string.IsNullOrWhiteSpace(audience))
            throw new InvalidOperationException("Configure Authentication:Authority and Authentication:Audience together.");
        if (!string.IsNullOrWhiteSpace(edgeAudience) && string.Equals(edgeAudience, audience, StringComparison.Ordinal))
            throw new InvalidOperationException("Edge and commercial audiences must differ.");
        if (!string.IsNullOrWhiteSpace(authority) &&
            (!Uri.TryCreate(authority, UriKind.Absolute, out var uri)
             || (uri.Scheme != Uri.UriSchemeHttps && !(allowHttp && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))))
            throw new InvalidOperationException("The identity authority must use HTTPS.");

        services.Configure<HumanClientOptions>(options =>
            options.ClientIds = configuration.GetSection("Authentication:HumanClients").Get<string[]>() ?? []);
        services.AddSingleton<HumanClientPolicy>();

        void Configure(JwtBearerOptions options, string? expectedAudience, bool edge)
        {
            options.MapInboundClaims = false;
            options.RequireHttpsMetadata = !allowHttp;
            if (!string.IsNullOrWhiteSpace(authority)) options.Authority = authority;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true, ValidIssuer = authority,
                ValidateAudience = true, ValidAudience = expectedAudience,
                ValidateLifetime = true, RequireExpirationTime = true,
                ValidateIssuerSigningKey = true, RequireSignedTokens = true,
                ValidTypes = new[] { "at+jwt", "application/at+jwt" },
                ClockSkew = TimeSpan.FromSeconds(30)
            };
            options.Events = new JwtBearerEvents
            {
                OnAuthenticationFailed = context =>
                {
                    RequestAudit.RejectedToken(context.HttpContext, edge);
                    return Task.CompletedTask;
                },
                OnMessageReceived = context =>
                {
                    if (string.IsNullOrWhiteSpace(authority) || string.IsNullOrWhiteSpace(expectedAudience))
                        context.Fail("Identity authority or audience is not configured.");
                    return Task.CompletedTask;
                },
                OnTokenValidated = edge ? ValidateEdgeClient : ValidateHumanClient
            };
        }

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options => Configure(options, audience, false))
            .AddJwtBearer(EdgePermissions.Scheme, options => Configure(options, edgeAudience, true));
        services.AddJuninaAuthorization();
        services.AddEdgeAuthorization();
        return services;
    }
}
