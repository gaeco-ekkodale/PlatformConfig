# Updating and deleting models

## Updating a Guideline or an Ontology

The replace icon on the chosen entry picks a new file for it; it lands in the batch as a line
*Replaces ...*, like a dropped one. For a guideline, the file has to carry the same identifier,
otherwise its line says that it is added beside it.

Treat the data model as stable once data refers to it. Adding classes and properties is safe.
Removing or renaming them withdraws them from the platform, because everything refers to them
by identifier; each module that uses them handles that in its own way. Replacing an ontology
changes what may be related from then on.

## Uploading a Second Model Instead of Updating

Another guideline with an identifier of its own is added beside the first, and both are part of
the data model. Unless you deliberately want several models on one platform, update rather than
add.

## Downloading and Deleting

The download icon returns the file of the chosen entry as it was uploaded. That is the reliable way
to check what a platform actually uses.

The bin deletes the chosen entry. The dialog says first what goes: for a guideline the classes only
it declares, with their properties, the classes that stay because another guideline declares them
as well, and for every ontology that names classes that leave how many of them; its relations with
them can no longer be used. For an ontology the relations, predicates and classes its file
declares. Properties of classes published before the services recorded them are shown as *not
recorded*. The dialog offers to download the file first; type the name to delete it. There is no
undo; the file has to be uploaded again.
