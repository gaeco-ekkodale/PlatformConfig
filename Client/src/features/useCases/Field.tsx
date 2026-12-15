// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { Box, TextField } from '@mui/material'

/** A field of a use case: below it what is wrong on the left and its length on the right. */
const Field = ({
	label,
	value,
	max,
	onChange,
	multiline,
	placeholder,
	error,
	autoFocus,
	disabled,
}: {
	label: string
	value: string
	max: number
	onChange: (value: string) => void
	multiline?: boolean
	placeholder?: string
	/** Shown below the field in red; marks the field as wrong. */
	error?: string
	autoFocus?: boolean
	disabled?: boolean
}) => (
	<TextField
		label={label}
		size='small'
		fullWidth
		value={value}
		onChange={event => onChange(event.target.value)}
		multiline={multiline}
		minRows={multiline ? 3 : undefined}
		placeholder={placeholder}
		autoFocus={autoFocus}
		disabled={disabled}
		error={!!error}
		sx={{ bgcolor: 'background.paper' }}
		slotProps={{
			htmlInput: { maxLength: max },
			inputLabel: placeholder ? { shrink: true } : undefined,
			formHelperText: { component: 'div', sx: { mx: 0 } },
		}}
		helperText={
			<Box component='span' sx={{ display: 'flex', justifyContent: 'space-between', gap: 2 }}>
				<span role={error ? 'alert' : undefined}>{error}</span>
				<Box component='span' sx={{ color: 'text.secondary', flex: 'none' }}>
					{value.length} / {max}
				</Box>
			</Box>
		}
	/>
)

export default Field
