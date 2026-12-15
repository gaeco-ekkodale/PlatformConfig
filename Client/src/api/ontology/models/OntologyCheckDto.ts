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
import type { OntologyIssue } from './OntologyIssue';
/**
 * What uploading an ontology file would do, worked out without storing or publishing anything.
 */
export type OntologyCheckDto = {
    canPublish: boolean;
    issues: Array<OntologyIssue>;
    updates?: string | null;
    /**
     * The IRI the file declares the ontology under (owl:Ontology); null when it declares none.
     */
    iri?: string | null;
    classCount: number;
    predicateCount: number;
    relationCount: number;
    classUris: Array<string>;
};

