// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { HttpTransportType, HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { useEffect, useRef } from 'react'

/** Server method carrying the progress of every event stream. */
const PROGRESS_CHANGED_EVENT = 'ProgressChanged'

/** How far a service is with publishing one stream of events. */
export type PublicationProgress = {
	/** The stream, e.g. `guidelines`. */
	source: string
	/** Events not sent yet; 0 when everything is published. */
	pending: number
	/** Events sent since everything was last published. */
	applied: number
	/** The guideline or ontology being published or published last. */
	subjectId: string | null
	/** True while publishing keeps failing and is retried. */
	retrying: boolean
	/** True while the service reads its topic back; `pending` and `applied` then count its messages. */
	rereading?: boolean
	/** True while a publication goes out as one batch (Kafka transaction): the other modules see none of it before it is committed. */
	batchOpen?: boolean
	/** The events of the open batch acknowledged so far. */
	batchEvents?: number
}

/**
 * Follows the progress hub of a service: `onProgress` receives the state of every stream on
 * connecting and whenever it changed.
 *
 * The connection carries no token: the messages hold counts and IDs only, names come from the
 * authenticated API. Without the hub everything still works, the user only sees no progress.
 *
 * @param hubUrl - The full URL of the hub.
 * @param onProgress - Called with the state of every stream.
 */
export const usePublicationProgress = (
	hubUrl: string,
	onProgress: (progress: PublicationProgress[]) => void,
) => {
	const onProgressRef = useRef(onProgress)

	useEffect(() => {
		onProgressRef.current = onProgress
	})

	useEffect(() => {
		let abandoned = false

		// Web sockets only and without credentials, like the graph hub of the InstanceService: the
		// services answer any origin with a wildcard, which a browser rejects with credentials.
		const connection = new HubConnectionBuilder()
			.withUrl(hubUrl, { withCredentials: false, transport: HttpTransportType.WebSockets })
			.configureLogging(LogLevel.Warning)
			.withAutomaticReconnect()
			.build()

		connection.on(PROGRESS_CHANGED_EVENT, (progress: PublicationProgress[]) =>
			onProgressRef.current(progress),
		)

		connection.start().catch(error => {
			// Stopping a connection that is still starting rejects the start.
			if (!abandoned) console.error('Publication progress unavailable:', error)
		})

		return () => {
			abandoned = true
			connection
				.stop()
				.catch(error => console.error('Failed to close the progress connection:', error))
		}
	}, [hubUrl])
}
