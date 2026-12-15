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
import { activitiesOfUseCases, streamOfUseCases } from './publicationOfUseCases.ts'
import type { PublicationProgress } from './usePublicationProgress.ts'

const stream = (values: Partial<PublicationProgress> = {}): PublicationProgress => ({
	source: 'useCases',
	pending: 0,
	applied: 0,
	subjectId: null,
	retrying: false,
	...values,
})

test('the use cases are found among the streams of the hub', () => {
	assert.equal(streamOfUseCases([stream({ source: 'other' }), stream({ applied: 3 })])?.applied, 3)
	assert.equal(streamOfUseCases([stream({ source: 'other' })]), undefined)
})

test('nothing to do, or no stream, shows nothing', () => {
	assert.deepEqual(activitiesOfUseCases(stream({ applied: 12 })), [])
	assert.deepEqual(activitiesOfUseCases(undefined), [])
})

test('publishing counts the changes sent of all', () => {
	const [line] = activitiesOfUseCases(stream({ pending: 2, applied: 1 }))
	assert.equal(line.kind, 'send')
	assert.equal(line.title, 'Publishing use cases')
	assert.deepEqual([line.done, line.total], [1, 3])
	assert.equal(line.error, undefined)
})

test('reading the topic back has a line of its own', () => {
	const [line] = activitiesOfUseCases(stream({ rereading: true, pending: 10, applied: 5 }))
	assert.equal(line.id, 'useCases.readBack')
	assert.equal(line.kind, 'consume')
	assert.equal(line.error, false)
})

test('a stuck publication is an error, also with nothing pending', () => {
	const [line] = activitiesOfUseCases(stream({ retrying: true }))
	assert.equal(line.error, true)
	assert.match(line.title, /stuck/)
	assert.equal(line.total, undefined)
})
