// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

namespace Gaeco.PlatformConfig.Api.Core.Options;

/// <summary>
/// Kafka rights of the apps, from their registrations. The server logs in to the broker with its own Keycloak client
/// (<see cref="KeycloakOptions"/>), which the broker lists as super user.
/// </summary>
public class KafkaOptions
{
    public const string SectionName = "Kafka";

    /// <summary>Broker address. Empty: the server sets no Kafka rights.</summary>
    public string? Address { get; set; }

    /// <summary>
    /// Keycloak's token endpoint for the server's broker login, as the server reaches Keycloak inside its network.
    /// Empty: built from <see cref="KeycloakOptions.Host"/> and <see cref="KeycloakOptions.Realm"/>.
    /// </summary>
    public string? TokenEndpoint { get; set; }
}
