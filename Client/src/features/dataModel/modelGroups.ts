// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { ModelEntry, ModelKind } from './modelFiles.ts'

/** Where a model comes from. Without the apps known, packages stay one group: whether one is an app is unknown. */
export type ModelOrigin = 'platform' | 'modelPackages' | 'apps' | 'packages' | 'admin'

export const ORIGIN_TITLE: Record<ModelOrigin, { title: string; subtitle: string }> = {
	platform: { title: 'Platform', subtitle: 'the models gaeco brings itself' },
	modelPackages: { title: 'Model packages', subtitle: 'packages that only bring models' },
	apps: { title: 'Apps', subtitle: 'the models apps bring along' },
	packages: { title: 'Packages', subtitle: 'the models packages bring' },
	admin: { title: 'Uploaded by an admin', subtitle: 'and models archived from removed packages' },
}

const ORDER: ModelOrigin[] = ['platform', 'modelPackages', 'apps', 'packages', 'admin']

/** The origin of a model: the platform's own, an admin's (also archived ones), an app's or a package's. */
export const originOf = (entry: ModelEntry, apps: ReadonlyMap<string, string> | undefined): ModelOrigin => {
	const owner = entry.owner
	if (owner === 'platform') return 'platform'
	if (!owner || owner === 'admin' || entry.archivedFrom) return 'admin'
	if (!apps) return 'packages'
	return apps.has(owner) ? 'apps' : 'modelPackages'
}

export type KindFilter = 'all' | ModelKind

export type ModelGroup = { origin: ModelOrigin; entries: ModelEntry[] }

/** Whether the entry matches the search in its name, file, owner or the name of the app that owns it. */
const matches = (entry: ModelEntry, search: string, apps: ReadonlyMap<string, string> | undefined) => {
	if (!search) return true
	const owner = entry.owner ?? ''
	return [entry.name, entry.fileName, owner, entry.archivedFrom ?? '', apps?.get(owner) ?? '']
		.join(' ')
		.toLowerCase()
		.includes(search)
}

/**
 * The models that match the search and the kind, grouped by origin in a fixed order and sorted by owner, then by
 * kind (guidelines first) and name; groups without a match are left out.
 *
 * @param apps The package ids of the apps with their names; undefined when the apps cannot be read.
 */
export const groupModels = (
	entries: ModelEntry[],
	apps: ReadonlyMap<string, string> | undefined,
	filter: { search: string; kind: KindFilter },
): ModelGroup[] => {
	const search = filter.search.trim().toLowerCase()
	const groups = new Map<ModelOrigin, ModelEntry[]>()
	for (const entry of entries) {
		if (filter.kind !== 'all' && entry.kind !== filter.kind) continue
		if (!matches(entry, search, apps)) continue
		const origin = originOf(entry, apps)
		groups.set(origin, [...(groups.get(origin) ?? []), entry])
	}
	const ownerLabel = (entry: ModelEntry) => (entry.owner && apps?.get(entry.owner)) || entry.owner || ''
	return ORDER.filter(origin => groups.has(origin)).map(origin => ({
		origin,
		entries: groups
			.get(origin)!
			.sort(
				(a, b) =>
					ownerLabel(a).localeCompare(ownerLabel(b)) ||
					(a.kind === b.kind ? 0 : a.kind === 'guideline' ? -1 : 1) ||
					a.name.localeCompare(b.name),
			),
	}))
}

/** A model in the URL: ?model=<kind>:<id>. */
export const modelParam = (entry: Pick<ModelEntry, 'kind' | 'id'>) => `${entry.kind}:${entry.id}`

export const parseModelParam = (value: string | undefined): { kind: ModelKind; id: string } | undefined => {
	const separator = value?.indexOf(':') ?? -1
	if (!value || separator < 0) return undefined
	const kind = value.slice(0, separator)
	const id = value.slice(separator + 1)
	return (kind === 'guideline' || kind === 'ontology') && id ? { kind, id } : undefined
}
