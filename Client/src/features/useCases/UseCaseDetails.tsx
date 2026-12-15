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
import { Box, Button, Chip, CircularProgress, Paper, Typography } from '@mui/material'
import ContentCopyIcon from '@mui/icons-material/ContentCopy'
import DeleteOutlinedIcon from '@mui/icons-material/DeleteOutlined'
import EditOutlinedIcon from '@mui/icons-material/EditOutlined'
import { formatDate } from '../dataModel/modelFiles'
import { errorText } from '@api/errorText'
import { notify } from '../progress/progressBoard'
import { DESCRIPTION_MAX, NAME_MAX, useCaseNamed, type UseCaseItem } from './catalog'
import Field from './Field'
import { Initial } from './UseCaseList'
import { useChangeUseCase } from './useUseCases'

export const Section = ({ title, hint, children }: { title: string; hint?: string; children: ReactNode }) => (
	<Box sx={{ pt: 1.75, mt: 1.75, borderTop: 1, borderColor: '#EEF1F6' }}>
		<Typography sx={{ fontSize: 12, fontWeight: 600, color: 'text.secondary', mb: hint ? 0.25 : 0.75 }}>
			{title}
		</Typography>
		{hint && (
			<Typography variant='caption' color='text.secondary' component='div' sx={{ mb: 0.75 }}>
				{hint}
			</Typography>
		)}
		{children}
	</Box>
)

const Fact = ({ label, children }: { label: string; children: ReactNode }) => (
	<Box sx={{ display: 'flex', gap: 2, py: 0.5 }}>
		<Typography variant='body2' color='text.secondary' sx={{ width: 100, flex: 'none' }}>
			{label}
		</Typography>
		<Box sx={{ minWidth: 0, flex: 1 }}>{children}</Box>
	</Box>
)

/** Who did something and when, as far as the service recorded it. */
const stampText = (who?: string | null, when?: string | null) =>
	[who, when ? formatDate(when) : undefined].filter(Boolean).join(' · ')

/**
 * The chosen use case beside the list: name, description, the apps that have it, and its record. An admin edits name
 * and description in place and deletes it here.
 */
const UseCaseDetails = ({
	useCase,
	useCases,
	mayChange,
	apps,
	onUnsavedChange,
	onDelete,
}: {
	useCase: UseCaseItem
	useCases: UseCaseItem[]
	/** Whether the user may edit and delete it. */
	mayChange: boolean
	/** The section with the apps that have it. */
	apps?: ReactNode
	/** Told whenever the fields come to differ from the saved use case, or no longer do. */
	onUnsavedChange: (unsaved: boolean) => void
	onDelete: () => void
}) => {
	const change = useChangeUseCase()
	const [editing, setEditing] = useState(false)
	const [name, setName] = useState(useCase.name)
	const [description, setDescription] = useState(useCase.description)

	const differs = (nextName: string, nextDescription: string) =>
		nextName.trim() !== useCase.name || nextDescription.trim() !== useCase.description
	const unsaved = editing && differs(name, description)
	const taken = useCaseNamed(useCases, name, useCase.id)
	const valid = name.trim() !== '' && !taken

	const edit = (nextName: string, nextDescription: string) => {
		setName(nextName)
		setDescription(nextDescription)
		onUnsavedChange(differs(nextName, nextDescription))
	}

	const startEditing = () => {
		setName(useCase.name)
		setDescription(useCase.description)
		setEditing(true)
	}

	const stopEditing = () => {
		setEditing(false)
		onUnsavedChange(false)
	}

	const save = () => {
		if (!unsaved) return stopEditing()
		if (!valid || change.isPending) return
		const input = { name: name.trim(), description: description.trim() }
		change.mutate(
			{ action: 'update', id: useCase.id, input },
			{
				onSuccess: () => {
					notify({ severity: 'success', title: `The use case ${input.name} is saved.` })
					stopEditing()
				},
				onError: error => notify({ severity: 'error', title: `Not saved: ${errorText(error)}` }),
			},
		)
	}

	const copyId = async () => {
		try {
			await navigator.clipboard.writeText(useCase.id)
			notify({ severity: 'success', title: 'ID copied.' })
		} catch {
			notify({ severity: 'error', title: 'The ID could not be copied.' })
		}
	}

	const created = stampText(useCase.createdBy, useCase.createdAt)
	const changed = stampText(useCase.updatedBy, useCase.updatedAt)

	return (
		<Paper variant='outlined' sx={{ borderRadius: '12px', px: 2.5, py: 2.25 }}>
			<Box sx={{ display: 'flex', alignItems: 'flex-start', gap: 1.5 }}>
				<Initial name={editing ? name.trim() : useCase.name} chosen size={44} />
				<Box sx={{ flex: 1, minWidth: 0 }}>
					<Typography sx={{ fontSize: 11.5, fontWeight: 600, letterSpacing: '0.6px', color: 'text.secondary' }}>
						{editing ? 'EDITING USE CASE' : 'USE CASE'}
					</Typography>
					<Typography component='h2' sx={{ fontSize: 18, fontWeight: 700, lineHeight: 1.3, overflowWrap: 'anywhere' }}>
						{useCase.name}
					</Typography>
				</Box>
				{mayChange && !editing && (
					<Button
						size='small'
						variant='outlined'
						startIcon={<EditOutlinedIcon />}
						onClick={startEditing}
						sx={{ flex: 'none' }}
					>
						Edit
					</Button>
				)}
				{unsaved && <Chip size='small' color='warning' variant='outlined' label='Unsaved changes' />}
			</Box>

			{editing ? (
				<Box
					component='form'
					aria-label={`Editing use case ${useCase.name}`}
					onSubmit={event => {
						event.preventDefault()
						save()
					}}
					sx={{ display: 'flex', flexDirection: 'column', gap: 1.5, mt: 2.25 }}
				>
					<Field
						label='Name'
						value={name}
						max={NAME_MAX}
						autoFocus
						disabled={change.isPending}
						onChange={value => edit(value, description)}
						error={taken ? `“${taken.name}” exists already.` : !name.trim() ? 'A use case needs a name.' : undefined}
					/>
					<Field
						label='Description (optional)'
						multiline
						value={description}
						max={DESCRIPTION_MAX}
						disabled={change.isPending}
						placeholder='What it is for and which data belongs in it'
						onChange={value => edit(name, value)}
					/>
					<Box sx={{ display: 'flex', justifyContent: 'flex-end', gap: 1 }}>
						<Button onClick={stopEditing} disabled={change.isPending} sx={{ color: '#3D4757' }}>
							Cancel
						</Button>
						<Button
							type='submit'
							variant='contained'
							disabled={(unsaved && !valid) || change.isPending}
							startIcon={change.isPending ? <CircularProgress size={16} color='inherit' /> : undefined}
						>
							Save
						</Button>
					</Box>
				</Box>
			) : (
				<Typography
					variant='body2'
					sx={{
						mt: 1.5,
						lineHeight: 1.6,
						overflowWrap: 'anywhere',
						whiteSpace: 'pre-line',
						...(useCase.description ? { color: '#3D4757' } : { color: '#9AA3B2', fontStyle: 'italic' }),
					}}
				>
					{useCase.description || 'No description'}
				</Typography>
			)}

			{apps}

			<Section title='Record'>
				<Fact label='ID'>
					<Typography
						variant='body2'
						sx={{ fontFamily: 'ui-monospace, SFMono-Regular, Consolas, monospace', fontSize: 12.5, wordBreak: 'break-all' }}
					>
						{useCase.id}
					</Typography>
					<Button
						size='small'
						variant='outlined'
						startIcon={<ContentCopyIcon sx={{ fontSize: '14px !important' }} />}
						onClick={copyId}
						sx={{ mt: 0.75, minHeight: 0, py: 0.25, fontSize: 12 }}
					>
						Copy ID
					</Button>
				</Fact>
				{created && (
					<Fact label='Created'>
						<Typography variant='body2'>{created}</Typography>
					</Fact>
				)}
				{changed && (
					<Fact label='Last changed'>
						<Typography variant='body2'>{changed}</Typography>
					</Fact>
				)}
				<Typography variant='caption' color='text.secondary' component='div' sx={{ mt: 0.5 }}>
					Renaming changes no data and no rights: they refer to the ID.
				</Typography>
			</Section>

			{mayChange && !editing && (
				<Box sx={{ display: 'flex', alignItems: 'center', gap: 1.5, pt: 1.75, mt: 1.75, borderTop: 1, borderColor: '#EEF1F6' }}>
					<Typography variant='caption' color='text.secondary' sx={{ flex: 1, lineHeight: 1.45 }}>
						Deleting removes it for everyone: its data, its access rights and the assignments of the apps.
					</Typography>
					<Button
						size='small'
						variant='outlined'
						color='error'
						startIcon={<DeleteOutlinedIcon />}
						onClick={onDelete}
						sx={{ flex: 'none' }}
					>
						Delete
					</Button>
				</Box>
			)}
		</Paper>
	)
}

export default UseCaseDetails
