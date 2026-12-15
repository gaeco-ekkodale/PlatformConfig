# Platform Config

Platform Config is where an admin sets up a gaeco platform.
It has three views, chosen in the bar at the top:

- **Use cases** - the working contexts data is seen and edited in. An app reads and writes only the
  data of the use cases it is assigned to.
- **Apps** - the apps the AppOrchestrator installed: which use cases each may use, the models it
  brings, and whether Keycloak, Kafka, the services and the PluginHost have what it declares.
- **Data model** - the shared data model of the platform.

Everything in gaeco refers to the data model. It decides which kinds of object exist and how they
may be connected, and it is made of two kinds of file:

- a **guideline** — the classifications you work with (portfolio, building, floor, space) and
  the properties each of them carries;
- an **ontology** — which relationships are permitted between those classifications, for
  example that a building has floors.

Nothing else in the platform can be configured before it is here: the modules work only with the
classes and relations it declares.

Guideline files (`.guideline`) and ontology files (`.ttl`, `.rdf`) are uploaded here; their formats
are described with the [Guideline-Service](https://github.com/gaeco-ekkodale/Guideline-Service) and
the [Ontology-Service](https://github.com/gaeco-ekkodale/Ontology-Service).

- [General usage](01-general-usage.md): the views, who may change what, the built-in tour
- [Use cases](02-use-cases.md): creating, editing and deleting use cases, assigning apps
- [Apps](03-apps.md): the installed apps, their state, assigning use cases, Repair
- [Data model](04-data-model.md): the guidelines and ontologies of the platform
- [Uploading models](05-uploading-models.md): the batch, checking and publishing
- [Updating and deleting models](06-updating-and-deleting-models.md): replacing, a second model, downloading, deleting

The platform as a whole: [gaeco user guide](https://github.com/gaeco-ekkodale/gaeco/tree/main/docs/user).
