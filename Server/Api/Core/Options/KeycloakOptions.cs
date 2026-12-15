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
/// The realm of the environment and the server's own client, which holds the admin rights in it: it manages the
/// clients of the apps, logs in to Kafka as its admin and calls the Guideline and Ontology Service.
/// </summary>
public class KeycloakOptions
{
    public const string SectionName = "Keycloak";
    public required string Host { get; set; }
    public required string Realm { get; set; }

    /// <summary>The server's own confidential client, e.g. core-platform-config.</summary>
    public required string ClientId { get; set; }
    public required string ClientSecret { get; set; }

    /// <summary>The PluginHost's confidential client, which exchanges the user tokens for plugin tokens.</summary>
    public string PluginHostClientId { get; set; } = "core-plugin-host-server";

    /// <summary>The public client the shell signs in with; its user tokens are what the PluginHost exchanges.</summary>
    public string ShellClientId { get; set; } = "core-plugin-host-client";

    /// <summary>
    /// The client of the PlatformConfig MFE: users reach this server with tokens the PluginHost exchanged for it, and
    /// its role <see cref="AdminRole"/> makes them admins.
    /// </summary>
    public string UserClientId { get; set; } = "core-platform-config";

    /// <summary>The client role of an admin of <see cref="UserClientId"/>.</summary>
    public string AdminRole { get; set; } = "admin";
}
