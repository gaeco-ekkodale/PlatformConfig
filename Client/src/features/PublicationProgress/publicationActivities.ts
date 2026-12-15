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

type Kind = 'guideline' | 'ontology'

const WORDS: Record<Kind, { many: string; Many: string }> = {
	guideline: { many: 'guidelines', Many: 'Guidelines' },
	ontology: { many: 'ontologies', Many: 'Ontologies' },
}

const count = (value: number) => formatCount(value, 'en-US')

/** True while a service has something to do or cannot go on. */
export const isBusy = (progress: PublicationProgress) =>
	progress.pending > 0 || Boolean(progress.rereading) || Boolean(progress.batchOpen) || progress.retrying

/**
 * The line of one service: reading its topic back, which has a line of its own, publishing, or
 * publishing that is stuck. Only a guideline is named: the GuidelineService publishes one at a
 * time, the OntologyService all changed ontologies together.
 */
const activityOf = (kind: Kind, progress: PublicationProgress, name: string | undefined): ProgressActivity => {
	const words = WORDS[kind]
	const total = progress.applied + progress.pending
	const counted = progress.pending > 0 ? { done: progress.applied, total } : {}

	if (progress.rereading) {
		const title = `Reading the published ${words.many} back`
		return {
			id: `${progress.source}.readBack`,
			kind: 'consume',
			title: progress.retrying ? `${title} is stuck` : title,
			detail: progress.retrying
				? 'The service keeps trying'
				: 'The topic differs from the record, e.g. after a restore; nothing is sent twice',
			error: progress.retrying,
			doneTitle: `Published ${words.many} read back`,
			...counted,
		}
	}

	const guideline = kind === 'guideline' ? name : undefined
	const title = guideline ? `Publishing guideline ${guideline}` : `Publishing ${words.many}`
	if (progress.retrying)
		return {
			id: progress.source,
			kind: 'send',
			title: `${title} is stuck`,
			detail:
				progress.pending > 0
					? `${count(progress.pending)} of ${count(total)} changes not sent yet; the service keeps trying`
					: 'The service keeps trying',
			error: true,
			...counted,
		}

	return {
		id: progress.source,
		kind: 'send',
		title,
		detail: progress.batchOpen ? 'As one batch: the other modules take it over once it is committed' : undefined,
		doneTitle: guideline ? `Guideline ${guideline} published` : `${words.Many} published`,
		...counted,
	}
}

/**
 * The lines of the snackbar from the progress hubs of the GuidelineService and the
 * OntologyService, in the order they publish: guidelines first.
 */
export const publicationActivities = (
	current: Partial<Record<Kind, PublicationProgress>>,
	name: (kind: Kind, id: string) => string | undefined,
): ProgressActivity[] => {
	const activities: ProgressActivity[] = []
	for (const kind of ['guideline', 'ontology'] as const) {
		const progress = current[kind]
		if (!progress || !isBusy(progress)) continue
		activities.push(activityOf(kind, progress, progress.subjectId ? name(kind, progress.subjectId) : undefined))
	}
	return activities
}
