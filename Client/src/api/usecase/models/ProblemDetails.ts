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
import type { ProblemDetails_Error } from './ProblemDetails_Error';
export type ProblemDetails = {
    type?: string;
    title?: string;
    status?: number;
    instance?: string;
    traceId?: string;
    detail?: string | null;
    errors?: Array<ProblemDetails_Error>;
};

