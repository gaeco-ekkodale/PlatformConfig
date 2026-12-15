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
import { test } from 'node:test'
import { publicationActivities } from './publicationActivities.ts'
import type { PublicationProgress } from './usePublicationProgress.ts'

const stream = (source: string, values: Partial<PublicationProgress> = {}): PublicationProgress => ({
	source,
	pending: 0,
	applied: 0,
	subjectId: null,
	retrying: false,
	...values,
})

const names = (kind: string, id: string) => (kind === 'guideline' && id === 'g1' ? 'IFC 4.3' : undefined)

test('a service with nothing to do shows nothing', () => {
	assert.deepEqual(
		publicationActivities({ guideline: stream('guidelines', { applied: 40 }), ontology: stream('ontologies') }, names),
		[],
	)
})

test('a guideline is named, with the batch it goes out in', () => {
	const [line] = publicationActivities(
		{ guideline: stream('guidelines', { pending: 60, applied: 40, subjectId: 'g1', batchOpen: true, batchEvents: 40 }) },
		names,
	)
	assert.equal(line.id, 'guidelines')
	assert.equal(line.kind, 'send')
	assert.equal(line.title, 'Publishing guideline IFC 4.3')
	assert.equal(line.doneTitle, 'Guideline IFC 4.3 published')
	assert.deepEqual([line.done, line.total], [40, 100])
	assert.match(line.detail ?? '', /one batch/)
})

test('a server without the batch fields still shows the publication', () => {
	const [line] = publicationActivities({ ontology: stream('ontologies', { pending: 2, applied: 1, subjectId: 'o1' }) }, names)
	assert.equal(line.title, 'Publishing ontologies')
	assert.equal(line.detail, undefined)
})

test('guidelines come before ontologies, and reading back has a line of its own', () => {
	const lines = publicationActivities(
		{
			ontology: stream('ontologies', { rereading: true, pending: 10, applied: 5 }),
			guideline: stream('guidelines', { pending: 1 }),
		},
		names,
	)
	assert.deepEqual(
		lines.map(line => [line.id, line.kind]),
		[
			['guidelines', 'send'],
			['ontologies.readBack', 'consume'],
		],
	)
})

test('retrying is an error, also with nothing counted', () => {
	const [stuck] = publicationActivities({ guideline: stream('guidelines', { pending: 3, applied: 1, retrying: true, subjectId: 'g1' }) }, names)
	assert.equal(stuck.title, 'Publishing guideline IFC 4.3 is stuck')
	assert.equal(stuck.error, true)
	assert.deepEqual([stuck.done, stuck.total], [1, 4])

	const [ontology] = publicationActivities({ ontology: stream('ontologies', { retrying: true }) }, names)
	assert.equal(ontology.error, true)
	assert.equal(ontology.total, undefined)
})
