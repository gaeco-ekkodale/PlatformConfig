// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { assignmentOf, type AppUseCases } from '../../api/platformconfig/useCases.ts'
import type { AppRow } from '../apps/appRows.ts'

/** How a Kafka client has a use case: through all use cases, assigned by id, or not at all. */
export type ClientHas = 'all' | 'assigned' | 'none'

/** A Kafka client of an app with the assignment the server reports for it. */
export type ClientUseCase = { clientId: string; assignment: AppUseCases; has: ClientHas }

/** An app with those of its Kafka clients that have an assignment. */
export type AppUseCase = { row: AppRow; clients: ClientUseCase[] }

/** A Kafka client the use case can be added to, with its app. */
export type AddableClient = { row: AppRow; client: ClientUseCase; label: string }

/**
 * The apps over the use case: those that have it (assigned, or through all) and the Kafka clients it can be added to.
 * Apps whose clients report no assignment are in neither.
 */
export const appsOfUseCase = (rows: AppRow[], useCaseId: string) => {
	const apps: AppUseCase[] = rows.flatMap(row => {
		const clients = row.item.clients.flatMap(client => {
			const assignment = assignmentOf(client)
			if (!assignment) return []
			const has: ClientHas = assignment.all ? 'all' : assignment.useCaseIds.includes(useCaseId) ? 'assigned' : 'none'
			return [{ clientId: client.clientId, assignment, has }]
		})
		return clients.length > 0 ? [{ row, clients }] : []
	})
	return {
		having: apps.filter(app => app.clients.some(client => client.has !== 'none')),
		addable: apps.flatMap(app =>
			app.clients
				.filter(client => client.has === 'none')
				.map(client => ({
					row: app.row,
					client,
					label: app.clients.length > 1 ? `${app.row.name} · ${client.clientId}` : app.row.name,
				})),
		),
	}
}

/** The assignment with the use case added. */
export const withUseCase = (assignment: AppUseCases, useCaseId: string): AppUseCases => ({
	all: false,
	useCaseIds: assignment.useCaseIds.includes(useCaseId) ? assignment.useCaseIds : [...assignment.useCaseIds, useCaseId],
})

/** The assignment with the use case taken away; the other ids stay, also those no use case carries any more. */
export const withoutUseCase = (assignment: AppUseCases, useCaseId: string): AppUseCases => ({
	all: false,
	useCaseIds: assignment.useCaseIds.filter(id => id !== useCaseId),
})
