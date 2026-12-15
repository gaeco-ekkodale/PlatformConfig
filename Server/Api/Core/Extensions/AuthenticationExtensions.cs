// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Gaeco.PlatformConfig.Api.Core.Options;

namespace Gaeco.PlatformConfig.Api.Core.Extensions;

/// <summary>
/// Extensions for configuring authentication and authorization.
/// </summary>
public static class AuthenticationExtensions
{
    /// <summary>
    /// Configures JWT authentication using Keycloak as the identity provider.
    /// </summary>
    /// <param name="services">The service collection to configure</param>
    public static void ConfigureAuthentication(this IServiceCollection services)
    {
        var serviceProvider = services.BuildServiceProvider();
        var opts = serviceProvider.GetRequiredService<IOptions<KeycloakOptions>>().Value;

        var authorityUrl = $"{opts.Host}/realms/{opts.Realm}";
        var keycloakUsesHttps = opts.Host.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = authorityUrl;
                options.IncludeErrorDetails = true;
                options.Events = new JwtBearerEvents
                {
                    OnAuthenticationFailed = context =>
                    {
                        context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                            .CreateLogger(typeof(AuthenticationExtensions))
                            .LogDebug("Authentication failed: {Message}", context.Exception.Message);
                        return Task.CompletedTask;
                    }
                };

                // Users come with the token the PluginHost exchanged for the PlatformConfig MFE.
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateAudience = true,
                    ValidAudience = opts.UserClientId,
                    // The realm's issuer from its metadata: Keycloak names it after its public address
                    // (KC_HOSTNAME), also where the container reaches Keycloak under another one.
                    ValidateIssuer = true,
                    ValidateLifetime = true,
                    NameClaimType = "preferred_username",
                };

                // Allow HTTP metadata when Keycloak is on HTTP (e.g. Docker internal)
                options.RequireHttpsMetadata = keycloakUsesHttps;
            })
            // The AppOrchestrator: the registration key, checked in every environment.
            .AddScheme<AuthenticationSchemeOptions, PlatformKeyAuthenticationHandler>(PlatformKeyAuthentication.Scheme, null);
    }

    /// <summary>
    /// Configures authorization policies for the application.
    /// </summary>
    /// <param name="services">The service collection to configure</param>
    public static void ConfigureAuthorization(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy(AdminPolicy.Name, policy => policy
                .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser()
                .AddRequirements(new AdminRequirement()))
            .AddPolicy(PlatformKeyAuthentication.Policy, policy => policy
                .AddAuthenticationSchemes(PlatformKeyAuthentication.Scheme)
                .RequireAuthenticatedUser());
        services.AddSingleton<IAuthorizationHandler, AdminAuthorizationHandler>();
    }
}