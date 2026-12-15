# Apps

The view lists the apps of the platform as a table, for admins only: per app its name and package,
its use cases, the models it brings and its state - a check when everything is in place, else the
number of problems. The line above counts the apps, those with problems and when the containers were
last seen. The search finds apps, packages, clients and use cases; the filters show only apps in one
state (*Installed*, *Being deployed*, *Uninstalled*, *Started without the AppOrchestrator*) or only
apps with problems. The platform's own apps are folded under **Platform** at the end. **Check again**
reads the state anew.

The use cases of an app show as chips: *All* filled, else up to three use cases and how many more;
*Not set* when none is assigned, a dash when the app uses no Kafka.

The panel on the right shows the chosen app: its state, package, stack and when it was updated, and
its sections:

- **Use cases** - which use cases the app may read and write on Kafka (see below).
- **Access** - its Keycloak clients, each with what it uses (backend, MFE, Kafka, inbox topic), its
  roles and the services it calls.
- **Interface** - its MFEs and viewers.
- **Data model** - the models it brings; one that is published opens in the **Data model** view.

Problems are shown in amber where they belong. **Repair** enables the app's clients, adds missing
roles, rights and Kafka rights, uploads models the services lack and passes the MFEs on to the
PluginHost again; it creates no client and removes nothing.

## Assigning Use Cases to an App

Under **Use cases**, each Kafka client of the app has one field with its use cases as chips. Add
from the list either **All use cases** - every use case, also those created later - or single use
cases; the cross on a chip removes it. Each change is saved at once and the Kafka rights follow.

Without a chip the use cases are not set: the app sees no graph data until you choose use cases or
all. A chip in orange names a use case that no longer exists. While no use case exists, the list
offers **Create one**, which opens the **Use cases** view. The event router always reads every use
case; its field cannot be changed. An app that uses no Kafka has no use cases.
