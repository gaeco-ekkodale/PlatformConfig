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
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Infrastructure.Repositories;

/// <inheritdoc />
public class AppRegistrationRepository(PlatformConfigDbContext dbContext) : IAppRegistrationRepository
{
    /// <inheritdoc />
    public AppRegistration? GetRegistration(string packageId) =>
        dbContext.AppRegistrations.FirstOrDefault(r => r.PackageId == packageId);

    /// <inheritdoc />
    public List<AppRegistration> GetRegistrations() => dbContext.AppRegistrations.ToList();

    /// <inheritdoc />
    public AppDeployment? GetDeployment(string operationId) =>
        dbContext.AppDeployments.FirstOrDefault(d => d.OperationId == operationId);

    /// <inheritdoc />
    public List<AppDeployment> GetPreparedDeployments() =>
        dbContext.AppDeployments.Where(d => d.State == AppDeploymentState.Prepared).ToList();

    /// <inheritdoc />
    public AppObservation? GetObservation(string clientId) =>
        dbContext.AppObservations.FirstOrDefault(o => o.ClientId == clientId);

    /// <inheritdoc />
    public List<AppObservation> GetObservations() => dbContext.AppObservations.ToList();

    /// <inheritdoc />
    public void AddObservation(AppObservation observation) => dbContext.AppObservations.Add(observation);

    /// <inheritdoc />
    public void RemoveObservations(IEnumerable<string> clientIds)
    {
        var ids = clientIds.ToList();
        dbContext.AppObservations.RemoveRange(dbContext.AppObservations.Where(o => ids.Contains(o.ClientId)));
    }

    /// <inheritdoc />
    public AppClientOwner? GetOwner(string clientId) =>
        dbContext.AppClientOwners.FirstOrDefault(o => o.ClientId == clientId);

    /// <inheritdoc />
    public List<AppClientOwner> GetOwners(string packageId) =>
        dbContext.AppClientOwners.Where(o => o.PackageId == packageId).ToList();

    /// <inheritdoc />
    public void AddOwner(AppClientOwner owner) => dbContext.AppClientOwners.Add(owner);

    /// <inheritdoc />
    public void RemoveOwner(AppClientOwner owner) => dbContext.AppClientOwners.Remove(owner);

    /// <inheritdoc />
    public void AddRegistration(AppRegistration registration) => dbContext.AppRegistrations.Add(registration);

    /// <inheritdoc />
    public void AddDeployment(AppDeployment deployment) => dbContext.AppDeployments.Add(deployment);

    /// <inheritdoc />
    public void Save() => dbContext.SaveChanges();
}
