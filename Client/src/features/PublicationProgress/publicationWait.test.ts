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
import { mock, test } from 'node:test'
import { newTrack, QUIET_MS, record, STUCK_MS, waitForPublication, type WaitOutcome } from './publicationWait.ts'
import type { PublicationProgress } from './usePublicationProgress.ts'

const message = (values: Partial<PublicationProgress> = {}): PublicationProgress => ({
	source: 'guidelines',
	pending: 0,
	applied: 0,
	subjectId: null,
	retrying: false,
	...values,
})

/** Starts a wait and tells whether it has ended, without waiting for it. */
const start = (track = newTrack(), subjectId?: string) => {
	let outcome: WaitOutcome | undefined
	const seen: PublicationProgress[] = []
	const controller = new AbortController()
	const wait = waitForPublication(track, track.seq, subjectId, progress => seen.push(progress), controller.signal)
	wait.then(result => (outcome = result))
	const settled = async () => {
		await Promise.resolve()
		return outcome
	}
	return { track, seen, controller, settled }
}

test('ends once the publication seen after the upload is through', async () => {
	const { track, seen, settled } = start()
	record(track, message({ pending: 3, applied: 1 }))
	assert.equal(await settled(), undefined)
	record(track, message({ applied: 4 }))
	assert.equal(await settled(), 'done')
	assert.deepEqual(
		seen.map(progress => progress.pending),
		[3, 0],
	)
	assert.equal(track.listeners.size, 0)
})

test('ends when a message names the file as published', async () => {
	const { track, settled } = start(newTrack(), 'g1')
	record(track, message({ subjectId: 'g2' }))
	assert.equal(await settled(), undefined)
	record(track, message({ subjectId: 'g1' }))
	assert.equal(await settled(), 'done')
})

test('ends after a quiet while without anything to publish', async () => {
	mock.timers.enable({ apis: ['setTimeout'] })
	try {
		const { settled } = start()
		mock.timers.tick(QUIET_MS - 1)
		assert.equal(await settled(), undefined)
		mock.timers.tick(1)
		assert.equal(await settled(), 'done')
	} finally {
		mock.timers.reset()
	}
})

test('ends as stuck when the service keeps retrying, not when it recovers in time', async () => {
	mock.timers.enable({ apis: ['setTimeout'] })
	try {
		const recovering = start()
		record(recovering.track, message({ pending: 2, retrying: true }))
		mock.timers.tick(STUCK_MS - 1)
		record(recovering.track, message({ pending: 2 }))
		mock.timers.tick(STUCK_MS)
		assert.equal(await recovering.settled(), undefined)
		recovering.controller.abort()
		assert.equal(await recovering.settled(), 'done')

		const failing = start()
		record(failing.track, message({ pending: 2, retrying: true }))
		mock.timers.tick(STUCK_MS)
		assert.equal(await failing.settled(), 'stuck')
	} finally {
		mock.timers.reset()
	}
})
