// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Gaeco.PlatformConfig.Api.Core.Options;

namespace Gaeco.PlatformConfig.Api.Services.Models;

/// <summary>A model file in the store: its SHA-256 (hex), which is its name there, and its size.</summary>
public sealed record StoredModel(string Hash, long Size);

/// <summary>A model file exceeds <see cref="ModelFileStore.MaxFileBytes"/>.</summary>
public class ModelTooLargeException(string message) : Exception(message);

/// <summary>
/// The content of the model files on disk (<see cref="ModelsOptions.StorageFolder"/>), named by their SHA-256; the
/// database keeps hash and size only. A file arrives in the subfolder <c>.incoming</c> first and is moved to its name
/// once its hash is known; what an upload left there is removed at start. Files neither the database nor a running
/// upload (<see cref="ModelLease"/>) refers to are removed by <see cref="CollectGarbage"/>.
/// </summary>
public sealed class ModelFileStore
{
    /// <summary>The largest model file: an IFC guideline has about 300 MB.</summary>
    public const long MaxFileBytes = 1L << 30;

    private const string IncomingFolder = ".incoming";

    private readonly Lock _lock = new();
    private readonly Dictionary<string, int> _leased = new(StringComparer.Ordinal);
    private readonly ILogger<ModelFileStore> _logger;

    public ModelFileStore(IOptions<ModelsOptions> options, IHostEnvironment environment, ILogger<ModelFileStore> logger)
        : this(Path.GetFullPath(Path.Combine(environment.ContentRootPath, options.Value.StorageFolder)), logger)
    {
    }

    public ModelFileStore(string root, ILogger<ModelFileStore> logger)
    {
        Root = root;
        _logger = logger;
        var incoming = Directory.CreateDirectory(Path.Combine(Root, IncomingFolder));
        foreach (var file in incoming.EnumerateFiles())
            TryDelete(file.FullName);
    }

    /// <summary>The folder of the files.</summary>
    public string Root { get; }

    /// <summary>A lease for the files of an upload: they stay until it is disposed, referenced or not.</summary>
    public ModelLease Lease() => new(this);

    /// <summary>
    /// Writes the stream to the store while hashing it, in chunks; content the store has already is kept once.
    /// </summary>
    /// <param name="lease">Keeps the file until the database refers to it.</param>
    /// <exception cref="ModelTooLargeException">The stream is longer than <see cref="MaxFileBytes"/>.</exception>
    public async Task<StoredModel> SaveAsync(Stream content, ModelLease lease, CancellationToken ct)
    {
        var incoming = Path.Combine(Root, IncomingFolder, Path.GetRandomFileName());
        try
        {
            string hash;
            long size = 0;
            await using (var file = new FileStream(incoming, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                             81920, FileOptions.Asynchronous))
            {
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[81920];
                int read;
                while ((read = await content.ReadAsync(buffer, ct)) > 0)
                {
                    size += read;
                    if (size > MaxFileBytes)
                        throw new ModelTooLargeException($"A model may have at most {MaxFileBytes >> 20} MB.");
                    sha.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), ct);
                }
                hash = Convert.ToHexStringLower(sha.GetHashAndReset());
            }

            lock (_lock)
            {
                Acquire(lease, hash);
                var target = PathOf(hash);
                if (File.Exists(target))
                    File.Delete(incoming);
                else
                    File.Move(incoming, target);
            }
            return new StoredModel(hash, size);
        }
        finally
        {
            if (File.Exists(incoming))
                File.Delete(incoming);
        }
    }

    /// <summary>Takes the file of the hash into the lease, if the store has it.</summary>
    /// <returns>False when the store lacks the file.</returns>
    public bool TryLease(string hash, ModelLease lease)
    {
        lock (_lock)
        {
            if (!File.Exists(PathOf(hash)))
                return false;
            Acquire(lease, hash);
            return true;
        }
    }

    /// <summary>Opens the file of the hash for reading.</summary>
    /// <exception cref="FileNotFoundException">The store lacks the file.</exception>
    public Stream OpenRead(string hash) =>
        new FileStream(PathOf(hash), FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

    /// <summary>Removes the files neither <paramref name="referenced"/> names nor a lease holds.</summary>
    /// <param name="referenced">The hashes the database refers to; read after the leases, so an upload that ends in
    /// between is in one of both.</param>
    public int CollectGarbage(Func<IReadOnlySet<string>> referenced)
    {
        // Listed first: a file created later belongs to a lease taken before it was created.
        var files = Directory.EnumerateFiles(Root).Where(file => IsHash(Path.GetFileName(file))).ToList();
        HashSet<string> leased;
        lock (_lock)
            leased = [.. _leased.Keys];
        var keep = referenced();

        var removed = 0;
        foreach (var file in files)
        {
            var hash = Path.GetFileName(file);
            if (keep.Contains(hash) || leased.Contains(hash))
                continue;
            lock (_lock)
            {
                if (_leased.ContainsKey(hash))
                    continue;
                TryDelete(file);
                removed++;
            }
        }
        if (removed > 0)
            _logger.LogInformation("Removed {Count} model file(s) nothing refers to any more.", removed);
        return removed;
    }

    internal void Release(IEnumerable<string> hashes)
    {
        lock (_lock)
            foreach (var hash in hashes)
                if (_leased.TryGetValue(hash, out var count))
                {
                    if (count > 1)
                        _leased[hash] = count - 1;
                    else
                        _leased.Remove(hash);
                }
    }

    private void Acquire(ModelLease lease, string hash)
    {
        _leased[hash] = _leased.GetValueOrDefault(hash) + 1;
        lease.Hashes.Add(hash);
    }

    private static bool IsHash(string name) => name.Length == 64 && name.All(char.IsAsciiHexDigitLower);

    private string PathOf(string hash) =>
        IsHash(hash) ? Path.Combine(Root, hash) : throw new ArgumentException($"'{hash}' is no SHA-256 in hex.", nameof(hash));

    private void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (IOException ex)
        {
            _logger.LogWarning("The model file {File} could not be removed: {Error}", file, ex.Message);
        }
    }
}

/// <summary>The model files of an upload; the store keeps them until the lease is disposed.</summary>
public sealed class ModelLease(ModelFileStore store) : IDisposable
{
    internal List<string> Hashes { get; } = [];

    public void Dispose()
    {
        store.Release(Hashes);
        Hashes.Clear();
    }
}
