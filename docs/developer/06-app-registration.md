# App Registration

Every app brings what it needs in gaeco in its package: in the labels of its Compose file the id of its Keycloak client (the repo name), the client's secret, the client's roles, its Kafka access with or without an inbox and the other app servers its plugin calls; in the folder `gaeco/` its ontologies and guidelines. The AppOrchestrator sends labels and files to the container with the label `orchestrator.platform=true` when it deploys a package: the PlatformConfig Server (`Server/`). It creates the clients with the secrets of the labels, the roles and Kafka rights, has the models checked and uploaded and passes the MFEs on to the PluginHost. Nobody creates anything in Keycloak or Kafka by hand or enters a secret: the AppOrchestrator generates the secret as a field of the package. Only the PlatformConfig Server holds admin rights in Keycloak (realm `gaeco`) and Kafka; the PluginHost delivers the MFEs and exchanges tokens.

## Labels

| Label | Meaning |
|---|---|
| `app.client` | The Keycloak client id of the service: the repo name for the module's own client (e.g. `core-use-case`, `app-room-booking`), `<repo name>-<part>` for a side client (e.g. `app-excel-worker`). Required: `core-<slug>` or `app-<slug>`, the slug lowercase letters and digits in parts joined by single `-`, starting with a letter. Several services may carry the same id (a server and its MFE). |
| `app.client.kafka` | `true`: the client gets Kafka access. |
| `app.client.inbox` | `true`: the module gets an inbox `ekkodale.gaeco.graph.inbox.<client id>` to the event router. Needs `app.client.kafka`; only on the module's own client, not on a side client. |
| `app.client.role.<role>` | A client role; the value is its description. Role names: lowercase letters, digits, `-`; not `user` (see below). |
| `app.client.secret` | The client's secret, on every backend service of the client with the same value. Required for a client with a backend, not allowed on an MFE. The package generates it as a secret field (usually `KEYCLOAK_CLIENT_SECRET`) and passes it to its service under the name the app reads, e.g. `app.client.secret=${KEYCLOAK_CLIENT_SECRET}`. |
| `app.client.audiences` | The other module servers the plugin calls, as client ids like in `app.client`, comma-separated (e.g. `core-access,core-ontology`). The plugin's token names their clients in `aud`, see [Plugin tokens](#plugin-tokens). Needs an MFE of the client. |
| `app.mfe.*` | The service is an MFE: an app (`displayName`, `route`, `entrypointPath`, `exposedModule`, `iconPath`, `description`) or a viewer (`entrypointPath`, `exposedModule`, `viewer.title` and `viewer.classifications` or `viewer.formats`, optional `viewer.indicator`, `viewer.keepMounted`). |

- A service with `app.client` and without `app.mfe.*` is a **backend**: the client gets a service account and the secret of `app.client.secret`. The service gets its client id (the value of `app.client` in the Compose file) and its secret from the package, not from the registration.
- A service with `app.client` and `app.mfe.*` is an **MFE**: no secret. It is registered as plugin `<client id>/<module>`; the PluginHost exchanges the user's token for one of this client.
- **Module and side clients:** a package's client named like the package (the repo name, `packageId` of its manifest) is the module: it gets the Kafka rights of a module, its inbox and its topic namespace. The package's other clients `<package id>-<part>` are side clients: with `app.client.kafka` they log in to Kafka, but they get no module rights (no topic namespace, no consumer groups or transactional ids, no inbox, no use cases). The Compose project name plays no role.
- Kafka, inbox, roles and audiences belong to the client: they may stand on any of its services, the union counts.
- Every client with an MFE gets the client role `user` ("Darf das Plugin öffnen") in addition to its declared roles: whoever holds it may open the plugin. It is a platform role: an app cannot declare it, and it stays as long as the client has an MFE.
- A client of MFE services only gets neither service account nor secret.
- Refused with 400: `app.mfe.id`, an MFE without `app.client`, an empty or malformed client id, an `app.client.*` label without `app.client` on the same service, unknown `app.client.*` labels, flags other than `true`/`false`, invalid role names, a role with two descriptions, the role `user`, an inbox without Kafka, audiences without an MFE, an empty or malformed client id in `app.client.audiences` or the client's own, `app.client.secret` on an MFE, empty or with different values on the backends of a client, a backend without `app.client.secret` (prepare only; the snapshot completes such a client all the same), `app.client.inbox` on a side client (prepare only), and the reserved slugs `graph` (the event router's namespace) and `debug` (the PluginHost's debug API), i.e. `core-graph`, `app-graph`, `core-debug`, `app-debug`. No error names the value of a secret. Other `app.*` labels are ignored.

## Names and Owners

A client id belongs to one package (`AppClientOwners`):

- **Claim:** a prepare that declares a name no package owns claims it for its package. A name of another package is refused with 409 (`The client app-x belongs to the package y; choose another name in app.client.`).
- **Release:** the abort of the deployment that claimed a name releases it, unless the installed version or another prepared deployment of the package declares it; a commit releases the names its version no longer declares (their clients are deleted). An uninstall keeps the names, so a later install gets its clients back.
- **Platform clients:** the clients of the gaeco realm export belong to their core packages from the start (`PlatformClients`): `core-access`, `core-event-router`, `core-guideline`, `core-homepage`, `core-instance`, `core-ontology`, `core-platform-config` and `core-use-case`, each to the package of the same id, which deploys it like any other; any other package is refused. `app-orchestrator` (the AppOrchestrator's own client) and the PluginHost's clients `core-plugin-host-client` and `core-plugin-host-server` belong to no package: no prepare gets them, only the snapshot completes them.
- The app registry reserves the names per package when a package is published and checks their format; the owners in the PlatformConfig Server apply the same rule at deploy time.
- `core-platform-config`, the PlatformConfig Server's own client and that of its MFE, comes with the realm export; its package does not register with itself, and no other package may declare it.

`AppLabels` (`Server/Api/Services/Apps/AppLabels.cs`) reads the labels.

## Fixed Rules

The same for every app, not configurable:

- **Keycloak:** a confidential client, marked with the attribute `gaeco.app=true`; a service account when a backend belongs to it; with `app.client.kafka` the optional scope `kafka`; the declared client roles, and `user` when an MFE belongs to it. For a client with an MFE, the roles the PlatformConfig Server creates are assigned to the group `Admin`, and `user` in any case, also when it existed before (prepare and snapshot): Admin thereby holds the licence for every plugin (licence = the plugin id in the `aud` claim) and can exchange tokens for it. These assignments are never taken back. No other group gets a role automatically; a role that exists already keeps its assignments.
- **Token roles:** the client has full scope turned off, so its tokens carry only its own roles and its scope mappings. Its roles are mapped into the client scope `app-roles`, the default scope of `core-plugin-host-client` and `core-plugin-host-server`: the user token keeps the licence in `aud`, the exchanged token the roles of the clients it names in `aud` (see [Plugin tokens](#plugin-tokens)). Prepare and snapshot both make sure of it; a deleted role leaves the scope with it.
- **Token exchange for every user:** Keycloak exchanges a token only when the subject token names `core-plugin-host-server` in `aud`. `core-plugin-host-client` has an audience mapper for it, so every user token of the shell carries it, without a role of `core-plugin-host-server`; `app-roles` adds the apps the user holds a role of. The PlatformConfig Server makes sure of both at startup (`TokenExchangeSetup`, retrying until Keycloak answers) and with every prepare and snapshot (`EnsureTokenExchange`); the PluginHost's clients are `Keycloak:PluginHostClientId` (default `core-plugin-host-server`) and `Keycloak:ShellClientId` (default `core-plugin-host-client`). The exchange endpoint answers 403 for a plugin not in the user token's `aud`.
- **Audience of the app servers:** the app servers accept only tokens that name their own client in `aud`. A client with a backend (service account) gets an audience mapper (`oidc-audience-mapper`, `included.client.audience` = the client id) in the client scope `app-audiences`, an optional scope of `core-plugin-host-server`, created on first use. It makes the server available as audience of a plugin token that declares it (see [Plugin tokens](#plugin-tokens)). Prepare and snapshot add the mapper; it goes with the client's deletion, its disabling (uninstall, abort) and its service account.
- **Kafka (modules only):** owner of `ekkodale.gaeco.<client id>.*`, the whole client id with its category (`app-use-case` does not reach the topics of `core-use-case`); transactional ids and consumer groups `<client id>.*`; with `app.client.inbox` write and read on its inbox `ekkodale.gaeco.graph.inbox.<client id>`, which the PlatformConfig Server creates with the settings of the event contract (1 partition, `delete`, 7 days); read on the state topics of its use cases, see [Use Cases](#use-cases). The event router (`core-event-router`) additionally owns and reads `ekkodale.gaeco.graph.public.*`, reads every inbox and keeps its settings, sees every consumer group and may describe the cluster's ACLs; it has no inbox. See `KafkaAppAcls` and [Kafka Access](#kafka-access).
- **Rights of platform service accounts:** the service account of `core-access` gets the roles `query-groups` and `view-users` of the client `realm-management`, so the Access service can read the groups of the realm and of a user, and the same roles as scope mappings of the client, so they reach its token. Fixed in code (`PlatformServiceAccounts`) like the router's Kafka rights; no label can request such a role. Assigned whenever the client is registered with a service account, by prepare and by the snapshot; never taken back.
- **Secrets:** the secret of a backend's client is the value of `app.client.secret`: prepare creates the client with it or sets it on the existing client. The value is kept in memory only, never in the database, the stored snapshot or a log line, and it is not passed on to the PluginHost. Rotation is the AppOrchestrator's: a new value of the package field reaches the client with the next deployment.

## Plugin Tokens

A plugin calls its own server, and other app servers only when it declares them. The PluginHost exchanges the user's token (`POST /api/plugins/{clientId}/token`, after the licence check) for one with:

| Claim | Content |
|---|---|
| `aud` | The plugin's client, and the clients of the servers in its `app.client.audiences` that run. Nothing else: no `account`, no other app. |
| `resource_access` | The user's roles of exactly these clients. |

- The exchange asks Keycloak (standard token exchange) for `audience` = the plugin's client and each declared server. Keycloak keeps only the requested audiences in `aud` and only their clients' roles in `resource_access`, so no role scope per app is needed.
- A declared server comes from the client scope `app-audiences` (requested with `scope=app-audiences`, only when the plugin declares servers), so its audience does not depend on the user: every user who may open the plugin gets it. What the user may do there is decided by the server with the user's roles of its client, which the token carries when the user holds them. A server without roles (e.g. `core-guideline`, `core-ontology`) checks the audience only.
- A declared server counts when it runs: a client with a backend of an installed package, a prepared deployment or the snapshots (`PluginAudiences`). The PlatformConfig Server sends them per client with the MFEs to the PluginHost (`audiences` of `PUT /api/plugins`). A declared app that is not installed is left out, so the plugin still gets its token. When Keycloak refuses a declared audience all the same (e.g. a client deleted by hand), the PluginHost logs a warning and exchanges for the plugin's client only.
- The declaration belongs to the deployment or snapshot like the other labels: commit, abort and uninstall change it with the package; a snapshot adds to what earlier snapshots reported.

## API

All calls except the local upload of models need the registration key of the AppOrchestrator, see [Authentication](#authentication).

| Call | Meaning |
|---|---|
| `PUT /api/apps/{packageId}/deployments/{operationId}` | **Prepare.** `multipart/form-data`: the field `request` (without file name) holds `{ "stack": "<name>", "services": { "<service>": { "<label>": "<value>" } } }` with all `app.*` labels of each service; each model of the package is a field with a file name, its field name the path below `gaeco/`, percent-encoded (`sub%2Fx.guideline`), see [Models](#models). Answer 200 `{ "services": {} }`: the services bring their client id and secret. 400 for a malformed form, invalid labels (also a backend without `app.client.secret`), an invalid package id or a model that cannot be uploaded, 413 for a model of more than 1 GB, 409 when the operation id belongs to another package or is no longer prepared, or a client id or a model belongs to another package or the platform, 503 when Kafka, Keycloak, the Guideline or the Ontology Service is unavailable. Idempotent per operation id; a prepare with other labels under the same operation id adds what they need (see [Flows](#flows)). |
| `POST /api/apps/{packageId}/deployments/{operationId}/commit` | **Commit.** 204. Idempotent. 404 for an unknown operation, 409 for an aborted or superseded one, 502 when the registration is committed but a model could not be uploaded or archived (a commit again or a repair retries it). |
| `POST /api/apps/{packageId}/deployments/{operationId}/abort` | **Abort.** 204. Idempotent; an unknown operation id is no error. 409 for a committed one. |
| `DELETE /api/apps/{packageId}` | **Uninstall.** 204. Idempotent. 502 when a model could not be archived. |
| `PUT /api/snapshot` | **Snapshot**, see [Snapshot](#snapshot). |
| `PUT /api/apps/{packageId}/models` | **Models in local mode**, without token; 404 outside local mode. See [Local Mode](#local-mode). |

Errors come as FastEndpoints error response (`statusCode`, `message`, and the messages in the arrays of `errors`; those of the server under `generalErrors`, those of the request validation under the property name).

## Flows

The state is stored per package (`AppRegistrations`, the committed state), per deployment (`AppDeployments`, the declared clients, what prepare added, and the state `Prepared`, `Committed`, `Aborted` or `Superseded`) and per client (`AppClientOwners`, its package; `AppObservations`, what the snapshots reported). See `Server/Infrastructure/PlatformConfigDbContext.cs`.

- **Prepare** only adds: it claims free client ids, creates missing clients, enables a disabled client, enables the service account, assigns the scope `kafka`, creates missing roles. Each addition is recorded in the deployment before it is made, so an abort after a failure in between takes everything back. A backend's client gets the secret of `app.client.secret`; a secret it replaces is kept in memory for the abort. From now on the deployment manages its clients: their observations end, and their Kafka rights follow the deployment.
- **Prepare again** under the same operation id while it is prepared: with the same labels it changes nothing; with other labels it adds what they need and records it with the earlier additions. The deployment then declares the labels of the last prepare, and the Kafka rights follow them. The AppOrchestrator does this when an update fails: it starts the previous version under the same operation id and then aborts.
- **Commit** makes the deployment (the labels of its last prepare) the package's registration and removes what it no longer declares: roles (even when groups hold them; `user` when the client no longer has an MFE), role descriptions are updated, service accounts of clients without backend, the scope `kafka` of clients without Kafka, clients the package no longer has (also those an earlier prepare of the operation created), and their Kafka rights. Other prepared deployments of the package end as `Superseded`; clients only they created are deleted.
- **Abort** takes back what the prepares of the operation added: deletes the clients they created (with their secrets), the roles they created, the scope `kafka` and service accounts they enabled, disables a client they enabled, sets back the secrets they replaced and releases the client ids they claimed. The replaced secrets live in memory only: after a restart of the server in between, the abort cannot set them back. A client the installed version declares stays, with its secret, enabled and with what that version needs, also when a prepare created it again: the previous version the AppOrchestrator restarted runs with it. The Kafka rights only this deployment gave are revoked. Topics are never deleted: an inbox created for an aborted deployment stays empty without rights.
- **Uninstall** disables the clients of the package (they stay, with roles, secrets and owners) and revokes their Kafka rights; their observations end. Prepared deployments of the package end as `Superseded`. A later install enables them again.

There is no time-out in the PlatformConfig Server: a deployment stays prepared until the AppOrchestrator commits or aborts it.

## Snapshot

The AppOrchestrator sends `PUT /api/snapshot` after every change of a container in the environment's network. Body:

```json
{
  "plugins": [
    { "client": "core-use-case", "displayName": "UseCases", "containerBaseUrl": "http://use-case-client:80",
      "entrypointPath": "/assets/remoteEntry.js", "exposedModule": "App", "route": "/usecase", "iconPath": "/Usecase.svg",
      "description": null, "state": "running" }
  ],
  "containers": [
    { "service": "use-case-server",
      "labels": { "app.client": "core-use-case", "app.client.kafka": "true", "app.client.role.admin": "…" } },
    { "service": "use-case-client",
      "labels": { "app.client": "core-use-case", "app.mfe.route": "/usecase", "app.mfe.entrypointPath": "/assets/remoteEntry.js" } }
  ]
}
```

- `plugins`: the MFE containers (label `app.mfe.entrypointPath`), the plugin catalog; `client` is the value of `app.client`. Plugins missing from it are removed; the plugin id is `<client>/<exposedModule>`. An MFE is an app (`route`) or a viewer (`app.mfe.viewer.title`); the viewer labels are read from the item's optional `labels`, else from the container in `containers` with the same `app.client` and `app.mfe.exposedModule`.
- `containers`: every container with `app.*` labels except the PlatformConfig Server itself, MFE or not, of stacks the AppOrchestrator deployed and of stacks started without it, with its Compose `service`. The server groups them by `app.client`; the labels of several containers of one client id and service add up.
- There is no package id: the client ids identify the clients.

The server keeps `plugins` and `containers` (`PluginSnapshots`) and passes both on to the PluginHost unread (`PUT /api/plugins`, with a token of its service account), with `audiences`: per client id the app servers its plugin tokens name (see [Plugin tokens](#plugin-tokens)). The PluginHost decides what makes a plugin: an MFE with an empty, malformed or reserved client id, without a required field, with both or neither of route and viewer title, or a viewer without classifications and formats or with a malformed indicator is left out with a log line. Refused with 400 are only a snapshot without its lists, a container without its service, and, by the PluginHost, two MFEs with the same plugin id or route; the server answers 503 when the PluginHost does not answer, so the AppOrchestrator sends the snapshot again.

From `containers` the server completes the clients the labels declare (`ReconcileSnapshotAsync`), only additively and only clients no deployment manages (the clients of an installed package and of a prepared deployment are the deployment's):

- on a client that exists and is enabled in Keycloak it adds the scope `kafka`, missing roles (with `user` for a client with an MFE), the role `user` for the group `Admin`, the token roles (full scope off, roles in `app-roles`) and the fixed rights of a service account;
- it keeps the client in `AppObservations`, merged over the snapshots: its Kafka rights, inbox and declared audiences count until a deployment takes the client over (prepare) or its package is uninstalled. Without a package, an observed client is a module unless its id is `<id>-<part>` of a package id or of another observed client: then it is a side client;
- it sets no secret, creates no service account and removes nothing; labels a later snapshot no longer reports stay; `app.client.secret` is taken out of `containers` before they are stored and passed on;
- a client missing or disabled in Keycloak is skipped with a log line, except in local mode.

So a stack started with `docker compose` gets its roles, Kafka rights and inbox.

### Local Mode

Started locally, the PlatformConfig Server also creates the clients of the snapshot that Keycloak lacks, so an app started with `docker compose` runs without an entry in the realm export:

| Setting | Meaning |
|---|---|
| `Apps:CreateMissingClients` | `true` switches local mode on. Only in `Development`: in any other environment the server does not start with it. |

- A client id with a backend becomes a confidential client with service account and the secret of its `app.client.secret`, and gets the scope `kafka`, roles, Kafka rights and inbox as its labels declare. Without that label it is not created.
- A client id of MFE containers only gets what the token exchange needs: the client and its roles, no service account, no known secret.
- An existing client keeps its secret; a disabled one stays disabled.

The local override of the PlatformConfig package switches it on (`Apps__CreateMissingClients`). An app started locally has its labels as on a server, with `app.client.secret` from `KEYCLOAK_CLIENT_SECRET` of its `.env`. The client exists from the first snapshot after the container started, so a backend requests its token again when the first attempts fail.

**Models.** An app started locally uploads the models of its folder `gaeco/` itself, e.g. from its `start.bat`, with `PUT /api/apps/{packageId}/models`. The server checks and commits them as a deployment of the package does (see [Models](#models)): the package id is the owner, unchanged content is not uploaded again, and the package's models the request no longer contains are archived, so each call sends all files of the folder.

```bat
curl -X PUT -F "mont-aas.ttl=@_docker/gaeco/mont-aas.ttl" -F "mont-aas.guideline=@_docker/gaeco/mont-aas.guideline" http://localhost:5134/api/apps/<packageId>/models
```

- `multipart/form-data`, one file per model. The field name is the path below `gaeco/` (`mont-aas.ttl`, `sub/x.guideline`); a field name that is no `*.ttl` or `*.guideline` path (e.g. `file`) falls back to the file name.
- 200 `{ "packageId": "…", "files": [ { "path": "mont-aas.ttl", "kind": "Ontology", "status": "uploaded" | "unchanged" } ], "archived": [ "<path>" ] }`; 400 for no files, a file that is no model or a model the service refuses, 409 for a model of another owner, 502 when an upload or archive failed (send again), 503 when a service does not answer. Errors as for the other calls.
- At most 1 GB per model. The files are streamed into the model store, as in a deployment.
- Only in local mode (`Apps:CreateMissingClients` in `Development`); otherwise 404. It takes no token: local mode binds the server's port to `127.0.0.1`.

## Kafka Access

`KafkaAccess` derives the Kafka rights from the stored state: the modules with `app.client.kafka` of the installed packages, of the prepared deployments and of the snapshots (`AppObservations`), with an inbox when one of them declares it, and with their use cases. Side clients are left out (`KafkaAccess.ModuleIds`, see [Labels](#labels)). The ACLs on the broker are exactly these:

| Topics | Who | Rights |
|---|---|---|
| `ekkodale.gaeco.<client id>.` (prefix) for every module with Kafka access | `User:*`, once for all clients | Read, Describe, DescribeConfigs |
| `ekkodale.gaeco.graph.public.<useCaseId>.` (prefix) | each module its assigned use cases | Read, Describe, DescribeConfigs |
| `ekkodale.gaeco.graph.public.` (prefix) | modules with all use cases, the event router | Read, Describe, DescribeConfigs |
| `ekkodale.gaeco.graph.inbox.<client id>` | the module with `app.client.inbox` | Write, Read |
| `ekkodale.gaeco.<client id>.` (prefix) | the module itself | Create, Write, Describe, DescribeConfigs, AlterConfigs |
| `<client id>.` (prefix), transactional ids and consumer groups | the module itself | Write, Describe; Read, Describe |

Every client that logs in to the broker reads the data products of the modules, also topics created later under a module's prefix. The inboxes and state topics lie under `graph`, which no module id can be, so a client reads only its own inbox and the state topics of its use cases. Rights for `User:*` not in this table are removed like any other.

`KafkaAclManager` creates the missing inboxes and makes the ACLs on the broker exactly those; it never deletes a topic. Every registration call reconciles, so does an assignment of use cases and the deletion of an assigned use case, and `KafkaAccessReconciler` does at startup and after each failed reconciliation, until it succeeds: after 1 s, then twice as long each time, at most 60 s. It does not poll; rights changed on the broker by hand are set back at the next registration call or restart. Each reconciliation opens its own admin client and closes it afterwards, so the server holds no connection to the broker in between; librdkafka's connection messages go to the log at Debug, and a failed reconciliation is logged once. The server logs in to the broker with its own client (`core-platform-config`), which the broker lists as super user.

## Use Cases

An app reads and writes the graph of the use cases assigned to it. The assignment is the Kafka right: a client is assigned a use case when it may read its state topic `ekkodale.gaeco.graph.public.<useCaseId>.current`. It sees the state topics of its use cases in the topic list and no others; the event router accepts its batches only for these use cases (it asks the broker with `DescribeAcls`).

- **Assignment** per client (`AppUseCaseAssignments`): all use cases (also those created later), or a list. The admin sets it on the page Apps; no package can give itself use cases.
- **Without assignment** the use cases are not set and the app gets no use case, in local mode and for the Instance Service too. An app without graph data stays not set. A new use case reaches an app only once the admin assigns it, or if the app has all use cases.
- The event router (`core-event-router`) always reads every use case; its use cases cannot be assigned.
- **Use cases:** the server reads the use cases of the UseCase Service (`ekkodale.gaeco.core-use-case.public.usecases`) into its database (Gaeco.UseCase.Projection, tables `usecase_*`, consumer group `<Keycloak:ClientId>.usecase`, its own login). A deleted use case leaves every assignment; an assignment left without use cases is removed, so the client's use cases are no longer set. The Kafka rights are reconciled once the projection has committed. Without `Kafka:Address` there are no use cases.

| Call | Meaning |
|---|---|
| `GET /api/apps` | Per Kafka client `useCases`: `{ "all": bool, "useCaseIds": [guid], "assigned": bool, "fixed": bool }` (`assigned` false: not set, no use case; `fixed`: the event router). At the top `useCases`: `[{ "id": guid, "name": "…", "description": "…" }]` (`description` null without one), the use cases to choose from. |
| `PUT /api/apps/clients/{clientId}/usecases` | Body `{ "all": bool, "useCaseIds": [guid] }`: all use cases, or those listed; with neither the assignment is removed and the use cases are not set. Sets the Kafka rights before it answers: 200 `{ "clientId": "core-…", "useCases": { … as above }, "kafkaRightsSet": bool }` (false: the broker did not answer, the server retries). 400 for a client id other than `core-<slug>` or `app-<slug>`, the event router or an unknown use case. Needs the role `admin` of `core-platform-config`; in local mode no token. |

```bat
curl -X PUT -H "Content-Type: application/json" -d "{\"all\":false,\"useCaseIds\":[\"<useCaseId>\"]}" http://localhost:5134/api/apps/clients/<client id>/usecases
```

## Models

A package brings its ontologies (`*.ttl`) and guidelines (`*.guideline`) in the folder `gaeco/`, declared under `packageFiles` in its manifest. The AppOrchestrator unpacks them into `package_files/gaeco/` of the stack's workspace and streams them with the prepare, one form field per file (the folder is its option `Modules:PlatformHost:FilesFolder`). The models belong to the package: their owner in the Guideline and Ontology Service is the package id.

- **Model store:** the server writes each file to disk while it arrives and hashes it on the way (SHA-256); nothing is held in memory as a whole. The files lie in `Models:StorageFolder` (default `data/models` below the content root; in Docker `/data/models`, the bind mount `${VOLUME_BASE_PATH}/platformconfig/server/`), named by their hash, same content once. The database keeps path, hash and size (`AppModelFiles`, `AppModels`). Checks and uploads stream the file from there to the services. After each prepare, commit, abort, uninstall and platform import the server removes the files no prepared file and no model that is not archived refers to; files of a request still running stay.
- **Limits:** 1 GB per model (413), 4 GB per request. The calls to the services may take 30 minutes each.

- **Prepare** checks each file with the service of its kind (`POST /Ontology/check`, `POST /guideline/check`, form fields `file` and `owner`) before it adds anything. A file that is no model, lies outside the folder or cannot be uploaded fails the prepare with 400, a model of another owner with 409, a service that does not answer with 503; the messages name the file. The files are kept for the commit (`AppModelFiles`).
- **Commit** makes them the package's models (`AppModels`) and uploads what the services lack, ontologies first: `POST /Ontology` and `POST /guideline` with `owner`. The services replace the model of the same IRI or identifier and keep unchanged content as it is, without an event. A model the package no longer declares is archived. A failed upload stays in `AppModels` with its error: a commit again or **Repair** on the page Apps retries it.
- **Abort** drops the files; nothing was uploaded.
- **Uninstall** archives the package's models (`POST /Ontology/{id}/archive`, `POST /guideline/{id}/archive`): they stay published and belong to the admin, who may delete them in the PlatformConfig. A package installed again takes them back.
- The server calls the services with its own service account; its token carries the role `admin` of `core-platform-config`, which both services check, and their audiences. Apps get no upload rights. A token names the audiences of the clients that existed when Keycloak issued it: a call a service refuses with 401 goes once more with a new token (`ServiceAccountHandler`, also on the calls to the PluginHost).
- The package ids `platform` and `admin` are reserved.

**`mont`** is the platform's own model, no app brings it. It is part of the server's image (`Server/Api/gaeco/mont.ttl`, `mont.guideline`; `Models:PlatformModelsFolder`), copied into the model store and uploaded at every start with the owner `platform` (`PlatformModelImport`), retrying while a service does not answer or refuses the server's token (its client may not exist yet; locally it comes with the first snapshot). The services keep unchanged content, so a start sends no events. `GET /health/models` (no token) answers 200 once the import is done, `Degraded` if a service refused a model of it, and 503 while it still retries: from then on the services accept the server's calls, so local start scripts wait for it before they upload models. `/health`, which the containers' health checks ask, does not wait for it. Apps bring only their extensions (`mont-aas`, `mont-iot`, ...).

## Page Apps

The page Apps of the PlatformConfig client (`?view=apps`) shows per package what it declares and what Keycloak, Kafka, the services and the PluginHost have (`GET /api/apps`): its apps and clients with roles, inbox, Kafka access, use cases and the servers they call, its models with their owner, and its MFEs and viewers from the last snapshot. Each client started without the AppOrchestrator is an app of its own with the state "Started without the AppOrchestrator", under its client id as package id (with ` (observed)` appended when a deployed package has that id), together with the models uploaded locally under that id; it has no **Repair**. The platform's models appear under `platform`. **Repair** (`POST /api/apps/{packageId}/repair`) enables the clients of an installed package and adds what they lack (scope `kafka`, roles, the role `user` for Admin, the rights of a service account, the secret of the last prepare or snapshot if one is known since the server started), sets the Kafka rights, uploads the models the services lack and passes the MFEs on to the PluginHost again; it creates no client and removes nothing. Both need the role `admin` of `core-platform-config`, like the data model.

## Authentication

The registration endpoints and the snapshot accept only the registration key in the header `X-Platform-Key` (scheme `PlatformKey`, policy `PlatformRegistration`), checked in every environment; without it or with another key they answer 401:

- **Key:** `Registration:Key`, in Docker `PLATFORMCONFIG_REGISTRATION_KEY`, a secret the AppOrchestrator generates per environment. The server compares it in constant time.
- **Label:** the server carries the same value in its label `orchestrator.platform.key`, next to `orchestrator.platform=true`. The AppOrchestrator finds the server by the one label, reads the key from the other and sends it with every call. Nothing about the AppOrchestrator is configured here.

Locally the key is the fixed dev value of `_docker/.env.example`; started from the IDE it is `Registration:Key` of `appsettings.Development.json`.

The endpoints of the page Apps take the user's token the PluginHost exchanged for `core-platform-config` (audience `Keycloak:UserClientId`) and need its role `admin` (`Keycloak:AdminRole`).

The server passes the snapshot on to the PluginHost with a client credentials token of its own client `core-platform-config`; its audience mapper names `core-plugin-host-server`, and the PluginHost checks `azp`.
