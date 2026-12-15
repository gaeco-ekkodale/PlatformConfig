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
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Gaeco.PlatformConfig.Api.Core.Options;

namespace Gaeco.PlatformConfig.Api.Core.Extensions;

/// <summary>
/// The policy of the endpoints of the admin UI: the role <see cref="KeycloakOptions.AdminRole"/> of the PlatformConfig
/// MFE's client (<see cref="KeycloakOptions.UserClientId"/>), as the Guideline and Ontology Service decide it.
/// </summary>
public static class AdminPolicy
{
    /// <summary>The name of the policy.</summary>
    public const string Name = "Admin";

    /// <summary>
    /// Whether <c>resource_access.&lt;clientId&gt;.roles</c> of the access token contains <paramref name="role"/>.
    /// </summary>
    public static bool HasClientRole(ClaimsPrincipal user, string clientId, string role) =>
        user.FindAll("resource_access").Any(claim => HasClientRole(claim.Value, clientId, role));

    private static bool HasClientRole(string resourceAccess, string clientId, string role)
    {
        try
        {
            using var json = JsonDocument.Parse(resourceAccess);
            return json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty(clientId, out var client)
                && client.ValueKind == JsonValueKind.Object
                && client.TryGetProperty("roles", out var roles)
                && roles.ValueKind == JsonValueKind.Array
                && roles.EnumerateArray().Any(entry => entry.ValueKind == JsonValueKind.String && entry.GetString() == role);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

/// <summary>The caller has to be an admin, see <see cref="AdminPolicy"/>.</summary>
public sealed class AdminRequirement : IAuthorizationRequirement;

/// <summary>Decides <see cref="AdminRequirement"/> on the client and the role in <see cref="KeycloakOptions"/>.</summary>
public sealed class AdminAuthorizationHandler(IOptions<KeycloakOptions> options) : AuthorizationHandler<AdminRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, AdminRequirement requirement)
    {
        if (AdminPolicy.HasClientRole(context.User, options.Value.UserClientId, options.Value.AdminRole))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
