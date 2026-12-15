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
import type { GuidelineCheckDto } from '@api/guideline'
import type { OntologyCheckDto } from '@api/ontology'
import {
	batchShare,
	describe,
	linesText,
	ontologyReplacement,
	publishButton,
	sentText,
	type BatchContext,
	type BatchFile,
	type CheckState,
} from './batch.ts'
import type { ModelEntry } from './modelFiles.ts'

const NONE = { count: 0, items: [] }

const guidelineCheck = (identifiers: string[], more: Partial<GuidelineCheckDto> = {}): CheckState => ({
	status: 'done',
	check: {
		kind: 'guideline',
		result: {
			canPublish: true,
			issues: [],
			guidelineId: `id-${identifiers[0]}`,
			updates: null,
			classificationCount: identifiers.length,
			propertyCount: 0,
			propertySetCount: 0,
			classificationIdentifiers: identifiers,
			added: { count: identifiers.length, items: [] },
			changed: NONE,
			removed: NONE,
			removedPropertyCount: 0,
			removedProperties: [],
			...more,
		},
	},
})

const ontologyCheck = (classUris: string[], more: Partial<OntologyCheckDto> = {}): CheckState => ({
	status: 'done',
	check: {
		kind: 'ontology',
		result: {
			canPublish: true,
			issues: [],
			classCount: classUris.length,
			predicateCount: 1,
			relationCount: 1,
			classUris,
			...more,
		},
	},
})

let keys = 0
const dropped = (name: string, more: Partial<BatchFile> = {}): BatchFile => ({
	key: `k${++keys}`,
	file: new File(['x'], name),
	kind: name.endsWith('.guideline') ? 'guideline' : 'ontology',
	...more,
})

const ontology = (id: string, fileName: string, iri?: string): ModelEntry => ({
	kind: 'ontology',
	id,
	name: fileName.replace(/\.[^.]+$/, ''),
	fileName,
	iri,
})

const context = (more: Partial<BatchContext> = {}): BatchContext => ({
	guidelines: [],
	ontologies: [],
	published: new Set(['urn:Building']),
	...more,
})

group('the order of the batch', () => {
	test('puts the guidelines first, each kind in the order dropped', () => {
		const files = [dropped('a.ttl'), dropped('b.guideline'), dropped('c.rdf'), dropped('d.guideline')]
		const lines = describe(files, {}, context())
		assert.deepEqual(
			lines.map(line => [line.n, line.file.file.name]),
			[
				[1, 'b.guideline'],
				[2, 'd.guideline'],
				[3, 'a.ttl'],
				[4, 'c.rdf'],
			],
		)
	})
})

group('an ontology held against the guidelines of the batch', () => {
	test('waits while a guideline of the batch is still checked', () => {
		const guideline = dropped('IFC.guideline')
		const onto = dropped('mapping.ttl')
		const lines = describe(
			[guideline, onto],
			{
				[guideline.key]: { status: 'sending', sent: 10, total: 100 },
				[onto.key]: ontologyCheck(['urn:IfcWall']),
			},
			context(),
		)
		assert.equal(lines[0].state, 'checking')
		assert.equal(lines[0].sent, 0.1)
		assert.equal(lines[1].state, 'checking')
		assert.match(lines[1].sub, /compared once line 1 is checked/)
	})

	test('finds classes a guideline of the batch brings, and names its line', () => {
		const guideline = dropped('IFC.guideline')
		const onto = dropped('mapping.ttl')
		const lines = describe(
			[onto, guideline],
			{
				[guideline.key]: guidelineCheck(['urn:IfcWall']),
				[onto.key]: ontologyCheck(['urn:IfcWall', 'urn:Building']),
			},
			context(),
		)
		assert.equal(lines[1].state, 'ready')
		assert.deepEqual(lines[1].unknown, [])
		assert.deepEqual(lines[1].uses, [1])
		assert.match(lines[1].sub, /uses classes of line 1/)
		assert.deepEqual(lines[0].usedBy, [{ n: 2, file: 'mapping.ttl', classes: ['urn:IfcWall'] }])
	})

	test('notes classes that come only with a guideline left out, and those in no guideline', () => {
		const faulty = dropped('Energy.guideline')
		const onto = dropped('IBPDI.ttl')
		const lines = describe(
			[faulty, onto],
			{
				[faulty.key]: guidelineCheck(['urn:Meter', 'urn:Rating'], {
					canPublish: false,
					issues: [
						{ code: 'Structure', message: 'No data type.', classification: 'https://example.org/Meter' },
						{ code: 'DuplicateClassification', message: 'Twice.' },
					],
				}),
				[onto.key]: ontologyCheck(['urn:Building', 'urn:Meter', 'urn:Rating', 'urn:Nowhere']),
			},
			context(),
		)
		assert.equal(lines[0].state, 'left-out')
		assert.equal(lines[0].what, 'Can’t be published: 2 errors')
		assert.equal(lines[0].issues[0].where, 'Class Meter')
		assert.equal(lines[1].state, 'note')
		assert.equal(lines[1].tone, 'warning')
		assert.deepEqual(lines[1].later, [{ n: 1, classes: ['urn:Meter', 'urn:Rating'] }])
		assert.equal(lines[1].sub, '2 classes it names come only with line 1 · 1 class it names is in no guideline')
	})
})

group('files left out', () => {
	test('a check the service could not do leaves the file out, to be tried again', () => {
		const file = dropped('IFC.guideline')
		const [line] = describe([file], { [file.key]: { status: 'failed', error: '503 Service Unavailable' } }, context())
		assert.equal(line.state, 'left-out')
		assert.equal(line.error, '503 Service Unavailable')
		assert.equal(publishButton([line], false).disabled, true)
		assert.equal(publishButton([line], false).reason, 'No file can be published.')
	})

	test('the button counts only the files that go', () => {
		const ok = dropped('a.guideline')
		const bad = dropped('b.guideline')
		const lines = describe(
			[ok, bad],
			{
				[ok.key]: guidelineCheck(['urn:A']),
				[bad.key]: guidelineCheck([], { canPublish: false, issues: [{ code: 'Unreadable', message: 'No JSON.' }] }),
			},
			context(),
		)
		assert.deepEqual(publishButton(lines, false), {
			label: 'Publish 1 file',
			disabled: false,
			reason: undefined,
			withdrawal: undefined,
		})
	})
})

group('the button', () => {
	test('waits, saying why, while a file is checked', () => {
		const a = dropped('a.guideline')
		const b = dropped('b.guideline')
		const lines = describe([a, b], { [a.key]: guidelineCheck(['urn:A']), [b.key]: { status: 'checking' } }, context())
		const button = publishButton(lines, false)
		assert.equal(button.label, 'Publish 1 file')
		assert.equal(button.disabled, true)
		assert.equal(button.reason, '1 file is still being checked.')
	})

	test('needs what leaves the model confirmed once', () => {
		const update = dropped('IBPDI.guideline')
		const lines = describe(
			[update],
			{
				[update.key]: guidelineCheck(['urn:A'], {
					updates: 'IBPDI Real Estate CDM',
					removed: { count: 2, items: [{ identifier: 'urn:x#BuildingPart' }, { identifier: 'urn:x#ParkingLot' }] },
					removedPropertyCount: 4,
				}),
			},
			context(),
		)
		assert.equal(lines[0].what, 'Replaces IBPDI Real Estate CDM')
		assert.equal(lines[0].sub, '1 class added, 2 removed')
		const unconfirmed = publishButton(lines, false)
		assert.equal(unconfirmed.disabled, true)
		assert.deepEqual(unconfirmed.withdrawal, {
			lines: [1],
			classCount: 2,
			classes: ['BuildingPart', 'ParkingLot'],
			properties: 4,
		})
		assert.equal(publishButton(lines, true).disabled, false)
	})
})

group('the ontology an ontology replaces', () => {
	const stored = [ontology('o1', 'IBPDI.ttl'), ontology('o2', 'mapping.ttl', 'http://example.org/map')]

	test('is the one of the same IRI before the one of the same file name', () => {
		const file = dropped('IBPDI.ttl')
		assert.deepEqual(ontologyReplacement(file, { iri: 'http://example.org/map' } as OntologyCheckDto, stored), {
			id: 'o2',
			name: 'mapping',
			by: 'iri',
		})
		assert.equal(ontologyReplacement(file, undefined, stored)?.by, 'file name')
	})

	test('follows Change, also to a new one', () => {
		assert.equal(ontologyReplacement(dropped('IBPDI.ttl', { chosen: null }), undefined, stored), undefined)
		assert.equal(ontologyReplacement(dropped('x.ttl', { chosen: 'o2' }), undefined, stored)?.id, 'o2')
	})
})

group('wording', () => {
	test('lines and sizes', () => {
		assert.equal(linesText([3]), 'line 3')
		assert.equal(linesText([1, 2, 4]), 'lines 1, 2 and 4')
		assert.equal(sentText(182 * 1024 ** 2, 311 * 1024 ** 2), '182 of 311 MB')
	})

	test('the share of the batch counts the files done and the one running', () => {
		const share = batchShare(['a', 'b'], {
			a: { status: 'published' },
			b: { status: 'publishing', applied: 50, total: 100 },
		})
		assert.equal(share, (1 + 0.2 + 0.4) / 2)
	})
})
