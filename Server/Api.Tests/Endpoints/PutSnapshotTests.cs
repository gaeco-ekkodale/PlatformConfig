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
using FastEndpoints;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Gaeco.PlatformConfig.Api.Endpoints.Apps;
using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Apps;

namespace Gaeco.PlatformConfig.Api.Tests.Endpoints;

/// <summary>The secret of app.client.secret reaches the registration, but neither the stored snapshot nor the PluginHost.</summary>
public class PutSnapshotTests
{
    [Fact]
    public async Task TheSecret_GoesToTheRegistrationOnly()
    {
        var registrations = Substitute.For<IAppRegistrationService>();
        var catalog = Substitute.For<IPluginCatalog>();
        var endpoint = Factory.Create<PutSnapshot>(registrations, catalog, NullLogger<PutSnapshot>.Instance);
        var request = new PutSnapshotRequest
        {
            Plugins = [],
            Containers =
            [
                new SnapshotContainer
                {
                    Service = "usecase-server",
                    Project = "usecase",
                    Labels = new() { [AppLabels.Client] = "core-use-case", [AppLabels.Secret] = "s3cret" },
                },
            ],
            HostProject = "platform",
        };

        await endpoint.HandleAsync(request, TestContext.Current.CancellationToken);

        await registrations.Received(1).ReconcileSnapshotAsync(
            Arg.Is<IReadOnlyDictionary<string, List<SnapshotLabels>>>(clients =>
                clients["core-use-case"].Single().Project == "usecase" && clients["core-use-case"].Single().Labels[AppLabels.Secret] == "s3cret"),
            "platform");
        await catalog.Received(1).PublishAsync(Arg.Any<JsonArray>(),
            Arg.Is<JsonArray>(containers => !containers.ToJsonString().Contains("s3cret") && containers.ToJsonString().Contains("usecase-server")),
            Arg.Any<CancellationToken>());
    }
}
