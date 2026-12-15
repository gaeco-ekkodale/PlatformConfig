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
/// The key of the app registration and the snapshot. The AppOrchestrator reads it from the label
/// <c>orchestrator.platform.key</c> of this server and sends it as header <c>X-Platform-Key</c>.
/// </summary>
public class RegistrationOptions
{
    public const string SectionName = "Registration";

    /// <summary>The key, generated per environment.</summary>
    public string Key { get; set; } = string.Empty;
}
