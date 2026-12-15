// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

namespace Gaeco.PlatformConfig.Api.Services.Apps;

/// <summary>
/// Rights in Keycloak that the service accounts of platform services need, fixed in code; no label can request
/// them. The registration assigns them whenever it registers such a client with a service account.
/// </summary>
public static class PlatformServiceAccounts
{
    /// <summary>The client of the AccessService.</summary>
    public const string AccessClientId = "core-access";

    /// <summary>
    /// The AccessService reads the groups of the realm (<c>GET /admin/realms/&lt;realm&gt;/groups</c>) and the
    /// groups of a user (<c>GET /admin/realms/&lt;realm&gt;/users/&lt;id&gt;/groups</c>).
    /// </summary>
    private static readonly string[] AccessRoles = ["query-groups", "view-users"];

    /// <summary>The roles of the client <c>realm-management</c> the client's service account gets; mostly none.</summary>
    public static IReadOnlyList<string> RealmManagementRoles(string clientId) =>
        clientId == AccessClientId ? AccessRoles : [];
}
