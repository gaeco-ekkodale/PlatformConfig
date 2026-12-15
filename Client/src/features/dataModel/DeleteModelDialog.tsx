// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useState, type ReactNode } from 'react'
import {
	Box,
	Button,
	CircularProgress,
	Dialog,
	DialogActions,
	DialogContent,
	DialogTitle,
	TextField,
	Typography,
} from '@mui/material'
import FileDownloadOutlinedIcon from '@mui/icons-material/FileDownloadOutlined'
import { useQueries, useQuery } from '@tanstack/react-query'
import { GuidelineService } from '@api/guideline'
import { OntologyService } from '@api/ontology'
import { notify } from '../progress/progressBoard'
import { shortName } from './batch'
import { errorText } from '@api/errorText'
import { counted, type ModelEntry } from './modelFiles'
import { downloadModel, ontologyClassesQuery, useDeleteModel } from './useDataModel'

interface DeleteModelDialogProps {
	entry: ModelEntry
	/** The ontologies, to tell which of them name the classes that leave. */
	ontologies: ModelEntry[]
	onClose: () => void
	onDeleted: (entry: ModelEntry) => void
}

/** The most classifications that stay named by name; the rest are counted. */
const KEPT_NAMED = 8

const count = (value: number) => value.toLocaleString()

/** A row of what leaves the data model. */
const Gone = ({ what, value }: { what: string; value: string }) => (
	<Box sx={{ display: 'flex', justifyContent: 'space-between', gap: 2, fontSize: 13, lineHeight: 1.45 }}>
		<Box component='span' sx={{ color: '#3D4757' }}>
			{what}
		</Box>
		<Box component='b' sx={{ fontWeight: 600 }}>
			{value}
		</Box>
	</Box>
)

const Panel = ({ title, tone, children }: { title: string; tone?: 'error' | 'warning'; children: ReactNode }) => (
	<Box
		sx={{
			border: 1,
			borderColor: tone === 'error' ? '#F1C9C4' : tone === 'warning' ? '#F3DDB8' : 'divider',
			bgcolor: tone === 'error' ? '#FDF6F5' : tone === 'warning' ? '#FFF8EC' : undefined,
			borderRadius: '10px',
			px: 2,
			py: 1.5,
			display: 'flex',
			flexDirection: 'column',
			gap: 0.75,
		}}
	>
		<Typography
			sx={{
				fontSize: 13.5,
				fontWeight: 600,
				color: tone === 'error' ? '#A3271F' : tone === 'warning' ? '#8A4B00' : 'text.primary',
			}}
		>
			{title}
		</Typography>
		{children}
	</Box>
)

/**
 * What deleting takes out of the data model, from the service that holds it: for a guideline the
 * classifications only it declares with their properties, and those another guideline keeps; for
 * an ontology what its file declares.
 */
const useRemoval = (entry: ModelEntry) =>
	useQuery({
		queryKey: ['removal', entry.kind, entry.id],
		queryFn: async () =>
			entry.kind === 'guideline'
				? {
						kind: 'guideline' as const,
						result: await GuidelineService.getGuidelineRemoval(entry.id),
					}
				: { kind: 'ontology' as const, result: await OntologyService.getOntologyRemoval(entry.id) },
		gcTime: 0,
		retry: false,
	})

/**
 * For a guideline, how many of the classes each ontology names leave with it: the identifiers
 * that leave held against the class URIs of every ontology, both of the data model.
 */
const useNamedByOntologies = (removed: string[] | undefined, ontologies: ModelEntry[]) => {
	const classes = useQueries({ queries: removed ? ontologies.map(ontologyClassesQuery) : [] })
	if (!removed) return []
	const leaving = new Set(removed)
	return ontologies
		.map((ontology, index) => {
			const named = classes[index]?.data
			return { ontology, named: named?.length ?? 0, leaving: named?.filter(uri => leaving.has(uri)) ?? [] }
		})
		.filter(entry => entry.leaving.length > 0)
}

/** Deleting says first what goes, offers the file, and asks for the name: it cannot be undone. */
const DeleteModelDialog = ({ entry, ontologies, onClose, onDeleted }: DeleteModelDialogProps) => {
	const remove = useDeleteModel()
	const removal = useRemoval(entry)
	const [typed, setTyped] = useState('')
	const kind = entry.kind === 'guideline' ? 'guideline' : 'ontology'
	const confirmed = typed.trim() === entry.name.trim()
	const named = useNamedByOntologies(
		removal.data?.kind === 'guideline' ? (removal.data.result.removed ?? []) : undefined,
		ontologies,
	)

	const confirm = () =>
		remove.mutate(entry, {
			onSuccess: () => {
				notify({ severity: 'success', title: `The ${kind} ${entry.name} is deleted.` })
				onDeleted(entry)
			},
			onError: error => notify({ severity: 'error', title: `Delete failed: ${errorText(error)}` }),
		})

	return (
		<Dialog
			open
			onClose={remove.isPending ? undefined : onClose}
			maxWidth='sm'
			fullWidth
			slotProps={{ paper: { sx: { borderRadius: '14px' } } }}
		>
			<DialogTitle sx={{ fontSize: 20, fontWeight: 700, pb: 1 }}>
				Delete the {kind} {entry.name}?
			</DialogTitle>
			<DialogContent sx={{ display: 'flex', flexDirection: 'column', gap: 1.75 }}>
				<Typography sx={{ fontSize: 13.5, color: '#3D4757', lineHeight: 1.5 }}>
					{entry.kind === 'guideline'
						? 'Its classes leave the data model.'
						: 'The relations it declares are no longer offered.'}{' '}
					This cannot be undone.
				</Typography>
				<Panel title='Leaves the model' tone='error'>
					{removal.isPending ? (
						<CircularProgress size={20} />
					) : removal.isError ? (
						<Typography sx={{ fontSize: 13, color: '#3D4757' }}>
							What goes could not be worked out: {errorText(removal.error)}
						</Typography>
					) : removal.data.kind === 'guideline' ? (
						<>
							<Gone
								what='Classes, with their properties'
								value={count(removal.data.result.classificationCount)}
							/>
							<Gone
								what='Properties'
								value={
									removal.data.result.propertyCount == null
										? 'not recorded'
										: count(removal.data.result.propertyCount)
								}
							/>
						</>
					) : (
						<>
							<Gone what='Relations between classes' value={count(removal.data.result.relationCount)} />
							<Gone what='Predicates' value={count(removal.data.result.predicateCount)} />
							<Gone what='Classes declared' value={count(removal.data.result.classCount)} />
						</>
					)}
				</Panel>
				{removal.data?.kind === 'guideline' && removal.data.result.keptCount > 0 && (
					<Panel title='Stays'>
						<Typography sx={{ fontSize: 12.5, color: '#3D4757', lineHeight: 1.5 }}>
							{removal.data.result.kept.slice(0, KEPT_NAMED).map(shortName).join(', ')}
							{removal.data.result.keptCount > KEPT_NAMED &&
								` and ${count(removal.data.result.keptCount - KEPT_NAMED)} more`}{' '}
							{removal.data.result.keptCount === 1 ? 'is' : 'are'} declared by another guideline too and{' '}
							{removal.data.result.keptCount === 1 ? 'stays' : 'stay'}.
						</Typography>
					</Panel>
				)}
				{named.length > 0 && (
					<Panel title='Ontologies that name these classes' tone='warning'>
						{named.map(({ ontology, named: all, leaving }) => (
							<Typography key={ontology.id} sx={{ fontSize: 12.5, color: '#3D4757', lineHeight: 1.5 }}>
								<Box component='b' sx={{ fontWeight: 600, color: 'text.primary' }}>
									{ontology.name}
								</Box>{' '}
								· {count(leaving.length)} of the {counted(all, 'class', 'classes')} it names{' '}
								{leaving.length === 1 ? 'leaves' : 'leave'}; its relations with them can no longer be used.
							</Typography>
						))}
					</Panel>
				)}
				<Typography sx={{ fontSize: 12.5, color: '#5B6576', lineHeight: 1.5 }}>
					Every module that uses these classes handles their removal on its own.
				</Typography>
				<Box sx={{ display: 'flex', alignItems: 'center', gap: 1, flexWrap: 'wrap', fontSize: 13, color: '#3D4757' }}>
					<span>Keep a copy first:</span>
					<Button
						size='small'
						startIcon={<FileDownloadOutlinedIcon />}
						onClick={() =>
							downloadModel(entry).catch(error =>
								notify({ severity: 'error', title: `Download failed: ${errorText(error)}` }),
							)
						}
					>
						Download {entry.fileName}
					</Button>
				</Box>
				<TextField
					fullWidth
					size='small'
					autoFocus
					label={`Type ${entry.name} to delete it`}
					value={typed}
					onChange={event => setTyped(event.target.value)}
					onKeyDown={event => {
						if (event.key === 'Enter' && confirmed && !remove.isPending) confirm()
					}}
				/>
			</DialogContent>
			<DialogActions sx={{ px: 3, pb: 2.5 }}>
				<Button onClick={onClose} disabled={remove.isPending} sx={{ color: '#3D4757' }}>
					Cancel
				</Button>
				<Button
					variant='contained'
					color='error'
					disabled={!confirmed || remove.isPending}
					startIcon={remove.isPending ? <CircularProgress size={16} color='inherit' /> : undefined}
					onClick={confirm}
				>
					Delete {kind}
				</Button>
			</DialogActions>
		</Dialog>
	)
}

export default DeleteModelDialog
