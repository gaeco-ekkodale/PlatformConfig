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
import type { ClassificationChanges } from './ClassificationChanges';
import type { GuidelineIssue } from './GuidelineIssue';
import type { RemovedProperty } from './RemovedProperty';
/**
 * What uploading a guideline file would do, worked out without storing or publishing anything.
 */
export type GuidelineCheckDto = {
    canPublish: boolean;
    issues: Array<GuidelineIssue>;
    guidelineId?: string | null;
    updates?: string | null;
    classificationCount: number;
    propertyCount: number;
    propertySetCount: number;
    /**
     * The identifier of every classification the file lists, sorted; also for a file that cannot be
     * published, as far as it could be read.
     */
    classificationIdentifiers: Array<string>;
    added: ClassificationChanges;
    changed: ClassificationChanges;
    removed: ClassificationChanges;
    removedPropertyCount: number;
    removedProperties: Array<RemovedProperty>;
};

