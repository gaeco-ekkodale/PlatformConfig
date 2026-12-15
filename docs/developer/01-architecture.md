# Architecture

## Parts

| Part | What |
|---|---|
| `Server/Api` (`Gaeco.PlatformConfig.Api`) | endpoints under `/api` for the AppOrchestrator (`Endpoints/Apps`: prepare, commit, abort, uninstall, snapshot, local models) and the admin UI (`Endpoints/Admin`: apps, use case assignment, repair; `Endpoints/Clients`); services for the registration (`Services/Apps`), Keycloak (`Services/Keycloak`), Kafka rights (`Services/Kafka`) and the models (`Services/Models`); the platform's own model `mont` in `gaeco/` |
| `Server/Domain` | registrations, deployments, owners and observations of the clients, the models of the packages, the last snapshot |
| `Server/Infrastructure` | `PlatformConfigDbContext`, migrations and repositories (PostgreSQL) |
| `Client` | the App: React micro-frontend `./App` with the pages Use cases, Apps and Data model |

## Server

The server is the only service with admin rights in Keycloak (realm `gaeco`) and on the Kafka broker
(its client `core-platform-config` is a super user there). It registers what the packages declare in
their labels and `gaeco/` folders; the rules, the API and the flows are in
[App registration](06-app-registration.md). What it talks to is listed in [Interfaces](02-interfaces.md), its tables in
[Data model](03-data-model.md).

## Client

The client is a micro-frontend in the PluginHost. It calls its own server
(`VITE_PLATFORMCONFIG_API_URL`), the UseCase-Service (`VITE_USECASE_API_URL`), the Guideline-Service
(`VITE_GUIDELINE_API_URL`) and the Ontology-Service (`VITE_ONTOLOGY_API_URL`). The label
`app.client.audiences: core-guideline,core-ontology,core-use-case` makes the PluginHost's token name
these servers. Changes need the role `admin` of `core-platform-config` (`useIsAdmin` hides what the
services would refuse). The calls are listed in [Interfaces](02-interfaces.md#client).

| Feature | What |
|---|---|
| `features/useCases` | create, edit and delete use cases in the UseCase-Service; the apps assigned to each |
| `features/apps` | the page Apps (`?view=apps`): per package its clients, roles, Kafka access, use cases, models and MFEs from `GET /api/apps`; use case assignment and Repair |
| `features/dataModel` | guidelines and ontologies: lists, drop field, batch upload, replace, download, delete |
| `features/PublicationProgress` | follows `/hubs/progress` of the Guideline and Ontology services |
| `features/progress` | the progress snackbar shared by the gaeco clients |
| `features/tour` | the built-in tour |

### Uploading the data model

Dropped files become one batch (`useBatch`; the logic in `batch.ts`, plain functions tested with
`npm test`). The kind is told by the extension (`.guideline`; `.ttl`, `.rdf`). Every file is checked
at once with `POST /guideline/check` or `POST /Ontology/check`, which store nothing, and becomes a
line that is `checking`, `ready`, `note` or `left-out`:

- A file with issues, or one the service could not check, is left out with every issue by place.
- A guideline replaces the guideline of the identifier inside the file. Withdrawing classes or
  classification properties needs one confirmation for the whole batch.
- An ontology replaces the one chosen with Change, else the one stored under the IRI its file
  declares, else the one of the same file name.
- An ontology is held against the classification identifiers of the published guidelines and of the
  ready guidelines of the batch; classes no guideline declares are a note, not a refusal.

**Publish** sends the ready files one after the other, guidelines first: `POST /guideline`,
`PUT /Ontology/{id}` or `POST /Ontology`, through `sendFile` (`XMLHttpRequest`, for the upload
progress). After each upload the batch waits until the service has published its events
(`waitForPublication`, from the service's progress hub). A file that fails does not stop the others.

Deleting asks the service first what goes: `GET /guideline/{id}/removal` and
`GET /Ontology/{id}/removal`; for a guideline the dialog also counts, per ontology, the classes that
leave. Each model shows its owner as the services keep it: a package, the platform (`mont`), an
admin's upload, or the package it was archived from.

The page shows only the data model. What a change means for the data of other modules is shown by
those modules.
