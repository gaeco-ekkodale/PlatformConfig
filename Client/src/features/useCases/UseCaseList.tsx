// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { alpha, Box, Button, ButtonBase, Paper, Typography } from '@mui/material'
import { primaryTint } from '../../styles/theme'
import { formatDay, type UseCaseItem } from './catalog'

/** Use case, apps, last changed - the columns of the list; apps only where they are known. */
const columns = (withApps: boolean) => ({
	xs: '36px minmax(0, 1fr)',
	md: withApps ? '36px minmax(0, 1.3fr) minmax(0, 1fr) 110px' : '36px minmax(0, 1fr) 110px',
})

/** The first letter of the name on a tile in the host's primary colour, filled when chosen. */
export const Initial = ({ name, chosen, size = 36 }: { name: string; chosen?: boolean; size?: number }) => (
	<Box
		component='span'
		sx={theme => ({
			width: size,
			height: size,
			flex: 'none',
			borderRadius: `${Math.round(size / 4)}px`,
			display: 'grid',
			placeItems: 'center',
			fontSize: Math.round(size * 0.4),
			fontWeight: 700,
			bgcolor: chosen ? 'primary.main' : alpha(theme.palette.primary.main, 0.09),
			color: chosen ? 'primary.contrastText' : 'primary.main',
		})}
	>
		{(name || '?').charAt(0).toUpperCase()}
	</Box>
)

/**
 * The use cases as rows of name and description, the apps that have each and when each last changed; the chosen one
 * marked, one with unsaved changes with a dot.
 */
const UseCaseList = ({
	items,
	selectedId,
	unsavedId,
	appsOf,
	search,
	onSelect,
	onClearSearch,
}: {
	items: UseCaseItem[]
	selectedId?: string
	unsavedId?: string
	/** The apps of a use case in words; undefined while they are not known. */
	appsOf?: (item: UseCaseItem) => string
	search: string
	onSelect: (item: UseCaseItem) => void
	onClearSearch: () => void
}) => {
	const grid = columns(!!appsOf)
	return (
		<Paper variant='outlined' sx={{ borderRadius: '12px', overflow: 'hidden' }}>
			<Box
				sx={{
					display: { xs: 'none', md: 'grid' },
					gridTemplateColumns: grid,
					gap: 1.5,
					px: 2.25,
					py: 1.25,
					bgcolor: '#FAFBFC',
					borderBottom: 1,
					borderColor: 'divider',
					fontSize: 12,
					fontWeight: 600,
					color: 'text.secondary',
				}}
			>
				<span />
				<span>Name and description</span>
				{appsOf && <span>Apps</span>}
				<Box component='span' sx={{ textAlign: 'right' }}>
					Last changed
				</Box>
			</Box>
			{items.length === 0 ? (
				<Box sx={{ px: 2.25, py: 3, display: 'flex', flexDirection: 'column', alignItems: 'flex-start', gap: 1 }}>
					<Typography variant='body2' color='text.secondary'>
						No use case matches “{search.trim()}”. Name and description are searched.
					</Typography>
					<Button size='small' variant='outlined' onClick={onClearSearch}>
						Clear search
					</Button>
				</Box>
			) : (
				<Box component='ul' sx={{ m: 0, p: 0, listStyle: 'none' }}>
					{items.map(item => {
						const chosen = item.id === selectedId
						const changedAt = item.updatedAt ?? item.createdAt
						return (
							<Box
								component='li'
								key={item.id}
								sx={{ '&:not(:last-of-type)': { borderBottom: 1, borderColor: '#EEF1F6' } }}
							>
								<ButtonBase
									onClick={() => onSelect(item)}
									aria-current={chosen ? 'true' : undefined}
									sx={theme => ({
										width: '100%',
										display: 'grid',
										gridTemplateColumns: grid,
										alignItems: 'center',
										gap: 1.5,
										textAlign: 'left',
										px: 2.25,
										py: 1.5,
										bgcolor: chosen ? primaryTint(theme) : undefined,
										boxShadow: chosen ? `inset 3px 0 0 ${theme.palette.primary.main}` : undefined,
										'&:hover': { bgcolor: chosen ? primaryTint(theme) : 'action.hover' },
									})}
								>
									<Initial name={item.name} chosen={chosen} />
									<Box sx={{ minWidth: 0 }}>
										<Box sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
											<Typography sx={{ fontSize: 14, fontWeight: 600 }} noWrap>
												{item.name}
											</Typography>
											{item.id === unsavedId && (
												<Box
													component='span'
													aria-label='Unsaved changes'
													sx={{ flex: 'none', width: 8, height: 8, borderRadius: 4, bgcolor: 'warning.main' }}
												/>
											)}
										</Box>
										<Typography
											variant='body2'
											noWrap
											sx={item.description ? { color: 'text.secondary' } : { color: '#9AA3B2', fontStyle: 'italic' }}
										>
											{item.description || 'No description'}
										</Typography>
									</Box>
									{appsOf && (
										<Typography variant='body2' noWrap sx={{ display: { xs: 'none', md: 'block' }, color: '#3D4757' }}>
											{appsOf(item)}
										</Typography>
									)}
									<Typography
										variant='body2'
										sx={{ display: { xs: 'none', md: 'block' }, color: 'text.secondary', textAlign: 'right' }}
									>
										{changedAt ? formatDay(changedAt) : '—'}
									</Typography>
								</ButtonBase>
							</Box>
						)
					})}
				</Box>
			)}
		</Paper>
	)
}

export default UseCaseList
