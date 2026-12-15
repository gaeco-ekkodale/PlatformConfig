// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

/* generated using openapi-typescript-codegen -- do not edit */
/* istanbul ignore file */
/* tslint:disable */
/* eslint-disable */
export type OntologyDto = {
    id?: string;
    name?: string | null;
    fileName?: string | null;
    format?: string | null;
    contentType?: string | null;
    size?: number;
    etag?: string | null;
    createdAt?: string;
    updatedAt?: string;
    /**
     * The classes the ontology declares; null while not counted yet.
     */
    classCount?: number | null;
    /**
     * The predicates the ontology declares; null while not counted yet.
     */
    predicateCount?: number | null;
    /**
     * The relations between classes the ontology declares; null while not counted yet.
     */
    relationCount?: number | null;
    /**
     * The IRI the file declares the ontology under (owl:Ontology); null when it declares none or is not read yet.
     */
    iri?: string | null;
    /**
     * Who the ontology belongs to: the ID of the package that brought it, or admin.
     */
    owner?: string;
    /**
     * The package the ontology was archived from; null while it is not archived.
     */
    archivedFrom?: string | null;
    /**
     * When the ontology was archived; null while it is not archived.
     */
    archivedAt?: string | null;
};

