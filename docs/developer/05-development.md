# Development

## Run locally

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

## Local mode

`docker-compose.override.yml` sets `Apps__CreateMissingClients=true` (only allowed in
`Development`). The server then creates the Keycloak clients of containers started with
`docker compose` and accepts the models of an app started locally with
`PUT /api/apps/{packageId}/models`; see [Local Mode](06-app-registration.md#local-mode). Use
case assignment works without a token in local mode.

## Running the server from the IDE

`Server/Api/appsettings.Development.json` points at PostgreSQL on 6435, Keycloak on
`localhost:9345`, the PluginHost on 5240 and the Guideline and Ontology services on 5008 and 5023,
with the registration key `local-registration-key`. `Kafka:Address` is empty there, so no use cases
are read; set it to `localhost:9092` to read them. Start the database with
`docker compose up -d platform-config-postgres` in `_docker`, then `dotnet run` in `Server/Api`
(profile `http`, port 5134).

## The standalone client

`npm run dev` serves `StandaloneApp` on port 3000, which logs in itself. Copy `Client/.env.example`
to `Client/.env`: the URLs of the four APIs, `VITE_KEYCLOAK_AUTHORITY`, `VITE_KEYCLOAK_CLIENT_ID` (a
public client of its own, created once in Keycloak, see
[own Keycloak client](https://github.com/gaeco-ekkodale/gaeco/blob/main/docs/developer/keycloak/own-keycloak-client.md))
and `VITE_MOUNT_PATH`. Standalone, `useIsAdmin` reads the role `admin` under the client the app
logged in as.

## Tests

```bash
dotnet test Gaeco.PlatformConfig.sln   # KafkaAclBrokerTests start Kafka with Testcontainers, skipped without Docker
cd Client && npm test                  # node --test over src/**/*.test.ts
```
