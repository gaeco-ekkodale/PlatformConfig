// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { formatCount, type ProgressActivity } from '../progress/progressBoard.ts'
import type { PublicationProgress } from './usePublicationProgress.ts'

/** The stream of the use case topic on the progress hub of the UseCase Service. */
export const USE_CASES_SOURCE = 'useCases'

const count = (value: number) => formatCount(value, 'en-US')

/** The stream of the use cases among those the hub sends. */
export const streamOfUseCases = (streams: PublicationProgress[]) =>
	streams.find(stream => stream.source === USE_CASES_SOURCE)

/** True while the stream has something to do or cannot go on. */
export const isBusy = (progress: PublicationProgress) =>
	progress.pending > 0 || Boolean(progress.rereading) || progress.retrying

/**
 * The lines of the snackbar from the progress hub of the UseCase Service: reading its topic back, which has a line of
 * its own, and sending the changes of the use cases. A failure turns the line it happens in into an error.
 */
export const activitiesOfUseCases = (progress: PublicationProgress | undefined): ProgressActivity[] => {
	if (!progress || !isBusy(progress)) return []
	const total = progress.applied + progress.pending
	const counted = progress.pending > 0 ? { done: progress.applied, total } : {}

	if (progress.rereading) {
		const title = 'Reading the published use cases back'
		return [
			{
				id: `${USE_CASES_SOURCE}.readBack`,
				kind: 'consume',
				title: progress.retrying ? `${title} is stuck` : title,
				detail: progress.retrying
					? 'The service keeps trying'
					: 'The topic differs from the record, e.g. after a restore; nothing is sent twice',
				error: progress.retrying,
				doneTitle: 'Published use cases read back',
				...counted,
			},
		]
	}

	if (progress.retrying)
		return [
			{
				id: USE_CASES_SOURCE,
				kind: 'send',
				title: 'Publishing use cases is stuck',
				detail:
					progress.pending > 0
						? `${count(progress.pending)} of ${count(total)} changes not sent yet; the service keeps trying`
						: 'The other modules get no changes until it works again; the service keeps trying',
				error: true,
				...counted,
			},
		]

	return [{ id: USE_CASES_SOURCE, kind: 'send', title: 'Publishing use cases', doneTitle: 'Use cases published', ...counted }]
}
