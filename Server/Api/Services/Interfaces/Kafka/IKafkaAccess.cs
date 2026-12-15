// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

namespace Gaeco.PlatformConfig.Api.Services.Interfaces.Kafka;

/// <summary>
/// Sets the Kafka rights and inboxes of the apps from their registrations, see
/// <see cref="Gaeco.PlatformConfig.Api.Services.Kafka.KafkaAccess.Apps"/>.
/// </summary>
public interface IKafkaAccess
{
    /// <summary>
    /// Lets the server log in to Kafka, creates the missing inboxes and makes the ACLs on the broker
    /// exactly those of the registered apps: apps no longer registered lose their rights. Does nothing
    /// when no broker is configured. Idempotent.
    /// </summary>
    /// <returns>
    /// True when everything succeeded; false when it failed, which is logged once and makes
    /// <see cref="Gaeco.PlatformConfig.Api.Services.Kafka.KafkaAccessReconciler"/> retry.
    /// </returns>
    Task<bool> ReconcileAsync();
}
