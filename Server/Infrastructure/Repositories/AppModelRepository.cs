// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Microsoft.EntityFrameworkCore;
using Gaeco.PlatformConfig.Domain.Models;
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Infrastructure.Repositories;

/// <inheritdoc />
public class AppModelRepository(PlatformConfigDbContext dbContext) : IAppModelRepository
{
    /// <inheritdoc />
    public List<AppModel> GetModels(string packageId) =>
        dbContext.AppModels.Where(m => m.PackageId == packageId).OrderBy(m => m.Path).ToList();

    /// <inheritdoc />
    public List<AppModel> GetModelInfos() =>
        dbContext.AppModels.AsNoTracking().OrderBy(m => m.PackageId).ThenBy(m => m.Path).ToList();

    /// <inheritdoc />
    public IReadOnlySet<string> GetReferencedHashes() =>
        dbContext.AppModels.Where(m => !m.Archived).Select(m => m.Hash)
            .Union(dbContext.AppModelFiles.Select(f => f.Hash))
            .ToHashSet(StringComparer.Ordinal);

    /// <inheritdoc />
    public void AddModel(AppModel model) => dbContext.AppModels.Add(model);

    /// <inheritdoc />
    public List<AppModelFile> GetModelFiles(string operationId) =>
        dbContext.AppModelFiles.Where(f => f.OperationId == operationId).OrderBy(f => f.Path).ToList();

    /// <inheritdoc />
    public void SetModelFiles(string operationId, IEnumerable<AppModelFile> files)
    {
        dbContext.AppModelFiles.RemoveRange(dbContext.AppModelFiles.Where(f => f.OperationId == operationId));
        dbContext.AppModelFiles.AddRange(files);
    }

    /// <inheritdoc />
    public void RemoveModelFiles(string packageId, string operationId) =>
        dbContext.AppModelFiles.RemoveRange(
            dbContext.AppModelFiles.Where(f => f.PackageId == packageId && f.OperationId == operationId));

    /// <inheritdoc />
    public void RemoveOtherModelFiles(string packageId, string operationId) =>
        dbContext.AppModelFiles.RemoveRange(
            dbContext.AppModelFiles.Where(f => f.PackageId == packageId && f.OperationId != operationId));

    /// <inheritdoc />
    public PluginSnapshot? GetSnapshot() => dbContext.PluginSnapshots.FirstOrDefault();

    /// <inheritdoc />
    public void SetSnapshot(string plugins, string containers, DateTimeOffset receivedAt)
    {
        var snapshot = dbContext.PluginSnapshots.FirstOrDefault();
        if (snapshot is null)
            dbContext.PluginSnapshots.Add(new PluginSnapshot { Plugins = plugins, Containers = containers, ReceivedAt = receivedAt });
        else
        {
            snapshot.Plugins = plugins;
            snapshot.Containers = containers;
            snapshot.ReceivedAt = receivedAt;
        }
    }

    /// <inheritdoc />
    public void Save() => dbContext.SaveChanges();
}
