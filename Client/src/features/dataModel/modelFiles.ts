// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { GuidelineDto } from '@api/guideline'
import type { OntologyDto } from '@api/ontology'

/** The two halves of the data model. */
export type ModelKind = 'guideline' | 'ontology'

export const KIND_LABEL: Record<ModelKind, string> = {
	guideline: 'Guideline',
	ontology: 'Ontology',
}

/** The file types each half is uploaded as. */
export const KIND_EXTENSIONS: Record<ModelKind, string[]> = {
	guideline: ['.guideline'],
	ontology: ['.ttl', '.rdf'],
}

export const ACCEPTED_EXTENSIONS = [...KIND_EXTENSIONS.guideline, ...KIND_EXTENSIONS.ontology]

/** A guideline or an ontology as the page lists it. */
export interface ModelEntry {
	kind: ModelKind
	id: string
	name: string
	fileName: string
	size?: number
	format?: string
	createdAt?: string
	updatedAt?: string
	/** What the file declares, counted by the service; absent while not counted yet. */
	declares?: ModelCounts
	/** For an ontology, the IRI its file declares it under, if one. */
	iri?: string
	/** Who it belongs to: the package that brought it, or admin. */
	owner?: string
	/** The package it was archived from, if it was. */
	archivedFrom?: string
}

/** Who a model belongs to, in words: an admin's own, a package's, or archived from a package. */
export const ownerText = (entry: Pick<ModelEntry, 'owner' | 'archivedFrom'>) =>
	entry.archivedFrom
		? `Archived from ${entry.archivedFrom}`
		: !entry.owner || entry.owner === 'admin'
			? 'Uploaded by an admin'
			: entry.owner === 'platform'
				? 'Platform'
				: `Package ${entry.owner}`

/** What a guideline or an ontology declares. */
export type ModelCounts =
	| { kind: 'guideline'; classifications: number; properties: number; propertySets: number }
	| { kind: 'ontology'; classes: number; predicates: number; relations: number }

/** The half of the model a file belongs to, by its extension; undefined for any other file. */
export const kindOf = (file: { name: string }): ModelKind | undefined => {
	const name = file.name.toLowerCase()
	return (Object.keys(KIND_EXTENSIONS) as ModelKind[]).find(kind =>
		KIND_EXTENSIONS[kind].some(extension => name.endsWith(extension)),
	)
}

export const fromGuideline = (dto: GuidelineDto): ModelEntry => ({
	kind: 'guideline',
	id: dto.id ?? '',
	name: dto.name || dto.fileName || 'Guideline',
	fileName: dto.fileName || `${dto.name ?? 'guideline'}.guideline`,
	size: dto.size,
	createdAt: dto.createdAt,
	updatedAt: dto.updatedAt,
	owner: dto.owner,
	archivedFrom: dto.archivedFrom ?? undefined,
	declares:
		dto.classificationCount == null
			? undefined
			: {
					kind: 'guideline',
					classifications: dto.classificationCount,
					properties: dto.propertyCount ?? 0,
					propertySets: dto.propertySetCount ?? 0,
				},
})

export const fromOntology = (dto: OntologyDto): ModelEntry => ({
	kind: 'ontology',
	id: dto.id ?? '',
	name: dto.name || dto.fileName || 'Ontology',
	fileName: dto.fileName || `${dto.name ?? 'ontology'}.${dto.format ?? 'ttl'}`,
	size: dto.size,
	format: dto.format ?? undefined,
	iri: dto.iri ?? undefined,
	owner: dto.owner,
	archivedFrom: dto.archivedFrom ?? undefined,
	createdAt: dto.createdAt,
	updatedAt: dto.updatedAt,
	declares:
		dto.classCount == null
			? undefined
			: {
					kind: 'ontology',
					classes: dto.classCount,
					predicates: dto.predicateCount ?? 0,
					relations: dto.relationCount ?? 0,
				},
})

/** A count with its noun, in the plural unless it is one. */
export const counted = (value: number, one: string, many = `${one}s`) =>
	`${value.toLocaleString()} ${value === 1 ? one : many}`

/** How far an ontology covers the classifications of the guidelines published. */
export interface OntologyCoverage {
	/** Classifications of the guidelines the ontology names. */
	covered: number
	/** Classifications of the guidelines, all told. */
	of: number
	/** Classes the ontology names that no guideline declares. */
	unknown: number
}

/** What an entry declares, in one line; a dash while the service has not counted it. */
export const declaresText = (entry: ModelEntry, coverage?: OntologyCoverage) => {
	const declares = entry.declares
	if (!declares) return '-'
	if (declares.kind === 'guideline')
		return `${counted(declares.classifications, 'class', 'classes')} · ${counted(declares.properties, 'property', 'properties')}`
	const classes = coverage
		? `${coverage.covered.toLocaleString()} of ${counted(coverage.of, 'class', 'classes')}`
		: counted(declares.classes, 'class', 'classes')
	return `${counted(declares.relations, 'relation')} · ${classes}`
}

export const formatSize = (bytes?: number) => {
	if (bytes === undefined) return '-'
	if (bytes < 1024) return `${bytes} B`
	const units = ['KB', 'MB', 'GB']
	let value = bytes / 1024
	let unit = 0
	while (value >= 1024 && unit < units.length - 1) {
		value /= 1024
		unit++
	}
	return `${value.toLocaleString(undefined, { maximumFractionDigits: value < 10 ? 1 : 0 })} ${units[unit]}`
}

export const formatDate = (iso?: string) =>
	iso
		? new Date(iso).toLocaleString(undefined, {
				day: 'numeric',
				month: 'short',
				year: 'numeric',
				hour: '2-digit',
				minute: '2-digit',
			})
		: '-'
