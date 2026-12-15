# Uploading models

Drop guidelines (`.guideline`, JSON) and ontologies (`.ttl` in Turtle or `.rdf`) on the field, or
click it or **Upload model file** to choose them - as many as you like, both kinds together. The
kind is told by the extension; any other file is named in one line under the batch and left out.
Nothing changes before you press **Publish**.

## The batch

All files dropped become one card, for example *5 files dropped · 3 guidelines · 2 ontologies*,
with one line per file. The lines are in the order they are published: the guidelines first, then
the ontologies, so that these find their classes. Each line says what happens and where the file
stands:

- **Checking** - the file is sent to its service, with how many MB are sent, and checked as the
  upload would check it, without storing anything. An ontology waits until the guidelines of the
  batch are checked.
- **Ready** - what it does: *New guideline: IFC 4.3*, *Replaces IBPDI Real Estate CDM* with how
  many classes are added, changed and removed, *New ontology* or *Replaces IBPDI relations* with
  its relations and which lines of the batch it uses classes of.
- **Ready · note** - it can be published, with something to know: an ontology names classes that
  no guideline declares, or that come only with a file left out (*3 classes it names come only
  with line 3*). Relations with those classes cannot be used until the guideline is there.
- **Left out** - it cannot be published: *Can't be published: 2 errors*, or the service could not
  check it, with **Try again**. It stays out by itself; the other files go without it.

Choose a line to see its details on the right: for a guideline what changes in the model, class by
class; for an ontology how its classes compare with the guidelines; for a file left out every
error with where it is and what to do. Drop the fixed file: a file with the same name takes its
line and is checked again. The cross takes a line out of the batch, **Cancel** all of them.

Which guideline a file replaces is the one of the identifier inside the file. Which ontology a file
replaces is the one stored under the IRI the file declares itself under (`owl:Ontology`), else the
one uploaded under the same file name; **Change** in its line picks another one or a new ontology.

What the guideline updates of the batch take out of the model - classes that are removed,
properties that leave their class - is confirmed once for the whole batch with the box next to
the button. Every module that uses these classes handles their withdrawal itself.

The button always reads **Publish N files**, N being the files that are ready. While a file is
still checked it waits and says so next to it.

## Publishing

Publishing goes line by line in the order shown; each file is published to the platform before
the next one starts, and the ontologies start when the guidelines are done. One bar in the card
shows how far the batch got, every line its own state: *Waiting*, *Publishing* with how many
changes are sent, *Published*, *Failed*. You can keep working or leave the page; publishing goes
on, and coming back shows in the small box at the bottom of the page what the services are still
publishing. The box closes a few seconds after everything went out, and the arrow folds it to one
line. If a service cannot publish, the box says so and stays until you close it; the service keeps
trying on its own.

Once through, the same card sums up: for example *4 files published · 1 left out*, and for every
file what it did, or why it was not published. A file that failed can be tried again from its
line; those before it stay published. **Done** closes the card. Every module that uses the data
model takes the change over on its own, and shows itself what it means for its data - this module
shows only the data model.
