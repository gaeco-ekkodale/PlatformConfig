// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

// What the dropped files do, as one batch: plain functions without React or requests, so that
// `npm test` runs them in Node. Imports from elsewhere are types only, or carry their extension.

import type { GuidelineCheckDto, GuidelineIssue } from '@api/guideline'
import type { OntologyCheckDto, OntologyIssue } from '@api/ontology'
import { counted, formatSize, type ModelEntry, type ModelKind } from './modelFiles.ts'

/** What the check of a dropped file found, by the kind of file. */
export type FileCheck =
	| { kind: 'guideline'; result: GuidelineCheckDto }
	| { kind: 'ontology'; result: OntologyCheckDto }

/** Where the check of a dropped file stands. */
export type CheckState =
	| { status: 'sending'; sent: number; total: number }
	| { status: 'checking' }
	| { status: 'failed'; error: string }
	| { status: 'done'; check: FileCheck }

/** A dropped or chosen file of the batch. */
export interface BatchFile {
	key: string
	file: File
	kind: ModelKind
	/** The entry the file was chosen for with Replace. */
	replacing?: string
	/** For an ontology, what Change chose: the id it replaces, or null for a new one. */
	chosen?: string | null
}

/** Before publishing a file is checked, ready (perhaps with a note) or left out. */
export type LineState = 'checking' | 'ready' | 'note' | 'left-out'

/** The ontology or guideline a file replaces, and how that was told. */
export interface Replacement {
	id: string
	name: string
	by: 'identifier' | 'iri' | 'file name' | 'choice'
}

/** A reason a file cannot be published: where, what, and what to do. */
export interface Issue {
	where: string
	what: string
	fix: string
}

/** One line of the batch: a file and what publishing it would do. */
export interface BatchLine {
	file: BatchFile
	/** The position, from 1: guidelines first, then ontologies. */
	n: number
	state: LineState
	/** What happens, in a few words. */
	what: string
	/** The detail below it. */
	sub: string
	tone: 'normal' | 'warning' | 'error'
	/** The share sent for the check, while it is sent. */
	sent?: number
	/** The name it has once published. */
	name: string
	replaces?: Replacement
	check?: FileCheck
	/** A check the service could not do; Try again checks once more. */
	error?: string
	issues: Issue[]
	/** For an ontology, the classes it names that no guideline declares, published or in the batch. */
	unknown: string[]
	/** For an ontology, the classes that come only with lines left out, by line. */
	later: { n: number; classes: string[] }[]
	/** For an ontology, the lines of guidelines whose classes it names. */
	uses: number[]
	/** For a guideline, the ontologies of the batch that name its classes, by line. */
	usedBy: { n: number; file: string; classes: string[] }[]
	/** For a guideline update, what leaves the model. */
	removes: { classCount: number; classes: string[]; properties: number }
}

/** What the batch is held against: the data model as published. */
export interface BatchContext {
	guidelines: ModelEntry[]
	ontologies: ModelEntry[]
	/** The classification identifiers of the published guidelines; undefined while they are read. */
	published?: ReadonlySet<string>
}

/** The readable end of an identifier or IRI: what follows its last # or /. */
export const shortName = (identifier: string) =>
	identifier.split(/[#/]/).filter(Boolean).pop() ?? identifier

/** The file name without its extension, the name the services give an upload. */
export const stem = (fileName: string) => fileName.replace(/\.[^.]+$/, '')

/** "line 3", "lines 1 and 2", "lines 1, 2 and 4". */
export const linesText = (lines: number[]) => {
	if (lines.length === 1) return `line ${lines[0]}`
	return `lines ${lines.slice(0, -1).join(', ')} and ${lines[lines.length - 1]}`
}

/** How much of a file is sent, in the unit of its size: "182 of 311 MB". */
export const sentText = (sent: number, total: number) => {
	const size = formatSize(total)
	const unit = size.split(' ')[1]
	const factor = { B: 1, KB: 1024, MB: 1024 ** 2, GB: 1024 ** 3 }[unit] ?? 1
	const value = sent / factor
	return `${value.toLocaleString(undefined, { maximumFractionDigits: value < 10 ? 1 : 0 })} of ${size}`
}

/** Guidelines first, then ontologies, each in the order they came. */
export const ordered = <T extends { kind: ModelKind }>(files: T[]) => [
	...files.filter(file => file.kind === 'guideline'),
	...files.filter(file => file.kind === 'ontology'),
]

const GUIDELINE_FIX: Record<string, string> = {
	Unreadable: 'Save it again as a guideline (.guideline, JSON) and drop it.',
	Structure: 'Correct it in the file and drop the file again.',
	IdentifierNotGuid: 'Give the guideline an identifier that is a GUID.',
	ClassificationWithoutIdentifier: 'Give the class an identifier.',
	DuplicateClassification: 'Keep one of the two, or give one another identifier.',
	ClassificationTooLarge: 'Make the class smaller, for example with fewer properties.',
	HeaderTooLarge: 'Shorten the texts of the guideline, its domain and complex data.',
	NulCharacter: 'Remove the NUL character (\\u0000) and drop the file again.',
	IdentifierTooLong: 'Shorten the identifier and drop the file again.',
	ConflictingDefinition: 'Give both definitions the same content, or one of them another identifier.',
}

const ONTOLOGY_FIX: Record<string, string> = {
	Empty: 'Drop the file with its content.',
	UnsupportedFormat: 'Save it as Turtle (.ttl) or RDF/XML (.rdf).',
	Unreadable: 'Correct the syntax and drop the file again.',
	NoContent: 'Declare at least one class or predicate.',
	TooLarge: 'Split it into several ontologies.',
	NulCharacter: 'Remove the NUL character (\\u0000) and drop the file again.',
	IriTooLong: 'Shorten the IRI and drop the file again.',
}

/** The reasons of a refused file, each with where it is and what to do. */
export const issuesOf = (check: FileCheck): Issue[] =>
	check.kind === 'guideline'
		? check.result.issues.map((issue: GuidelineIssue) => ({
				where: issue.classification ? `Class ${shortName(issue.classification)}` : 'The file',
				what: issue.message,
				fix: GUIDELINE_FIX[issue.code] ?? 'Correct it and drop the file again.',
			}))
		: check.result.issues.map((issue: OntologyIssue) => ({
				where: 'The file',
				what: issue.message,
				fix: ONTOLOGY_FIX[issue.code] ?? 'Correct it and drop the file again.',
			}))

/**
 * The ontology a dropped ontology replaces: the one Change or Replace chose, else the one stored
 * under the IRI the file declares, else the one uploaded under the same file name; none for a new one.
 */
export const ontologyReplacement = (
	file: BatchFile,
	check: OntologyCheckDto | undefined,
	ontologies: ModelEntry[],
): Replacement | undefined => {
	const byId = (id: string | null | undefined, by: Replacement['by']) => {
		const found = id ? ontologies.find(ontology => ontology.id === id) : undefined
		return found && { id: found.id, name: found.name, by }
	}
	if (file.chosen !== undefined) return byId(file.chosen, 'choice') ?? undefined
	if (file.replacing) return byId(file.replacing, 'choice')
	const iri = check?.iri
	const sameIri = iri ? ontologies.find(ontology => ontology.iri === iri) : undefined
	if (sameIri) return byId(sameIri.id, 'iri')
	return byId(ontologies.find(ontology => ontology.fileName === file.file.name)?.id, 'file name')
}

/** "5 classes added, 38 changed, 2 removed"; what a guideline update changes. */
export const changesText = (result: GuidelineCheckDto) => {
	const parts = (
		[
			[result.added.count, 'added'],
			[result.changed.count, 'changed'],
			[result.removed.count, 'removed'],
		] as const
	).filter(([count]) => count > 0)
	if (parts.length === 0) return 'No class changes'
	return parts
		.map(([count, how], index) =>
			index === 0 ? `${counted(count, 'class', 'classes')} ${how}` : `${count.toLocaleString()} ${how}`,
		)
		.join(', ')
}

const NOTHING_REMOVED = { classCount: 0, classes: [], properties: 0 }

const blank = (file: BatchFile, n: number): BatchLine => ({
	file,
	n,
	state: 'checking',
	what: '',
	sub: '',
	tone: 'normal',
	name: stem(file.file.name),
	issues: [],
	unknown: [],
	later: [],
	uses: [],
	usedBy: [],
	removes: NOTHING_REMOVED,
})

/** The line of a file whose check is not done, failed, or refused it; undefined once it passed. */
const unfinished = (line: BatchLine, state: CheckState | undefined, kind: string): BatchLine | undefined => {
	if (!state || state.status === 'sending') {
		const sent = state?.status === 'sending' ? state.sent : 0
		const total = state?.status === 'sending' ? state.total : line.file.file.size
		return {
			...line,
			what: 'Sending for the check',
			sub: sentText(sent, total),
			sent: total ? sent / total : 0,
		}
	}
	if (state.status === 'checking') return { ...line, what: 'Checking', sub: `The service reads the ${kind}` }
	if (state.status === 'failed')
		return { ...line, state: 'left-out', what: 'Couldn’t be checked', sub: state.error, tone: 'error', error: state.error }
	if (!state.check.result.canPublish) {
		const issues = issuesOf(state.check)
		return {
			...line,
			state: 'left-out',
			check: state.check,
			what: `Can’t be published: ${counted(issues.length, 'error')}`,
			sub: 'Fix the file and drop it again',
			tone: 'error',
			issues,
		}
	}
	return undefined
}

const intersect = (named: string[], declared: ReadonlySet<string>) => named.filter(uri => declared.has(uri))

/**
 * Every file of the batch as a line, in the order they are published: guidelines first, so that
 * the ontologies find their classes. An ontology is held against the published guidelines and
 * those of the batch that will be published; while one of those is still checked, so is it.
 */
export const describe = (
	files: BatchFile[],
	checks: Record<string, CheckState | undefined>,
	context: BatchContext,
): BatchLine[] => {
	const lines = ordered(files).map((file, index) => blank(file, index + 1))
	const guidelines = lines.filter(line => line.file.kind === 'guideline')
	const ontologies = lines.filter(line => line.file.kind === 'ontology')
	const result = new Map<string, BatchLine>()
	// The classes of each guideline line, ready or left out, as far as the check read them.
	const classesOf = new Map<number, ReadonlySet<string>>()
	const identifierOf = new Map<string, number>()

	for (const blankLine of guidelines) {
		const state = checks[blankLine.file.key]
		if (state?.status === 'done' && state.check.kind === 'guideline')
			classesOf.set(blankLine.n, new Set(state.check.result.classificationIdentifiers ?? []))
		const done = unfinished(blankLine, state, 'guideline')
		if (done) {
			result.set(done.file.key, done)
			continue
		}
		const check = (state as Extract<CheckState, { status: 'done' }>).check
		if (check.kind !== 'guideline') continue
		const r = check.result
		const replaces: Replacement | undefined =
			r.updates && r.guidelineId ? { id: r.guidelineId, name: r.updates, by: 'identifier' } : undefined
		const name = replaces?.name ?? stem(blankLine.file.file.name)
		let line: BatchLine = {
			...blankLine,
			state: 'ready',
			check,
			name,
			replaces,
			what: replaces ? `Replaces ${replaces.name}` : `New guideline: ${name}`,
			sub: replaces
				? changesText(r)
				: `${counted(r.classificationCount, 'class', 'classes')} · ${counted(r.propertyCount, 'property', 'properties')} · ${counted(r.propertySetCount, 'property set')}`,
			removes: {
				classCount: r.removed.count,
				classes: r.removed.items.map(item => item.name || shortName(item.identifier)),
				properties: r.removedPropertyCount,
			},
		}
		const replacing = blankLine.file.replacing
		const twin = r.guidelineId ? identifierOf.get(r.guidelineId) : undefined
		if (replacing && replacing !== r.guidelineId) {
			const meant = context.guidelines.find(guideline => guideline.id === replacing)?.name ?? 'the chosen one'
			line = {
				...line,
				state: 'note',
				tone: 'warning',
				sub: `Its identifier is not the one of ${meant}: it ${replaces ? `replaces ${replaces.name}` : 'is added beside it'}`,
			}
		} else if (twin) {
			line = { ...line, state: 'note', tone: 'warning', sub: `Carries the identifier of line ${twin} too; the later one wins` }
		}
		if (r.guidelineId) identifierOf.set(r.guidelineId, line.n)
		result.set(line.file.key, line)
	}

	const isPublished = (line?: BatchLine) => line?.state === 'ready' || line?.state === 'note'
	const stillChecked = guidelines.filter(line => result.get(line.file.key)?.state === 'checking').map(line => line.n)
	const ready = guidelines.filter(line => isPublished(result.get(line.file.key)))
	const leftOut = guidelines.filter(line => result.get(line.file.key)?.state === 'left-out')
	const usedBy = new Map<number, BatchLine['usedBy']>()

	for (const blankLine of ontologies) {
		const state = checks[blankLine.file.key]
		const done = unfinished(blankLine, state, 'ontology')
		if (done) {
			result.set(done.file.key, done)
			continue
		}
		const check = (state as Extract<CheckState, { status: 'done' }>).check
		if (check.kind !== 'ontology') continue
		const r = check.result
		const replaces = ontologyReplacement(blankLine.file, r, context.ontologies)
		const name = replaces?.name ?? stem(blankLine.file.file.name)
		const relations = counted(r.relationCount, 'relation')
		const line: BatchLine = {
			...blankLine,
			check,
			name,
			replaces,
			what: replaces ? `Replaces ${replaces.name}` : `New ontology: ${name}`,
		}
		for (const guideline of [...ready, ...leftOut]) {
			const classes = intersect(r.classUris, classesOf.get(guideline.n) ?? new Set())
			if (classes.length > 0)
				usedBy.set(guideline.n, [...(usedBy.get(guideline.n) ?? []), { n: line.n, file: line.file.file.name, classes }])
		}
		if (stillChecked.length > 0) {
			result.set(line.file.key, {
				...line,
				sub: `${relations} · its classes are compared once ${linesText(stillChecked)} ${stillChecked.length === 1 ? 'is' : 'are'} checked`,
			})
			continue
		}
		if (!context.published) {
			result.set(line.file.key, { ...line, sub: `${relations} · comparing its classes with the guidelines` })
			continue
		}
		const declared = new Set(context.published)
		for (const guideline of ready) for (const uri of classesOf.get(guideline.n) ?? []) declared.add(uri)
		const unknown = r.classUris.filter(uri => !declared.has(uri))
		const later = leftOut
			.map(guideline => ({ n: guideline.n, classes: intersect(unknown, classesOf.get(guideline.n) ?? new Set()) }))
			.filter(entry => entry.classes.length > 0)
		const comingLater = new Set(later.flatMap(entry => entry.classes))
		const nowhere = unknown.filter(uri => !comingLater.has(uri))
		const uses = ready.filter(guideline => intersect(r.classUris, classesOf.get(guideline.n) ?? new Set()).length > 0).map(guideline => guideline.n)
		const notes = [
			later.length > 0 &&
				`${counted(comingLater.size, 'class', 'classes')} it names ${comingLater.size === 1 ? 'comes' : 'come'} only with ${linesText(later.map(entry => entry.n))}`,
			nowhere.length > 0 && `${counted(nowhere.length, 'class it names is', 'classes it names are')} in no guideline`,
		].filter(Boolean)
		const how = replaces?.by === 'file name' ? 'Same file name as before' : replaces?.by === 'iri' ? 'Same ontology IRI as before' : undefined
		result.set(line.file.key, {
			...line,
			state: notes.length > 0 ? 'note' : 'ready',
			tone: notes.length > 0 ? 'warning' : 'normal',
			sub: notes.length > 0 ? notes.join(' · ') : [how, relations, uses.length > 0 && `uses classes of ${linesText(uses)}`].filter(Boolean).join(' · '),
			unknown,
			later,
			uses,
		})
	}

	return lines.map(blankLine => {
		const line = result.get(blankLine.file.key) ?? blankLine
		return line.file.kind === 'guideline' ? { ...line, usedBy: usedBy.get(line.n) ?? [] } : line
	})
}

/** Whether a line is published with the batch. */
export const isPublishable = (line: BatchLine) => line.state === 'ready' || line.state === 'note'

/** What the batch confirms once for all its files: what leaves the model. */
export interface Withdrawal {
	lines: number[]
	classCount: number
	classes: string[]
	properties: number
}

/** What the guideline updates of the batch take out of the model; undefined when nothing. */
export const withdrawalOf = (lines: BatchLine[]): Withdrawal | undefined => {
	const removing = lines.filter(line => isPublishable(line) && line.removes.classCount + line.removes.properties > 0)
	if (removing.length === 0) return undefined
	return {
		lines: removing.map(line => line.n),
		classCount: removing.reduce((sum, line) => sum + line.removes.classCount, 0),
		classes: removing.flatMap(line => line.removes.classes),
		properties: removing.reduce((sum, line) => sum + line.removes.properties, 0),
	}
}

/** The one button of the batch, and why it waits. */
export const publishButton = (lines: BatchLine[], confirmed: boolean) => {
	const checking = lines.filter(line => line.state === 'checking').length
	const ready = lines.filter(isPublishable).length
	const withdrawal = withdrawalOf(lines)
	const reason = checking
		? `${counted(checking, 'file is', 'files are')} still being checked.`
		: ready === 0
			? 'No file can be published.'
			: undefined
	return {
		label: `Publish ${counted(ready, 'file')}`,
		disabled: checking > 0 || ready === 0 || (!!withdrawal && !confirmed),
		reason,
		withdrawal,
	}
}

/** Where publishing a file stands. */
export type PublishState =
	| { status: 'waiting' }
	| { status: 'sending'; sent: number; total: number }
	| { status: 'publishing'; applied: number; total: number; retrying?: boolean }
	| { status: 'published' }
	| { status: 'failed'; error: string }

/** How far one file got, from 0 to 1: sending is the first fifth, publishing the rest. */
export const shareOf = (state?: PublishState) => {
	if (!state || state.status === 'waiting') return 0
	if (state.status === 'sending') return state.total ? (0.2 * state.sent) / state.total : 0
	if (state.status === 'publishing') return 0.2 + (state.total ? (0.8 * state.applied) / state.total : 0)
	return 1
}

/** How far the batch got, from 0 to 1: the files done, and the share of the one running. */
export const batchShare = (order: string[], states: Record<string, PublishState | undefined>) =>
	order.length === 0 ? 1 : order.reduce((sum, key) => sum + shareOf(states[key]), 0) / order.length
