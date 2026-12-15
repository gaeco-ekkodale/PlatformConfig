// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.PlatformConfig.Api.Services.Kafka;
using Gaeco.PlatformConfig.Domain.Models;
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Api.Services.Apps;

/// <summary>
/// The use cases each app client gets: the event router always all of them; else the admin's assignment; else none.
/// A new use case reaches an app only if the admin assigns it, or assigned the app all use cases.
/// </summary>
public sealed class UseCaseGrants
{
    private readonly Dictionary<string, AppUseCaseAssignment> _assignments;

    /// <param name="assignments">The admin's assignments.</param>
    public UseCaseGrants(IEnumerable<AppUseCaseAssignment> assignments) =>
        _assignments = assignments.ToDictionary(a => a.ClientId, StringComparer.Ordinal);

    /// <summary>Whether the client's use cases are fixed: the event router reads and checks all of them.</summary>
    public static bool IsFixed(string clientId) => clientId == KafkaAppAcls.EventRouterClientId;

    /// <summary>The use cases of the client.</summary>
    public UseCaseGrant For(string clientId) =>
        IsFixed(clientId) ? UseCaseGrant.Everything
        : !_assignments.TryGetValue(clientId, out var assignment) ? UseCaseGrant.None
        : assignment.All ? UseCaseGrant.Everything
        : UseCaseGrant.Of(assignment.UseCaseIds);

    /// <summary>Whether the admin assigned the client its use cases.</summary>
    public bool IsAssigned(string clientId) => _assignments.ContainsKey(clientId);

    /// <summary>Reads the assignments.</summary>
    public static UseCaseGrants Read(IAppUseCaseRepository assignments) => new(assignments.GetAssignments());
}
