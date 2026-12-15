// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { APPS_QUERY_KEY } from '../apps/useApps'
import type { ProgressActivity } from '../progress/progressBoard'
import { USECASES_QUERY_KEY } from '../useCases/useUseCases'
import { activitiesOfUseCases, streamOfUseCases } from './publicationOfUseCases'
import { usePublicationProgress, type PublicationProgress } from './usePublicationProgress'

/**
 * Follows the progress hub of the UseCase Service: the lines of the snackbar while it publishes the use cases. Once a
 * publication is done, the use cases and the apps are read again: the PlatformConfig Server takes the change over
 * from the topic.
 */
export const useUseCaseProgress = () => {
	const queryClient = useQueryClient()
	const previous = useRef<PublicationProgress>(undefined)
	const [activities, setActivities] = useState<ProgressActivity[]>([])

	usePublicationProgress(`${import.meta.env.VITE_USECASE_API_URL}/hubs/progress`, streams => {
		const progress = streamOfUseCases(streams)
		if (!progress) return
		const before = previous.current
		previous.current = progress
		setActivities(activitiesOfUseCases(progress))
		// On connecting there is nothing to compare with.
		if (progress.pending === 0 && before && (before.pending > 0 || before.applied !== progress.applied)) {
			queryClient.invalidateQueries({ queryKey: USECASES_QUERY_KEY })
			queryClient.invalidateQueries({ queryKey: APPS_QUERY_KEY })
		}
	})

	return activities
}
