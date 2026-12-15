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
/**
 * What deleting a guideline takes out of the data model, from what was published of it.
 */
export type GuidelineRemovalDto = {
    /**
     * The classifications that leave the data model: no other guideline declares them.
     */
    classificationCount: number;
    /**
     * The identifiers of all of them, sorted.
     */
    removed: Array<string>;
    /**
     * The classification properties that leave with them; null when they are not known for all of them.
     */
    propertyCount?: number | null;
    /**
     * The classifications that stay because another guideline declares them as well.
     */
    keptCount: number;
    /**
     * The identifiers of the first 50 of them.
     */
    kept: Array<string>;
};
