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
import { Box, Divider, Typography } from '@mui/material'

/** The bar on top of every view: the module's name, the views, and the actions of the view on the right. */
const PageHeader = ({ nav, children }: { nav?: ReactNode; children?: ReactNode }) => (
	<Box
		component='header'
		sx={{
			position: 'sticky',
			top: 0,
			zIndex: 2,
			display: 'flex',
			alignItems: 'center',
			gap: 1.5,
			height: 60,
			px: 2,
			bgcolor: 'background.paper',
			borderBottom: 1,
			borderColor: 'divider',
		}}
	>
		<Typography component='span' sx={{ fontSize: 18, fontWeight: 700, whiteSpace: 'nowrap' }}>
			Platform Config
		</Typography>
		<Divider orientation='vertical' flexItem sx={{ my: 2 }} />
		{nav}
		<Box sx={{ flex: 1 }} />
		{children}
	</Box>
)

export default PageHeader
