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

/// <summary>
/// A registration call the server refuses: the endpoint answers with <see cref="StatusCode"/> and the errors.
/// </summary>
public class AppRegistrationException(int statusCode, IReadOnlyList<string> errors)
    : Exception(string.Join(" ", errors))
{
    public AppRegistrationException(int statusCode, string error) : this(statusCode, [error])
    {
    }

    /// <summary>The HTTP status code to answer with.</summary>
    public int StatusCode { get; } = statusCode;

    /// <summary>What is wrong, one message each.</summary>
    public IReadOnlyList<string> Errors { get; } = errors;
}
