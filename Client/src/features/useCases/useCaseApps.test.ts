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
import type { AppClientStatus, AppPackageStatus } from '@api/platformconfig/apps'
import { appRows } from '../apps/appRows.ts'
import { catalogOf, useCaseNamed } from './catalog.ts'
import { appsOfUseCase, withUseCase, withoutUseCase } from './useCaseApps.ts'

const client = (clientId: string, more: Partial<AppClientStatus> = {}): AppClientStatus => ({
	clientId,
	backendServices: [],
	mfe: false,
	kafka: true,
	inbox: false,
	roles: {},
	audiences: [],
	missingRoles: [],
	missingAcls: [],
	...more,
})

const pkg = (packageId: string, clients: AppClientStatus[]): AppPackageStatus => ({
	packageId,
	state: 'installed',
	clients,
	models: [],
	mfes: [],
	problems: [],
})

const rowsOf = (...packages: AppPackageStatus[]) => appRows({ packages, kafkaEnabled: true }).apps

group('appsOfUseCase', () => {
	const rows = rowsOf(
		pkg('all', [client('app-all', { useCases: { all: true, useCaseIds: [] } })]),
		pkg('some', [client('app-some', { useCases: { all: false, useCaseIds: ['u1'] } })]),
		pkg('none', [client('app-none', { useCases: { all: false, useCaseIds: [] } })]),
		pkg('two', [
			client('app-two-a', { useCases: { all: false, useCaseIds: ['u1'] } }),
			client('app-two-b', { useCases: { all: false, useCaseIds: [] } }),
		]),
		pkg('unknown', [client('app-unknown')]),
		pkg('no-kafka', [client('app-web', { kafka: false })]),
	)

	test('apps with the use case assigned or through all have it', () => {
		const { having } = appsOfUseCase(rows, 'u1')
		assert.deepEqual(
			having.map(app => [app.row.key, app.clients.map(entry => entry.has)]),
			[
				['all', ['all']],
				['some', ['assigned']],
				['two', ['assigned', 'none']],
			],
		)
	})

	test('it can be added to every Kafka client with an assignment that lacks it, named by client when an app has several', () => {
		const { addable } = appsOfUseCase(rows, 'u1')
		assert.deepEqual(
			addable.map(entry => [entry.client.clientId, entry.label]),
			[
				['app-none', 'none'],
				['app-two-b', 'two · app-two-b'],
			],
		)
	})

	test('clients without an assignment from the server are left out', () => {
		const { having, addable } = appsOfUseCase(rows, 'u2')
		assert.deepEqual(
			having.map(app => app.row.key),
			['all'],
		)
		assert.ok(![...having.map(app => app.row.key), ...addable.map(entry => entry.row.key)].includes('unknown'))
	})
})

group('changing an assignment', () => {
	test('adding keeps the other ids and adds the use case once', () => {
		assert.deepEqual(withUseCase({ all: false, useCaseIds: ['gone'] }, 'u1'), { all: false, useCaseIds: ['gone', 'u1'] })
		assert.deepEqual(withUseCase({ all: false, useCaseIds: ['u1'] }, 'u1'), { all: false, useCaseIds: ['u1'] })
	})

	test('removing takes only the use case away', () => {
		assert.deepEqual(withoutUseCase({ all: false, useCaseIds: ['u1', 'gone'] }, 'u1'), {
			all: false,
			useCaseIds: ['gone'],
		})
	})
})

group('useCaseNamed', () => {
	const items = catalogOf([
		{ id: 'u1', name: 'Facility', description: '' },
		{ id: 'u2', name: 'Energy', description: '' },
	])

	test('finds another use case of the name, ignoring case and spaces', () => {
		assert.equal(useCaseNamed(items, '  facility ')?.id, 'u1')
		assert.equal(useCaseNamed(items, 'Facility', 'u1'), undefined)
		assert.equal(useCaseNamed(items, ' '), undefined)
	})

	test('keeps who created and changed it when', () => {
		const [item] = catalogOf([{ id: 'u1', name: 'A', description: '', createdAt: '2026-11-01T10:00:00Z', createdBy: 'Eva' }])
		assert.equal(item.createdBy, 'Eva')
		assert.equal(item.createdAt, '2026-11-01T10:00:00Z')
	})
})
