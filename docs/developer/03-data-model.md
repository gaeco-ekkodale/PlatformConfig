# Data model

PostgreSQL database `platformconfig`:

| Table | What |
|---|---|
| `AppRegistrations` | the committed state per package |
| `AppDeployments` | per deployment: declared clients, what prepare added, state |
| `AppClientOwners` | which package owns a client id |
| `AppObservations` | clients reported by snapshots and not managed by a deployment |
| `AppUseCaseAssignments` | the use cases per Kafka client |
| `AppModels`, `AppModelFiles` | the models of the packages and their files in the model store |
| `PluginSnapshots` | the last snapshot of the AppOrchestrator |
| `usecase_*` | the use case projection |

The model files themselves lie on disk in `Models:StorageFolder` (in Docker `/data/models`), named
by their SHA-256.

The domain (`Server/Domain`): registrations, deployments, owners and observations of the clients, the
models of the packages, the last snapshot. How the registration state changes is described in
[Flows](06-app-registration.md#flows).
