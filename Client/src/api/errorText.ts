// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { ApiError as GuidelineApiError } from '@api/guideline/core/ApiError'
import { ApiError as OntologyApiError } from '@api/ontology/core/ApiError'
import { ApiError as UseCaseApiError } from '@api/usecase/core/ApiError'

/**
 * What went wrong, as the service said it: the guideline answers a refused upload with a plain
 * text, the services answer anything else with problem details.
 */
export const errorText = (error: unknown): string => {
	if (error instanceof GuidelineApiError || error instanceof OntologyApiError || error instanceof UseCaseApiError) {
		const body: unknown = error.body
		if (typeof body === 'string' && body.trim()) return body
		if (body && typeof body === 'object') {
			const problem = body as { detail?: string; message?: string; title?: string; errors?: Record<string, string[] | string> }
			const listed = problem.errors ? Object.values(problem.errors).flat().join(' ') : ''
			const text = problem.detail || listed || problem.message || problem.title
			if (text) return text
		}
		return `${error.status} ${error.statusText}`.trim()
	}
	return error instanceof Error ? error.message : String(error)
}
