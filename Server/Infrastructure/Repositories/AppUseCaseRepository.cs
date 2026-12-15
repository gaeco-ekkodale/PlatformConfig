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
public class AppUseCaseRepository(PlatformConfigDbContext dbContext) : IAppUseCaseRepository
{
    /// <inheritdoc />
    public List<AppUseCaseAssignment> GetAssignments() => dbContext.AppUseCaseAssignments.ToList();

    /// <inheritdoc />
    public AppUseCaseAssignment? GetAssignment(string clientId) =>
        dbContext.AppUseCaseAssignments.FirstOrDefault(a => a.ClientId == clientId);

    /// <inheritdoc />
    public void AddAssignment(AppUseCaseAssignment assignment) => dbContext.AppUseCaseAssignments.Add(assignment);

    /// <inheritdoc />
    public void RemoveAssignment(AppUseCaseAssignment assignment) => dbContext.AppUseCaseAssignments.Remove(assignment);

    /// <inheritdoc />
    public void Save() => dbContext.SaveChanges();
}
