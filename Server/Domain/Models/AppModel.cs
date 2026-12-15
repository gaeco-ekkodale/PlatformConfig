// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

namespace Gaeco.PlatformConfig.Domain.Models;

/// <summary>What a model file holds.</summary>
public enum AppModelKind
{
    /// <summary>An ontology (<c>*.ttl</c>), stored by the Ontology Service.</summary>
    Ontology,

    /// <summary>A guideline (<c>*.guideline</c>), stored by the Guideline Service.</summary>
    Guideline,
}

/// <summary>
/// A model a package brings in its files folder, or a model of the platform. Its owner in the Guideline or Ontology
/// Service is the package id. <see cref="Hash"/> is what the package declares, <see cref="UploadedHash"/> what the
/// service has; they differ until an upload succeeds.
/// </summary>
public class AppModel
{
    /// <summary>The package the model belongs to, its owner in the service; <c>platform</c> for the platform's own.</summary>
    public required string PackageId { get; set; }

    /// <summary>The path of the file relative to the package's files folder, e.g. <c>mont-aas.ttl</c>.</summary>
    public required string Path { get; set; }

    public AppModelKind Kind { get; set; }

    /// <summary>The SHA-256 of the content, hex; the name of the file in the model store of the server.</summary>
    public required string Hash { get; set; }

    /// <summary>The size of the content in bytes.</summary>
    public long Size { get; set; }

    /// <summary>The hash of the content the service has; null before the first upload.</summary>
    public string? UploadedHash { get; set; }

    /// <summary>The id of the ontology or guideline in its service; null before the first upload.</summary>
    public Guid? ModelId { get; set; }

    /// <summary>The ontology IRI or the guideline identifier the file declares, as the check reported it.</summary>
    public string? Identifier { get; set; }

    /// <summary>True when the package no longer declares the model or was uninstalled: the service handed it to the admin.</summary>
    public bool Archived { get; set; }

    /// <summary>Why the last upload or archive failed; null when it succeeded.</summary>
    public string? Error { get; set; }

    /// <summary>When the state last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>A model file a prepare of a deployment received; commit uploads it, abort drops it.</summary>
public class AppModelFile
{
    /// <summary>The AppOrchestrator's operation id.</summary>
    public required string OperationId { get; set; }

    /// <summary>The package being deployed.</summary>
    public required string PackageId { get; set; }

    /// <summary>The path relative to the package's files folder.</summary>
    public required string Path { get; set; }

    public AppModelKind Kind { get; set; }

    /// <summary>The SHA-256 of the content, hex; the name of the file in the model store of the server.</summary>
    public required string Hash { get; set; }

    /// <summary>The size of the content in bytes.</summary>
    public long Size { get; set; }

    /// <summary>The ontology IRI or the guideline identifier, as the check reported it.</summary>
    public string? Identifier { get; set; }
}

/// <summary>The last snapshot of the AppOrchestrator: the containers it reported, passed on to the PluginHost.</summary>
public class PluginSnapshot
{
    /// <summary>One row only.</summary>
    public int Id { get; set; } = 1;

    /// <summary>The MFE containers as JSON, unread: the PluginHost decides what makes a plugin.</summary>
    public required string Plugins { get; set; }

    /// <summary>All containers with <c>app.*</c> labels as JSON, unread: the PluginHost reads the labels of the MFEs.</summary>
    public string Containers { get; set; } = "[]";

    /// <summary>When it arrived.</summary>
    public DateTimeOffset ReceivedAt { get; set; }

    /// <summary>Why the PluginHost did not take it; null when it did.</summary>
    public string? Error { get; set; }
}
