// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

// The assignment of apps to use cases at the PlatformConfig Server. Everything the UI knows about its shape is in
// this file: the fields it reads from the apps overview and the request that saves an assignment.

import { requestJson } from '../http.ts'
import { PlatformConfigAPI, type AppClientStatus, type AppsOverview } from './apps.ts'

/** Which use cases a Kafka client may read and write: all of them, or the ones listed. */
export type AppUseCases = { all: boolean; useCaseIds: string[] }

/**
 * The use cases of a client as the apps overview reports them: the ones that apply, whether the admin assigned them
 * (else the client gets none) and whether they are fixed (the event router reads every use case).
 */
export type AppUseCasesStatus = AppUseCases & { assigned?: boolean | null; fixed?: boolean | null }

/** A use case as the apps overview may list it. */
export type AvailableUseCase = { id: string; name: string; description?: string | null }

/** The assignment of a client, or undefined when the server sends none (not supported, or no Kafka client). */
export const assignmentOf = (client: AppClientStatus): AppUseCases | undefined => {
	if (!client.kafka) return undefined
	const value = client.useCases
	if (!value || typeof value.all !== 'boolean') return undefined
	return { all: value.all, useCaseIds: Array.isArray(value.useCaseIds) ? value.useCaseIds : [] }
}

/**
 * Whether the admin assigned the client's use cases and whether they can be assigned at all; undefined like
 * {@link assignmentOf}. Without the field from the server, use cases that apply count as assigned.
 */
export const assignmentStateOf = (client: AppClientStatus): { assigned: boolean; fixed: boolean } | undefined => {
	const assignment = assignmentOf(client)
	if (!assignment) return undefined
	const value = client.useCases
	return {
		assigned:
			typeof value?.assigned === 'boolean' ? value.assigned : assignment.all || assignment.useCaseIds.length > 0,
		fixed: value?.fixed === true,
	}
}

/** Whether the server sends assignments at all: some Kafka client carries the field. */
export const assignmentsSupported = (overview: AppsOverview | undefined) =>
	!!overview?.packages.some(item => item.clients.some(client => client.kafka && client.useCases != null))

/** The use cases the apps overview lists, if it lists any. */
export const availableUseCasesOf = (overview: AppsOverview | undefined): AvailableUseCase[] | undefined =>
	Array.isArray(overview?.useCases) ? overview.useCases : undefined

/** Saves which use cases a Kafka client may read and write. */
export const saveAssignment = (clientId: string, assignment: AppUseCases) =>
	requestJson<unknown>(PlatformConfigAPI, 'PUT', `apps/clients/${encodeURIComponent(clientId)}/usecases`, {
		all: assignment.all,
		useCaseIds: assignment.all ? [] : assignment.useCaseIds,
	})
