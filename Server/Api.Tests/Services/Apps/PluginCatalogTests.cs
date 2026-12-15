// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text.Json.Nodes;
using NSubstitute;
using Gaeco.PlatformConfig.Api.Endpoints.Apps;
using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Api.Tests.Services.Models;
using Gaeco.PlatformConfig.Domain.Models;

namespace Gaeco.PlatformConfig.Api.Tests.Services.Apps;

/// <summary>
/// The MFE containers of the snapshot go on to the PluginHost unread, with the app servers each client's plugin
/// tokens name in aud; the labels of all containers go to the registration per name and service.
/// </summary>
public class PluginCatalogTests
{
    private readonly FakeAppModels _snapshots = new();
    private readonly FakeAppRegistrations _registrations = new();
    private readonly IPluginHostClient _pluginHost = Substitute.For<IPluginHostClient>();
    private readonly PluginCatalog _sut;
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    public PluginCatalogTests() =>
        _sut = new PluginCatalog(_snapshots, _registrations, _pluginHost, TimeProvider.System);

    private static AppClient Client(string clientId, bool backend, params string[] audiences) => new()
    {
        ClientId = clientId,
        BackendServices = backend ? [$"{clientId}-server"] : [],
        Mfe = !backend,
        Audiences = [.. audiences],
    };

    [Fact]
    public async Task Publish_PassesThePluginsOn_WithTheServersTheirClientsDeclare()
    {
        _registrations.AddRegistration(new AppRegistration
        {
            PackageId = "core-platform-config",
            Stack = "platform-config",
            Clients = [Client("core-platform-config", false, "core-guideline", "core-ontology", "core-missing")],
        });
        _registrations.AddRegistration(new AppRegistration
        {
            PackageId = "core-guideline", Stack = "guideline", Clients = [Client("core-guideline", true)],
        });
        _registrations.AddRegistration(new AppRegistration
        {
            PackageId = "core-ontology", Stack = "ontology", Clients = [Client("core-ontology", true)],
        });
        var plugins = JsonNode.Parse("""
            [{"client":"core-platform-config","displayName":"Platform Config","viewerTitle":"x"},{"client":"Bad Name"},{"client":"platformconfig"},{"client":"core-guideline"}]
            """)!.AsArray();

        var containers = JsonNode.Parse("""[{"service":"platformconfig-client","labels":{"app.client":"core-platform-config"}}]""")!.AsArray();

        await _sut.PublishAsync(plugins, containers, _ct);

        await _pluginHost.Received(1).PutPluginsAsync(
            Arg.Is<JsonArray>(p => p.ToJsonString() == plugins.ToJsonString()),
            Arg.Is<JsonArray>(c => c.ToJsonString() == containers.ToJsonString()),
            Arg.Is<IReadOnlyDictionary<string, List<string>>>(a =>
                a.Count == 1 && a["core-platform-config"].SequenceEqual(new[] { "core-guideline", "core-ontology" })),
            _ct);
        Assert.Equal(plugins.ToJsonString(), _sut.Plugins().ToJsonString());
    }

    [Fact]
    public async Task Publish_KeepsTheSnapshot_AndItsError_WhenThePluginHostRefusesIt()
    {
        _pluginHost.PutPluginsAsync(default!, default!, default!, default).ReturnsForAnyArgs(
            Task.FromException(new PluginHostException("down")));

        await Assert.ThrowsAsync<PluginHostException>(() => _sut.PublishAsync([], [], _ct));

        Assert.Equal("down", _snapshots.Snapshot!.Error);
    }

    /// <summary>All containers with app.* labels go to the registration per name, project and service; replicas add up.</summary>
    [Fact]
    public void LabelsByClient_GroupsTheContainersPerNameAndService()
    {
        var request = new PutSnapshotRequest
        {
            Plugins = [],
            Containers =
            [
                new() { Service = "usecase-server", Project = "usecase", Labels = new() { ["app.client"] = "core-use-case", ["app.client.kafka"] = "true" } },
                new() { Service = "usecase-server", Project = "usecase", Labels = new() { ["app.client"] = "core-use-case" } },
                new() { Service = "usecase-server", Project = "usecase-2", Labels = new() { ["app.client"] = "core-use-case" } },
                new() { Service = "usecase-client", Project = "usecase", Labels = new() { ["app.client"] = "core-use-case", ["app.mfe.route"] = "/usecase" } },
                new() { Service = "server", Labels = new() { ["app.client"] = "core-access", ["app.client.role.admin"] = "Admin" } },
                new() { Service = "server", Labels = new() { ["app.client"] = null, ["app.client.kafka"] = "true" } },
                new() { Service = "other", Labels = null! },
            ],
        };

        var passed = request.LabelsByClient();

        Assert.Equal(["", "core-access", "core-use-case"], passed.Keys.Order());
        Assert.Equal([("usecase", "usecase-client"), ("usecase", "usecase-server"), ("usecase-2", "usecase-server")],
            passed["core-use-case"].Select(l => (l.Project, l.Service)).Order());
        Assert.Equal("true", passed["core-use-case"].Single(l => l is { Project: "usecase", Service: "usecase-server" }).Labels["app.client.kafka"]);
        Assert.DoesNotContain("app.client.kafka", passed["core-use-case"].Single(l => l.Project == "usecase-2").Labels.Keys);
        Assert.Equal("Admin", passed["core-access"].Single().Labels["app.client.role.admin"]);
        Assert.Equal(["other", "server"], passed[""].Select(l => l.Service).Order());
    }

    [Fact]
    public void Validator_RefusesASnapshotWithoutPlugins_OrAContainerWithoutService()
    {
        Assert.False(new PutSnapshotValidator().Validate(new PutSnapshotRequest()).IsValid);
        Assert.False(new PutSnapshotValidator().Validate(
            new PutSnapshotRequest { Plugins = [], Containers = [new() { Service = "" }] }).IsValid);
        Assert.True(new PutSnapshotValidator().Validate(new PutSnapshotRequest { Plugins = [] }).IsValid);
    }
}
