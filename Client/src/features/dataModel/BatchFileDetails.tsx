// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { ReactNode } from 'react'
import { Box, Button, Paper, Typography } from '@mui/material'
import FileUploadOutlinedIcon from '@mui/icons-material/FileUploadOutlined'
import ReplayIcon from '@mui/icons-material/Replay'
import { linesText, shortName, type BatchLine } from './batch'
import { KIND_LABEL, counted } from './modelFiles'

/** The most classes listed by name in a note. */
const LISTED = 20

const TEXT = '#3D4757'
const MUTED = '#5B6576'

const Figure = ({ value, label, colour }: { value: string; label: string; colour?: string }) => (
	<Box sx={{ px: 1, py: 1, borderRadius: '10px', bgcolor: '#F5F7FA', minWidth: 0 }}>
		<Typography sx={{ fontSize: 17, fontWeight: 700, color: colour ?? 'text.primary', lineHeight: 1.25 }}>{value}</Typography>
		<Typography sx={{ fontSize: 11.5, color: MUTED, mt: 0.25, lineHeight: 1.3 }}>{label}</Typography>
	</Box>
)

const Figures = ({ children, columns }: { children: ReactNode; columns: number }) => (
	<Box sx={{ display: 'grid', gridTemplateColumns: `repeat(${columns}, minmax(0, 1fr))`, gap: 0.75 }}>{children}</Box>
)

const Note = ({ tone, children }: { tone: 'warning' | 'error' | 'info'; children: ReactNode }) => (
	<Box
		sx={{
			border: 1,
			borderColor: tone === 'error' ? '#F1C9C4' : tone === 'warning' ? '#F3DDB8' : 'divider',
			bgcolor: tone === 'error' ? '#FDF6F5' : tone === 'warning' ? '#FFF8EC' : '#FAFBFC',
			borderRadius: '10px',
			px: 1.5,
			py: 1.25,
			fontSize: 12.5,
			lineHeight: 1.5,
			color: TEXT,
		}}
	>
		{children}
	</Box>
)

const KIND_CHIP = {
	Added: { bgcolor: '#E8F2EC', color: '#1E6B45' },
	Changed: { bgcolor: '#E8EEF8', color: 'primary.main' },
	Removed: { bgcolor: '#FBE7E5', color: '#A3271F' },
} as const

const listed = (classes: string[]) =>
	`${classes.slice(0, LISTED).map(shortName).join(', ')}${classes.length > LISTED ? ` and ${classes.length - LISTED} more` : ''}`

/** What a guideline of the batch changes in the model. */
const GuidelineChanges = ({ line }: { line: BatchLine }) => {
	if (line.check?.kind !== 'guideline') return null
	const r = line.check.result
	if (!line.replaces)
		return (
			<Figures columns={3}>
				<Figure value={r.classificationCount.toLocaleString()} label='classes' />
				<Figure value={r.propertyCount.toLocaleString()} label='properties' />
				<Figure value={r.propertySetCount.toLocaleString()} label='property sets' />
			</Figures>
		)
	const changes = [
		...r.added.items.map(c => ({ kind: 'Added' as const, c })),
		...r.changed.items.map(c => ({ kind: 'Changed' as const, c })),
		...r.removed.items.map(c => ({ kind: 'Removed' as const, c })),
	]
	const unchanged = r.classificationCount - r.added.count - r.changed.count
	return (
		<>
			<Figures columns={4}>
				<Figure value={`+${r.added.count.toLocaleString()}`} label='classes added' colour='#1E6B45' />
				<Figure value={r.changed.count.toLocaleString()} label='classes changed' />
				<Figure value={`−${r.removed.count.toLocaleString()}`} label='classes removed' colour='#A3271F' />
				<Figure value={`−${r.removedPropertyCount.toLocaleString()}`} label='properties removed' colour='#A3271F' />
			</Figures>
			{changes.length > 0 && (
				<Box component='ul' sx={{ m: 0, p: 0, listStyle: 'none', maxHeight: 260, overflowY: 'auto' }}>
					{changes.map(({ kind, c }) => (
						<Box
							component='li'
							key={`${kind}-${c.identifier}`}
							sx={{ display: 'flex', alignItems: 'center', gap: 1, py: 0.75, borderBottom: 1, borderColor: '#EEF1F6', fontSize: 12.5 }}
						>
							<Box
								component='span'
								sx={{ fontSize: 11, fontWeight: 600, px: 1, py: 0.25, borderRadius: '10px', minWidth: 58, textAlign: 'center', ...KIND_CHIP[kind] }}
							>
								{kind}
							</Box>
							<Box component='span' sx={{ fontWeight: 600, whiteSpace: 'nowrap' }}>
								{c.name || shortName(c.identifier)}
							</Box>
							<Box component='span' sx={{ color: MUTED, flex: 1, minWidth: 0, whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }} title={c.identifier}>
								{c.identifier}
							</Box>
						</Box>
					))}
				</Box>
			)}
			<Typography sx={{ fontSize: 12.5, color: MUTED, lineHeight: 1.5 }}>
				{unchanged > 0 && `${counted(unchanged, 'class is', 'classes are')} unchanged and not sent again. `}
				{line.removes.classCount + line.removes.properties > 0 &&
					'What leaves the model you confirm once for the whole batch, above Publish.'}
			</Typography>
		</>
	)
}

/** How an ontology of the batch compares with the guidelines, published and in the batch. */
const OntologyClasses = ({ line }: { line: BatchLine }) => {
	if (line.check?.kind !== 'ontology') return null
	const r = line.check.result
	const later = new Set(line.later.flatMap(entry => entry.classes))
	const nowhere = line.unknown.filter(uri => !later.has(uri))
	return (
		<>
			<Figures columns={3}>
				<Figure value={r.relationCount.toLocaleString()} label='relations' />
				<Figure value={r.predicateCount.toLocaleString()} label='predicates' />
				<Figure value={r.classUris.length.toLocaleString()} label='classes it names' />
			</Figures>
			{line.state !== 'checking' && (
				<Typography sx={{ fontSize: 13, color: TEXT, lineHeight: 1.5 }}>
					{line.unknown.length === 0
						? 'Every class it names is declared by a guideline'
						: `${counted(r.classUris.length - line.unknown.length, 'class it names is', 'classes it names are')} declared by a guideline`}
					{line.uses.length > 0 ? `, some of them by ${linesText(line.uses)} of this batch.` : '.'}
				</Typography>
			)}
			{line.later.map(entry => (
				<Note key={entry.n} tone='warning'>
					<Box component='b' sx={{ fontWeight: 600, color: '#8A4B00' }}>
						{counted(entry.classes.length, 'class', 'classes')} only with line {entry.n},
					</Box>{' '}
					which is left out: {listed(entry.classes)}. Relations with them can be used once that file is published.
				</Note>
			))}
			{nowhere.length > 0 && (
				<Note tone='warning'>
					<Box component='b' sx={{ fontWeight: 600, color: '#8A4B00' }}>
						{counted(nowhere.length, 'class', 'classes')} in no guideline:
					</Box>{' '}
					{listed(nowhere)}. Relations from or to them can never be used; usually a spelling difference between the two
					files. Publishing goes on all the same.
				</Note>
			)}
		</>
	)
}

interface BatchFileDetailsProps {
	line: BatchLine
	lines: BatchLine[]
	onRetry: () => void
}

/** The chosen line of the batch: what the file would change, or why it cannot be published. */
const BatchFileDetails = ({ line, lines, onRetry }: BatchFileDetailsProps) => {
	const kind = KIND_LABEL[line.file.kind]
	const leftOut = line.state === 'left-out'
	const others = lines.filter(other => other !== line && (other.state === 'ready' || other.state === 'note')).length
	const status =
		line.state === 'checking' ? 'BEING CHECKED' : leftOut ? (line.error ? 'NOT CHECKED' : "CAN'T BE PUBLISHED") : 'NOT PUBLISHED YET'
	const how =
		line.replaces?.by === 'identifier'
			? 'recognised by the identifier inside the file'
			: line.replaces?.by === 'iri'
				? 'recognised by the IRI the file declares'
				: line.replaces?.by === 'file name'
					? 'uploaded under the same file name before'
					: 'as chosen'

	return (
		<Paper component='section' aria-label='Chosen file' variant='outlined' sx={{ borderRadius: '12px', px: 2.5, py: 2.25, display: 'flex', flexDirection: 'column', gap: 1.5 }}>
			<Box>
				<Typography sx={{ fontSize: 11.5, fontWeight: 600, letterSpacing: '0.6px', color: leftOut ? '#A3271F' : MUTED }}>
					{kind.toUpperCase()} · {status}
				</Typography>
				<Typography component='h2' sx={{ fontSize: 17, fontWeight: 700, mt: 0.25, overflowWrap: 'anywhere' }}>
					{line.file.file.name}
				</Typography>
				<Typography sx={{ fontSize: 13, color: TEXT, mt: 0.75, lineHeight: 1.45 }}>
					{line.state === 'checking' ? (
						line.sent !== undefined ? (
							`Sent for the check: ${line.sub}.`
						) : (
							'The service reads it as the upload would, without storing anything.'
						)
					) : line.error ? (
						<>The service could not check it: {line.error}</>
					) : leftOut ? (
						<>
							Nothing of it is stored.{' '}
							{others > 0 && `The other ${counted(others, 'file')} can be published without it.`}
						</>
					) : line.replaces ? (
						<>
							Replaces{' '}
							<Box component='b' sx={{ fontWeight: 600 }}>
								{line.replaces.name}
							</Box>
							, {how}.
						</>
					) : (
						`A new ${kind.toLowerCase()}: ${line.name}.`
					)}
				</Typography>
			</Box>

			{line.error && (
				<Button variant='outlined' startIcon={<ReplayIcon />} onClick={onRetry} sx={{ alignSelf: 'flex-start' }}>
					Try again
				</Button>
			)}

			{line.issues.map((issue, index) => (
				<Box
					key={index}
					sx={{ border: 1, borderColor: '#F1C9C4', bgcolor: '#FDF6F5', borderRadius: '10px', px: 1.5, py: 1.25, display: 'flex', flexDirection: 'column', gap: 0.375 }}
				>
					<Typography sx={{ fontSize: 12, fontWeight: 600, color: '#A3271F' }}>{issue.where}</Typography>
					<Typography sx={{ fontSize: 13, lineHeight: 1.45 }}>{issue.what}</Typography>
					<Typography sx={{ fontSize: 12.5, color: MUTED, lineHeight: 1.45 }}>{issue.fix}</Typography>
				</Box>
			))}

			{leftOut &&
				line.usedBy.map(user => (
					<Note key={user.n} tone='warning'>
						<Box component='b' sx={{ fontWeight: 600, color: '#8A4B00' }}>
							Line {user.n} refers to it.
						</Box>{' '}
						{user.file} names {counted(user.classes.length, 'of its classes', 'of its classes')} ({listed(user.classes)}).
						Relations with them can be used once this file is published.
					</Note>
				))}

			{line.state === 'note' && line.file.kind === 'guideline' && <Note tone='warning'>{line.sub}.</Note>}

			{!leftOut && line.check && (line.file.kind === 'guideline' ? <GuidelineChanges line={line} /> : <OntologyClasses line={line} />)}

			{leftOut && (
				<Box sx={{ display: 'flex', gap: 1.25, alignItems: 'flex-start', fontSize: 12.5, lineHeight: 1.5, color: TEXT }}>
					<FileUploadOutlinedIcon sx={{ fontSize: 16, mt: '2px', color: 'primary.main' }} />
					<span>
						Drop the {line.error ? 'file again' : 'fixed file'}: a file named {line.file.file.name} takes this line and is checked
						again.
					</span>
				</Box>
			)}
		</Paper>
	)
}

export default BatchFileDetails
