// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

/** Where a hand-written API client sends its requests, and with which token. */
export type ApiTarget = { BASE: string; TOKEN?: string }

/** The message of a failed response: problem details, an error field or the plain text. */
const messageOf = (body: string) => {
	try {
		const json = JSON.parse(body) as {
			error?: string
			detail?: string
			title?: string
			errors?: Record<string, string[] | string>
		}
		const listed = json.errors ? Object.values(json.errors).flat().join(' ') : ''
		return json.error || json.detail || listed || json.title || body
	} catch {
		return body
	}
}

/**
 * Sends a request to `<BASE>/api/<path>` with the target's token and a JSON body if one is given; resolves with the
 * parsed answer, or undefined for an empty one.
 */
export const requestJson = async <T,>(target: ApiTarget, method: string, path: string, body?: unknown): Promise<T> => {
	const headers: Record<string, string> = {}
	if (target.TOKEN) headers['Authorization'] = `Bearer ${target.TOKEN}`
	if (body !== undefined) headers['Content-Type'] = 'application/json'
	const response = await fetch(`${target.BASE.replace(/\/$/, '')}/api/${path}`, {
		method,
		headers,
		body: body === undefined ? undefined : JSON.stringify(body),
	})
	const text = await response.text()
	if (!response.ok) throw new Error(messageOf(text) || `${response.status} ${response.statusText}`)
	return (text ? JSON.parse(text) : undefined) as T
}
