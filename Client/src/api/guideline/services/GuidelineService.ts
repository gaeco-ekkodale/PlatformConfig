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
import type { GuidelineCheckDto } from '../models/GuidelineCheckDto';
import type { GuidelineDto } from '../models/GuidelineDto';
import type { GuidelineRemovalDto } from '../models/GuidelineRemovalDto';
import type { CancelablePromise } from '../core/CancelablePromise';
import { OpenAPI } from '../core/OpenAPI';
import { request as __request } from '../core/request';
export class GuidelineService {
    /**
     * Checks a guideline file as an upload would, without storing or publishing anything.
     * @param formData
     * @returns GuidelineCheckDto The outcome of the check.
     * @throws ApiError
     */
    public static checkGuideline(
        formData?: {
            file?: Blob;
        },
    ): CancelablePromise<GuidelineCheckDto> {
        return __request(OpenAPI, {
            method: 'POST',
            url: '/guideline/check',
            formData: formData,
            mediaType: 'multipart/form-data',
            errors: {
                400: `The file is missing.`,
                401: `Unauthorized`,
            },
        });
    }
    /**
     * Returns the identifiers of the classifications published of any guideline, distinct and sorted.
     * @returns string Success.
     * @throws ApiError
     */
    public static getClassificationIdentifiers(): CancelablePromise<Array<string>> {
        return __request(OpenAPI, {
            method: 'GET',
            url: '/guidelines/classifications',
            errors: {
                401: `Unauthorized`,
            },
        });
    }
    /**
     * Uploads a guideline (JSON). The identifier carried by the guideline itself is used as its id:
     * a guideline that is not yet known is created, an already known one is replaced.
     * @param formData
     * @returns GuidelineDto An existing guideline was replaced.
     * @throws ApiError
     */
    public static postGuideline(
        formData?: {
            file?: Blob;
        },
    ): CancelablePromise<GuidelineDto> {
        return __request(OpenAPI, {
            method: 'POST',
            url: '/guideline',
            formData: formData,
            mediaType: 'multipart/form-data',
            errors: {
                400: `The file is missing or invalid, or its Identifier is not a valid GUID.`,
                401: `Unauthorized`,
            },
        });
    }
    /**
     * Returns the metadata of all uploaded guidelines.
     * @returns GuidelineDto Success.
     * @throws ApiError
     */
    public static getGuidelines(): CancelablePromise<Array<GuidelineDto>> {
        return __request(OpenAPI, {
            method: 'GET',
            url: '/guidelines',
            errors: {
                400: `Bad Request`,
                401: `Unauthorized`,
            },
        });
    }
    /**
     * Returns the metadata of a single guideline.
     * @param id The identifier of the guideline.
     * @returns GuidelineDto Success.
     * @throws ApiError
     */
    public static getGuideline(
        id: string,
    ): CancelablePromise<GuidelineDto> {
        return __request(OpenAPI, {
            method: 'GET',
            url: '/guideline/{id}',
            path: {
                'id': id,
            },
            errors: {
                400: `Bad Request`,
                401: `Unauthorized`,
                404: `No guideline exists with the given id.`,
            },
        });
    }
    /**
     * Deletes a guideline, its file, and notifies downstream services.
     * @param id The identifier of the guideline to delete.
     * @returns void
     * @throws ApiError
     */
    public static deleteGuideline(
        id: string,
    ): CancelablePromise<void> {
        return __request(OpenAPI, {
            method: 'DELETE',
            url: '/guideline/{id}',
            path: {
                'id': id,
            },
            errors: {
                400: `Bad Request`,
                401: `Unauthorized`,
                404: `No guideline exists with the given id.`,
            },
        });
    }
    /**
     * Downloads the raw guideline file.
     * @param id The identifier of the guideline.
     * @returns binary Success.
     * @throws ApiError
     */
    public static getGuidelineFile(
        id: string,
    ): CancelablePromise<Blob> {
        return __request(OpenAPI, {
            method: 'GET',
            url: '/guideline/{id}/file',
            path: {
                'id': id,
            },
            errors: {
                400: `Bad Request`,
                401: `Unauthorized`,
                404: `No guideline exists with the given id.`,
            },
        });
    }
    /**
     * Tells what deleting a guideline takes out of the data model
     * Counts the published classifications of the guideline that no other guideline declares, with their properties, and lists those that stay because another guideline declares them as well.
     * @param id The identifier of the guideline.
     * @returns GuidelineRemovalDto Success.
     * @throws ApiError
     */
    public static getGuidelineRemoval(
        id: string,
    ): CancelablePromise<GuidelineRemovalDto> {
        return __request(OpenAPI, {
            method: 'GET',
            url: '/guideline/{id}/removal',
            path: {
                'id': id,
            },
            errors: {
                401: `Unauthorized`,
                403: `The caller is not an admin.`,
                404: `No guideline exists with the given id.`,
            },
        });
    }
}
