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
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Api.Services.Kafka;
using Gaeco.PlatformConfig.Domain.Models;
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Api.Tests.Services.Apps;

/// <summary>A deleted use case leaves every assignment, and the Kafka rights follow once the projection committed.</summary>
public class UseCaseAssignmentCleanupTests
{
    private static readonly Guid Deleted = Guid.NewGuid();
    private static readonly Guid Kept = Guid.NewGuid();

    private readonly IAppUseCaseRepository _repository = Substitute.For<IAppUseCaseRepository>();
    private readonly KafkaAccessRequests _requests = new();
    private readonly UseCaseAssignmentCleanup _sut;
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    public UseCaseAssignmentCleanupTests() =>
        _sut = new UseCaseAssignmentCleanup(_repository, _requests, TimeProvider.System, NullLogger<UseCaseAssignmentCleanup>.Instance);

    private static UseCaseChanges DeletedUseCase(Guid id) => new() { DeletedUseCases = [new UseCaseDeletedChange { UseCaseId = id }] };

    [Fact]
    public async Task ADeletedUseCase_LeavesTheAssignments_AndAnEmptyOneIsRemoved()
    {
        var both = new AppUseCaseAssignment { ClientId = "app-both", UseCaseIds = [Kept, Deleted] };
        var only = new AppUseCaseAssignment { ClientId = "app-only", UseCaseIds = [Deleted] };
        var other = new AppUseCaseAssignment { ClientId = "app-other", UseCaseIds = [Kept] };
        _repository.GetAssignments().Returns([both, only, other]);

        await _sut.OnBatchAppliedAsync(DeletedUseCase(Deleted), _ct);

        Assert.Equal([Kept], both.UseCaseIds);
        Assert.Equal([Kept], other.UseCaseIds);
        _repository.Received(1).RemoveAssignment(only);
        _repository.DidNotReceive().RemoveAssignment(both);
        // The projection saves with its batch.
        _repository.DidNotReceive().Save();
    }

    [Fact]
    public async Task TheKafkaRights_AreReconciled_OnlyAfterTheBatchIsCommitted()
    {
        _repository.GetAssignments().Returns([new AppUseCaseAssignment { ClientId = "app-only", UseCaseIds = [Deleted] }]);

        await _sut.OnBatchAppliedAsync(DeletedUseCase(Deleted), _ct);
        Assert.False(_requests.IsPending);

        await _sut.OnCaughtUpAsync("ekkodale.gaeco.core-use-case.public.usecases", _ct);
        Assert.True(_requests.IsPending);
    }

    [Fact]
    public async Task AUseCaseNoAppHas_ChangesNothing()
    {
        _repository.GetAssignments().Returns([new AppUseCaseAssignment { ClientId = "app-all", All = true }]);

        await _sut.OnBatchAppliedAsync(DeletedUseCase(Deleted), _ct);
        await _sut.OnCaughtUpAsync("ekkodale.gaeco.core-use-case.public.usecases", _ct);

        Assert.False(_requests.IsPending);
        _repository.DidNotReceiveWithAnyArgs().RemoveAssignment(default!);
    }
}
