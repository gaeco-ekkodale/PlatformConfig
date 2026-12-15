// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Microsoft.Extensions.Hosting;
using NSubstitute;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Core.Options.Validators;

namespace Gaeco.PlatformConfig.Api.Tests.Core;

/// <summary>Local mode starts only in Development; anywhere else the server does not start.</summary>
public class AppsOptionsValidatorTests
{
    private static bool IsValid(string environmentName, bool createMissingClients)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);
        return new AppsOptionsValidator(environment)
            .Validate(new AppsOptions { CreateMissingClients = createMissingClients })
            .IsValid;
    }

    [Theory]
    [InlineData("Development", false, true)]
    [InlineData("Production", false, true)]
    [InlineData("Development", true, true)]
    [InlineData("Production", true, false)]
    [InlineData("Staging", true, false)]
    public void LocalMode_IsValidOnlyInDevelopment(string environment, bool on, bool valid) =>
        Assert.Equal(valid, IsValid(environment, on));
}
