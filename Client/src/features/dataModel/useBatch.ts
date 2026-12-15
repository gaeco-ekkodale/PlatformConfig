// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useEffect, useMemo, useRef, useState, type RefObject } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { OpenAPI as GuidelineAPI, type GuidelineCheckDto, type GuidelineDto } from '@api/guideline'
import { OpenAPI as OntologyAPI, type OntologyCheckDto, type OntologyDto } from '@api/ontology'
import { sendFile, type UploadProgress } from '@api/sendFile'
import { GUIDELINES_QUERY_KEY } from '../../hooks/useGetGuidelines'
import { ONTOLOGIES_QUERY_KEY } from '../../hooks/useGetOntologies'
import { waitForPublication } from '../PublicationProgress/publicationWait'
import type { ProgressTracks } from '../PublicationProgress/useServiceProgress'
import {
	describe,
	isPublishable,
	ordered,
	type BatchContext,
	type BatchFile,
	type BatchLine,
	type CheckState,
	type FileCheck,
	type PublishState,
} from './batch'
import { errorText } from '@api/errorText'
import { KIND_LABEL, kindOf, type ModelEntry } from './modelFiles'

/** Open: files are checked and wait. Publishing, then done: the card sums up until closed. */
export type BatchPhase = 'open' | 'publishing' | 'done'

/** A file that was dropped but is no model file, and why. */
export interface IgnoredFile {
	name: string
	why: string
}

/** One file to publish, as the batch hands it over. */
interface Step {
	key: string
	line: BatchLine
}

const isAbort = (error: unknown) => error instanceof DOMException && error.name === 'AbortError'

/** Calls back at most every half per cent, so that a large file does not render on every chunk. */
const throttled = (report: UploadProgress): UploadProgress => {
	let last = -1
	return (sent, total) => {
		const step = Math.floor((sent / total) * 200)
		if (step === last) return
		last = step
		report(sent, total)
	}
}

const check = (batchFile: BatchFile, onProgress: UploadProgress, signal: AbortSignal): Promise<FileCheck> =>
	batchFile.kind === 'guideline'
		? sendFile<GuidelineCheckDto>(GuidelineAPI, {
				method: 'POST',
				url: '/guideline/check',
				file: batchFile.file,
				onUploadProgress: onProgress,
				signal,
			}).then(result => ({ kind: 'guideline', result }))
		: sendFile<OntologyCheckDto>(OntologyAPI, {
				method: 'POST',
				url: '/Ontology/check',
				file: batchFile.file,
				onUploadProgress: onProgress,
				signal,
			}).then(result => ({ kind: 'ontology', result }))

/**
 * Uploads a file for good: a guideline to the one upload, which replaces the guideline of the
 * identifier inside the file; an ontology as a new one or in place of the one it replaces.
 */
const upload = (line: BatchLine, onProgress: UploadProgress, signal: AbortSignal) =>
	line.file.kind === 'guideline'
		? sendFile<GuidelineDto>(GuidelineAPI, { method: 'POST', url: '/guideline', file: line.file.file, onUploadProgress: onProgress, signal })
		: line.replaces
			? sendFile<OntologyDto>(OntologyAPI, {
					method: 'PUT',
					url: '/Ontology/{id}',
					id: line.replaces.id,
					file: line.file.file,
					onUploadProgress: onProgress,
					signal,
				})
			: sendFile<OntologyDto>(OntologyAPI, { method: 'POST', url: '/Ontology', file: line.file.file, onUploadProgress: onProgress, signal })

let batchKeys = 0

/**
 * The dropped files as one batch: each is checked at once, the lines say what it would do, and
 * Publish sends them in their order - guidelines first, each waited for until its service has
 * published it, so that the ontologies find their classes. A file that fails does not stop the
 * others; those before stay published.
 */
export const useBatch = (
	context: BatchContext,
	tracks: RefObject<ProgressTracks>,
	onIgnoredAlone: (ignored: IgnoredFile[]) => void,
) => {
	const queryClient = useQueryClient()
	const [files, setFiles] = useState<BatchFile[]>([])
	const [checks, setChecks] = useState<Record<string, CheckState>>({})
	const [ignored, setIgnored] = useState<IgnoredFile[]>([])
	const [confirmed, setConfirmed] = useState(false)
	const [dropped, setDropped] = useState(false)
	const [phase, setPhase] = useState<BatchPhase>('open')
	const [order, setOrder] = useState<Step[]>([])
	/** The lines as they were when Publish was pressed, for the summary. */
	const [atPublish, setAtPublish] = useState<BatchLine[]>([])
	const [publishing, setPublishing] = useState<Record<string, PublishState>>({})
	const [finishedAt, setFinishedAt] = useState<Date>()
	const controllers = useRef(new Map<string, AbortController>())
	const lifetime = useRef(new AbortController())

	const lines = useMemo(() => describe(files, checks, context), [files, checks, context])
	const linesRef = useRef(lines)
	useEffect(() => {
		linesRef.current = lines
	})

	useEffect(() => {
		const alive = new AbortController()
		lifetime.current = alive
		const running = controllers.current
		return () => {
			alive.abort()
			running.forEach(controller => controller.abort())
			running.clear()
		}
	}, [])

	// Closing or reloading the tab would lose what is dropped and not published yet.
	const unsaved = files.length > 0 && phase !== 'done'
	useEffect(() => {
		if (!unsaved) return
		const warn = (event: BeforeUnloadEvent) => event.preventDefault()
		window.addEventListener('beforeunload', warn)
		return () => window.removeEventListener('beforeunload', warn)
	}, [unsaved])

	const setCheck = (key: string, state: CheckState) => setChecks(current => ({ ...current, [key]: state }))

	const startCheck = (batchFile: BatchFile) => {
		const controller = new AbortController()
		controllers.current.get(batchFile.key)?.abort()
		controllers.current.set(batchFile.key, controller)
		setCheck(batchFile.key, { status: 'sending', sent: 0, total: batchFile.file.size })
		const progress = throttled((sent, total) =>
			setCheck(batchFile.key, sent < total ? { status: 'sending', sent, total } : { status: 'checking' }),
		)
		check(batchFile, progress, controller.signal)
			.then(result => setCheck(batchFile.key, { status: 'done', check: result }))
			.catch(error => {
				if (!isAbort(error)) setCheck(batchFile.key, { status: 'failed', error: errorText(error) })
			})
			.finally(() => {
				if (controllers.current.get(batchFile.key) === controller) controllers.current.delete(batchFile.key)
			})
	}

	const forget = (key: string) => {
		controllers.current.get(key)?.abort()
		controllers.current.delete(key)
		setChecks(current => {
			const rest = { ...current }
			delete rest[key]
			return rest
		})
	}

	const reset = () => {
		controllers.current.forEach(controller => controller.abort())
		controllers.current.clear()
		setFiles([])
		setChecks({})
		setIgnored([])
		setConfirmed(false)
		setDropped(false)
		setPhase('open')
		setOrder([])
		setAtPublish([])
		setPublishing({})
		setFinishedAt(undefined)
	}

	/**
	 * Takes files into the batch and checks them. A file named like one already listed takes its
	 * line; one that is no model file is named under the batch. Returns the keys of the new lines.
	 */
	const add = (incoming: File[], how: { dropped?: boolean; replacing?: ModelEntry } = {}) => {
		if (phase === 'publishing') return []
		const current = phase === 'done' ? [] : files
		if (phase === 'done') reset()
		const skipped: IgnoredFile[] = []
		const next = [...current]
		const added: BatchFile[] = []
		for (const file of incoming) {
			const kind = kindOf(file)
			if (!kind) {
				skipped.push({ name: file.name, why: 'not a guideline (.guideline) or an ontology (.ttl, .rdf)' })
				continue
			}
			if (how.replacing && how.replacing.kind !== kind) {
				skipped.push({ name: file.name, why: `not a ${KIND_LABEL[how.replacing.kind].toLowerCase()} file` })
				continue
			}
			const batchFile: BatchFile = { key: `file-${++batchKeys}`, file, kind, replacing: how.replacing?.id }
			const same = next.findIndex(other => other.file.name === file.name)
			if (same >= 0) {
				forget(next[same].key)
				next[same] = batchFile
			} else next.push(batchFile)
			added.push(batchFile)
		}
		if (next.length === 0) {
			if (skipped.length > 0) onIgnoredAlone(skipped)
			return []
		}
		setFiles(next)
		setIgnored(skipped)
		if (how.dropped) setDropped(true)
		added.forEach(startCheck)
		return ordered(added).map(batchFile => batchFile.key)
	}

	const remove = (key: string) => {
		forget(key)
		const next = files.filter(file => file.key !== key)
		if (next.length === 0) reset()
		else setFiles(next)
	}

	/** Checks a file once more, after the service could not. */
	const retry = (key: string) => {
		const batchFile = files.find(file => file.key === key)
		if (batchFile) startCheck(batchFile)
	}

	/** For an ontology: the one it replaces, or null for a new one. */
	const choose = (key: string, replaces: string | null) =>
		setFiles(current => current.map(file => (file.key === key ? { ...file, chosen: replaces } : file)))

	const setStep = (key: string, state: PublishState) => setPublishing(current => ({ ...current, [key]: state }))

	const publishStep = async ({ key, line }: Step) => {
		const signal = lifetime.current.signal
		const track = tracks.current[line.file.kind]
		const fromSeq = track.seq
		setStep(key, { status: 'sending', sent: 0, total: line.file.file.size })
		try {
			const stored = await upload(
				line,
				throttled((sent, total) => setStep(key, { status: 'sending', sent, total })),
				signal,
			)
			setStep(key, { status: 'publishing', applied: 0, total: 0 })
			queryClient.invalidateQueries({
				queryKey: line.file.kind === 'guideline' ? GUIDELINES_QUERY_KEY : ONTOLOGIES_QUERY_KEY,
			})
			const outcome = await waitForPublication(
				track,
				fromSeq,
				stored?.id,
				progress =>
					progress.pending > 0 &&
					setStep(key, {
						status: 'publishing',
						applied: progress.applied,
						total: progress.applied + progress.pending,
						retrying: progress.retrying,
					}),
				signal,
			)
			setStep(
				key,
				outcome === 'done'
					? { status: 'published' }
					: { status: 'failed', error: 'Stored, but publishing is stuck; the service keeps trying on its own.' },
			)
		} catch (error) {
			if (!isAbort(error)) setStep(key, { status: 'failed', error: errorText(error) })
		}
	}

	const run = async (steps: Step[]) => {
		setPhase('publishing')
		for (const step of steps) {
			if (lifetime.current.signal.aborted) return
			await publishStep(step)
		}
		setFinishedAt(new Date())
		setPhase('done')
		queryClient.invalidateQueries({ queryKey: GUIDELINES_QUERY_KEY })
		queryClient.invalidateQueries({ queryKey: ONTOLOGIES_QUERY_KEY })
	}

	/** Publishes every file that is ready, in the order of the lines. */
	const publish = () => {
		const steps = linesRef.current.filter(isPublishable).map(line => ({ key: line.file.key, line }))
		setAtPublish(linesRef.current)
		setOrder(steps)
		setPublishing(Object.fromEntries(steps.map(step => [step.key, { status: 'waiting' } as PublishState])))
		void run(steps)
	}

	/** Publishes a file once more that failed. */
	const retryPublish = (key: string) => {
		const step = order.find(other => other.key === key)
		if (!step) return
		setStep(key, { status: 'waiting' })
		void run([step])
	}

	return {
		files,
		lines,
		ignored,
		confirmed,
		setConfirmed,
		dropped,
		phase,
		order,
		atPublish,
		publishing,
		finishedAt,
		add,
		remove,
		retry,
		choose,
		publish,
		retryPublish,
		close: reset,
	}
}

export type Batch = ReturnType<typeof useBatch>
