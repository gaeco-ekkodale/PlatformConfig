// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.UseCase.Projection;
using Gaeco.PlatformConfig.Api.Services.Kafka;
using Gaeco.PlatformConfig.Domain.Models;
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Api.Services.Apps;

/// <summary>Stores the use cases the admin assigns to an app client.</summary>
public interface IUseCaseAssignmentService
{
    /// <summary>
    /// Assigns the client all use cases or those listed; with neither, the use cases are no longer set and the
    /// client gets none. Refuses with <see cref="AppRegistrationException"/> (400) a client id that is no module
    /// (<see cref="KafkaAppAcls.IsModuleId"/>), the event router, and use cases the server does not know. Sets no Kafka rights.
    /// </summary>
    /// <returns>The client's use cases now.</returns>
    Task<ClientUseCases> AssignAsync(string clientId, bool all, IReadOnlyCollection<Guid> useCaseIds, CancellationToken ct);
}

/// <inheritdoc />
public sealed class UseCaseAssignmentService(
    IAppUseCaseRepository assignments,
    IUseCaseCatalog useCases,
    TimeProvider clock) : IUseCaseAssignmentService
{
    /// <inheritdoc />
    public async Task<ClientUseCases> AssignAsync(string clientId, bool all, IReadOnlyCollection<Guid> useCaseIds, CancellationToken ct)
    {
        if (!KafkaAppAcls.IsModuleId(clientId))
            throw new AppRegistrationException(StatusCodes.Status400BadRequest,
                $"{clientId} is no module client: use core-<slug> or app-<slug>, the value of its label app.client.");
        if (UseCaseGrants.IsFixed(clientId))
            throw new AppRegistrationException(StatusCodes.Status400BadRequest,
                $"{clientId} reads every use case; its use cases cannot be assigned.");

        List<Guid> ids = all ? [] : [.. useCaseIds.Distinct().Order()];
        if (ids.Count > 0)
        {
            var known = (await useCases.GetUseCasesAsync(ids, ct)).Select(u => u.UseCaseId).ToHashSet();
            var unknown = ids.Where(id => !known.Contains(id)).ToList();
            if (unknown.Count > 0)
                throw new AppRegistrationException(StatusCodes.Status400BadRequest,
                    $"Unknown use case{(unknown.Count == 1 ? string.Empty : "s")}: {string.Join(", ", unknown)}.");
        }

        var assignment = assignments.GetAssignment(clientId);
        if (!all && ids.Count == 0)
        {
            if (assignment is not null)
                assignments.RemoveAssignment(assignment);
        }
        else
        {
            if (assignment is null)
                assignments.AddAssignment(assignment = new AppUseCaseAssignment { ClientId = clientId });
            assignment.All = all;
            assignment.UseCaseIds = ids;
            assignment.UpdatedAt = clock.GetUtcNow();
        }
        assignments.Save();

        return ClientUseCases.Of(UseCaseGrants.Read(assignments), clientId);
    }
}
