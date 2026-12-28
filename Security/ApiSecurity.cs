using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace curitibano.microservico.junina.Security;

public static class ApiSecurity
{
    public static IServiceCollection AddApiSecurity(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var authority = configuration["Authentication:Authority"];
        var audience = configuration["Authentication:Audience"];
        var allowHttp = environment.IsDevelopment()
            && configuration.GetValue<bool>("Authentication:AllowHttpMetadata");

        if (string.IsNullOrWhiteSpace(authority) != string.IsNullOrWhiteSpace(audience))
            throw new InvalidOperationException("Configure Authentication:Authority and Authentication:Audience together.");

        if (!string.IsNullOrWhiteSpace(authority))
        {
            if (!Uri.TryCreate(authority, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttps
                    && !(allowHttp && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
                throw new InvalidOperationException("The identity authority must use HTTPS. HTTP is permitted only on loopback in Development when explicitly enabled.");
        }

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.RequireHttpsMetadata = !allowHttp;
                if (!string.IsNullOrWhiteSpace(authority))
                    options.Authority = authority;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = authority,
                    ValidateAudience = true,
                    ValidAudience = audience,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    ValidateIssuerSigningKey = true,
                    RequireSignedTokens = true,
                    ValidTypes = new[] { "at+jwt", "application/at+jwt" },
                    ClockSkew = TimeSpan.FromSeconds(30)
                };
                if (string.IsNullOrWhiteSpace(authority))
                {
                    // An unconfigured instance must never accept a bearer token.
                    options.Events = new JwtBearerEvents
                    {
                        OnMessageReceived = context =>
                        {
                            context.Fail("Identity authority is not configured.");
                            return Task.CompletedTask;
                        }
                    };
                }
            });

        services.AddAuthorization(options =>
        {
            var authenticated = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser().Build();
            options.DefaultPolicy = authenticated;
            options.FallbackPolicy = authenticated;
        });
        return services;
    }
}
