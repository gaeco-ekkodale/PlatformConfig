// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { ApiRequestOptions } from './guideline/core/ApiRequestOptions'
import type { OpenAPIConfig } from './guideline/core/OpenAPI'
import { catchErrorCodes, getHeaders, getResponseBody } from './guideline/core/request'

/**
 * Reads a file the way the generated clients do - same base, token, headers and errors - but as its
 * raw bytes: the generated fetch client hands JSON back parsed and anything else as text.
 */
export const getFile = async (config: OpenAPIConfig, url: string, id: string): Promise<Blob> => {
	const options: ApiRequestOptions = { method: 'GET', url, path: { id }, headers: { Accept: '*/*' } }
	const headers = await getHeaders(config, options)
	const response = await fetch(`${config.BASE}${url.replace('{id}', encodeURIComponent(id))}`, {
		headers,
		credentials: config.WITH_CREDENTIALS ? config.CREDENTIALS : undefined,
	})
	if (!response.ok) {
		const body: unknown = await getResponseBody(response)
		catchErrorCodes(options, { url, ok: false, status: response.status, statusText: response.statusText, body })
	}
	return response.blob()
}
