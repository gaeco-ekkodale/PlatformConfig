// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Domain.Models;

namespace Gaeco.PlatformConfig.Api.Tests.Services.Apps;

public class PluginAudiencesTests
{
    private static AppClient Server(string clientId) => new() { ClientId = clientId, BackendServices = ["server"] };

    private static AppClient Plugin(string clientId, params string[] audiences) =>
        new() { ClientId = clientId, Mfe = true, Audiences = [.. audiences] };

    private static AppRegistration Package(string id, params AppClient[] clients) =>
        new() { PackageId = id, Stack = id, Clients = [.. clients] };

    [Fact]
    public void Of_GivesTheDeclaredServersThatRun_FromPackagesDeploymentsAndSnapshots()
    {
        var audiences = PluginAudiences.Of(
            "core-homepage",
            [Package("homepage", Plugin("core-homepage", "core-ontology", "core-access", "core-guideline", "core-use-case")),
             Package("access", Server("core-access")),
             Package("usecase", Server("core-use-case"))],
            [new AppDeployment { OperationId = "op", PackageId = "guideline", Stack = "guideline", Clients = [Server("core-guideline")] }],
            [new AppObservation { ClientId = "core-ontology", Client = Server("core-ontology") }]);

        Assert.Equal(["core-access", "core-guideline", "core-ontology", "core-use-case"], audiences);
    }

    /// <summary>A declared app that is not installed, uninstalled or has no server is left out.</summary>
    [Fact]
    public void Of_LeavesOutServersThatDoNotRun()
    {
        var uninstalled = Package("access", Server("core-access"));
        uninstalled.Uninstalled = true;

        var audiences = PluginAudiences.Of(
            "core-platform-config",
            [Package("platformconfig", Plugin("core-platform-config", "core-access", "core-guideline", "core-instance")),
             uninstalled,
             Package("instance", Plugin("core-instance"))],
            [],
            []);

        Assert.Empty(audiences);
    }

    [Fact]
    public void Of_GivesAPluginWithoutTheLabelNothing() =>
        Assert.Empty(PluginAudiences.Of("core-use-case", [Package("usecase", Plugin("core-use-case"), Server("core-access"))], [], []));
}
