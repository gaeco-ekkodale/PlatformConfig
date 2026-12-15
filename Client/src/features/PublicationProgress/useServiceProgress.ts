// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useQueryClient, type QueryKey } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { GUIDELINES_QUERY_KEY } from '../../hooks/useGetGuidelines'
import { ONTOLOGIES_QUERY_KEY } from '../../hooks/useGetOntologies'
import { newTrack, record, type ProgressTrack } from './publicationWait'
import { usePublicationProgress, type PublicationProgress } from './usePublicationProgress'

type Kind = 'guideline' | 'ontology'

export type ProgressTracks = Record<Kind, ProgressTrack>

const STREAMS: Record<Kind, { source: string; hub: string; lists: QueryKey }> = {
	guideline: {
		source: 'guidelines',
		hub: `${import.meta.env.VITE_GUIDELINE_API_URL}/hubs/progress`,
		lists: GUIDELINES_QUERY_KEY,
	},
	ontology: {
		source: 'ontologies',
		hub: `${import.meta.env.VITE_ONTOLOGY_API_URL}/hubs/progress`,
		lists: ONTOLOGIES_QUERY_KEY,
	},
}

/**
 * Follows the progress hubs of the Guideline and the Ontology Service: how far each is with
 * publishing, as state for the page and as tracks for waiting on a file. Once a publication is done, the
 * lists of that service are read again.
 */
export const useServiceProgress = () => {
	const queryClient = useQueryClient()
	const tracks = useRef<ProgressTracks>({ guideline: newTrack(), ontology: newTrack() })
	const [current, setCurrent] = useState<Partial<Record<Kind, PublicationProgress>>>({})

	const follow = (kind: Kind, streams: PublicationProgress[]) => {
		const progress = streams.find(stream => stream.source === STREAMS[kind].source)
		if (!progress) return
		const previous = tracks.current[kind].progress
		record(tracks.current[kind], progress)
		setCurrent(state => ({ ...state, [kind]: progress }))
		// Done: a publication between two messages shows only in what was sent; on connecting there is
		// nothing to compare with.
		if (
			progress.pending === 0 &&
			previous &&
			(previous.pending > 0 ||
				previous.applied !== progress.applied ||
				previous.subjectId !== progress.subjectId)
		)
			queryClient.invalidateQueries({ queryKey: STREAMS[kind].lists })
	}

	usePublicationProgress(STREAMS.guideline.hub, streams => follow('guideline', streams))
	usePublicationProgress(STREAMS.ontology.hub, streams => follow('ontology', streams))
	return { current, tracks }
}
