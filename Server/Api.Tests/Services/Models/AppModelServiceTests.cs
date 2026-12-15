// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Api.Services.Models;
using Gaeco.PlatformConfig.Domain.Models;
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Api.Tests.Services.Models;

/// <summary>
/// Prepare checks the models of a package with the package id as owner and fails before anything is added; commit
/// uploads them, abort drops them, an uninstall archives them. The content goes through the store in a temporary
/// folder.
/// </summary>
public sealed class AppModelServiceTests : IDisposable
{
    private readonly FakeAppModels _repository = new();
    private readonly IModelServiceClient _services = Substitute.For<IModelServiceClient>();
    private readonly TestModelStore _store = new();
    private readonly AppModelService _sut;
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    /// <summary>Per path the content of the last upload.</summary>
    private readonly Dictionary<string, string> _uploaded = [];

    public AppModelServiceTests()
    {
        _services.CheckAsync(default, default!, default!, default!, default, default)
            .ReturnsForAnyArgs(new ModelCheck([], false, null));
        _services.UploadAsync(default, default!, default!, default!, default).ReturnsForAnyArgs(call =>
        {
            if (call.ArgAt<Stream>(2) is { } content)
                _uploaded[call.ArgAt<string>(1)] = new StreamReader(content).ReadToEnd();
            return Task.FromResult(Guid.NewGuid());
        });
        _sut = new AppModelService(_repository, _services, _store.Store, TimeProvider.System, NullLogger<AppModelService>.Instance);
    }

    public void Dispose() => _store.Dispose();

    private Dictionary<string, StoredModel> Files(params (string Path, string Content)[] files) =>
        files.ToDictionary(f => f.Path, f => _store.Save(f.Content));

    private async Task InstallAsync(string operationId, params (string Path, string Content)[] files)
    {
        _sut.Keep(operationId, await _sut.CheckAsync("aasx", operationId, Files(files), _ct));
        Assert.Empty(await _sut.CommitAsync("aasx", operationId, _ct));
    }

    [Fact]
    public async Task Check_AsksTheServiceOfEachFile_WithThePackageAsOwner()
    {
        var files = await _sut.CheckAsync("aasx", "op-1", Files(("mont-aas.ttl", "ttl"), ("mont-aas.guideline", "{}")), _ct);

        Assert.Equal(["mont-aas.guideline", "mont-aas.ttl"], files.Select(f => f.Path));
        await _services.Received(1).CheckAsync(AppModelKind.Ontology, "mont-aas.ttl", Arg.Any<Stream>(), "aasx", null, _ct);
        await _services.Received(1).CheckAsync(AppModelKind.Guideline, "mont-aas.guideline", Arg.Any<Stream>(), "aasx", null, _ct);
    }

    [Theory]
    [InlineData("readme.md")]
    [InlineData("../mont.ttl")]
    [InlineData("/mont.ttl")]
    public async Task Check_RefusesAFileThatIsNoModelOrOutsideTheFolder(string path)
    {
        var ex = await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.CheckAsync("aasx", "op-1", Files((path, "x")), _ct));

        Assert.Equal(400, ex.StatusCode);
        await _services.DidNotReceiveWithAnyArgs().CheckAsync(default, default!, default!, default!, default, default);
    }

    [Fact]
    public async Task Check_FailsWithTheIssues_AndWith409_ForAModelOfAnotherOwner()
    {
        _services.CheckAsync(AppModelKind.Ontology, "mont.ttl", Arg.Any<Stream>(), "aasx", null, _ct)
            .Returns(new ModelCheck(["The ontology belongs to the package 'platform'."], true, "https://x/mont"));

        var ex = await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.CheckAsync("aasx", "op-1", Files(("mont.ttl", "x")), _ct));

        Assert.Equal(409, ex.StatusCode);
        Assert.Equal(["mont.ttl: The ontology belongs to the package 'platform'."], ex.Errors);
    }

    [Fact]
    public async Task Check_Fails503_WhenAServiceDoesNotAnswer()
    {
        _services.CheckAsync(default, default!, default!, default!, default, default)
            .ThrowsAsyncForAnyArgs(new ModelServiceException("The Ontology Service is unreachable."));

        var ex = await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.CheckAsync("aasx", "op-1", Files(("a.ttl", "x")), _ct));

        Assert.Equal(503, ex.StatusCode);
    }

    [Theory]
    [InlineData("platform")]
    [InlineData("admin")]
    public async Task Check_RefusesTheReservedOwners(string packageId)
    {
        var ex = await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.CheckAsync(packageId, "op-1", Files(), _ct));

        Assert.Equal(400, ex.StatusCode);
    }

    [Fact]
    public async Task Commit_UploadsTheFiles_OntologiesFirst_AndAgainOnlyWhatChanged()
    {
        await InstallAsync("op-1", ("b.guideline", "g1"), ("a.ttl", "o1"));

        Received.InOrder(() =>
        {
            _services.UploadAsync(AppModelKind.Ontology, "a.ttl", Arg.Any<Stream>(), "aasx", _ct);
            _services.UploadAsync(AppModelKind.Guideline, "b.guideline", Arg.Any<Stream>(), "aasx", _ct);
        });

        _services.ClearReceivedCalls();
        await InstallAsync("op-2", ("b.guideline", "g2"), ("a.ttl", "o1"));

        await _services.Received(1).UploadAsync(Arg.Any<AppModelKind>(), Arg.Any<string>(), Arg.Any<Stream>(), Arg.Any<string>(), _ct);
        await _services.Received(1).UploadAsync(AppModelKind.Guideline, "b.guideline", Arg.Any<Stream>(), "aasx", _ct);
        Assert.Equal("g2", _uploaded["b.guideline"]);
        Assert.All(_repository.Files, file => Assert.Equal("op-2", file.OperationId));
    }

    [Fact]
    public async Task Commit_RemovesTheFiles_NothingRefersToAnyMore()
    {
        await InstallAsync("op-1", ("a.ttl", "o1"), ("b.guideline", "g1"));
        await InstallAsync("op-2", ("a.ttl", "o2"));

        Assert.Equal([_store.HashOf("o2")], _store.Hashes());
    }

    [Fact]
    public async Task Commit_ReportsAMissingFile_AsAnErrorOfTheModel()
    {
        _sut.Keep("op-1", await _sut.CheckAsync("aasx", "op-1", Files(("a.ttl", "o1")), _ct));
        File.Delete(Path.Combine(_store.Store.Root, _store.HashOf("o1")));

        var failed = await _sut.CommitAsync("aasx", "op-1", _ct);

        Assert.Contains("deploy the package again", Assert.Single(failed));
    }

    [Fact]
    public async Task Commit_ArchivesWhatThePackageNoLongerDeclares()
    {
        await InstallAsync("op-1", ("a.ttl", "o1"), ("b.guideline", "g1"));
        var guideline = _repository.Models.Single(m => m.Path == "b.guideline").ModelId!.Value;

        await InstallAsync("op-2", ("a.ttl", "o1"));

        await _services.Received(1).ArchiveAsync(AppModelKind.Guideline, guideline, _ct);
        Assert.True(_repository.Models.Single(m => m.Path == "b.guideline").Archived);
    }

    [Fact]
    public async Task Commit_ReportsAFailedUpload_AndTheNextCommitRetriesIt()
    {
        _services.UploadAsync(AppModelKind.Ontology, "a.ttl", Arg.Any<Stream>(), "aasx", _ct)
            .Returns(
                _ => Task.FromException<Guid>(new ModelServiceException("refused", HttpStatusCode.Conflict)),
                _ => Task.FromResult(Guid.NewGuid()));
        _sut.Keep("op-1", await _sut.CheckAsync("aasx", "op-1", Files(("a.ttl", "o1")), _ct));

        Assert.Single(await _sut.CommitAsync("aasx", "op-1", _ct));
        Assert.Empty(await _sut.CommitAsync("aasx", "op-1", _ct));
        Assert.Null(_repository.Models.Single().Error);
    }

    [Fact]
    public async Task Abort_DropsTheFiles_AndUploadsNothing()
    {
        _sut.Keep("op-1", await _sut.CheckAsync("aasx", "op-1", Files(("a.ttl", "o1")), _ct));

        _sut.Abort("aasx", "op-1");

        Assert.Empty(_repository.Files);
        Assert.Empty(_repository.Models);
        Assert.Empty(_store.Hashes());
        await _services.DidNotReceiveWithAnyArgs().UploadAsync(default, default!, default!, default!, default);
    }

    /// <summary>An abort names the package: the files another package received in that operation stay.</summary>
    [Fact]
    public async Task Abort_KeepsTheFilesOfAnotherPackage()
    {
        _sut.Keep("op-1", await _sut.CheckAsync("aasx", "op-1", Files(("a.ttl", "o1")), _ct));

        _sut.Abort("other", "op-1");

        Assert.Single(_repository.Files);
    }

    [Fact]
    public async Task Uninstall_ArchivesEveryModel_AndAnInstallAgainUploadsThemAgain()
    {
        await InstallAsync("op-1", ("a.ttl", "o1"), ("b.guideline", "g1"));

        Assert.Empty(await _sut.UninstallAsync("aasx", _ct));

        await _services.ReceivedWithAnyArgs(2).ArchiveAsync(default, default, default);
        Assert.All(_repository.Models, m => Assert.True(m.Archived));

        _services.ClearReceivedCalls();
        await InstallAsync("op-2", ("a.ttl", "o1"), ("b.guideline", "g1"));
        await _services.ReceivedWithAnyArgs(2).UploadAsync(default, default!, default!, default!, default);
    }

    [Fact]
    public async Task ImportPlatformModels_UploadsWithTheOwnerPlatform_AtEveryStart()
    {
        var files = Files(("mont.ttl", "o"), ("mont.guideline", "g"));

        Assert.True((await _sut.ImportPlatformModelsAsync(files, _ct)).Succeeded);
        Assert.True((await _sut.ImportPlatformModelsAsync(files, _ct)).Succeeded);

        await _services.Received(2).UploadAsync(AppModelKind.Ontology, "mont.ttl", Arg.Any<Stream>(), "platform", _ct);
        await _services.Received(2).UploadAsync(AppModelKind.Guideline, "mont.guideline", Arg.Any<Stream>(), "platform", _ct);
    }

    [Fact]
    public async Task ImportPlatformModels_IsRetryable_OnlyWhenAServiceDidNotAnswer()
    {
        var files = Files(("mont.ttl", "o"));
        _services.UploadAsync(default, default!, default!, default!, default)
            .ThrowsAsyncForAnyArgs(new ModelServiceException("unreachable"));
        Assert.True((await _sut.ImportPlatformModelsAsync(files, _ct)).Retryable);

        _services.UploadAsync(default, default!, default!, default!, default)
            .ThrowsAsyncForAnyArgs(new ModelServiceException("refused", HttpStatusCode.Conflict));
        Assert.False((await _sut.ImportPlatformModelsAsync(files, _ct)).Retryable);
    }
}

internal sealed class FakeAppModels : IAppModelRepository
{
    public List<AppModel> Models { get; } = [];
    public List<AppModelFile> Files { get; } = [];
    public PluginSnapshot? Snapshot { get; set; }

    public List<AppModel> GetModels(string packageId) => [.. Models.Where(m => m.PackageId == packageId)];
    public List<AppModel> GetModelInfos() => [.. Models];
    public void AddModel(AppModel model) => Models.Add(model);
    public List<AppModelFile> GetModelFiles(string operationId) => [.. Files.Where(f => f.OperationId == operationId)];

    public IReadOnlySet<string> GetReferencedHashes() =>
        Models.Where(m => !m.Archived).Select(m => m.Hash).Concat(Files.Select(f => f.Hash)).ToHashSet(StringComparer.Ordinal);

    public void SetModelFiles(string operationId, IEnumerable<AppModelFile> files)
    {
        Files.RemoveAll(f => f.OperationId == operationId);
        Files.AddRange(files);
    }

    public void RemoveModelFiles(string packageId, string operationId) =>
        Files.RemoveAll(f => f.PackageId == packageId && f.OperationId == operationId);

    public void RemoveOtherModelFiles(string packageId, string operationId) =>
        Files.RemoveAll(f => f.PackageId == packageId && f.OperationId != operationId);

    public PluginSnapshot? GetSnapshot() => Snapshot;

    public void SetSnapshot(string plugins, string containers, DateTimeOffset receivedAt) =>
        Snapshot = new PluginSnapshot { Plugins = plugins, Containers = containers, ReceivedAt = receivedAt };

    public void Save()
    {
    }
}

/// <summary>A <see cref="ModelFileStore"/> in a temporary folder, deleted with it.</summary>
internal sealed class TestModelStore : IDisposable
{
    public TestModelStore() =>
        Store = new ModelFileStore(Directory.CreateTempSubdirectory("models-").FullName, NullLogger<ModelFileStore>.Instance);

    public ModelFileStore Store { get; }

    /// <summary>Stores the content outside a lease, as the database would refer to it.</summary>
    public StoredModel Save(string content)
    {
        using var lease = Store.Lease();
        return Store.SaveAsync(new MemoryStream(Encoding.UTF8.GetBytes(content)), lease, CancellationToken.None).GetAwaiter().GetResult();
    }

    public string HashOf(string content) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    /// <summary>The hashes of the files in the store.</summary>
    public List<string> Hashes() => [.. Directory.EnumerateFiles(Store.Root).Select(f => Path.GetFileName(f)).Order()];

    public void Dispose() => Directory.Delete(Store.Root, recursive: true);
}
