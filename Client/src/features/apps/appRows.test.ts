// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import assert from 'node:assert/strict'
import { describe as group, test } from 'node:test'
import type { AppClientStatus, AppPackageStatus, AppsOverview } from '@api/platformconfig/apps'
import { appsWithUseCase, catalogOf } from '../useCases/catalog.ts'
import {
	appPackageIds,
	appRows,
	assignedText,
	filterApps,
	modelPackageProblems,
	modelsText,
	repairable,
	summarizeUseCases,
} from './appRows.ts'

const client = (clientId: string, more: Partial<AppClientStatus> = {}): AppClientStatus => ({
	clientId,
	backendServices: [],
	mfe: false,
	kafka: false,
	inbox: false,
	roles: {},
	audiences: [],
	missingRoles: [],
	missingAcls: [],
	...more,
})

const pkg = (packageId: string, more: Partial<AppPackageStatus> = {}): AppPackageStatus => ({
	packageId,
	state: 'installed',
	clients: [],
	models: [],
	mfes: [],
	problems: [],
	...more,
})

const overview = (...packages: AppPackageStatus[]): AppsOverview => ({ packages, kafkaEnabled: true })

group('appRows', () => {
	test('a package with models only is no app, one with clients or MFEs is', () => {
		const rows = appRows(
			overview(
				pkg('model-ifc4x3', { models: [{ path: 'a.guideline', kind: 'Guideline', archived: false, uploaded: true }] }),
				pkg('viewer', { mfes: [{ displayName: 'Viewer', exposedModule: 'App' }] }),
				pkg('graph', { clients: [client('app-graph', { kafka: true })] }),
			),
		)
		assert.deepEqual(
			rows.apps.map(row => row.key),
			['graph', 'viewer'],
		)
		assert.equal(rows.apps[1].name, 'Viewer')
	})

	test('an app is named after its app MFE, a viewer-only package after the viewer title', () => {
		const rows = appRows(
			overview(
				pkg('instance', {
					mfes: [
						{ displayName: 'orch-gaeco-instance-properties-viewer-1', exposedModule: 'PropertiesViewer', viewerTitle: 'Properties' },
						{ displayName: 'Instances', exposedModule: 'App', route: '/instances' },
					],
				}),
				pkg('pdf-viewer', { mfes: [{ displayName: 'orch-gaeco-pdf-viewer-1', exposedModule: 'Viewer', viewerTitle: 'PDF' }] }),
			),
		)
		assert.deepEqual(
			rows.apps.map(row => row.name),
			['Instances', 'PDF'],
		)
	})

	test('the platform is listed apart and cannot be repaired', () => {
		const rows = appRows(
			overview(pkg('core-platform-config', { state: 'platform', clients: [client('core-platform-config', { mfe: true })], problems: ['x'] })),
		)
		assert.deepEqual(rows.apps, [])
		assert.equal(repairable(rows.platform[0].item, rows.platform[0].problems), false)
	})

	test('each client started without the AppOrchestrator is its own app, without repair', () => {
		const rows = appRows(
			overview(
				pkg('app-excel', { state: 'observed', clients: [client('app-excel')], problems: ['Kafka: down'] }),
				pkg('core-use-case', { state: 'observed', clients: [client('core-use-case')] }),
			),
		).apps
		assert.deepEqual(
			rows.map(row => [row.key, row.name]),
			[
				['app-excel', 'app-excel'],
				['core-use-case', 'core-use-case'],
			],
		)
		assert.equal(repairable(rows[0].item, rows[0].problems), false)
	})

	test('platform apps are kept apart', () => {
		const rows = appRows(overview(pkg('core-access', { state: 'platform', clients: [client('core-access')] }), pkg('b', { clients: [client('app-b')] })))
		assert.deepEqual(rows.platform.map(row => row.key), ['core-access'])
		assert.deepEqual(rows.apps.map(row => row.key), ['b'])
	})

	test('problems are counted per package, client and model', () => {
		const [row] = appRows(
			overview(
				pkg('a', {
					problems: ['Keycloak: down'],
					clients: [client('app-a', { exists: true, enabled: true, missingRoles: ['admin'] })],
					models: [{ path: 'm.ttl', kind: 'Ontology', archived: false, uploaded: false }],
				}),
			),
		).apps
		assert.equal(row.problems.count, 3)
		assert.deepEqual(row.problems.clients['app-a'], ['Roles missing: admin'])
		assert.equal(row.problems.models['m.ttl'], 'Not uploaded yet')
	})
})

group('summarizeUseCases', () => {
	const names = new Map([
		['u1', 'Facility'],
		['u2', 'Energy'],
	])

	test('without a Kafka client there is nothing to assign', () => {
		const summary = summarizeUseCases(pkg('a', { clients: [client('app-a')] }))
		assert.deepEqual(summary, { kind: 'noKafka' })
		assert.equal(assignedText(summary, names), '—')
	})

	test('without assignment data from the server it is unknown', () => {
		const summary = summarizeUseCases(pkg('a', { clients: [client('app-a', { kafka: true })] }))
		assert.deepEqual(summary, { kind: 'unknown' })
		assert.equal(assignedText(summary, names), '—')
	})

	test('all, some and none', () => {
		const of = (all: boolean, useCaseIds: string[]) =>
			summarizeUseCases(pkg('a', { clients: [client('app-a', { kafka: true, useCases: { all, useCaseIds } })] }))
		assert.equal(assignedText(of(true, []), names), 'All')
		assert.equal(assignedText(of(false, ['u2', 'u1']), names), 'Energy, Facility')
		assert.equal(assignedText(of(false, []), names), 'Not set')
	})

	test('the ids of several Kafka clients are joined', () => {
		const summary = summarizeUseCases(
			pkg('a', {
				clients: [
					client('app-a', { kafka: true, useCases: { all: false, useCaseIds: ['u1'] } }),
					client('app-a2', { kafka: true, useCases: { all: false, useCaseIds: ['u1', 'u2'] } }),
				],
			}),
		)
		assert.deepEqual(summary, { kind: 'some', ids: ['u1', 'u2'] })
	})
})

group('filterApps', () => {
	const rows = appRows(
		overview(
			pkg('graph', { clients: [client('app-graph', { kafka: true, useCases: { all: false, useCaseIds: ['u1'] } })] }),
			pkg('broken', { state: 'uninstalled', clients: [client('app-broken')], problems: ['Kafka: down'] }),
		),
	).apps
	const names = new Map([['u1', 'Facility']])

	test('searches name, package, clients and use case names', () => {
		const keys = (search: string) =>
			filterApps(rows, { search, state: 'all', onlyProblems: false }, names).map(row => row.key)
		assert.deepEqual(keys('facility'), ['graph'])
		assert.deepEqual(keys('APP-BROKEN'), ['broken'])
		assert.deepEqual(keys(''), ['broken', 'graph'])
	})

	test('filters by state and problems', () => {
		assert.deepEqual(
			filterApps(rows, { search: '', state: 'installed', onlyProblems: false }, names).map(row => row.key),
			['graph'],
		)
		assert.deepEqual(
			filterApps(rows, { search: '', state: 'all', onlyProblems: true }, names).map(row => row.key),
			['broken'],
		)
	})
})

group('the apps and the data model', () => {
	test('models are counted by kind', () => {
		assert.equal(modelsText([]), '—')
		assert.equal(
			modelsText([
				{ path: 'a', kind: 'Guideline', archived: false, uploaded: true },
				{ path: 'b', kind: 'Ontology', archived: false, uploaded: true },
				{ path: 'c', kind: 'Ontology', archived: false, uploaded: true },
			]),
			'1 guideline, 2 ontologies',
		)
	})

	test('apps own models under their package id, also those started without the AppOrchestrator', () => {
		const ids = appPackageIds(
			overview(
				pkg('model-ifc', { models: [{ path: 'a', kind: 'Guideline', archived: false, uploaded: true }] }),
				pkg('graph', { mfes: [{ displayName: 'Graph' }] }),
				pkg('mont', { state: 'observed', clients: [client('app-mont')] }),
			),
		)
		assert.deepEqual([...ids], [['graph', 'Graph'], ['mont', 'mont']])
	})

	test('problems of model packages are listed for the data model', () => {
		const listed = modelPackageProblems(
			overview(
				pkg('model-ifc', {
					models: [{ path: 'ifc.guideline', name: 'IFC', kind: 'Guideline', archived: false, uploaded: false }],
				}),
				pkg('ok', { models: [{ path: 'x', kind: 'Guideline', archived: false, uploaded: true }] }),
				pkg('graph', { clients: [client('app-graph')], problems: ['Kafka: down'] }),
			),
		)
		assert.deepEqual(
			listed.map(entry => [entry.item.packageId, entry.lines, entry.repairable]),
			[['model-ifc', ['IFC: Not uploaded yet'], true]],
		)
	})
})

group('use cases', () => {
	test('the service list wins over the one of the apps overview, sorted by name', () => {
		const items = catalogOf(
			[{ id: 'u1', name: 'Facility', description: 'FM' }],
			[
				{ id: 'u1', name: 'Old name' },
				{ id: 'u2', name: 'Energy' },
			],
		)
		assert.deepEqual(
			items.map(item => [item.id, item.name, item.description]),
			[
				['u2', 'Energy', ''],
				['u1', 'Facility', 'FM'],
			],
		)
	})

	test('apps with all use cases count for every use case', () => {
		const rows = appRows(
			overview(
				pkg('a', { clients: [client('app-a', { kafka: true, useCases: { all: true, useCaseIds: [] } })] }),
				pkg('b', { clients: [client('app-b', { kafka: true, useCases: { all: false, useCaseIds: ['u1'] } })] }),
				pkg('c', { clients: [client('app-c', { kafka: true, useCases: { all: false, useCaseIds: [] } })] }),
			),
		).apps
		assert.deepEqual(
			appsWithUseCase(rows, 'u1').map(row => row.key),
			['a', 'b'],
		)
		assert.deepEqual(
			appsWithUseCase(rows, 'u2').map(row => row.key),
			['a'],
		)
	})
})
