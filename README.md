<div align="center">
  <img src="https://raw.githubusercontent.com/gaeco-ekkodale/.github/main/assets/gaeco_logo_horizontal_color.png" width="200" alt="gaeco logo">

  # PlatformConfig

  <em>Registers the apps of a gaeco environment; admin UI for use cases, apps and the data model.</em>

  [![License](https://img.shields.io/badge/license-fair--code-blue.svg)](LICENSE.md)
  [![Version](https://img.shields.io/github/v/release/gaeco-ekkodale/PlatformConfig)](../../releases)

  [gaeco-ekkodale Organization](https://github.com/gaeco-ekkodale) · [All Repos](https://github.com/orgs/gaeco-ekkodale/repositories)
</div>

---

gaeco (Graphs for Architecture, Engineering, Construction, Operations) is an event-driven microservice platform for BIM data management. It translates external building-industry standards (IFC, IBPDI, Brick Schema, ASHRAE 223 and others) into a shared, versioned classification and relationship model (Guideline + Ontology) and exposes consistent, graph-based building data (Instance) across use cases and departments — without forcing every consumer onto one rigid schema. Built for organizations managing building/portfolio data across disconnected departmental systems (construction, facilities management, leasing, accounting) that need automatic, reliable data propagation instead of manual, error-prone hand-offs.

> This project is licensed under the [Source Available](LICENSE.md). Source code is viewable and usable; commercial use is restricted.

# PlatformConfig

PlatformConfig (`core-platform-config`) has two parts. The **server** registers the apps of a gaeco
environment: the AppOrchestrator sends it the labels and models of every package it deploys, and it
creates the Keycloak clients, roles, Kafka rights and inboxes, uploads the models to the
[Guideline-Service](https://github.com/gaeco-ekkodale/Guideline-Service) and
[Ontology-Service](https://github.com/gaeco-ekkodale/Ontology-Service), and passes the
micro-frontends on to the [PluginHost](https://github.com/gaeco-ekkodale/PluginHost). The **client**
is the admin UI: use cases, which apps may use them, and the guidelines and ontologies of the data
model.

## Running it

PlatformConfig is part of the gaeco platform and runs as the package `core-platform-config`. To run
the platform, follow the [quick start](https://github.com/gaeco-ekkodale/gaeco).

## Develop locally

Requirements: Docker, the .NET 10 SDK, Node.js and the running platform (Keycloak, Kafka, the
PluginHost, the Guideline, Ontology and UseCase services).

```bash
cd _docker
cp .env.example .env
docker compose up -d --build     # docker-compose.yml + docker-compose.override.yml (local mode)
```

| Service | Host port (`127.0.0.1`) |
|---|---|
| `platform-config-server` (API, Swagger at `/swagger`) | 5134 |
| `platform-config-client` (App) | 3133 |
| `platform-config-postgres` | 6435 |

Building the server image needs a nuget.config for the `Gaeco.*` packages (compose secret
`nugetconfig`, file `_docker/nuget.config`): copy
`_docker/nuget.config.example` to `_docker/nuget.config` and add a GitHub token with `read:packages`.

Server and client alone:

```bash
cd Server/Api && dotnet run          # http://localhost:5134, appsettings.Development.json
dotnet test Gaeco.PlatformConfig.sln # Kafka ACL tests use Testcontainers, skipped without Docker
cd Client && npm ci && npm run dev   # standalone on http://localhost:3000, settings in Client/.env
cd Client && npm run build && npm run lint && npm test
```

## Documentation

- [docs/user/](docs/user/README.md): use cases, apps and the data model in the UI
- [docs/developer/](docs/developer/README.md): server and client, what they read and write, data
  model, configuration, development
- [App registration](docs/developer/06-app-registration.md): labels, the registration API, Kafka
  rights, use case assignment, models
- Platform: [user guide](https://github.com/gaeco-ekkodale/gaeco/tree/main/docs/user),
  [writing an app](https://github.com/gaeco-ekkodale/gaeco/tree/main/docs/developer/modules)

## License

[Source Available](LICENSE.md). Report vulnerabilities as described in [SECURITY.md](SECURITY.md).
