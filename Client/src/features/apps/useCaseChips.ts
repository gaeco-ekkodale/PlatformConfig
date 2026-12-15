// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { AppUseCases } from '../../api/platformconfig/useCases.ts'
import type { UseCaseSummary } from './appRows.ts'

/** A chip of the use case input: all use cases, or one. */
export type UseCaseChip = { kind: 'all' } | { kind: 'useCase'; id: string }

export const ALL_CHIP: UseCaseChip = { kind: 'all' }

const isAll = (chip: UseCaseChip) => chip.kind === 'all'

export const chipKey = (chip: UseCaseChip) => (chip.kind === 'all' ? '*' : chip.id)

/** The chip's text; an id no use case carries shows its first characters, so it can be found and removed. */
export const chipLabel = (chip: UseCaseChip, names: ReadonlyMap<string, string>) =>
	chip.kind === 'all' ? 'All use cases' : (names.get(chip.id) ?? `Unknown use case ${chip.id.slice(0, 8)}`)

/** What the input offers: "All use cases" first, then each use case. */
export const chipOptions = (useCaseIds: string[]): UseCaseChip[] => [
	ALL_CHIP,
	...useCaseIds.map(id => ({ kind: 'useCase' as const, id })),
]

/** The chips of an assignment; none while the admin assigned nothing and the default applies. */
export const chipsOf = (assignment: AppUseCases, assigned: boolean): UseCaseChip[] => {
	if (!assigned) return []
	if (assignment.all) return [ALL_CHIP]
	return assignment.useCaseIds.map(id => ({ kind: 'useCase', id }))
}

/**
 * The chips after a change of the input: "All use cases" picked replaces the others, a use case picked while all
 * are set replaces "All use cases".
 */
export const nextChips = (previous: UseCaseChip[], next: UseCaseChip[]): UseCaseChip[] => {
	if (!next.some(isAll)) return next
	if (!previous.some(isAll)) return [ALL_CHIP]
	return next.length > 1 ? next.filter(chip => !isAll(chip)) : next
}

/** The assignment the chips stand for; no chip removes the assignment, so the use cases are not set. */
export const assignmentOfChips = (chips: UseCaseChip[]): AppUseCases =>
	chips.some(isAll)
		? { all: true, useCaseIds: [] }
		: { all: false, useCaseIds: chips.flatMap(chip => (chip.kind === 'useCase' ? [chip.id] : [])) }

/** What applies while the use cases are not set: the client gets none. */
export const NOT_SET_TEXT = 'Not set: the app sees no graph data until you choose use cases or all.'

/** The use cases of an app for the table: at most `max` chips and how many more, or a text where there are none. */
export type UseCaseCell =
	| { kind: 'chips'; chips: { key: string; label: string; all: boolean }[]; more: number }
	| { kind: 'text'; text: string }

export const useCaseCell = (summary: UseCaseSummary, names: ReadonlyMap<string, string>, max = 3): UseCaseCell => {
	switch (summary.kind) {
		case 'all':
			return { kind: 'chips', chips: [{ key: '*', label: 'All', all: true }], more: 0 }
		case 'some':
			return {
				kind: 'chips',
				chips: summary.ids
					.slice(0, max)
					.map(id => ({ key: id, label: chipLabel({ kind: 'useCase', id }, names), all: false })),
				more: Math.max(0, summary.ids.length - max),
			}
		case 'unassigned':
			return { kind: 'text', text: 'Not set' }
		default:
			return { kind: 'text', text: '—' }
	}
}
