// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Gaeco.PlatformConfig.Api.Core.Options;

namespace Gaeco.PlatformConfig.Api.Core.Extensions;

/// <summary>
/// How the AppOrchestrator signs in: the header <see cref="HeaderName"/> with the key of
/// <see cref="RegistrationOptions"/>. Endpoints for it set <c>AuthSchemes(Scheme)</c> and <c>Policies(Policy)</c>.
/// </summary>
public static class PlatformKeyAuthentication
{
    /// <summary>The authentication scheme of the key.</summary>
    public const string Scheme = "PlatformKey";

    /// <summary>The policy: a request authenticated by that scheme.</summary>
    public const string Policy = "PlatformRegistration";

    public const string HeaderName = "X-Platform-Key";

    /// <summary>Compares in constant time; hashing first hides the length of the key as well.</summary>
    public static bool Matches(string? sent, string key) =>
        !string.IsNullOrEmpty(sent) && !string.IsNullOrEmpty(key)
        && CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(sent)), SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}

/// <summary>Authenticates a request that carries the registration key; without it or with another key, 401.</summary>
public class PlatformKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IOptions<RegistrationOptions> registration)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(PlatformKeyAuthentication.HeaderName, out var sent))
            return Task.FromResult(AuthenticateResult.NoResult());

        if (!PlatformKeyAuthentication.Matches(sent.ToString(), registration.Value.Key))
            return Task.FromResult(AuthenticateResult.Fail($"The header {PlatformKeyAuthentication.HeaderName} holds another key."));

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "app-orchestrator")], PlatformKeyAuthentication.Scheme);
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), PlatformKeyAuthentication.Scheme)));
    }
}
