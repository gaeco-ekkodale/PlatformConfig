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
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Api.Services.Apps;

/// <summary>
/// Drops a deleted use case from every assignment, in the transaction of the projection's batch; an assignment left
/// without use cases is removed, so the client has none. Once the batch is committed and the
/// projection has caught up, the Kafka rights are reconciled.
/// </summary>
public sealed class UseCaseAssignmentCleanup(
    IAppUseCaseRepository assignments,
    KafkaAccessRequests requests,
    TimeProvider clock,
    ILogger<UseCaseAssignmentCleanup> logger) : IUseCaseProjectionHandler
{
    /// <inheritdoc />
    public Task OnBatchAppliedAsync(UseCaseChanges changes, CancellationToken cancellationToken)
    {
        if (changes.DeletedUseCases.Count == 0)
            return Task.CompletedTask;

        var deleted = changes.DeletedUseCases.Select(d => d.UseCaseId).ToHashSet();
        var changed = new List<string>();
        foreach (var assignment in assignments.GetAssignments().Where(a => a.UseCaseIds.Any(deleted.Contains)))
        {
            assignment.UseCaseIds = [.. assignment.UseCaseIds.Where(id => !deleted.Contains(id))];
            assignment.UpdatedAt = clock.GetUtcNow();
            if (!assignment.All && assignment.UseCaseIds.Count == 0)
                assignments.RemoveAssignment(assignment);
            changed.Add(assignment.ClientId);
        }
        // The projection saves the changes with its batch.
        if (changed.Count > 0)
        {
            logger.LogInformation("Deleted use cases {UseCases} are no longer assigned to {Clients}.",
                string.Join(", ", deleted), string.Join(", ", changed));
            requests.RequestDeferred();
        }
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task OnCaughtUpAsync(string topic, CancellationToken cancellationToken)
    {
        requests.ReleaseDeferred();
        return Task.CompletedTask;
    }
}

/// <summary>The use cases without a broker: none.</summary>
public sealed class NoUseCases : IUseCaseCatalog
{
    /// <inheritdoc />
    public Task<IReadOnlyList<UseCaseInfo>> GetUseCasesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<UseCaseInfo>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<UseCaseInfo>> GetUseCasesAsync(IEnumerable<Guid> useCaseIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<UseCaseInfo>>([]);

    /// <inheritdoc />
    public Task<UseCaseInfo?> FindUseCaseAsync(Guid useCaseId, CancellationToken cancellationToken = default) =>
        Task.FromResult<UseCaseInfo?>(null);
}
