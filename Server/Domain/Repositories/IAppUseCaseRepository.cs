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

/// <summary>The use cases the admin assigned to the app clients.</summary>
public interface IAppUseCaseRepository
{
    /// <summary>All assignments.</summary>
    List<AppUseCaseAssignment> GetAssignments();

    /// <summary>The assignment of the client, or null when it has none.</summary>
    AppUseCaseAssignment? GetAssignment(string clientId);

    /// <summary>Adds an assignment; it is stored with <see cref="Save"/>.</summary>
    void AddAssignment(AppUseCaseAssignment assignment);

    /// <summary>Removes an assignment; it is stored with <see cref="Save"/>.</summary>
    void RemoveAssignment(AppUseCaseAssignment assignment);

    /// <summary>Stores what was added and changed.</summary>
    void Save();
}
