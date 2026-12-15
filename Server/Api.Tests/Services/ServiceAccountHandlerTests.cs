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
using Microsoft.Extensions.Options;
using NSubstitute;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Services.Keycloak;

namespace Gaeco.PlatformConfig.Api.Tests.Services;

public class ServiceAccountHandlerTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            respond(request);
    }

    private int _issued;

    /// <summary>The service accounts' tokens, from a Keycloak that issues token-1, token-2, ...</summary>
    private ServiceAccountTokens Tokens()
    {
        var keycloak = new HttpClient(new StubHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                $$"""{"access_token":"token-{{Interlocked.Increment(ref _issued)}}","expires_in":300}""",
                Encoding.UTF8, "application/json"),
        })));
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient("KeycloakClient").Returns(keycloak);
        return new ServiceAccountTokens(factory, Options.Create(new KeycloakOptions
        {
            Host = "http://keycloak.test", Realm = "gaeco", ClientId = "core-platform-config", ClientSecret = "secret",
        }), TimeProvider.System);
    }

    /// <summary>
    /// A token cached before the service's client existed lacks its audience: the service refuses it until it
    /// expires. The request goes again with a new token, its content as well.
    /// </summary>
    [Fact]
    public async Task SendAsync_SendsAgainWithANewToken_WhenTheServiceRefusesTheCachedOne()
    {
        var tokens = Tokens();
        var seen = new List<(string? Token, string Body)>();
        using var invoker = new HttpMessageInvoker(new ServiceAccountHandler(tokens)
        {
            InnerHandler = new StubHandler(async request =>
            {
                var token = request.Headers.Authorization?.Parameter;
                seen.Add((token, await request.Content!.ReadAsStringAsync()));
                return new HttpResponseMessage(token == "token-1" ? HttpStatusCode.Unauthorized : HttpStatusCode.OK);
            }),
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, "http://guideline.test/guideline/check")
        {
            Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes("model"))),
        };

        using var response = await invoker.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([("token-1", "model"), ("token-2", "model")], seen);
    }

    /// <summary>A service that refuses a new token too gets no third request.</summary>
    [Fact]
    public async Task SendAsync_SendsOnce_WhenTheNewTokenIsRefusedToo()
    {
        var tokens = Tokens();
        var sent = 0;
        using var invoker = new HttpMessageInvoker(new ServiceAccountHandler(tokens)
        {
            InnerHandler = new StubHandler(_ =>
            {
                sent++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
            }),
        });

        using (var first = new HttpRequestMessage(HttpMethod.Get, "http://guideline.test/guidelines"))
            Assert.Equal(HttpStatusCode.Unauthorized, (await invoker.SendAsync(first, TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(2, sent);

        using (var second = new HttpRequestMessage(HttpMethod.Get, "http://guideline.test/guidelines"))
            Assert.Equal(HttpStatusCode.Unauthorized, (await invoker.SendAsync(second, TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(4, sent);
    }
}
