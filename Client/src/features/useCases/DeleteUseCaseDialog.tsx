// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useState } from 'react'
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
import { errorText } from '@api/errorText'
import { notify } from '../progress/progressBoard'
import type { AppRow } from '../apps/appRows'
import type { UseCaseItem } from './catalog'
import { useChangeUseCase } from './useUseCases'

const Consequence = ({ children }: { children: string }) => (
	<Box component='li' sx={{ fontSize: 13, color: '#3D4757', lineHeight: 1.5 }}>
		{children}
	</Box>
)

/**
 * Deleting a use case says first what goes with it and asks for the name: it cannot be undone. The apps listed are
 * those assigned to it by name; apps with all use cases keep theirs.
 */
const DeleteUseCaseDialog = ({
	useCase,
	assigned,
	onClose,
	onDeleted,
}: {
	useCase: UseCaseItem
	/** The apps it is assigned to by name; undefined when the apps are not known. */
	assigned?: AppRow[]
	onClose: () => void
	onDeleted: () => void
}) => {
	const change = useChangeUseCase()
	const [typed, setTyped] = useState('')
	const confirmed = typed.trim() === useCase.name.trim()

	const confirm = () =>
		change.mutate(
			{ action: 'delete', id: useCase.id },
			{
				onSuccess: () => {
					notify({ severity: 'success', title: `The use case ${useCase.name} is deleted.` })
					onDeleted()
				},
				onError: error => notify({ severity: 'error', title: `Delete failed: ${errorText(error)}` }),
			},
		)

	return (
		<Dialog
			open
			onClose={change.isPending ? undefined : onClose}
			maxWidth='sm'
			fullWidth
			slotProps={{ paper: { sx: { borderRadius: '14px' } } }}
		>
			<DialogTitle sx={{ fontSize: 20, fontWeight: 700, pb: 1 }}>Delete the use case {useCase.name}?</DialogTitle>
			<DialogContent sx={{ display: 'flex', flexDirection: 'column', gap: 1.75 }}>
				<Box
					sx={{
						border: 1,
						borderColor: '#F1C9C4',
						bgcolor: '#FDF6F5',
						borderRadius: '10px',
						px: 2,
						py: 1.5,
					}}
				>
					<Typography sx={{ fontSize: 13.5, fontWeight: 600, color: '#A3271F', mb: 0.5 }}>
						This cannot be undone
					</Typography>
					<Box component='ul' sx={{ m: 0, pl: 2.25 }}>
						<Consequence>The state topic of the use case is cleared.</Consequence>
						<Consequence>The data delivered through this use case is withdrawn from the apps that use it.</Consequence>
						<Consequence>Its access rights are deleted.</Consequence>
						<Consequence>Apps assigned to it lose the assignment.</Consequence>
					</Box>
				</Box>
				{assigned && assigned.length > 0 && (
					<Typography sx={{ fontSize: 13, color: '#3D4757', lineHeight: 1.5 }}>
						Assigned to it:{' '}
						<Box component='b' sx={{ fontWeight: 600, color: 'text.primary' }}>
							{assigned.map(row => row.name).join(', ')}
						</Box>
						.
					</Typography>
				)}
				<TextField
					fullWidth
					size='small'
					autoFocus
					label={`Type ${useCase.name} to delete it`}
					value={typed}
					onChange={event => setTyped(event.target.value)}
					onKeyDown={event => {
						if (event.key === 'Enter' && confirmed && !change.isPending) confirm()
					}}
				/>
			</DialogContent>
			<DialogActions sx={{ px: 3, pb: 2.5 }}>
				<Button onClick={onClose} disabled={change.isPending} sx={{ color: '#3D4757' }}>
					Cancel
				</Button>
				<Button
					variant='contained'
					color='error'
					disabled={!confirmed || change.isPending}
					startIcon={change.isPending ? <CircularProgress size={16} color='inherit' /> : undefined}
					onClick={confirm}
				>
					Delete use case
				</Button>
			</DialogActions>
		</Dialog>
	)
}

export default DeleteUseCaseDialog
