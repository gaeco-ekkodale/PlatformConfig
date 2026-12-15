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
using Gaeco.PlatformConfig.Api.Services.Interfaces.Apps;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Kafka;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Keycloak;
using Gaeco.PlatformConfig.Api.Services.Kafka;
using Gaeco.PlatformConfig.Api.Services.Keycloak;
using Gaeco.PlatformConfig.Api.Services.Models;

namespace Gaeco.PlatformConfig.Api.Core.Extensions;

/// <summary>
/// Extension methods for configuring application services.
/// </summary>
public static class ServiceExtensions
{
    /// <summary>
    /// Configures and registers application services in the service collection.
    /// </summary>
    /// <param name="services">The service collection to configure</param>
    public static void ConfigureServices(this IServiceCollection services)
    {
        // HTTP client used to communicate with Keycloak for authentication and client management.
        // KeycloakAvailabilityHandler reports a Keycloak that does not answer as a
        // retryable outage, with a much shorter timeout than HttpClient's default.
        services.AddTransient<KeycloakAvailabilityHandler>();
        services.AddHttpClient("KeycloakClient")
            .AddHttpMessageHandler<KeycloakAvailabilityHandler>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IServiceAccountTokens, ServiceAccountTokens>();
        services.AddTransient<ServiceAccountHandler>();

        services.AddScoped<IKeycloakHelper, KeycloakHelper>();
        services.AddScoped<IKeycloakClientManager, KeycloakClientManager>();
        services.AddHostedService<TokenExchangeSetup>();

        // Kafka rights of the apps (ACLs), from their registrations.
        services.AddSingleton<IKafkaAclManager, KafkaAclManager>();
        services.AddScoped<IKafkaAccess, KafkaAccess>();
        services.AddSingleton<KafkaAccessRequests>();
        services.AddHostedService<KafkaAccessReconciler>();

        // Registration of the packages the AppOrchestrator deploys.
        services.AddScoped<IAppRegistrationService, AppRegistrationService>();
        services.AddSingleton<AppClientSecrets>();

        // The models the packages bring, and the platform's own.
        services.AddHttpClient(ModelServiceClient.HttpClientName, client => client.Timeout = ModelServiceClient.Timeout)
            .AddHttpMessageHandler<ServiceAccountHandler>();
        services.AddSingleton<ModelFileStore>();
        services.AddScoped<IModelServiceClient, ModelServiceClient>();
        services.AddScoped<IAppModelService, AppModelService>();
        services.AddSingleton<PlatformModelImport>();
        services.AddHostedService(provider => provider.GetRequiredService<PlatformModelImport>());

        // The MFEs go on to the PluginHost.
        services.AddHttpClient(PluginHostClient.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30))
            .AddHttpMessageHandler<ServiceAccountHandler>();
        services.AddScoped<IPluginHostClient, PluginHostClient>();
        services.AddScoped<IPluginCatalog, PluginCatalog>();

        services.AddScoped<IAppStatusService, AppStatusService>();
        services.AddScoped<IUseCaseAssignmentService, UseCaseAssignmentService>();
    }
}
