// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Kafka;
using Gaeco.PlatformConfig.Api.Services.Kafka;

namespace Gaeco.PlatformConfig.Api.Tests.Services.Kafka;

/// <summary>Reconciles at startup and after a failure until it succeeds, otherwise not at all.</summary>
public sealed class KafkaAccessReconcilerTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly IKafkaAccess _access = Substitute.For<IKafkaAccess>();
    private readonly IKafkaAclManager _acls = Substitute.For<IKafkaAclManager>();
    private readonly KafkaAccessRequests _requests = new();
    private readonly ServiceProvider _services;
    private readonly KafkaAccessReconciler _sut;
    private int _calls;

    public KafkaAccessReconcilerTests()
    {
        _acls.IsEnabled.Returns(true);
        _services = new ServiceCollection().AddScoped(_ => _access).BuildServiceProvider();
        _sut = new KafkaAccessReconciler(
            _services.GetRequiredService<IServiceScopeFactory>(), _acls, _requests, NullLogger<KafkaAccessReconciler>.Instance)
        {
            FirstDelay = TimeSpan.FromMilliseconds(1),
        };
    }

    public void Dispose()
    {
        _sut.Dispose();
        _services.Dispose();
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>The reconciliations return <paramref name="results"/> in turn, then the last one.</summary>
    private void Results(params bool[] results)
    {
        var queue = new Queue<bool>(results);
        _access.ReconcileAsync().Returns(_ =>
        {
            Interlocked.Increment(ref _calls);
            return Task.FromResult(queue.Count > 1 ? queue.Dequeue() : queue.Peek());
        });
    }

    private async Task UntilCalls(int calls)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (Volatile.Read(ref _calls) < calls && DateTime.UtcNow < deadline)
            await Task.Delay(5, Cancel);
        Assert.Equal(calls, Volatile.Read(ref _calls));
    }

    [Fact]
    public async Task RetriesAFailedStartup_UntilItSucceeds_ThenWaits()
    {
        Results(false, false, true);

        await _sut.StartAsync(Cancel);
        await UntilCalls(3);
        await Task.Delay(200, Cancel);
        await _sut.StopAsync(Cancel);

        Assert.Equal(3, _calls);
    }

    /// <summary>A failed registration requests a retry; requests made meanwhile count once.</summary>
    [Fact]
    public async Task ReconcilesAgain_WhenRequested()
    {
        Results(true);

        await _sut.StartAsync(Cancel);
        await UntilCalls(1);
        _requests.Request();
        _requests.Request();
        await UntilCalls(2);
        await Task.Delay(200, Cancel);
        await _sut.StopAsync(Cancel);

        Assert.Equal(2, _calls);
    }

    [Fact]
    public void Backoff_DoublesUpToAMinute()
    {
        var delay = TimeSpan.FromSeconds(1);
        var delays = new List<double>();
        for (var i = 0; i < 9; i++, delay = KafkaAccessReconciler.NextDelay(delay))
            delays.Add(delay.TotalSeconds);

        Assert.Equal([1, 2, 4, 8, 16, 32, 60, 60, 60], delays);
    }

    [Fact]
    public async Task DoesNothing_WithoutABroker()
    {
        _acls.IsEnabled.Returns(false);

        await _sut.StartAsync(Cancel);
        await Task.Delay(100, Cancel);
        await _sut.StopAsync(Cancel);

        await _access.DidNotReceive().ReconcileAsync();
    }
}
