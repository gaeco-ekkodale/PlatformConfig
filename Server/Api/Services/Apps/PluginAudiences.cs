// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.PlatformConfig.Domain.Models;

namespace Gaeco.PlatformConfig.Api.Services.Apps;

/// <summary>
/// The audiences a plugin token gets besides the plugin's own client: the app servers its labels declare in
/// <c>app.client.audiences</c>.
/// </summary>
public static class PluginAudiences
{
    /// <summary>
    /// The servers <paramref name="clientId"/> declares, as far as they run: clients with a backend in an installed
    /// package, a prepared deployment or the snapshots. These have their audience mapper; a declared app that is not
    /// installed is left out, so the plugin still gets its token.
    /// </summary>
    public static List<string> Of(
        string clientId, IEnumerable<AppRegistration> registrations, IEnumerable<AppDeployment> preparedDeployments,
        IEnumerable<AppObservation> observations)
    {
        var clients = registrations.Where(r => !r.Uninstalled).SelectMany(r => r.Clients)
            .Concat(preparedDeployments.SelectMany(d => d.Clients))
            .Concat(observations.Select(o => o.Client))
            .ToList();
        var servers = clients.Where(client => client.HasBackend).Select(client => client.ClientId).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. clients.Where(client => client.ClientId == clientId)
                .SelectMany(client => client.Audiences)
                .Where(servers.Contains)
                .Distinct()
                .Order(StringComparer.Ordinal),
        ];
    }
}
