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

/// <summary>The PluginHost of the environment, which gets the list of the MFEs from this server.</summary>
public class PluginHostOptions
{
    public const string SectionName = "PluginHost";

    /// <summary>The PluginHost's server inside the environment's network, e.g. http://plugin-host-server:80.</summary>
    public string Url { get; set; } = string.Empty;
}
