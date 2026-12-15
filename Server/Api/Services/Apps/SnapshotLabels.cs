// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

namespace Gaeco.PlatformConfig.Api.Services.Apps;

/// <summary>The <c>app.*</c> labels of a service in a snapshot, added up over its containers of one Compose project.</summary>
/// <param name="Project">The Compose project of the containers; null when they were not started by Compose.</param>
/// <param name="Service">The Compose service.</param>
/// <param name="Labels">The <c>app.*</c> labels.</param>
public sealed record SnapshotLabels(string? Project, string Service, Dictionary<string, string?> Labels);
