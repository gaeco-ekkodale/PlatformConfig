// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import assert from 'node:assert/strict'
import { describe as group, test } from 'node:test'
import type { AppClientStatus } from '@api/platformconfig/apps'
import { assignmentStateOf } from '../../api/platformconfig/useCases.ts'
import {
	ALL_CHIP,
	assignmentOfChips,
	chipLabel,
	chipOptions,
	chipsOf,
	nextChips,
	useCaseCell,
	type UseCaseChip,
} from './useCaseChips.ts'

const uc = (id: string): UseCaseChip => ({ kind: 'useCase', id })
const names = new Map([
	['u1', 'Facility'],
	['u2', 'Energy'],
])

group('the use case chips', () => {
	test('"All use cases" comes first among the options', () => {
		assert.deepEqual(chipOptions(['u1', 'u2']), [ALL_CHIP, uc('u1'), uc('u2')])
	})

	test('an assignment as chips; none while the default applies', () => {
		assert.deepEqual(chipsOf({ all: true, useCaseIds: [] }, true), [ALL_CHIP])
		assert.deepEqual(chipsOf({ all: false, useCaseIds: ['u1', 'u2'] }, true), [uc('u1'), uc('u2')])
		assert.deepEqual(chipsOf({ all: true, useCaseIds: [] }, false), [])
	})

	test('"All use cases" replaces the others, a use case picked replaces "All use cases"', () => {
		assert.deepEqual(nextChips([uc('u1')], [uc('u1'), ALL_CHIP]), [ALL_CHIP])
		assert.deepEqual(nextChips([ALL_CHIP], [ALL_CHIP, uc('u2')]), [uc('u2')])
		assert.deepEqual(nextChips([uc('u1')], [uc('u1'), uc('u2')]), [uc('u1'), uc('u2')])
		assert.deepEqual(nextChips([ALL_CHIP], []), [])
	})

	test('the chips as the request; none removes the assignment', () => {
		assert.deepEqual(assignmentOfChips([ALL_CHIP]), { all: true, useCaseIds: [] })
		assert.deepEqual(assignmentOfChips([uc('u1'), uc('u2')]), { all: false, useCaseIds: ['u1', 'u2'] })
		assert.deepEqual(assignmentOfChips([]), { all: false, useCaseIds: [] })
	})

	test('an unknown id shows its first characters', () => {
		assert.equal(chipLabel(uc('u1'), names), 'Facility')
		assert.equal(chipLabel(uc('0f3c9a2e-1111-2222-3333-444455556666'), names), 'Unknown use case 0f3c9a2e')
		assert.equal(chipLabel(ALL_CHIP, names), 'All use cases')
	})
})

group('the assignment state of a client', () => {
	const client = (useCases: AppClientStatus['useCases'], kafka = true): AppClientStatus => ({
		clientId: 'app-a',
		backendServices: [],
		mfe: false,
		kafka,
		inbox: false,
		roles: {},
		audiences: [],
		missingRoles: [],
		missingAcls: [],
		useCases,
	})

	test('as the server reports it, else what applies counts as assigned', () => {
		assert.deepEqual(assignmentStateOf(client({ all: true, useCaseIds: [], assigned: false, fixed: false })), {
			assigned: false,
			fixed: false,
		})
		assert.deepEqual(assignmentStateOf(client({ all: true, useCaseIds: [], assigned: true, fixed: true })), {
			assigned: true,
			fixed: true,
		})
		assert.deepEqual(assignmentStateOf(client({ all: false, useCaseIds: ['u1'] })), { assigned: true, fixed: false })
		assert.deepEqual(assignmentStateOf(client({ all: false, useCaseIds: [] })), { assigned: false, fixed: false })
		assert.equal(assignmentStateOf(client({ all: true, useCaseIds: [] }, false)), undefined)
	})
})

group('the use cases column', () => {
	test('all as one chip, at most three use cases and how many more, unassigned as text', () => {
		assert.deepEqual(useCaseCell({ kind: 'all' }, names), {
			kind: 'chips',
			chips: [{ key: '*', label: 'All', all: true }],
			more: 0,
		})
		const cell = useCaseCell({ kind: 'some', ids: ['u1', 'u2', 'u3', 'u4', 'u5'] }, names)
		assert.equal(cell.kind, 'chips')
		if (cell.kind === 'chips') {
			assert.deepEqual(
				cell.chips.map(chip => chip.label),
				['Facility', 'Energy', 'Unknown use case u3'],
			)
			assert.equal(cell.more, 2)
		}
		assert.deepEqual(useCaseCell({ kind: 'unassigned' }, names), { kind: 'text', text: 'Not set' })
		assert.deepEqual(useCaseCell({ kind: 'noKafka' }, names), { kind: 'text', text: '—' })
	})
})
