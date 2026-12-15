// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { AvailableUseCase } from '@api/platformconfig/useCases'
import type { UseCaseDto } from '@api/usecase'
import { hasUseCase, type AppRow } from '../apps/appRows.ts'

/** A use case as the views list it; who created and last changed it when, as far as the UseCase Service says. */
export type UseCaseItem = {
	id: string
	name: string
	description: string
	createdAt?: string | null
	createdBy?: string | null
	updatedAt?: string | null
	updatedBy?: string | null
}

/** What the UseCase Service allows. */
export const NAME_MAX = 150
export const DESCRIPTION_MAX = 500

/**
 * The use cases by name: those of the UseCase Service, completed by those the apps overview lists, so a name is
 * known while one of the two cannot be read.
 */
export const catalogOf = (fromService?: UseCaseDto[], fromApps?: AvailableUseCase[]): UseCaseItem[] => {
	const byId = new Map<string, UseCaseItem>()
	for (const item of fromApps ?? [])
		byId.set(item.id, { id: item.id, name: item.name, description: item.description ?? '' })
	for (const item of fromService ?? []) byId.set(item.id, { ...item, description: item.description ?? '' })
	return [...byId.values()].sort((a, b) => a.name.localeCompare(b.name))
}

export const namesOf = (items: UseCaseItem[]) => new Map(items.map(item => [item.id, item.name]))

/** The apps that may read and write the use case, those with all use cases included. */
export const appsWithUseCase = (rows: AppRow[], useCaseId: string) =>
	rows.filter(row => hasUseCase(row.useCases, useCaseId))

/** The use cases whose name or description contains the search. */
export const filterUseCases = (items: UseCaseItem[], search: string) => {
	const text = search.trim().toLowerCase()
	if (!text) return items
	return items.filter(item => `${item.name} ${item.description}`.toLowerCase().includes(text))
}

/** The other use case that has this name already, ignoring case and surrounding spaces. */
export const useCaseNamed = (items: UseCaseItem[], name: string, exceptId?: string) => {
	const wanted = name.trim().toLocaleLowerCase()
	return wanted ? items.find(item => item.id !== exceptId && item.name.trim().toLocaleLowerCase() === wanted) : undefined
}

/** A day as the list shows it, e.g. "3 Nov 2026". */
export const formatDay = (iso: string) =>
	new Date(iso).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' })
