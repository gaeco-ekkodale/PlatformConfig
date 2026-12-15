// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useMemo } from 'react'
import { useMutation, useQueries, useQuery, useQueryClient } from '@tanstack/react-query'
import { getFile } from '@api/getFile'
import { GuidelineService, OpenAPI as GuidelineAPI } from '@api/guideline'
import { OntologyService, OpenAPI as OntologyAPI } from '@api/ontology'
import useGetGuidelines, { GUIDELINES_QUERY_KEY } from '../../hooks/useGetGuidelines'
import useGetOntologies, { ONTOLOGIES_QUERY_KEY } from '../../hooks/useGetOntologies'
import { fromGuideline, fromOntology, type ModelEntry, type OntologyCoverage } from './modelFiles'

const byName = (a: ModelEntry, b: ModelEntry) => a.name.localeCompare(b.name)

/** The guidelines and ontologies of the platform, each sorted by name. */
export const useDataModel = () => {
	const guidelines = useGetGuidelines()
	const ontologies = useGetOntologies()
	const guidelineEntries = useMemo(() => (guidelines.data ?? []).map(fromGuideline).sort(byName), [guidelines.data])
	const ontologyEntries = useMemo(() => (ontologies.data ?? []).map(fromOntology).sort(byName), [ontologies.data])
	return {
		guidelines: guidelineEntries,
		ontologies: ontologyEntries,
		isLoading: guidelines.isLoading || ontologies.isLoading,
		isError: guidelines.isError || ontologies.isError,
	}
}

/**
 * The classification identifiers of the guidelines published, to hold an ontology against;
 * undefined while they are read, empty if they cannot be.
 */
export const useGuidelineClasses = (enabled: boolean) => {
	const query = useQuery({
		queryKey: [...GUIDELINES_QUERY_KEY, 'classifications'],
		queryFn: () => GuidelineService.getClassificationIdentifiers(),
		enabled,
	})
	return useMemo(
		() => (query.data ? new Set(query.data) : query.isError ? new Set<string>() : undefined),
		[query.data, query.isError],
	)
}

/** The class URIs the stored file of an ontology names, read once per version of the file. */
export const ontologyClassesQuery = (ontology: ModelEntry) => ({
	queryKey: [...ONTOLOGIES_QUERY_KEY, 'classes', ontology.id, ontology.updatedAt],
	queryFn: () => OntologyService.getOntologyClasses(ontology.id),
	staleTime: Infinity,
})

/**
 * The coverage of every ontology, by its id: the class URIs its stored file names held against the
 * classification identifiers of the guidelines - both of the data model, nothing of other modules.
 * Missing while either is being read.
 */
export const useOntologyCoverage = (ontologies: ModelEntry[], declared: ReadonlySet<string> | undefined) => {
	const classes = useQueries({ queries: ontologies.map(ontologyClassesQuery) })
	const coverage: Record<string, OntologyCoverage> = {}
	ontologies.forEach((ontology, index) => {
		const named = classes[index]?.data
		if (!named || !declared) return
		const covered = named.filter(uri => declared.has(uri)).length
		coverage[ontology.id] = { covered, of: declared.size, unknown: named.length - covered }
	})
	return coverage
}

/** Deletes a guideline or an ontology. */
export const useDeleteModel = () => {
	const queryClient = useQueryClient()
	return useMutation<unknown, Error, ModelEntry>({
		mutationFn: ({ kind, id }) =>
			kind === 'guideline'
				? GuidelineService.deleteGuideline(id)
				: OntologyService.deleteOntology(id),
		onSuccess: (_result, { kind }) =>
			queryClient.invalidateQueries({
				queryKey: kind === 'guideline' ? GUIDELINES_QUERY_KEY : ONTOLOGIES_QUERY_KEY,
			}),
	})
}

/** Saves the file of a guideline or an ontology as it was uploaded. */
export const downloadModel = async (entry: ModelEntry) => {
	const blob =
		entry.kind === 'guideline'
			? await getFile(GuidelineAPI, '/guideline/{id}/file', entry.id)
			: await getFile(OntologyAPI, '/Ontology/{id}/file', entry.id)
	const url = URL.createObjectURL(blob)
	const anchor = document.createElement('a')
	anchor.href = url
	anchor.download = entry.fileName
	document.body.appendChild(anchor)
	anchor.click()
	anchor.remove()
	// Released after the click is handled, as some browsers read the URL only then.
	setTimeout(() => URL.revokeObjectURL(url))
}
