// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Confluent.Kafka.Admin;
using Gaeco.PlatformConfig.Api.Services.Kafka;

namespace Gaeco.PlatformConfig.Api.Services.Interfaces.Kafka;

/// <summary>
/// Sets the Kafka rights (ACLs) of the apps, see <see cref="Gaeco.PlatformConfig.Api.Services.Kafka.KafkaAppAcls"/>,
/// and creates their inboxes.
/// </summary>
public interface IKafkaAclManager
{
    /// <summary>False when no broker is configured; then nothing is granted.</summary>
    bool IsEnabled { get; }

    /// <summary>
    /// Creates the missing inboxes of the apps and makes the ACLs on the broker exactly theirs:
    /// apps that are no longer registered lose their rights. <paramref name="apps"/> is read
    /// while no other reconciliation runs, so an app registered meanwhile keeps its rights.
    /// </summary>
    Task ReconcileAsync(Func<IReadOnlyCollection<KafkaApp>> apps);

    /// <summary>The ACLs of <paramref name="apps"/> the broker lacks; none when no broker is configured.</summary>
    Task<IReadOnlyList<AclBinding>> MissingAsync(IReadOnlyCollection<KafkaApp> apps);
}
