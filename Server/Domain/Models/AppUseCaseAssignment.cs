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

/// <summary>
/// The use cases the admin assigned to an app client: all of them, or a list. A client without an assignment gets
/// none. The Kafka rights on the state topics follow it.
/// </summary>
public class AppUseCaseAssignment
{
    /// <summary>The client id, <c>core-&lt;slug&gt;</c> or <c>app-&lt;slug&gt;</c>.</summary>
    public required string ClientId { get; set; }

    /// <summary>True: every use case, also those created later; <see cref="UseCaseIds"/> is empty then.</summary>
    public bool All { get; set; }

    /// <summary>The use cases, when not <see cref="All"/>; never empty, an empty assignment is removed.</summary>
    public List<Guid> UseCaseIds { get; set; } = [];

    /// <summary>When the assignment last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}
