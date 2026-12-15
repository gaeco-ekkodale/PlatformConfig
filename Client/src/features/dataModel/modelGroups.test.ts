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
import type { ModelEntry } from './modelFiles.ts'
import { groupModels, modelParam, originOf, parseModelParam } from './modelGroups.ts'

const entry = (name: string, more: Partial<ModelEntry> = {}): ModelEntry => ({
	kind: 'guideline',
	id: name,
	name,
	fileName: `${name}.guideline`,
	...more,
})

const APPS = new Map([['graph', 'Graph Viewer']])

const MODELS = [
	entry('mont', { owner: 'platform', kind: 'ontology' }),
	entry('ifc', { owner: 'model-ifc4x3' }),
	entry('ifc-rel', { owner: 'model-ifc4x3', kind: 'ontology' }),
	entry('graph-classes', { owner: 'graph' }),
	entry('mine', { owner: 'admin' }),
	entry('old', { owner: 'admin', archivedFrom: 'removed-app' }),
]

const shape = (groups: ReturnType<typeof groupModels>) =>
	groups.map(item => [item.origin, item.entries.map(model => model.name)])

group('groupModels', () => {
	test('groups by origin in a fixed order', () => {
		assert.deepEqual(shape(groupModels(MODELS, APPS, { search: '', kind: 'all' })), [
			['platform', ['mont']],
			['modelPackages', ['ifc', 'ifc-rel']],
			['apps', ['graph-classes']],
			['admin', ['mine', 'old']],
		])
	})

	test('without the apps known, packages stay one group', () => {
		assert.deepEqual(shape(groupModels(MODELS, undefined, { search: '', kind: 'all' })), [
			['platform', ['mont']],
			['packages', ['graph-classes', 'ifc', 'ifc-rel']],
			['admin', ['mine', 'old']],
		])
	})

	test('filters by kind and searches names, owners and app names', () => {
		assert.deepEqual(shape(groupModels(MODELS, APPS, { search: '', kind: 'ontology' })), [
			['platform', ['mont']],
			['modelPackages', ['ifc-rel']],
		])
		assert.deepEqual(shape(groupModels(MODELS, APPS, { search: 'viewer', kind: 'all' })), [
			['apps', ['graph-classes']],
		])
		assert.deepEqual(shape(groupModels(MODELS, APPS, { search: 'REMOVED', kind: 'all' })), [['admin', ['old']]])
	})

	test('an archived model counts as an admin one', () => {
		assert.equal(originOf(entry('x', { owner: 'graph', archivedFrom: 'graph' }), APPS), 'admin')
		assert.equal(originOf(entry('x'), APPS), 'admin')
	})
})

group('model parameter', () => {
	test('round trip', () => {
		assert.deepEqual(parseModelParam(modelParam({ kind: 'ontology', id: 'a:b' })), { kind: 'ontology', id: 'a:b' })
	})

	test('rejects what names no model', () => {
		assert.equal(parseModelParam(undefined), undefined)
		assert.equal(parseModelParam('guideline'), undefined)
		assert.equal(parseModelParam('file:x'), undefined)
		assert.equal(parseModelParam('guideline:'), undefined)
	})
})
