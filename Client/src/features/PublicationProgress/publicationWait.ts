// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { PublicationProgress } from './usePublicationProgress.ts'

/** What a service published lately, for waiting on it without re-rendering. */
export interface ProgressTrack {
	progress?: PublicationProgress
	/** Counts the messages received. */
	seq: number
	/** The `seq` of the last message with something pending. */
	busySeq: number
	/** Called after each message. */
	listeners: Set<() => void>
}

export const newTrack = (): ProgressTrack => ({ seq: 0, busySeq: 0, listeners: new Set() })

/** Takes a message of the hub into the track and tells those waiting on it. */
export const record = (track: ProgressTrack, progress: PublicationProgress) => {
	track.seq++
	if (progress.pending > 0) track.busySeq = track.seq
	track.progress = progress
	track.listeners.forEach(listener => listener())
}

/** How a wait for a published file ended. */
export type WaitOutcome = 'done' | 'stuck'

/** How long a service may stay silent after an upload before it counts as having nothing to send. */
export const QUIET_MS = 3000

/** How long the service may keep retrying before the file counts as stuck. */
export const STUCK_MS = 15000

/**
 * Waits until the service has published what an upload handed it: a publication seen since `fromSeq`
 * is over, or a message names the file as done, or nothing happened for a while (a file without
 * changes, or no hub). Looks at each message of the hub as it arrives and reports it; ends as stuck when
 * the service keeps retrying.
 */
export const waitForPublication = (
	track: ProgressTrack,
	fromSeq: number,
	subjectId: string | undefined,
	onProgress: (progress: PublicationProgress) => void,
	signal: AbortSignal,
): Promise<WaitOutcome> =>
	new Promise(resolve => {
		if (signal.aborted) return resolve('done')
		let quiet = false
		let stuck: ReturnType<typeof setTimeout> | undefined

		const check = () => {
			const progress = track.progress
			const fresh = track.seq > fromSeq
			if (fresh && progress) onProgress(progress)
			if (fresh && progress?.retrying && progress.pending > 0) stuck ??= setTimeout(() => finish('stuck'), STUCK_MS)
			else {
				clearTimeout(stuck)
				stuck = undefined
			}
			if (track.busySeq > fromSeq) {
				if (progress?.pending === 0) finish('done')
				return
			}
			if (fresh && progress?.pending === 0 && progress.subjectId === subjectId) return finish('done')
			if (quiet && (progress?.pending ?? 0) === 0) finish('done')
		}
		const aborted = () => finish('done')
		const silence = setTimeout(() => {
			quiet = true
			check()
		}, QUIET_MS)
		const finish = (outcome: WaitOutcome) => {
			clearTimeout(silence)
			clearTimeout(stuck)
			track.listeners.delete(check)
			signal.removeEventListener('abort', aborted)
			resolve(outcome)
		}

		track.listeners.add(check)
		signal.addEventListener('abort', aborted)
		check()
	})
