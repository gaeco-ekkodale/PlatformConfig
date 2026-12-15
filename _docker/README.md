# PlatformConfig

Registers the apps of a gaeco environment and is the admin UI for use cases, apps and the data model.

- **platform-config-server**: registers every package the AppOrchestrator deploys (Keycloak clients,
  roles, Kafka rights, inboxes, the models in `gaeco/`) and passes the micro-frontends on to the
  PluginHost. Carries the labels `orchestrator.platform=true` and `orchestrator.platform.key`; the only
  service with admin rights in Keycloak (realm `gaeco`) and Kafka.
- **platform-config-postgres**: PostgreSQL, database `platformconfig`.
- **platform-config-client**: the App *Platform Config*, mounted at `MOUNT_ROUTE`: use cases, the apps
  and their use cases, guidelines and ontologies.

Changes need the role `admin` of the client `core-platform-config`, which the group `Admin` holds.
