// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { AppModelStatus, AppPackageStatus, AppsOverview } from '@api/platformconfig/apps'
import { assignmentOf } from '../../api/platformconfig/useCases.ts'
import { clientProblems, modelProblem, packageIsOff } from './appStatus.ts'

export const STATE_LABEL: Record<AppPackageStatus['state'], string> = {
	installed: 'Installed',
	prepared: 'Being deployed',
	uninstalled: 'Uninstalled',
	observed: 'Started without the AppOrchestrator',
	platform: 'Platform',
}

/** A package is an app when it brings clients or MFEs; one with models only belongs to the data model. */
export const isApp = (item: AppPackageStatus) => item.clients.length > 0 || item.mfes.length > 0

/**
 * What identifies an app in the URL: its package id. A client started without the AppOrchestrator is an app of its
 * own; the server names it after the client.
 */
export const appKey = (item: AppPackageStatus) => item.packageId

/** The name an app is shown with: the display name of its app (an MFE with a route), else a viewer's title, else any display name, else its package id. */
export const appName = (item: AppPackageStatus) =>
	item.mfes.find(mfe => mfe.route && mfe.displayName)?.displayName ||
	item.mfes.find(mfe => mfe.viewerTitle)?.viewerTitle ||
	item.mfes.find(mfe => mfe.displayName)?.displayName ||
	item.packageId

/** The problems of a package where they belong: its own, per client id, per model path. */
export type AppProblems = {
	package: string[]
	clients: Record<string, string[]>
	models: Record<string, string>
	count: number
}

export const appProblems = (item: AppPackageStatus): AppProblems => {
	const off = packageIsOff(item)
	const clients: Record<string, string[]> = {}
	const models: Record<string, string> = {}
	let count = item.problems.length
	for (const client of item.clients) {
		const problems = clientProblems(client, off)
		if (problems.length > 0) clients[client.clientId] = problems
		count += problems.length
	}
	for (const model of item.models) {
		const problem = modelProblem(model)
		if (problem) {
			models[model.path] = problem
			count++
		}
	}
	return { package: item.problems, clients, models, count }
}

/** Whether an admin may repair the package: it has problems and the AppOrchestrator installed it. */
export const repairable = (item: AppPackageStatus, problems: AppProblems) =>
	(item.state === 'installed' || item.state === 'uninstalled') && problems.count > 0

/**
 * The use cases of an app over its Kafka clients: unknown while the server sends no assignment, none without a Kafka
 * client, else all, the ids assigned, or unassigned (not set).
 */
export type UseCaseSummary =
	| { kind: 'unknown' }
	| { kind: 'noKafka' }
	| { kind: 'all' }
	| { kind: 'some'; ids: string[] }
	| { kind: 'unassigned' }

export const summarizeUseCases = (item: AppPackageStatus): UseCaseSummary => {
	const kafka = item.clients.filter(client => client.kafka)
	if (kafka.length === 0) return { kind: 'noKafka' }
	const assignments = kafka.map(assignmentOf).filter(assignment => assignment !== undefined)
	if (assignments.length === 0) return { kind: 'unknown' }
	if (assignments.some(assignment => assignment.all)) return { kind: 'all' }
	const ids = [...new Set(assignments.flatMap(assignment => assignment.useCaseIds))]
	return ids.length > 0 ? { kind: 'some', ids } : { kind: 'unassigned' }
}

/** Whether the app may read and write the use case. */
export const hasUseCase = (summary: UseCaseSummary, useCaseId: string) =>
	summary.kind === 'all' || (summary.kind === 'some' && summary.ids.includes(useCaseId))

/** The use cases of an app in words; a dash where there is nothing to assign or nothing is known. */
export const assignedText = (summary: UseCaseSummary, names: ReadonlyMap<string, string>) => {
	switch (summary.kind) {
		case 'all':
			return 'All'
		case 'some':
			return summary.ids.map(id => names.get(id) ?? 'Unknown use case').join(', ')
		case 'unassigned':
			return 'Not set'
		default:
			return '—'
	}
}

/** The models of a package counted by kind, e.g. "1 guideline, 1 ontology"; a dash for none. */
export const modelsText = (models: AppModelStatus[]) => {
	const guidelines = models.filter(model => model.kind === 'Guideline').length
	const ontologies = models.length - guidelines
	const parts = [
		guidelines > 0 ? `${guidelines} ${guidelines === 1 ? 'guideline' : 'guidelines'}` : undefined,
		ontologies > 0 ? `${ontologies} ${ontologies === 1 ? 'ontology' : 'ontologies'}` : undefined,
	].filter(Boolean)
	return parts.join(', ') || '—'
}

/** An app as a row of the table. */
export type AppRow = {
	key: string
	name: string
	item: AppPackageStatus
	problems: AppProblems
	useCases: UseCaseSummary
}

const toRow = (item: AppPackageStatus): AppRow => ({
	key: appKey(item),
	name: appName(item),
	item,
	problems: appProblems(item),
	useCases: summarizeUseCases(item),
})

/** The apps of the overview by name, the platform's own apart. */
export const appRows = (overview: AppsOverview | undefined) => {
	const rows = (overview?.packages ?? [])
		.filter(isApp)
		.map(toRow)
		.sort((a, b) => a.name.localeCompare(b.name))
	return {
		apps: rows.filter(row => row.item.state !== 'platform'),
		platform: rows.filter(row => row.item.state === 'platform'),
	}
}

/** The package ids of the apps: an owner among them is an app, any other package only brings models. */
export const appPackageIds = (overview: AppsOverview | undefined) =>
	new Map(
		(overview?.packages ?? [])
			.filter(item => isApp(item) && item.packageId)
			.map(item => [item.packageId, appName(item)] as const),
	)

export type AppStateFilter = 'all' | Exclude<AppPackageStatus['state'], 'platform'>

export type AppFilter = { search: string; state: AppStateFilter; onlyProblems: boolean }

/** The rows that match the search (name, package, clients, use cases), the state and the problems toggle. */
export const filterApps = (rows: AppRow[], filter: AppFilter, names: ReadonlyMap<string, string>) => {
	const search = filter.search.trim().toLowerCase()
	return rows.filter(row => {
		if (filter.state !== 'all' && row.item.state !== filter.state) return false
		if (filter.onlyProblems && row.problems.count === 0) return false
		if (!search) return true
		const text = [
			row.name,
			row.item.packageId,
			...row.item.clients.map(client => client.clientId),
			assignedText(row.useCases, names),
		]
			.join(' ')
			.toLowerCase()
		return text.includes(search)
	})
}

/** A package that only brings models, with what is wrong with it, for the data model to show. */
export type ModelPackageProblems = { item: AppPackageStatus; lines: string[]; repairable: boolean }

/** The packages without clients or MFEs that have problems: their own, and per model its path and problem. */
export const modelPackageProblems = (overview: AppsOverview | undefined): ModelPackageProblems[] =>
	(overview?.packages ?? [])
		.filter(item => !isApp(item) && item.packageId)
		.map(item => {
			const problems = appProblems(item)
			const lines = [
				...problems.package,
				...item.models.filter(model => problems.models[model.path]).map(model => `${model.name || model.path}: ${problems.models[model.path]}`),
			]
			return { item, lines, repairable: repairable(item, problems) }
		})
		.filter(entry => entry.lines.length > 0)
