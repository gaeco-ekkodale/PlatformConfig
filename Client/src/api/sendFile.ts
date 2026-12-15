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
import { catchErrorCodes, getFormData, getHeaders, getQueryString } from './guideline/core/request'

/** Bytes of the request body sent so far, of all of them. */
export type UploadProgress = (sent: number, total: number) => void

/** A file upload to a generated service, as the generated client sends it. */
export interface FileRequest {
	method: 'POST' | 'PUT'
	/** The path, with {id} for `id`. */
	url: string
	id?: string
	query?: Record<string, string | undefined>
	file: Blob
	onUploadProgress?: UploadProgress
	signal?: AbortSignal
}

const parse = (xhr: XMLHttpRequest): unknown => {
	const type = xhr.getResponseHeader('Content-Type')?.toLowerCase() ?? ''
	if (xhr.status === 204 || !xhr.responseText) return undefined
	if (type.startsWith('application/json') || type.startsWith('application/problem+json')) {
		try {
			return JSON.parse(xhr.responseText)
		} catch {
			return xhr.responseText
		}
	}
	return xhr.responseText
}

/**
 * Sends a file the way the generated clients do - same base, token, headers and errors - but with
 * XMLHttpRequest, as fetch cannot tell how far an upload got. The cores of both generated clients
 * are the same code, so the one of the guideline client serves both.
 */
export const sendFile = <T>(config: OpenAPIConfig, request: FileRequest): Promise<T> => {
	const options: ApiRequestOptions = {
		method: request.method,
		url: request.url,
		path: request.id ? { id: request.id } : undefined,
		query: request.query,
		formData: { file: request.file },
		mediaType: 'multipart/form-data',
	}
	return new Promise<T>((resolve, reject) => {
		const xhr = new XMLHttpRequest()
		const abort = () => xhr.abort()
		request.signal?.addEventListener('abort', abort)
		const done = () => request.signal?.removeEventListener('abort', abort)

		xhr.upload.onprogress = event => {
			if (event.lengthComputable) request.onUploadProgress?.(event.loaded, event.total)
		}
		xhr.onload = () => {
			done()
			const result = {
				url: options.url,
				ok: xhr.status >= 200 && xhr.status < 300,
				status: xhr.status,
				statusText: xhr.statusText,
				body: parse(xhr),
			}
			try {
				catchErrorCodes(options, result)
				resolve(result.body as T)
			} catch (error) {
				reject(error)
			}
		}
		xhr.onerror = () => {
			done()
			reject(new Error('The service could not be reached.'))
		}
		const stopped = () => {
			done()
			reject(new DOMException('The upload was stopped.', 'AbortError'))
		}
		xhr.onabort = stopped

		getHeaders(config, options)
			.then(headers => {
				if (request.signal?.aborted) return stopped()
				const path = request.url.replace('{id}', encodeURIComponent(request.id ?? ''))
				xhr.open(request.method, `${config.BASE}${path}${getQueryString(request.query ?? {})}`)
				headers.forEach((value, name) => xhr.setRequestHeader(name, value))
				xhr.withCredentials = config.WITH_CREDENTIALS
				xhr.send(getFormData(options) ?? null)
			})
			.catch(error => {
				done()
				reject(error)
			})
	})
}
