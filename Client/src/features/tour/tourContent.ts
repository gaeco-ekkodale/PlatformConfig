// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import {TourPanel} from "./Tour";

export const TOUR_KEY = "platformconfig";
export const TOUR_MODULE_NAME = "Platform Config";

/**
 * Describes this module and its place in gaeco - nothing beyond it. No pointers to other
 * modules or to tools outside the platform.
 *
 * Kept as data, not JSX, so the wording can be revised without touching a component.
 */
export const TOUR_PANELS: TourPanel[] = [
  {
    title: "The shared data model",
    body: "Everything in gaeco refers to a shared data model: it decides which kinds of objects exist and how they may be connected. This module is where that model lives.",
  },
  {
    title: "The guideline: what exists",
    body: "It defines the classifications — the object types you work with, such as portfolio, building, floor and space — and the properties each of them carries.",
  },
  {
    title: "The ontology: how things connect",
    body: "It declares which relationships are permitted between those classifications, for example that a building has floors. Only connections the ontology allows can be created later.",
  },
  {
    title: "Uploading a model",
    body: "Drop guidelines (.guideline) and ontologies (.ttl or .rdf) on the field at the top right, as many as you like at once, or choose Upload model file in the bar. They become one batch: one line per file, each checked at once. Nothing changes before you press Publish.",
  },
  {
    title: "What each line says",
    body: "Whether the file is new or what it replaces: a guideline the one whose identifier it carries, an ontology the one of the same IRI or file name - Change picks another. A line is Checking, Ready or Left out; a file with errors stays out by itself and says why on the right.",
  },
  {
    title: "Publishing in order",
    body: "The guidelines go first, then the ontologies, so these find their classes; an ontology is checked against the published guidelines and those of the batch. What leaves the model you confirm once for the whole batch. One bar shows the progress, and the card then says what each file did.",
  },
  {
    title: "Replace, download, delete",
    body: "The list groups the models by where they come from - the platform, model packages, apps or an admin - and says what each declares. Choose an entry to see it on the right: the arrows put a new file for it into the batch, the arrow down gives the file as it was uploaded, the bin deletes it after saying what leaves the data model and which ontologies name those classes. Only admins change the data model.",
  },
  {
    title: "After publishing",
    body: "Every module that uses the data model takes a change over on its own, and shows itself what it means for its data.",
  },
];

export const USE_CASES_TOUR_KEY = "platformconfig-usecases";

/** The tour of the use cases view, the same rules as above. */
export const USE_CASES_TOUR_PANELS: TourPanel[] = [
  {
    title: "The working context",
    body: "gaeco never shows simply all the data. Every view and every permission is bound to a use case: the working context you look at the data from.",
  },
  {
    title: "One data set, several perspectives",
    body: "Energy management and maintenance planning can address the same building and expose different parts of it. The building is stored once; the use case decides which section is relevant.",
  },
  {
    title: "Finding a good name",
    body: "Name a use case after the task it serves rather than after a department or a team — “Energy monitoring”, “Maintenance planning”, “Space management”. That name is what people choose from later.",
  },
  {
    title: "Creating and editing",
    body: "Choose New use case, or press Ctrl+K to search first; a name that is taken already is marked. Choose a use case in the list to see it on the right: Edit changes its name or description, Save writes them. Renaming changes no data and no rights: they refer to its ID, which Copy ID puts on the clipboard.",
  },
  {
    title: "Which apps use it",
    body: "The panel lists the apps that may read and write the use case: assigned to it, or with all use cases. Admins add an app or take it away there; an app with all use cases is changed in the app itself.",
  },
  {
    title: "Deleting",
    body: "Delete says first what goes with the use case and asks for its name: its data is withdrawn from the apps, its access rights are deleted and the apps lose the assignment. This cannot be undone.",
  },
];
