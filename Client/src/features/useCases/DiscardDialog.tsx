// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { Button, Dialog, DialogActions, DialogContent, DialogTitle, Typography } from '@mui/material'

/** Asked before leaving a use case whose changes are not saved yet. */
const DiscardDialog = ({ name, onKeep, onDiscard }: { name: string; onKeep: () => void; onDiscard: () => void }) => (
	<Dialog open onClose={onKeep} maxWidth='xs' fullWidth slotProps={{ paper: { sx: { borderRadius: '14px' } } }}>
		<DialogTitle sx={{ fontSize: 20, fontWeight: 700, pb: 1 }}>Discard your changes?</DialogTitle>
		<DialogContent>
			<Typography variant='body2' sx={{ color: '#3D4757', overflowWrap: 'anywhere' }}>
				The changes to {name} are not saved yet.
			</Typography>
		</DialogContent>
		<DialogActions sx={{ px: 3, pb: 2.5 }}>
			<Button color='error' onClick={onDiscard}>
				Discard changes
			</Button>
			<Button variant='contained' autoFocus onClick={onKeep}>
				Keep editing
			</Button>
		</DialogActions>
	</Dialog>
)

export default DiscardDialog
