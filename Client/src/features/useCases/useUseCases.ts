// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useMemo } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import type { AppsOverview } from '@api/platformconfig/apps'
import { availableUseCasesOf } from '@api/platformconfig/useCases'
import { UsecasesService, type CreateUseCaseRequest, type UseCaseDto } from '@api/usecase'
import { APPS_QUERY_KEY } from '../apps/useApps'
import { catalogOf, namesOf } from './catalog'

export const USECASES_QUERY_KEY = ['usecases'] as const

/** The use cases of the UseCase Service, completed by those the apps overview lists. */
export const useUseCaseCatalog = (overview?: AppsOverview) => {
	const query = useQuery({ queryKey: USECASES_QUERY_KEY, queryFn: () => UsecasesService.getAllUseCasesEndpoint() })
	const items = useMemo(
		() => catalogOf(query.data, availableUseCasesOf(overview)),
		[query.data, overview],
	)
	const names = useMemo(() => namesOf(items), [items])
	return { query, items, names }
}

type UseCaseChange =
	| { action: 'create'; input: CreateUseCaseRequest }
	| { action: 'update'; id: string; input: CreateUseCaseRequest }
	| { action: 'delete'; id: string }

/** The list of use cases with the change made, until the service is read again. */
const changedList = (list: UseCaseDto[], change: UseCaseChange, result: unknown): UseCaseDto[] => {
	if (change.action === 'create') return result ? [...list, result as UseCaseDto] : list
	if (change.action === 'delete') return list.filter(useCase => useCase.id !== change.id)
	return list.map(useCase =>
		useCase.id === change.id
			? { ...useCase, name: change.input.name ?? useCase.name, description: change.input.description ?? '' }
			: useCase,
	)
}

/**
 * Creates, changes or deletes a use case at the UseCase Service. The list shows the change at once; the use cases and
 * the apps are read again in the background, since the PlatformConfig Server learns of the change over Kafka and may
 * lag behind.
 */
export const useChangeUseCase = () => {
	const queryClient = useQueryClient()
	return useMutation<unknown, Error, UseCaseChange>({
		mutationFn: change =>
			change.action === 'create'
				? UsecasesService.createUseCaseEndpoint(change.input)
				: change.action === 'update'
					? UsecasesService.updateUseCaseEndpoint(change.id, change.input)
					: UsecasesService.deleteUseCaseEndpoint(change.id),
		onSuccess: (result, change) =>
			queryClient.setQueryData<UseCaseDto[]>(USECASES_QUERY_KEY, list => list && changedList(list, change, result)),
		onSettled: () => {
			void queryClient.invalidateQueries({ queryKey: USECASES_QUERY_KEY })
			void queryClient.invalidateQueries({ queryKey: APPS_QUERY_KEY })
		},
	})
}
