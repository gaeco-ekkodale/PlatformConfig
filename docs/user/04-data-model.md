# Data model

The view lists the guidelines and ontologies in one list, grouped by where each comes from:

- **Platform** - the models gaeco brings itself;
- **Model packages** - packages that only bring models;
- **Apps** - the models apps bring along; the app's name opens it in the **Apps** view;
- **Uploaded by an admin** - and models archived from removed packages.

Which packages are apps only admins can tell; everyone else sees the models of all packages in one
group **Packages**. Each group folds with a click on its title; while a search or filter is set,
every group is open. The search finds models by name, file, package and app; **All**, **Guidelines**
and **Ontologies** show one kind only. A problem of a platform package or a model package shows at
the top of its group, with **Repair** for an admin.

Each row shows the model, its owner, file and size, what it declares and when it last changed:

- a guideline its classes and properties, for example *312 classes · 2,140 properties*;
- an ontology its relations and how many of the classes of the guidelines it relates, for example
  *41 relations · 296 of 312 classes*, and below in orange how many classes it names that no
  guideline declares.

On the right, at the top, is the field to drop files on (for admins); below it the entry you choose,
the first one until you choose. It shows what the file declares as figures - classes, properties and
property sets of a guideline; relations, predicates and classes of an ontology - with the file, its
owner, its ID (and for an ontology the IRI it declares) and when it was uploaded and last changed.
Three icons act on it: replace it with a new file, download it, delete it. A dash stands for figures
the service has not counted yet; it counts them shortly after it starts.

Files dropped become one batch, shown above the list; see [Uploading models](05-uploading-models.md).

An empty platform shows **Set up the data model** instead: one large drop field for all files at
once and what the two kinds of file are.

Everyone signed in sees the list and the chosen entry and can download its file; for everyone but
admins the bar says *View only · admins change the data model*, and an empty platform says that an
admin sets it up.
