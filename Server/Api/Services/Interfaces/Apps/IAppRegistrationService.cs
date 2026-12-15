// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.PlatformConfig.Api.Services.Apps;

namespace Gaeco.PlatformConfig.Api.Services.Interfaces.Apps;

/// <summary>
/// Registers the packages the AppOrchestrator deploys: their Keycloak clients, roles and Kafka access,
/// declared by the <c>app.*</c> labels of their services. A deployment first only adds (prepare), removes
/// what is no longer declared once the stack runs (commit) and takes its additions back when it failed (abort).
/// Every method throws <see cref="AppRegistrationException"/> for a call it refuses.
/// Prepare, commit, abort and uninstall take no <see cref="CancellationToken"/> on purpose: cancelled midway,
/// they would leave Keycloak and Kafka half changed. They run to the end; a Keycloak call ends after 10 s
/// (<see cref="Gaeco.PlatformConfig.Api.Services.Keycloak.KeycloakAvailabilityHandler"/>), a Kafka admin call after 30 s.
/// </summary>
public interface IAppRegistrationService
{
    /// <summary>
    /// Adds what the labels declare and is missing: clients, service accounts, the scope "kafka", roles and
    /// Kafka rights, and records what it added. Every client with a backend needs <c>app.client.secret</c> (400
    /// otherwise); its client gets that secret, created with it or set on it. Claims the names no package owns for the package; a name of another
    /// package or of the platform is refused with 409. Idempotent per operation id. Under the same operation id with
    /// other labels it adds what those need to the recorded additions; the deployment then declares these labels.
    /// </summary>
    /// <returns>Per service the environment variables it gets from the registration: none, the services bring their
    /// client id and secret.</returns>
    Task<Dictionary<string, Dictionary<string, string>>> PrepareAsync(
        string packageId, string operationId, string stack, IReadOnlyDictionary<string, Dictionary<string, string?>> services);

    /// <summary>
    /// Makes the deployment the package's registration and removes the roles, service accounts, Kafka scopes,
    /// clients and Kafka rights it no longer declares. Idempotent.
    /// </summary>
    Task CommitAsync(string packageId, string operationId);

    /// <summary>
    /// Takes back what the prepares of the deployment added: deletes the clients they created, the roles they
    /// created and the Kafka rights only the deployment had, and sets the secrets back it replaced (known in memory
    /// only, so not after a restart). Topics stay. Idempotent; an unknown operation id is no error.
    /// </summary>
    Task AbortAsync(string packageId, string operationId);

    /// <summary>Disables the clients of the package (they stay) and revokes their Kafka rights. Idempotent.</summary>
    Task UninstallAsync(string packageId);

    /// <summary>
    /// Adds to the clients of an installed package what Keycloak and Kafka lack of what it declares: enables them,
    /// the scope "kafka", roles, the role user for the group Admin, the fixed rights of a service account and the
    /// secret of the last prepare or snapshot, if one is known since this server started. Creates no client and removes
    /// nothing.
    /// </summary>
    /// <returns>What could not be repaired, e.g. a client missing in Keycloak.</returns>
    Task<List<string>> RepairAsync(string packageId);

    /// <summary>
    /// Completes the existing clients the containers of the AppOrchestrator's snapshot declare, also those of
    /// stacks it did not deploy: only adds what is missing (the scope "kafka", roles, the role user for the group
    /// Admin, the fixed rights of a service account) and keeps their Kafka rights and inbox until a deployment takes
    /// the client over or its package is uninstalled. Sets no secret, creates no service account and removes nothing; in
    /// local mode (<see cref="Gaeco.PlatformConfig.Api.Core.Options.AppsOptions"/>) it creates missing clients, a backend's
    /// with the secret of <c>app.client.secret</c>.
    /// A client changes only from the Compose project it is bound to, recorded with its observation: the first project
    /// that declares it alone, before anything is done in Keycloak; declared from several projects at first, it waits.
    /// The binding ends when no container of its project declares the client any more; a single other project that
    /// declares it in the same snapshot takes it over. The server's own client changes only from <paramref name="hostProject"/>. Labels of containers without a project
    /// change nothing. Of a client a deployment manages only the secret of its stack's labels is kept, for the repair.
    /// Skipped with a log line: clients a deployment manages, labels from another project, invalid labels, a missing
    /// or disabled client. Idempotent.
    /// </summary>
    /// <param name="clients">Per value of <c>app.client</c> the <c>app.*</c> labels of each service per project.</param>
    /// <param name="hostProject">The Compose project of this server's stack; null when it was not started by Compose.</param>
    Task ReconcileSnapshotAsync(IReadOnlyDictionary<string, List<SnapshotLabels>> clients, string? hostProject);
}
