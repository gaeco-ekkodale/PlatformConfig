// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using Gaeco.PlatformConfig.Api.Core.Extensions;
using Gaeco.PlatformConfig.Api.Core.Options;

namespace Gaeco.PlatformConfig.Api.Tests.Core;

/// <summary>
/// The registration endpoints and the plugin snapshot accept only the registration key in the header X-Platform-Key.
/// </summary>
public class PlatformKeyAuthenticationTests
{
    private const string Key = "registration-key";

    private readonly ServiceProvider _services;

    public PlatformKeyAuthenticationTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var environment = Substitute.For<IWebHostEnvironment>();
        environment.EnvironmentName.Returns(Environments.Development);
        services.AddSingleton(environment);
        services.AddSingleton(Options.Create(new KeycloakOptions
        {
            Host = "http://keycloak.test", Realm = "gaeco", ClientId = "platformconfig", ClientSecret = "secret", PluginHostClientId = "pluginhost",
        }));
        services.AddSingleton(Options.Create(new RegistrationOptions { Key = Key }));
        services.ConfigureAuthentication();
        services.ConfigureAuthorization();
        _services = services.BuildServiceProvider();
    }

    /// <summary>Authenticates a request with these headers as the scheme PlatformKey does; the context holds the challenge.</summary>
    private async Task<(AuthenticateResult Result, HttpContext Http)> AuthenticateAsync(params (string Name, string Value)[] headers)
    {
        var http = new DefaultHttpContext { RequestServices = _services };
        foreach (var (name, value) in headers)
            http.Request.Headers[name] = value;

        var result = await _services.GetRequiredService<IAuthenticationService>().AuthenticateAsync(http, PlatformKeyAuthentication.Scheme);
        return (result, http);
    }

    [Fact]
    public async Task TheKey_IsAuthenticated_AndAuthorized()
    {
        var (result, _) = await AuthenticateAsync((PlatformKeyAuthentication.HeaderName, Key));

        Assert.True(result.Succeeded);
        var policy = await _services.GetRequiredService<IAuthorizationPolicyProvider>().GetPolicyAsync(PlatformKeyAuthentication.Policy);
        Assert.Equal([PlatformKeyAuthentication.Scheme], policy!.AuthenticationSchemes);
        var authorized = await _services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(result.Principal!, policy);
        Assert.True(authorized.Succeeded);
    }

    /// <summary>Without the header, with another key or with a user's token the answer is 401.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("registration-key ")]
    [InlineData("other-key")]
    public async Task WithoutTheKey_TheAnswerIs401(string? sent)
    {
        var headers = sent is null
            ? new[] { ("Authorization", "Bearer a.b.c") }
            : new[] { (PlatformKeyAuthentication.HeaderName, sent) };
        var (result, http) = await AuthenticateAsync(headers);

        Assert.False(result.Succeeded);
        await _services.GetRequiredService<IAuthenticationService>().ChallengeAsync(http, PlatformKeyAuthentication.Scheme, null);
        Assert.Equal(StatusCodes.Status401Unauthorized, http.Response.StatusCode);
    }

    /// <summary>A server without a key accepts no key at all, also no empty one.</summary>
    [Theory]
    [InlineData("", "")]
    [InlineData("", "key")]
    [InlineData("key", "")]
    [InlineData("key", "Key")]
    public void Matches_RefusesEmptyAndOtherKeys(string sent, string key) =>
        Assert.False(PlatformKeyAuthentication.Matches(sent, key));

    [Fact]
    public void Matches_TheSameKey() => Assert.True(PlatformKeyAuthentication.Matches(Key, Key));

    /// <summary>The environment is Development: the user tokens are checked there as anywhere else.</summary>
    [Fact]
    public void TheUserSchemeChecksIssuerAudienceAndLifetime()
    {
        var parameters = _services.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme).TokenValidationParameters;

        Assert.True(parameters.ValidateIssuer);
        Assert.True(parameters.ValidateAudience);
        Assert.True(parameters.ValidateLifetime);
    }
}
