// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useRef, type ReactNode } from 'react'
import { Box, IconButton, Paper, Tooltip, Typography } from '@mui/material'
import DeleteOutlinedIcon from '@mui/icons-material/DeleteOutlined'
import FileDownloadOutlinedIcon from '@mui/icons-material/FileDownloadOutlined'
import SyncIcon from '@mui/icons-material/Sync'
import { notify } from '../progress/progressBoard'
import { errorText } from '@api/errorText'
import {
	KIND_EXTENSIONS,
	KIND_LABEL,
	formatDate,
	formatSize,
	ownerText,
	type ModelEntry,
	type OntologyCoverage,
} from './modelFiles'
import { downloadModel } from './useDataModel'

interface ModelDetailsProps {
	entry: ModelEntry
	/** Whether the user may replace and delete it; everyone may download it. */
	mayChange: boolean
	/** A new file for it, which goes into the batch. */
	onReplace: (entry: ModelEntry, file: File) => void
	onDelete: (entry: ModelEntry) => void
	/** For an ontology, how far it covers the classifications of the guidelines. */
	coverage?: OntologyCoverage
}

/** One figure of what the file declares. */
const Figure = ({ value, label }: { value?: number; label: string }) => (
	<Box sx={{ px: 1.5, py: 1.25, borderRadius: '10px', bgcolor: '#F5F7FA', minWidth: 0 }}>
		<Typography sx={{ fontSize: 18, fontWeight: 700, lineHeight: 1.2 }}>
			{value === undefined ? '-' : value.toLocaleString()}
		</Typography>
		<Typography variant='caption' color='text.secondary' sx={{ lineHeight: 1.3, display: 'block' }}>
			{label}
		</Typography>
	</Box>
)

const Fact = ({ label, value }: { label: string; value: string }) => (
	<Box sx={{ display: 'flex', gap: 2, py: 0.5 }}>
		<Typography variant='body2' color='text.secondary' sx={{ width: 110, flex: 'none' }}>
			{label}
		</Typography>
		<Typography variant='body2' sx={{ minWidth: 0, overflowWrap: 'anywhere' }}>
			{value}
		</Typography>
	</Box>
)

/** One action of the entry, as an icon. */
const Action = ({ title, colour, onClick, children }: { title: string; colour?: 'primary' | 'error'; onClick: () => void; children: ReactNode }) => (
	<Tooltip title={title}>
		<IconButton
			aria-label={title}
			onClick={onClick}
			sx={{
				width: 36,
				height: 36,
				border: 1,
				borderRadius: 2,
				borderColor: colour === 'error' ? '#F1C9C4' : '#D5DAE3',
				color: colour === 'error' ? '#A3271F' : colour === 'primary' ? 'primary.main' : '#3D4757',
			}}
		>
			{children}
		</IconButton>
	</Tooltip>
)

/** The chosen guideline or ontology: its file, and what can be done with it. */
const ModelDetails = ({ entry, mayChange, onReplace, onDelete, coverage }: ModelDetailsProps) => {
	const input = useRef<HTMLInputElement>(null)

	const download = async () => {
		try {
			await downloadModel(entry)
		} catch (error) {
			notify({ severity: 'error', title: `Download failed: ${errorText(error)}` })
		}
	}

	return (
		<Paper variant='outlined' sx={{ borderRadius: '12px', px: 2.5, py: 2.25 }}>
			<Box sx={{ display: 'flex', alignItems: 'flex-start', gap: 1 }}>
				<Box sx={{ flex: 1, minWidth: 0 }}>
					<Typography sx={{ fontSize: 11.5, fontWeight: 600, letterSpacing: '0.6px', color: 'text.secondary' }}>
						{KIND_LABEL[entry.kind].toUpperCase()}
					</Typography>
					<Typography component='h2' sx={{ fontSize: 18, fontWeight: 700, lineHeight: 1.3, overflowWrap: 'anywhere' }}>
						{entry.name}
					</Typography>
				</Box>
				{mayChange && (
					<>
						<input
							ref={input}
							type='file'
							hidden
							accept={KIND_EXTENSIONS[entry.kind].join(',')}
							onChange={event => {
								const file = event.target.files?.[0]
								if (file) onReplace(entry, file)
								event.target.value = ''
							}}
						/>
						<Action title='Replace with a new file' colour='primary' onClick={() => input.current?.click()}>
							<SyncIcon fontSize='small' />
						</Action>
					</>
				)}
				<Action title='Download the file' onClick={download}>
					<FileDownloadOutlinedIcon fontSize='small' />
				</Action>
				{mayChange && (
					<Action title={`Delete ${entry.name}`} colour='error' onClick={() => onDelete(entry)}>
						<DeleteOutlinedIcon fontSize='small' />
					</Action>
				)}
			</Box>
			<Box
				sx={{ display: 'grid', gridTemplateColumns: 'repeat(3, minmax(0, 1fr))', gap: 1, mt: 2 }}
			>
				{entry.kind === 'guideline' ? (
					<>
						<Figure
							value={
								entry.declares?.kind === 'guideline' ? entry.declares.classifications : undefined
							}
							label='classes'
						/>
						<Figure
							value={entry.declares?.kind === 'guideline' ? entry.declares.properties : undefined}
							label='properties'
						/>
						<Figure
							value={entry.declares?.kind === 'guideline' ? entry.declares.propertySets : undefined}
							label='property sets'
						/>
					</>
				) : (
					<>
						<Figure
							value={entry.declares?.kind === 'ontology' ? entry.declares.relations : undefined}
							label='relations'
						/>
						<Figure
							value={entry.declares?.kind === 'ontology' ? entry.declares.predicates : undefined}
							label='predicates'
						/>
						<Figure
							value={entry.declares?.kind === 'ontology' ? entry.declares.classes : undefined}
							label='classes'
						/>
					</>
				)}
			</Box>
			{!entry.declares && (
				<Typography variant='caption' color='text.secondary' sx={{ display: 'block', mt: 0.75 }}>
					Not counted yet - the service counts it shortly, or on the next upload.
				</Typography>
			)}
			{coverage && (
				<Typography variant='body2' sx={{ mt: 1.25 }}>
					Relates {coverage.covered.toLocaleString()} of the {coverage.of.toLocaleString()} classes
					the guidelines declare.
					{coverage.unknown > 0 && (
						<Box component='span' sx={{ color: 'warning.dark' }}>
							{' '}
							{coverage.unknown.toLocaleString()}{' '}
							{coverage.unknown === 1 ? 'class it names is' : 'classes it names are'} declared by no
							guideline.
						</Box>
					)}
				</Typography>
			)}
			<Box sx={{ mt: 1.5 }}>
				<Fact label='File' value={`${entry.fileName} · ${formatSize(entry.size)}`} />
				<Fact label={entry.kind === 'guideline' ? 'Identifier' : 'ID'} value={entry.id} />
				{entry.iri && <Fact label='IRI' value={entry.iri} />}
				<Fact label='Owner' value={ownerText(entry)} />
				<Fact label='Uploaded' value={formatDate(entry.createdAt)} />
				<Fact label='Last changed' value={formatDate(entry.updatedAt)} />
			</Box>
		</Paper>
	)
}

export default ModelDetails
