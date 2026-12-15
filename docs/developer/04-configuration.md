# Configuration

## Environment variables

The package's variables (`_docker/.env.schema.yaml`; local defaults in `_docker/.env.example`):

| Variable | What |
|---|---|
| `DOMAIN` | the API is served at `platformconfig.api.${DOMAIN}` |
| `GUIDELINE_SERVER_HOSTNAME`, `ONTOLOGY_SERVER_HOSTNAME`, `USECASE_SERVER_HOSTNAME` | the services as the browser reaches them |
| `GUIDELINE_SERVER_URL`, `ONTOLOGY_SERVER_URL`, `PLUGINHOST_SERVER_URL` | the services as the server reaches them in the Docker network |
| `KEYCLOAK_SERVER_HOSTNAME`, `KEYCLOAK_REALM` | Keycloak as the browser reaches it |
| `KEYCLOAK_URL` | Keycloak inside the Docker network; the Kafka login fetches its token there |
| `PLATFORMCONFIG_SERVER_CLIENT_ID`, `PLATFORMCONFIG_SERVER_CLIENT_SECRET` | the server's client `core-platform-config` (Keycloak and Kafka admin) |
| `PLUGINHOST_SERVER_CLIENT_ID`, `PLUGINHOST_CLIENT_CLIENT_ID` | the PluginHost's clients, set up for the token exchange |
| `PLATFORMCONFIG_REGISTRATION_KEY` | the key the AppOrchestrator sends in `X-Platform-Key`, generated per environment |
| `KAFKA_ADDRESS` | bootstrap address of the broker; without it there are no use cases to assign |
| `PLATFORMCONFIG_POSTGRES_PASSWORD` | database password |
| `MOUNT_ROUTE` | route of the App, `/platform-config` |
| `IMAGE_BASE_PATH` | registry of the images |

`docker-compose.yml` maps them to the server's settings `Keycloak__*`, `Kafka__Address`,
`Kafka__TokenEndpoint`, `PluginHost__Url`, `Models__GuidelineUrl`, `Models__OntologyUrl`,
`Models__StorageFolder` (`/data/models`, a bind mount under `${VOLUME_BASE_PATH}/platformconfig/server/`),
`Postgres__*` and `Registration__Key`. Defaults in `appsettings.json`: `Keycloak:UserClientId`
(`core-platform-config`), `Keycloak:AdminRole` (`admin`), `Models:PlatformModelsFolder` (`gaeco`).

## Labels

The server carries `orchestrator.platform=true` and `orchestrator.platform.key`, by which the
AppOrchestrator finds it and reads the registration key ([Authentication](06-app-registration.md#authentication)).
The client's label `app.client.audiences: core-guideline,core-ontology,core-use-case` makes the
PluginHost's token name the servers it calls; the role `admin` of `core-platform-config` is declared
with `app.client.role.admin`. The labels apps declare are described in
[App registration](06-app-registration.md#labels).
