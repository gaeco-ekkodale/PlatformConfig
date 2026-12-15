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
import { Box, ButtonBase, Link, Paper, Typography } from '@mui/material'
import ExpandMoreIcon from '@mui/icons-material/ExpandMore'
import { primaryTint } from '../../styles/theme'
import KindBadge from './KindBadge'
import { ORIGIN_TITLE, type ModelGroup, type ModelOrigin } from './modelGroups'
import {
	counted,
	declaresText,
	formatDate,
	formatSize,
	ownerText,
	type ModelEntry,
	type OntologyCoverage,
} from './modelFiles'

/** Name, declares, last changed - the columns of the list. */
const COLUMNS = { xs: 'minmax(0, 1fr) auto', md: 'minmax(0, 1fr) 230px 150px' }

interface ModelGroupListProps {
	groups: ModelGroup[]
	/** The package ids of the apps with their names; undefined when the apps are not known. */
	apps?: ReadonlyMap<string, string>
	selected?: ModelEntry
	onSelect: (entry: ModelEntry) => void
	/** Opens the app of the package id. */
	onOpenApp: (packageId: string) => void
	/** The coverage of the ontologies, by id. */
	coverage?: Record<string, OntologyCoverage>
	/** Whether a search or filter is set: every group is then open. */
	filtered: boolean
	/** What a group says above its models, such as the problems of its packages. */
	notices?: Partial<Record<ModelOrigin, ReactNode>>
}

const EntryRow = ({
	entry,
	chosen,
	appName,
	coverage,
	onSelect,
	onOpenApp,
}: {
	entry: ModelEntry
	chosen: boolean
	appName?: string
	coverage?: OntologyCoverage
	onSelect: () => void
	onOpenApp: () => void
}) => (
	<Box component='li' sx={{ '&:not(:last-of-type)': { borderBottom: 1, borderColor: '#EEF1F6' } }}>
		<ButtonBase
			component='div'
			role='button'
			tabIndex={0}
			onClick={onSelect}
			onKeyDown={event => {
				if (event.key === 'Enter' || event.key === ' ') onSelect()
			}}
			aria-current={chosen ? 'true' : undefined}
			sx={theme => ({
				width: '100%',
				display: 'grid',
				gridTemplateColumns: COLUMNS,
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
			<Box sx={{ display: 'flex', alignItems: 'center', gap: 1.5, minWidth: 0 }}>
				<KindBadge kind={entry.kind} />
				<Box sx={{ minWidth: 0 }}>
					<Typography sx={{ fontSize: 14, fontWeight: 600 }} noWrap>
						{entry.name}
					</Typography>
					<Typography variant='caption' color='text.secondary' noWrap component='div'>
						{appName ? (
							<>
								App{' '}
								<Link
									component='button'
									variant='caption'
									onClick={event => {
										event.stopPropagation()
										onOpenApp()
									}}
									sx={{ verticalAlign: 'baseline' }}
								>
									{appName}
								</Link>
							</>
						) : (
							ownerText(entry)
						)}{' '}
						· {entry.fileName} · {formatSize(entry.size)}
					</Typography>
					<Typography variant='caption' color='text.secondary' noWrap component='div' sx={{ display: { md: 'none' } }}>
						{declaresText(entry, coverage)}
					</Typography>
				</Box>
			</Box>
			<Box sx={{ display: { xs: 'none', md: 'block' }, minWidth: 0 }}>
				<Typography variant='body2' sx={{ color: '#3D4757' }} noWrap>
					{declaresText(entry, coverage)}
				</Typography>
				{!!coverage?.unknown && (
					<Typography sx={{ fontSize: 12, color: '#8A4B00' }} noWrap>
						{counted(coverage.unknown, 'class it names is', 'classes it names are')} in no guideline
					</Typography>
				)}
			</Box>
			<Typography variant='body2' sx={{ color: '#3D4757', whiteSpace: 'nowrap' }}>
				{formatDate(entry.updatedAt ?? entry.createdAt)}
			</Typography>
		</ButtonBase>
	</Box>
)

/** The data model in one list, grouped by where each model comes from; each group folds. */
const ModelGroupList = ({
	groups,
	apps,
	selected,
	onSelect,
	onOpenApp,
	coverage,
	filtered,
	notices,
}: ModelGroupListProps) => {
	const [closed, setClosed] = useState<ReadonlySet<ModelOrigin>>(new Set())
	const toggle = (origin: ModelOrigin) =>
		setClosed(current => {
			const next = new Set(current)
			if (!next.delete(origin)) next.add(origin)
			return next
		})

	return (
		<Paper variant='outlined' sx={{ borderRadius: '12px', overflow: 'hidden' }}>
			<Box
				sx={{
					display: 'grid',
					gridTemplateColumns: COLUMNS,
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
				<span>Model</span>
				<Box component='span' sx={{ display: { xs: 'none', md: 'block' } }}>
					Declares
				</Box>
				<span>Last changed</span>
			</Box>
			{groups.length === 0 ? (
				<Typography variant='body2' color='text.secondary' sx={{ px: 2.25, py: 2 }}>
					No model matches.
				</Typography>
			) : (
				groups.map(group => {
					const open = filtered || !closed.has(group.origin)
					const { title, subtitle } = ORIGIN_TITLE[group.origin]
					return (
						<Box key={group.origin} sx={{ '&:not(:last-of-type)': { borderBottom: 1, borderColor: 'divider' } }}>
							<ButtonBase
								onClick={() => toggle(group.origin)}
								aria-expanded={open}
								sx={{
									width: '100%',
									display: 'flex',
									justifyContent: 'flex-start',
									alignItems: 'baseline',
									gap: 1,
									px: 2.25,
									py: 1.1,
									bgcolor: '#FCFCFD',
									borderBottom: open ? 1 : 0,
									borderColor: '#EEF1F6',
								}}
							>
								<ExpandMoreIcon
									sx={{
										fontSize: 20,
										alignSelf: 'center',
										color: 'text.secondary',
										transform: open ? undefined : 'rotate(-90deg)',
										transition: 'transform 120ms',
									}}
								/>
								<Typography component='span' sx={{ fontSize: 13, fontWeight: 700 }}>
									{title} ({group.entries.length})
								</Typography>
								<Typography component='span' sx={{ fontSize: 12, color: 'text.secondary' }}>
									· {subtitle}
								</Typography>
							</ButtonBase>
							{open && notices?.[group.origin]}
							{open && (
								<Box component='ul' sx={{ m: 0, p: 0, listStyle: 'none' }}>
									{group.entries.map(entry => (
										<EntryRow
											key={`${entry.kind}:${entry.id}`}
											entry={entry}
											chosen={selected?.kind === entry.kind && selected.id === entry.id}
											appName={group.origin === 'apps' && entry.owner ? apps?.get(entry.owner) : undefined}
											coverage={entry.kind === 'ontology' ? coverage?.[entry.id] : undefined}
											onSelect={() => onSelect(entry)}
											onOpenApp={() => entry.owner && onOpenApp(entry.owner)}
										/>
									))}
								</Box>
							)}
						</Box>
					)
				})
			)}
		</Paper>
	)
}

export default ModelGroupList
