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

/// <summary>The models of the packages, the model files of the prepared deployments and the last snapshot.</summary>
public interface IAppModelRepository
{
    /// <summary>The models of the package.</summary>
    List<AppModel> GetModels(string packageId);

    /// <summary>All models, untracked.</summary>
    List<AppModel> GetModelInfos();

    /// <summary>The hashes of the content still needed: of the models not archived and of the prepared files.</summary>
    IReadOnlySet<string> GetReferencedHashes();

    void AddModel(AppModel model);

    /// <summary>The model files a prepare of the operation received.</summary>
    List<AppModelFile> GetModelFiles(string operationId);

    /// <summary>Replaces the model files of the operation.</summary>
    void SetModelFiles(string operationId, IEnumerable<AppModelFile> files);

    /// <summary>Drops the model files the package received in the operation.</summary>
    void RemoveModelFiles(string packageId, string operationId);

    /// <summary>Drops the model files of the package's other operations.</summary>
    void RemoveOtherModelFiles(string packageId, string operationId);

    /// <summary>The last snapshot, or null.</summary>
    PluginSnapshot? GetSnapshot();

    /// <summary>Stores the snapshot in place of the last one.</summary>
    void SetSnapshot(string plugins, string containers, DateTimeOffset receivedAt);

    /// <summary>Stores what was added and changed.</summary>
    void Save();
}
