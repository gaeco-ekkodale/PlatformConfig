// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Threading.Channels;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Kafka;

namespace Gaeco.PlatformConfig.Api.Services.Kafka;

/// <summary>
/// Asks <see cref="KafkaAccessReconciler"/> to reconcile again. Requests made while one is pending count once.
/// </summary>
public sealed class KafkaAccessRequests
{
    private readonly Channel<bool> _pending = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    private int _deferred;

    public void Request() => _pending.Writer.TryWrite(true);

    /// <summary>
    /// Asks to reconcile once <see cref="ReleaseDeferred"/> is called: inside a transaction that changes what the
    /// reconciliation reads, which it would not see before the commit.
    /// </summary>
    public void RequestDeferred() => Interlocked.Exchange(ref _deferred, 1);

    /// <summary>Requests the reconciliation <see cref="RequestDeferred"/> asked for, if any.</summary>
    public void ReleaseDeferred()
    {
        if (Interlocked.Exchange(ref _deferred, 0) == 1)
            Request();
    }

    public bool IsPending => _pending.Reader.TryPeek(out _);

    internal ValueTask<bool> WaitAsync(CancellationToken cancellationToken) => _pending.Reader.ReadAsync(cancellationToken);

    /// <summary>Drops a pending request: the reconciliation that starts now covers it.</summary>
    internal void Clear() => _pending.Reader.TryRead(out _);
}

/// <summary>
/// Reconciles the Kafka access of the registered apps (<see cref="IKafkaAccess.ReconcileAsync"/>) at startup and
/// whenever one failed (<see cref="KafkaAccessRequests"/>), until it succeeds: first after 1 s, then twice as long
/// each time, at most 60 s. Otherwise it does nothing.
/// </summary>
public class KafkaAccessReconciler(
    IServiceScopeFactory scopes,
    IKafkaAclManager acls,
    KafkaAccessRequests requests,
    ILogger<KafkaAccessReconciler> logger) : BackgroundService
{
    internal static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(60);

    internal TimeSpan FirstDelay { get; init; } = TimeSpan.FromSeconds(1);

    internal static TimeSpan NextDelay(TimeSpan delay) => delay * 2 < MaxDelay ? delay * 2 : MaxDelay;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!acls.IsEnabled)
        {
            logger.LogWarning("Kafka:Address is not set: the server grants no Kafka rights.");
            return;
        }

        requests.Request();
        while (true)
        {
            await requests.WaitAsync(stoppingToken);
            await ReconcileUntilCompleteAsync(stoppingToken);
        }
    }

    private async Task ReconcileUntilCompleteAsync(CancellationToken stoppingToken)
    {
        var delay = FirstDelay;
        for (var attempt = 1; ; attempt++)
        {
            requests.Clear();
            bool complete;
            using (var scope = scopes.CreateScope())
                complete = await scope.ServiceProvider.GetRequiredService<IKafkaAccess>().ReconcileAsync();
            if (complete)
            {
                if (attempt > 1)
                    logger.LogInformation("The Kafka access of the apps is complete after {Attempts} attempts.", attempt);
                return;
            }
            logger.LogDebug("Retrying the Kafka access of the apps in {Delay}.", delay);
            await Task.Delay(delay, stoppingToken);
            delay = NextDelay(delay);
        }
    }
}
