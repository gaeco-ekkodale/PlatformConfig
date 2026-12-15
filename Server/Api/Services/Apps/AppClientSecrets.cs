// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Collections.Concurrent;

namespace Gaeco.PlatformConfig.Api.Services.Apps;

/// <summary>
/// The client secrets of <c>app.client.secret</c>, in memory only: never in the database, never in a log. Keeps the
/// last secret the labels of a prepare or snapshot named per client, for the repair, and the secret a prepare replaced,
/// for the abort. After a restart both are empty until the next prepare or snapshot.
/// </summary>
public sealed class AppClientSecrets
{
    private readonly ConcurrentDictionary<string, string> _declared = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<(string OperationId, string ClientId), string> _replaced = new();

    /// <summary>Keeps the secrets the labels name, per client id.</summary>
    public void Declare(IReadOnlyDictionary<string, string> secrets)
    {
        foreach (var (clientId, secret) in secrets)
            _declared[clientId] = secret;
    }

    /// <summary>The last secret the labels named for the client.</summary>
    public string? Declared(string clientId) => _declared.GetValueOrDefault(clientId);

    /// <summary>Keeps the secret a prepare replaced; a later prepare of the same operation keeps the first.</summary>
    public void Replaced(string operationId, string clientId, string secret) =>
        _replaced.TryAdd((operationId, clientId), secret);

    /// <summary>The secrets the prepares of the operation replaced, per client id.</summary>
    public Dictionary<string, string> ReplacedBy(string operationId) =>
        _replaced.Where(entry => entry.Key.OperationId == operationId)
            .ToDictionary(entry => entry.Key.ClientId, entry => entry.Value, StringComparer.Ordinal);

    /// <summary>Forgets the replaced secrets of an operation that ended.</summary>
    public void Forget(string operationId)
    {
        foreach (var key in _replaced.Keys.Where(key => key.OperationId == operationId))
            _replaced.TryRemove(key, out _);
    }
}
