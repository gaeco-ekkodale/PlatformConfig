// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { getApps, repairApp } from '@api/platformconfig/apps'
import { saveAssignment, type AppUseCases } from '@api/platformconfig/useCases'
import { notify } from '../progress/progressBoard'

export const APPS_QUERY_KEY = ['apps'] as const

/**
 * The apps overview of the PlatformConfig Server; only admins may read it. Reading it asks Keycloak and Kafka, so
 * switching views reuses it for a while; Check again reads it at once.
 */
export const useApps = (isAdmin: boolean) =>
	useQuery({ queryKey: APPS_QUERY_KEY, queryFn: getApps, enabled: isAdmin, staleTime: 30_000 })

/**
 * Saves which use cases a Kafka client may read and write, then reads the apps again. The saves run one after the
 * other, so the last change is the one that stays.
 */
export const useSaveAssignment = () => {
	const queryClient = useQueryClient()
	return useMutation<unknown, Error, { clientId: string; assignment: AppUseCases }>({
		scope: { id: 'usecase-assignment' },
		mutationFn: ({ clientId, assignment }) => saveAssignment(clientId, assignment),
		onSuccess: (_result, { clientId }) =>
			notify({ severity: 'success', title: `The use cases of ${clientId} are saved.` }),
		onError: (error, { clientId }) =>
			notify({ severity: 'error', title: `The use cases of ${clientId} could not be saved: ${error.message}` }),
		onSettled: () => queryClient.invalidateQueries({ queryKey: APPS_QUERY_KEY }),
	})
}

/** Adds what Keycloak, Kafka, the services and the PluginHost lack of a package, then reads the apps again. */
export const useRepairApp = () => {
	const queryClient = useQueryClient()
	return useMutation({
		mutationFn: repairApp,
		onSuccess: (result, packageId) => {
			if (result.errors.length === 0) notify({ severity: 'success', title: `${packageId || 'The apps'} repaired.` })
			else notify({ severity: 'warning', title: `${packageId}: ${result.errors.join(' ')}` })
		},
		onError: (error, packageId) =>
			notify({ severity: 'error', title: `${packageId} could not be repaired: ${error.message}` }),
		onSettled: () => queryClient.invalidateQueries({ queryKey: APPS_QUERY_KEY }),
	})
}
