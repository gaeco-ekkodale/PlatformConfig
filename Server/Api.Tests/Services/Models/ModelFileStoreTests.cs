// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text;
using Gaeco.PlatformConfig.Api.Services.Models;

namespace Gaeco.PlatformConfig.Api.Tests.Services.Models;

/// <summary>The store names each file by its SHA-256 and removes what neither the database nor an upload needs.</summary>
public sealed class ModelFileStoreTests : IDisposable
{
    private readonly TestModelStore _store = new();
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    public void Dispose() => _store.Dispose();

    private Task<StoredModel> SaveAsync(string content, ModelLease lease) =>
        _store.Store.SaveAsync(new MemoryStream(Encoding.UTF8.GetBytes(content)), lease, _ct);

    [Fact]
    public async Task Save_NamesTheFileByItsHash_AndKeepsSameContentOnce()
    {
        using var lease = _store.Store.Lease();

        var first = await SaveAsync("ttl", lease);
        var second = await SaveAsync("ttl", lease);

        Assert.Equal(new StoredModel(_store.HashOf("ttl"), 3), first);
        Assert.Equal(first, second);
        Assert.Equal([first.Hash], _store.Hashes());
        using var reader = new StreamReader(_store.Store.OpenRead(first.Hash));
        Assert.Equal("ttl", await reader.ReadToEndAsync(_ct));
    }

    [Fact]
    public async Task CollectGarbage_KeepsReferencedAndLeasedFiles_AndRemovesTheOthers()
    {
        var referenced = _store.Save("referenced");
        _store.Save("unreferenced");
        var lease = _store.Store.Lease();
        var leased = await SaveAsync("leased", lease);

        _store.Store.CollectGarbage(() => new HashSet<string> { referenced.Hash });

        Assert.Equal(new[] { referenced.Hash, leased.Hash }.Order(), _store.Hashes());

        lease.Dispose();
        _store.Store.CollectGarbage(() => new HashSet<string> { referenced.Hash });

        Assert.Equal([referenced.Hash], _store.Hashes());
    }
}
