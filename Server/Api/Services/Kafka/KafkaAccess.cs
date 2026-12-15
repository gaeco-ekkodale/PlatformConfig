// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Confluent.Kafka;
using Microsoft.Extensions.Options;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Kafka;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Keycloak;
using Gaeco.PlatformConfig.Domain.Models;
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Api.Services.Kafka;

/// <summary>
/// How apps log in to Kafka: with the access token of their Keycloak service account
/// (client credentials), requested with the scope "kafka". The scope adds the audience
/// "kafka", which the broker requires; the broker's principal is the token's client_id.
/// </summary>
public static class KafkaLogin
{
    public const string Scope = "kafka";
    public const string Audience = "kafka";
}

/// <inheritdoc />
public class KafkaAccess(
    IKeycloakClientManager keycloak,
    IKafkaAclManager acls,
    IAppRegistrationRepository registrations,
    IAppUseCaseRepository useCases,
    IOptions<KeycloakOptions> keycloakOptions,
    KafkaAccessRequests retries,
    ILogger<KafkaAccess> logger) : IKafkaAccess
{
    /// <inheritdoc />
    public async Task<bool> ReconcileAsync()
    {
        if (!acls.IsEnabled)
            return true;

        try
        {
            // The server's own login comes first: it sets the rights through it.
            var own = keycloakOptions.Value.ClientId;
            if (!await keycloak.EnableKafkaLogin(own))
                throw new InvalidOperationException($"Keycloak client {own} not found, so it cannot log in to Kafka.");

            await acls.ReconcileAsync(() => Apps(
                registrations.GetRegistrations(), registrations.GetPreparedDeployments(), registrations.GetObservations(),
                UseCaseGrants.Read(useCases)));
            return true;
        }
        catch (KafkaException ex)
        {
            logger.LogWarning("Could not set the Kafka rights and inboxes of the apps, the broker answered: {Reason} ({Code}). Retrying later.",
                ex.Error.Reason, ex.Error.Code);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not set the Kafka rights and inboxes of the apps. Retrying later.");
        }
        retries.Request();
        return false;
    }

    /// <summary>
    /// The modules with Kafka access (<see cref="ModuleIds"/>): those of the installed packages, those of the prepared
    /// deployments, which keep theirs until they are committed or aborted, and those the snapshots reported. Side
    /// clients are left out: they get no module rights. A module has an inbox when one of them declares it, and the use
    /// cases of <paramref name="grants"/>, none without.
    /// </summary>
    public static IReadOnlyCollection<KafkaApp> Apps(
        IEnumerable<AppRegistration> registrations, IEnumerable<AppDeployment> preparedDeployments,
        IEnumerable<AppObservation> observations, UseCaseGrants? grants = null)
    {
        var packages = registrations.Where(r => !r.Uninstalled).Select(r => (r.PackageId, r.Clients))
            .Concat(preparedDeployments.Select(d => (d.PackageId, d.Clients)))
            .ToList();
        var observed = observations.Select(o => o.Client).ToList();
        var modules = ModuleIds(packages, observed.Select(client => client.ClientId));
        return packages.SelectMany(package => package.Clients)
            .Concat(observed)
            .Where(client => client.Kafka && modules.Contains(client.ClientId))
            .GroupBy(client => client.ClientId, StringComparer.Ordinal)
            .Select(clients => new KafkaApp(clients.Key, clients.Any(client => client.Inbox))
            {
                UseCases = grants?.For(clients.Key) ?? UseCaseGrant.None,
            })
            .OrderBy(app => app.ClientId, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// The client ids that are modules. Of a package: the client named like the package, the value of
    /// <c>app.client</c> of the repo's module; its other clients <c>&lt;package id&gt;-&lt;part&gt;</c> are side clients.
    /// A client the snapshot reported without a package is a module unless it is named
    /// <c>&lt;module&gt;-&lt;part&gt;</c> after a package or another such client.
    /// </summary>
    public static IReadOnlySet<string> ModuleIds(
        IEnumerable<(string PackageId, List<AppClient> Clients)> packages, IEnumerable<string> observed)
    {
        var packageList = packages.ToList();
        var modules = packageList
            .Where(package => package.Clients.Any(client => client.ClientId == package.PackageId))
            .Select(package => package.PackageId)
            .ToHashSet(StringComparer.Ordinal);
        var observedIds = observed.ToHashSet(StringComparer.Ordinal);
        var parents = packageList.Select(package => package.PackageId).Concat(observedIds).ToHashSet(StringComparer.Ordinal);
        foreach (var clientId in observedIds.Where(id => !parents.Any(parent => id.StartsWith(parent + "-", StringComparison.Ordinal))))
            modules.Add(clientId);
        return modules;
    }
}
