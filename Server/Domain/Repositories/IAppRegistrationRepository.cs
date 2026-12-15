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

namespace Gaeco.PlatformConfig.Domain.Repositories;

/// <summary>
/// The registrations of the installed packages, their deployments, the owners of the clients and what the snapshots
/// reported.
/// </summary>
public interface IAppRegistrationRepository
{
    /// <summary>The registration of the package, or null when it was never committed.</summary>
    AppRegistration? GetRegistration(string packageId);

    /// <summary>All registrations, uninstalled ones included.</summary>
    List<AppRegistration> GetRegistrations();

    /// <summary>The deployment with this operation id, or null.</summary>
    AppDeployment? GetDeployment(string operationId);

    /// <summary>The deployments that are prepared, neither committed nor aborted.</summary>
    List<AppDeployment> GetPreparedDeployments();

    /// <summary>What the snapshots reported for the client, or null.</summary>
    AppObservation? GetObservation(string clientId);

    /// <summary>What the snapshots reported, for all clients.</summary>
    List<AppObservation> GetObservations();

    /// <summary>Adds an observation; it is stored with <see cref="Save"/>.</summary>
    void AddObservation(AppObservation observation);

    /// <summary>Removes the observations of the clients, if any; it is stored with <see cref="Save"/>.</summary>
    void RemoveObservations(IEnumerable<string> clientIds);

    /// <summary>The package the client was claimed for, or null.</summary>
    AppClientOwner? GetOwner(string clientId);

    /// <summary>The clients claimed for the package.</summary>
    List<AppClientOwner> GetOwners(string packageId);

    /// <summary>Claims a client for a package; it is stored with <see cref="Save"/>.</summary>
    void AddOwner(AppClientOwner owner);

    /// <summary>Releases a client; it is stored with <see cref="Save"/>.</summary>
    void RemoveOwner(AppClientOwner owner);

    /// <summary>Adds a registration; it is stored with <see cref="Save"/>.</summary>
    void AddRegistration(AppRegistration registration);

    /// <summary>Adds a deployment; it is stored with <see cref="Save"/>.</summary>
    void AddDeployment(AppDeployment deployment);

    /// <summary>Stores what was added and changed.</summary>
    void Save();
}
