// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text.Json.Serialization;

namespace Gaeco.PlatformConfig.Domain.Models;

/// <summary>
/// The committed state of an installed package: the Keycloak clients its labels declare.
/// The Kafka rights of the apps are derived from it.
/// </summary>
public class AppRegistration
{
    /// <summary>The package id from the AppRegistry.</summary>
    public required string PackageId { get; set; }

    /// <summary>The name of the stack the AppOrchestrator runs the package in.</summary>
    public required string Stack { get; set; }

    /// <summary>The clients the package declares.</summary>
    public List<AppClient> Clients { get; set; } = [];

    /// <summary>True after the AppOrchestrator reported the package removed: its clients are disabled.</summary>
    public bool Uninstalled { get; set; }

    /// <summary>When the state last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// A client the AppOrchestrator's snapshots reported from the labels of containers, also of stacks it did not
/// deploy, while no deployment manages it. It exists in Keycloak and keeps its Kafka rights until a deployment
/// takes it over or its package is uninstalled.
/// </summary>
public class AppObservation
{
    /// <summary>The client id.</summary>
    public required string ClientId { get; set; }

    /// <summary>The client as the labels declare it, merged over all snapshots since.</summary>
    public required AppClient Client { get; set; }

    /// <summary>
    /// The Compose project the client is bound to: only labels of its containers change the client. Null while no
    /// project is bound, and for the PlatformConfig Server's own client, which changes only from the server's project.
    /// </summary>
    public string? Project { get; set; }

    /// <summary>When the state last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// The package a client belongs to. The first prepare that declares a free name claims it; an abort of the
/// deployment that claimed it and a commit without the client release it. An uninstall keeps it.
/// </summary>
public class AppClientOwner
{
    /// <summary>The client id.</summary>
    public required string ClientId { get; set; }

    /// <summary>The package id.</summary>
    public required string PackageId { get; set; }
}

/// <summary>
/// One deployment of a package (install or update) by the AppOrchestrator, identified by its operation id.
/// Prepare only adds and records here what it added; commit removes what the package no longer declares;
/// abort takes back the additions.
/// </summary>
public class AppDeployment
{
    /// <summary>The AppOrchestrator's operation id.</summary>
    public required string OperationId { get; set; }

    /// <summary>The package being deployed.</summary>
    public required string PackageId { get; set; }

    /// <summary>The name of the stack.</summary>
    public required string Stack { get; set; }

    /// <summary>The clients this deployment declares.</summary>
    public List<AppClient> Clients { get; set; } = [];

    /// <summary>What prepare added in Keycloak, per client.</summary>
    public List<AppClientAdditions> Added { get; set; } = [];

    /// <summary>Where the deployment stands.</summary>
    public AppDeploymentState State { get; set; }

    /// <summary>When the state last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Where a deployment stands.</summary>
public enum AppDeploymentState
{
    /// <summary>Prepared; its clients have their Kafka rights until it is committed or aborted.</summary>
    Prepared,

    /// <summary>Committed: its clients are the package's registration.</summary>
    Committed,

    /// <summary>Aborted: its additions are taken back.</summary>
    Aborted,

    /// <summary>Ended by a later commit or by the uninstall of its package, without taking anything back.</summary>
    Superseded,
}

/// <summary>A Keycloak client as the labels of a package declare it.</summary>
public class AppClient
{
    /// <summary>The client id, the value of <c>app.client</c>.</summary>
    public required string ClientId { get; set; }

    /// <summary>The backend services of the client; each gets its id and secret.</summary>
    public List<string> BackendServices { get; set; } = [];

    /// <summary>True when an MFE belongs to the client: it is then a plugin, reached by token exchange.</summary>
    public bool Mfe { get; set; }

    /// <summary>True when the client gets Kafka access.</summary>
    public bool Kafka { get; set; }

    /// <summary>True when the client gets an inbox to the event router.</summary>
    public bool Inbox { get; set; }

    /// <summary>The client roles by name, with their descriptions.</summary>
    public Dictionary<string, string> Roles { get; set; } = [];

    /// <summary>
    /// The client ids of the other app servers the client's plugin calls: its exchanged token names them in
    /// <c>aud</c> besides its own client.
    /// </summary>
    public List<string> Audiences { get; set; } = [];

    /// <summary>True when a backend belongs to the client: it then has a service account and a secret.</summary>
    [JsonIgnore]
    public bool HasBackend => BackendServices.Count > 0;
}

/// <summary>What one deployment added to a client in Keycloak, so that abort can take it back.</summary>
public class AppClientAdditions
{
    /// <summary>The client id.</summary>
    public required string ClientId { get; set; }

    /// <summary>The deployment claimed the client for its package (<see cref="AppClientOwner"/>).</summary>
    public bool Claimed { get; set; }

    /// <summary>The deployment created the client.</summary>
    public bool Created { get; set; }

    /// <summary>The deployment enabled the client, which was disabled.</summary>
    public bool Enabled { get; set; }

    /// <summary>The deployment enabled the client's service account.</summary>
    public bool ServiceAccount { get; set; }

    /// <summary>The deployment gave the client the scope <c>kafka</c>.</summary>
    public bool KafkaScope { get; set; }

    /// <summary>The roles the deployment created.</summary>
    public List<string> Roles { get; set; } = [];
}
