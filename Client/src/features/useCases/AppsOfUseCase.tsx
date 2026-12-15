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
	Chip,
	CircularProgress,
	IconButton,
	Link,
	MenuItem,
	TextField,
	Tooltip,
	Typography,
} from '@mui/material'
import CloseIcon from '@mui/icons-material/Close'
import type { AppRow } from '../apps/appRows'
import { useSaveAssignment } from '../apps/useApps'
import { Section } from './UseCaseDetails'
import { appsOfUseCase, withUseCase, withoutUseCase, type ClientUseCase } from './useCaseApps'

/** What is known of the apps: only admins read them, and the server may not report assignments yet. */
export type AppsState =
	| { kind: 'adminOnly' }
	| { kind: 'loading' }
	| { kind: 'error'; message: string }
	| { kind: 'unsupported' }
	| { kind: 'ready'; rows: AppRow[] }

const Hint = ({ children }: { children: ReactNode }) => (
	<Typography variant='caption' color='text.secondary' component='div'>
		{children}
	</Typography>
)

/**
 * The apps that may read and write the use case on Kafka: assigned to it, or with all use cases. An admin adds it to
 * the Kafka client of an app or takes it away; an app with all use cases is changed in the app.
 */
const AppsOfUseCase = ({
	useCaseId,
	useCaseName,
	state,
	mayChange,
	onOpenApp,
}: {
	useCaseId: string
	useCaseName: string
	state: AppsState
	mayChange: boolean
	onOpenApp: (row: AppRow) => void
}) => {
	const save = useSaveAssignment()
	const [adding, setAdding] = useState('')
	const busyClient = save.isPending ? save.variables?.clientId : undefined

	const body = () => {
		switch (state.kind) {
			case 'adminOnly':
				return <Hint>Only admins see which apps use it.</Hint>
			case 'loading':
				return <CircularProgress size={18} />
			case 'error':
				return <Hint>The apps could not be loaded: {state.message}</Hint>
			case 'unsupported':
				return (
					<>
						<Typography variant='body2'>—</Typography>
						<Hint>The PlatformConfig Server reports no use case assignment yet, so it cannot be changed here.</Hint>
					</>
				)
		}

		const { having, addable } = appsOfUseCase(state.rows, useCaseId)
		const chosen = addable.find(entry => entry.client.clientId === adding)

		const remove = (client: ClientUseCase) =>
			save.mutate({ clientId: client.clientId, assignment: withoutUseCase(client.assignment, useCaseId) })

		const add = () => {
			if (!chosen) return
			save.mutate(
				{ clientId: chosen.client.clientId, assignment: withUseCase(chosen.client.assignment, useCaseId) },
				{ onSuccess: () => setAdding('') },
			)
		}

		return (
			<>
				{having.length === 0 ? (
					<Typography variant='body2' color='text.secondary'>
						No app has it yet.
					</Typography>
				) : (
					<Box component='ul' sx={{ m: 0, p: 0, listStyle: 'none' }}>
						{having.map(({ row, clients }) => {
							const own = clients.filter(client => client.has !== 'none')
							const several = clients.length > 1
							return (
								<Box
									component='li'
									key={row.key}
									sx={{ py: 0.75, '&:not(:last-of-type)': { borderBottom: 1, borderColor: '#F2F4F7' } }}
								>
									<Box sx={{ display: 'flex', alignItems: 'center', gap: 1, minWidth: 0 }}>
										<Link
											component='button'
											variant='body2'
											onClick={() => onOpenApp(row)}
											sx={{ fontWeight: 600, textAlign: 'left', minWidth: 0, overflowWrap: 'anywhere' }}
										>
											{row.name}
										</Link>
										{!several && own[0].has === 'all' && (
											<Chip size='small' variant='outlined' label='All use cases' />
										)}
										<Box sx={{ flex: 1 }} />
										{!several && own[0].has === 'assigned' && mayChange && (
											<RemoveButton
												label={`Remove ${useCaseName} from ${row.name}`}
												busy={busyClient === own[0].clientId}
												disabled={save.isPending}
												onClick={() => remove(own[0])}
											/>
										)}
									</Box>
									{several &&
										own.map(client => (
											<Box key={client.clientId} sx={{ display: 'flex', alignItems: 'center', gap: 1, pl: 1.5 }}>
												<Typography variant='caption' color='text.secondary' noWrap sx={{ minWidth: 0 }}>
													{client.clientId}
												</Typography>
												{client.has === 'all' && <Chip size='small' variant='outlined' label='All use cases' />}
												<Box sx={{ flex: 1 }} />
												{client.has === 'assigned' && mayChange && (
													<RemoveButton
														label={`Remove ${useCaseName} from ${client.clientId}`}
														busy={busyClient === client.clientId}
														disabled={save.isPending}
														onClick={() => remove(client)}
													/>
												)}
											</Box>
										))}
									{mayChange && own.some(client => client.has === 'all') && (
										<Hint>
											It has all use cases, so it cannot lose this one here.{' '}
											<Link component='button' variant='caption' onClick={() => onOpenApp(row)} sx={{ verticalAlign: 'baseline' }}>
												Change it in the app
											</Link>
										</Hint>
									)}
								</Box>
							)
						})}
					</Box>
				)}
				{mayChange && addable.length > 0 && (
					<Box sx={{ display: 'flex', alignItems: 'center', gap: 1, mt: 1.25 }}>
						<TextField
							select
							size='small'
							label='Add an app'
							value={chosen ? adding : ''}
							onChange={event => setAdding(event.target.value)}
							disabled={save.isPending}
							sx={{ flex: 1, minWidth: 0, bgcolor: 'background.paper' }}
						>
							{addable.map(entry => (
								<MenuItem key={entry.client.clientId} value={entry.client.clientId}>
									{entry.label}
								</MenuItem>
							))}
						</TextField>
						<Button
							variant='outlined'
							disabled={!chosen || save.isPending}
							startIcon={chosen && busyClient === chosen.client.clientId ? <CircularProgress size={14} /> : undefined}
							onClick={add}
						>
							Add
						</Button>
					</Box>
				)}
			</>
		)
	}

	return (
		<Section title='Apps' hint='Which apps may read and write it on Kafka.'>
			{body()}
		</Section>
	)
}

const RemoveButton = ({
	label,
	busy,
	disabled,
	onClick,
}: {
	label: string
	busy: boolean
	disabled: boolean
	onClick: () => void
}) => (
	<Tooltip title={label}>
		<span>
			<IconButton size='small' aria-label={label} disabled={disabled} onClick={onClick} sx={{ color: '#A3271F' }}>
				{busy ? <CircularProgress size={14} /> : <CloseIcon fontSize='small' />}
			</IconButton>
		</span>
	</Tooltip>
)

export default AppsOfUseCase
