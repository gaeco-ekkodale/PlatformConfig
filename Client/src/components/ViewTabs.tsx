// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { Tab, Tabs } from '@mui/material'
import type { View } from './viewParams'

/** The views of the module, in the header beside its name. */
const ViewTabs = ({ value, onChange }: { value: View; onChange: (view: View) => void }) => (
	<Tabs
		value={value}
		onChange={(_, next: View) => onChange(next)}
		sx={{
			minHeight: 60,
			'& .MuiTab-root': { minHeight: 60, textTransform: 'none', fontWeight: 600, fontSize: 14, px: 1.5 },
		}}
	>
		<Tab value='usecases' label='Use cases' />
		<Tab value='apps' label='Apps' />
		<Tab value='model' label='Data model' />
	</Tabs>
)

export default ViewTabs
