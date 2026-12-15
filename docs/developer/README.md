# PlatformConfig: developer documentation

PlatformConfig (`core-platform-config`) has two parts. The **server** registers the apps of a gaeco
environment: it takes the labels and models the AppOrchestrator sends for every package and creates
the Keycloak clients, roles, Kafka rights and inboxes, uploads the models and passes the
micro-frontends on to the PluginHost. The **client** is the admin UI for use cases, apps and the
data model.

- [Architecture](01-architecture.md): parts, server, client, uploading the data model
- [Interfaces](02-interfaces.md): what the server and the client talk to, the API, Kafka, health
- [Data model](03-data-model.md): the PostgreSQL tables and the model store
- [Configuration](04-configuration.md): environment variables, settings, labels
- [Development](05-development.md): run locally, local mode, the server from the IDE, the standalone client, tests
- [App registration](06-app-registration.md): labels, names and owners, rules, plugin tokens, the registration API, flows, snapshot, Kafka access, use cases, models, authentication
