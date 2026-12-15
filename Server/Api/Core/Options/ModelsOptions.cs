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
/// The services that store the models (ontologies and guidelines) the packages bring along. The server calls them with
/// its own service account and names the owner.
/// </summary>
public class ModelsOptions
{
    public const string SectionName = "Models";

    /// <summary>The Guideline Service inside the environment's network, e.g. http://guideline-server:80.</summary>
    public string GuidelineUrl { get; set; } = string.Empty;

    /// <summary>The Ontology Service inside the environment's network, e.g. http://ontology-server:80.</summary>
    public string OntologyUrl { get; set; } = string.Empty;

    /// <summary>The folder with the platform's own models, imported at start with the owner <c>platform</c>.</summary>
    public string PlatformModelsFolder { get; set; } = "gaeco";

    /// <summary>
    /// The folder with the content of the models, one file per SHA-256; relative to the content root or absolute. In
    /// the container a bind mount, so the files outlive it.
    /// </summary>
    public string StorageFolder { get; set; } = "data/models";
}
