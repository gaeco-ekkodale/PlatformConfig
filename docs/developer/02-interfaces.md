# Interfaces

## Server

| Talks to | For |
|---|---|
| AppOrchestrator → server | prepare, commit, abort, uninstall and the container snapshot, with the key in `X-Platform-Key` |
| Keycloak admin API | clients, roles, service accounts, client scopes `kafka`, `app-roles`, `app-audiences`, the token exchange of the PluginHost |
| Kafka admin API | ACLs and inboxes `ekkodale.gaeco.graph.inbox.<client id>` (`KafkaAclManager`) |
| Kafka topic `ekkodale.gaeco.core-use-case.public.usecases` | the use cases to assign, kept by `Gaeco.UseCase.Projection` (tables `usecase_*`, group `core-platform-config.usecase`) |
| Guideline-Service, Ontology-Service | check, upload and archive the models of the packages and `mont` |
| PluginHost `PUT /api/plugins` | the MFEs of the snapshot and the audiences of each client's plugin tokens |

The registration API the AppOrchestrator calls (prepare, commit, abort, uninstall, snapshot, local
models) and its authentication are described in [App registration](06-app-registration.md#api), the
endpoints of the page Apps (`GET /api/apps`, `POST /api/apps/{packageId}/repair`) under
[Page Apps](06-app-registration.md#page-apps). Of Kafka the server only reads the use case topic
above; it writes no topic and offers no SignalR hub.

Health: `/health` for the container, `/health/models` once `mont` is imported.

## Client

The client calls its own server (`VITE_PLATFORMCONFIG_API_URL`), the UseCase-Service
(`VITE_USECASE_API_URL`), the Guideline-Service (`VITE_GUIDELINE_API_URL`) and the Ontology-Service
(`VITE_ONTOLOGY_API_URL`), and follows `/hubs/progress` of the Guideline and Ontology services. The
calls of the data model upload are in [Uploading the data model](01-architecture.md#uploading-the-data-model).
