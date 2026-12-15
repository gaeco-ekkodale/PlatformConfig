# Use cases

A use case is a view on the shared data: an app reads and writes only the data of the use cases it
is assigned to. The view lists the use cases the UseCase Service has, with their name and
description, the apps that have each (for admins) and when each last changed. The search above the
list (Ctrl+K) finds use cases by name and description.

The panel on the right shows the chosen use case: its name and description, the apps that have it,
and its record - the ID (**Copy ID** puts it on the clipboard), who created it and who last changed
it, and when. Renaming changes no data and no rights: they refer to the ID.

If the UseCase Service does not answer, the view says so and lists the use cases the PlatformConfig
Server knows; they cannot be changed until the service answers again.

## Creating a Use Case

**New use case** in the bar (on an empty platform **Create the first use case**) opens a dialog with
the name and an optional description. The name must not be taken already, ignoring case; a taken
name is marked at once and keeps **Create use case** disabled. The new use case is chosen in the
list. Name a use case after the task it serves rather than after a department or a team, for
example *Energy monitoring* or *Maintenance planning*.

## Editing a Use Case

**Edit** in the panel turns name and description into fields; **Save** writes them, **Cancel** drops
the changes. While changes are not saved, the panel says *Unsaved changes* and the list marks the
use case with a dot; choosing another use case asks first whether to discard them.

## Assigning Apps to a Use Case

The section **Apps** in the panel lists the apps that may read and write the use case on Kafka:
those assigned to it, and those with all use cases (marked *All use cases*). An app with several
Kafka clients lists each client on its own line. The name of an app opens it in the **Apps** view.

- **Add an app** picks an app that does not have the use case yet; **Add** assigns it.
- The cross beside an app takes the use case away from it.

Each change is saved at once, and the Kafka rights of the app are set before the answer. An app with
all use cases cannot lose a single one here; **Change it in the app** opens it in the **Apps** view.
How to give one app several use cases at once is described under [Apps](03-apps.md#assigning-use-cases-to-an-app).

## Deleting a Use Case

**Delete** at the bottom of the panel opens a dialog that says first what goes with the use case:

- its state topic is cleared,
- the data delivered through it is withdrawn from the apps that use it,
- its access rights are deleted,
- the apps assigned to it lose the assignment; the dialog names them. Apps with all use cases keep
  theirs.

Type the name of the use case and press **Delete use case**. There is no undo.
