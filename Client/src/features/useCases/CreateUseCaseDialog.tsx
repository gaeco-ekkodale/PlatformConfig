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
	Typography,
} from '@mui/material'
import type { UseCaseDto } from '@api/usecase'
import { errorText } from '@api/errorText'
import { notify } from '../progress/progressBoard'
import { DESCRIPTION_MAX, NAME_MAX, useCaseNamed, type UseCaseItem } from './catalog'
import Field from './Field'
import { useChangeUseCase } from './useUseCases'

/**
 * A new use case. A name another use case has already, ignoring case, is marked at once and keeps Create disabled;
 * once sent, the name is no longer checked, since the list then holds the new use case itself.
 */
const CreateUseCaseDialog = ({
	useCases,
	onClose,
	onCreated,
}: {
	useCases: UseCaseItem[]
	onClose: () => void
	/** With the id the service gave it, if it answered with the use case. */
	onCreated: (id?: string) => void
}) => {
	const change = useChangeUseCase()
	const [name, setName] = useState('')
	const [description, setDescription] = useState('')
	const sameName = useCaseNamed(useCases, name)
	const taken = change.isIdle || change.isError ? sameName : undefined
	const valid = name.trim() !== '' && !taken

	const close = () => {
		if (!change.isPending) onClose()
	}

	const submit = () => {
		if (!valid || change.isPending) return
		const input = { name: name.trim(), description: description.trim() }
		change.mutate(
			{ action: 'create', input },
			{
				onSuccess: result => {
					notify({ severity: 'success', title: `The use case ${input.name} is created.` })
					onCreated((result as UseCaseDto | undefined)?.id)
				},
				onError: error => notify({ severity: 'error', title: `Not created: ${errorText(error)}` }),
			},
		)
	}

	return (
		<Dialog open onClose={close} maxWidth='sm' fullWidth slotProps={{ paper: { sx: { borderRadius: '14px' } } }}>
			<Box
				component='form'
				onSubmit={event => {
					event.preventDefault()
					submit()
				}}
			>
				<DialogTitle sx={{ fontSize: 20, fontWeight: 700, pb: 0.5 }}>New use case</DialogTitle>
				<DialogContent sx={{ display: 'flex', flexDirection: 'column', gap: 1.5 }}>
					<Typography variant='body2' sx={{ color: '#3D4757', lineHeight: 1.5 }}>
						The context data is seen and edited in. Apps read and write only the data of the use cases they are
						assigned to.
					</Typography>
					<Box sx={{ display: 'flex', flexDirection: 'column', gap: 1.5, pt: 1 }}>
						<Field
							label='Name'
							value={name}
							max={NAME_MAX}
							autoFocus
							onChange={setName}
							error={taken ? `“${taken.name}” exists already.` : undefined}
						/>
						<Field
							label='Description (optional)'
							multiline
							value={description}
							max={DESCRIPTION_MAX}
							placeholder='What it is for and which data belongs in it'
							onChange={setDescription}
						/>
					</Box>
				</DialogContent>
				<DialogActions sx={{ px: 3, pb: 2.5 }}>
					<Button onClick={close} disabled={change.isPending} sx={{ color: '#3D4757' }}>
						Cancel
					</Button>
					<Button
						type='submit'
						variant='contained'
						disabled={!valid || change.isPending}
						startIcon={change.isPending ? <CircularProgress size={16} color='inherit' /> : undefined}
					>
						Create use case
					</Button>
				</DialogActions>
			</Box>
		</Dialog>
	)
}

export default CreateUseCaseDialog
