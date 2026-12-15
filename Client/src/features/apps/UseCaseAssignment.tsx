// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useMemo, useRef, useState } from 'react'
import { Autocomplete, Box, Chip, CircularProgress, Link, TextField, Typography } from '@mui/material'
import type { AppClientStatus } from '@api/platformconfig/apps'
import { assignmentOf, assignmentStateOf } from '@api/platformconfig/useCases'
import { namesOf, type UseCaseItem } from '../useCases/catalog'
import {
	assignmentOfChips,
	chipKey,
	chipLabel,
	chipOptions,
	chipsOf,
	nextChips,
	NOT_SET_TEXT,
	type UseCaseChip,
} from './useCaseChips'
import { useSaveAssignment } from './useApps'

/**
 * Which use cases a Kafka client may read and write, as chips: "All use cases" or single use cases. An admin adds
 * them from the list and removes them; each change is saved at once. No chip: not set, the app gets no use case.
 */
const UseCaseAssignment = ({
	client,
	useCases,
	isAdmin,
	label,
	onOpenUseCases,
}: {
	client: AppClientStatus
	useCases: UseCaseItem[]
	isAdmin: boolean
	/** The client id, when the app has more than one Kafka client. */
	label?: string
	onOpenUseCases: () => void
}) => {
	const saved = assignmentOf(client)
	const state = assignmentStateOf(client)
	const save = useSaveAssignment()
	// The chips of the last change until the apps are read again; only the latest change clears them.
	const [pending, setPending] = useState<UseCaseChip[]>()
	const changes = useRef(0)
	const names = useMemo(() => namesOf(useCases), [useCases])
	const options = useMemo(() => chipOptions(useCases.map(item => item.id)), [useCases])

	if (!saved || !state)
		return (
			<Box sx={{ py: 0.5 }}>
				{label && <Typography sx={{ fontSize: 13, fontWeight: 600 }}>{label}</Typography>}
				<Typography variant='body2'>—</Typography>
				<Typography variant='caption' color='text.secondary' component='div'>
					The PlatformConfig Server reports no use case assignment yet, so it cannot be changed here.
				</Typography>
			</Box>
		)

	const value = pending ?? chipsOf(saved, state.assigned || state.fixed)
	const readOnly = !isAdmin || state.fixed
	const change = (next: UseCaseChip[]) => {
		const chips = nextChips(value, next)
		const id = ++changes.current
		setPending(chips)
		save.mutate(
			{ clientId: client.clientId, assignment: assignmentOfChips(chips) },
			{ onSettled: () => id === changes.current && setPending(undefined) },
		)
	}

	const helper = state.fixed
		? 'The event router always reads every use case.'
		: value.length === 0
			? NOT_SET_TEXT
			: undefined

	return (
		<Box sx={{ py: 0.5 }}>
			{label && <Typography sx={{ fontSize: 13, fontWeight: 600, mb: 0.5 }}>{label}</Typography>}
			<Autocomplete
				multiple
				size='small'
				options={options}
				value={value}
				onChange={(_event, next) => change(next)}
				readOnly={readOnly}
				disableClearable={readOnly}
				filterSelectedOptions
				isOptionEqualToValue={(option, chosen) => chipKey(option) === chipKey(chosen)}
				getOptionLabel={chip => chipLabel(chip, names)}
				noOptionsText={
					useCases.length === 0 ? (
						<>
							No use case exists yet.{' '}
							<Link component='button' variant='body2' onClick={onOpenUseCases} sx={{ verticalAlign: 'baseline' }}>
								Create one
							</Link>
						</>
					) : (
						'No other use case'
					)
				}
				renderOption={({ key, ...props }, chip) => (
					<Box component='li' key={key} {...props}>
						<Typography variant='body2' sx={{ fontWeight: chip.kind === 'all' ? 600 : undefined }}>
							{chipLabel(chip, names)}
						</Typography>
					</Box>
				)}
				renderValue={(chips, getItemProps) =>
					chips.map((chip, index) => {
						const { key, ...itemProps } = getItemProps({ index })
						const unknown = chip.kind === 'useCase' && !names.has(chip.id)
						return (
							<Chip
								key={key}
								{...itemProps}
								size='small'
								variant={chip.kind === 'all' ? 'filled' : 'outlined'}
								color={chip.kind === 'all' ? 'primary' : unknown ? 'warning' : 'default'}
								label={chipLabel(chip, names)}
							/>
						)
					})
				}
				renderInput={params => (
					<TextField
						{...params}
						placeholder={readOnly ? undefined : value.length === 0 ? 'Add use cases' : undefined}
						helperText={
							(helper || save.isPending) && (
								<Box component='span' sx={{ display: 'inline-flex', alignItems: 'center', gap: 0.75 }}>
									{save.isPending && <CircularProgress size={10} color='inherit' />}
									{save.isPending ? 'Saving…' : helper}
								</Box>
							)
						}
					/>
				)}
			/>
		</Box>
	)
}

export default UseCaseAssignment
