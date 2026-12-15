// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useMemo, useState, type ReactNode } from 'react'
import {
	Alert,
	Box,
	Button,
	ButtonBase,
	Chip,
	CircularProgress,
	FormControlLabel,
	InputAdornment,
	MenuItem,
	Paper,
	Switch,
	TextField,
	ThemeProvider,
	Tooltip,
	Typography,
} from '@mui/material'
import CheckCircleOutlineIcon from '@mui/icons-material/CheckCircleOutlined'
import ErrorOutlineIcon from '@mui/icons-material/ErrorOutlined'
import ExpandMoreIcon from '@mui/icons-material/ExpandMore'
import RefreshIcon from '@mui/icons-material/Refresh'
import SearchIcon from '@mui/icons-material/Search'
import { assignmentsSupported } from '@api/platformconfig/useCases'
import PageHeader from '../../components/PageHeader'
import SidePanelLayout from '../../components/SidePanelLayout'
import { useOpenView, useSelectionParam } from '../../components/viewParams'
import { createBaseTheme, primaryTint } from '../../styles/theme'
import { formatDate } from '../dataModel/modelFiles'
import { useIsAdmin } from '../dataModel/useIsAdmin'
import { useUseCaseCatalog } from '../useCases/useUseCases'
import AppDetails from './AppDetails'
import {
	STATE_LABEL,
	appRows,
	filterApps,
	modelsText,
	type AppRow,
	type AppStateFilter,
} from './appRows'
import { useCaseCell } from './useCaseChips'
import { useApps, useRepairApp } from './useApps'

/** App, use cases, data model, state - the columns of the table. */
const COLUMNS = { xs: 'minmax(0, 1fr) 64px', md: 'minmax(0, 1.3fr) minmax(0, 1fr) minmax(0, 0.9fr) 64px' }

const STATE_FILTERS: { value: AppStateFilter; label: string }[] = [
	{ value: 'all', label: 'All states' },
	{ value: 'installed', label: STATE_LABEL.installed },
	{ value: 'prepared', label: STATE_LABEL.prepared },
	{ value: 'uninstalled', label: STATE_LABEL.uninstalled },
	{ value: 'observed', label: STATE_LABEL.observed },
]

const State = ({ count }: { count: number }) =>
	count === 0 ? (
		<Tooltip title='In place'>
			<CheckCircleOutlineIcon sx={{ fontSize: 18, color: 'success.main' }} />
		</Tooltip>
	) : (
		<Tooltip title={`${count} ${count === 1 ? 'problem' : 'problems'}`}>
			<Box sx={{ display: 'flex', alignItems: 'center', gap: 0.5, color: '#8A4B00' }}>
				<ErrorOutlineIcon sx={{ fontSize: 18 }} />
				<Typography variant='body2' sx={{ fontWeight: 600 }}>
					{count}
				</Typography>
			</Box>
		</Tooltip>
	)

/** The use cases of an app as small chips: "All" stands out, at most three use cases and how many more. */
const UseCasesCell = ({ row, names }: { row: AppRow; names: ReadonlyMap<string, string> }) => {
	const cell = useCaseCell(row.useCases, names)
	if (cell.kind === 'text')
		return (
			<Typography
				variant='body2'
				noWrap
				sx={{ display: { xs: 'none', md: 'block' }, color: '#3D4757' }}
			>
				{cell.text}
			</Typography>
		)
	return (
		<Box sx={{ display: { xs: 'none', md: 'flex' }, alignItems: 'center', gap: 0.5, minWidth: 0, overflow: 'hidden' }}>
			{cell.chips.map(chip => (
				<Chip
					key={chip.key}
					size='small'
					label={chip.label}
					variant={chip.all ? 'filled' : 'outlined'}
					color={chip.all ? 'primary' : 'default'}
					sx={{ minWidth: 0, flexShrink: 1, height: 22, fontSize: 12 }}
				/>
			))}
			{cell.more > 0 && (
				<Typography variant='caption' color='text.secondary' sx={{ flex: 'none' }}>
					+{cell.more}
				</Typography>
			)}
		</Box>
	)
}

const Row = ({
	row,
	chosen,
	names,
	indent,
	onSelect,
}: {
	row: AppRow
	chosen: boolean
	names: ReadonlyMap<string, string>
	indent?: boolean
	onSelect: () => void
}) => {
	return (
		<Box component='li' sx={{ '&:not(:last-of-type)': { borderBottom: 1, borderColor: '#EEF1F6' } }}>
			<ButtonBase
				onClick={onSelect}
				aria-current={chosen ? 'true' : undefined}
				sx={theme => ({
					width: '100%',
					display: 'grid',
					gridTemplateColumns: COLUMNS,
					alignItems: 'center',
					gap: 1.5,
					textAlign: 'left',
					pl: indent ? 4.5 : 2.25,
					pr: 2.25,
					py: 1.5,
					bgcolor: chosen ? primaryTint(theme) : undefined,
					boxShadow: chosen ? `inset 3px 0 0 ${theme.palette.primary.main}` : undefined,
					'&:hover': { bgcolor: chosen ? primaryTint(theme) : 'action.hover' },
				})}
			>
				<Box sx={{ minWidth: 0 }}>
					<Typography sx={{ fontSize: 14, fontWeight: 600 }} noWrap>
						{row.name}
					</Typography>
					<Typography variant='caption' color='text.secondary' component='div' noWrap>
						{[row.item.packageId, row.item.state === 'installed' ? undefined : STATE_LABEL[row.item.state]]
							.filter(Boolean)
							.join(' · ')}
					</Typography>
				</Box>
				<UseCasesCell row={row} names={names} />
				<Typography variant='body2' noWrap sx={{ display: { xs: 'none', md: 'block' }, color: '#3D4757' }}>
					{modelsText(row.item.models)}
				</Typography>
				<State count={row.problems.count} />
			</ButtonBase>
		</Box>
	)
}

/**
 * The apps of the environment as a table: per app its use cases, its models and whether Keycloak, Kafka, the
 * services and the PluginHost have what it declares. The chosen app shows its details beside the table, where an
 * admin assigns use cases and repairs what is missing.
 */
const AppsPage = ({ nav }: { nav?: ReactNode }) => {
	const theme = useMemo(() => createBaseTheme(), [])
	const isAdmin = useIsAdmin()
	const apps = useApps(isAdmin)
	const catalog = useUseCaseCatalog(apps.data)
	const [selected, setSelected] = useSelectionParam('app')
	const openView = useOpenView()
	const [search, setSearch] = useState('')
	const [state, setState] = useState<AppStateFilter>('all')
	const [onlyProblems, setOnlyProblems] = useState(false)
	const [platformOpen, setPlatformOpen] = useState(false)
	const repair = useRepairApp()

	const rows = useMemo(() => appRows(apps.data), [apps.data])
	const filter = { search, state, onlyProblems }
	const shown = filterApps(rows.apps, filter, catalog.names)
	const shownPlatform = filterApps(rows.platform, filter, catalog.names)
	const chosen = [...rows.apps, ...rows.platform].find(row => row.key === selected)
	const problemCount = [...rows.apps, ...rows.platform].filter(row => row.problems.count > 0).length
	const filtered = search.trim() !== '' || state !== 'all' || onlyProblems
	const supported = assignmentsSupported(apps.data)
	// The platform's apps stay folded unless asked for, searched or filtered, or one of them is chosen.
	const platformShown = platformOpen || filtered || shownPlatform.some(row => row.key === chosen?.key)

	const renderRow = (row: AppRow, indent?: boolean) => (
		<Row
			key={row.key}
			row={row}
			chosen={row.key === chosen?.key}
			names={catalog.names}
			indent={indent}
			onSelect={() => setSelected(row.key === chosen?.key ? undefined : row.key)}
		/>
	)

	return (
		<ThemeProvider theme={theme}>
			<Box sx={{ minHeight: '100%', bgcolor: 'background.default' }}>
				<PageHeader nav={nav}>
					{isAdmin && (
						<Button
							variant='outlined'
							startIcon={apps.isFetching ? <CircularProgress size={16} /> : <RefreshIcon />}
							disabled={apps.isFetching}
							onClick={() => apps.refetch()}
						>
							Check again
						</Button>
					)}
				</PageHeader>
				<SidePanelLayout
					side={
						chosen && (
							<AppDetails
								row={chosen}
								useCases={catalog.items}
								isAdmin={isAdmin}
								repairing={repair.isPending && repair.variables === chosen.item.packageId}
								onRepair={() => repair.mutate(chosen.item.packageId)}
								onOpenModel={(kind, id) => openView('model', { model: `${kind}:${id}` })}
								onOpenUseCases={() => openView('usecases')}
							/>
						)
					}
				>
					<>
						<Box sx={{ display: 'flex', alignItems: 'baseline', gap: 1.5 }}>
							<Typography component='h1' sx={{ fontSize: 22, fontWeight: 700 }}>
								Apps
							</Typography>
							{apps.data && (
								<Typography variant='body2' color='text.secondary'>
									{rows.apps.length} {rows.apps.length === 1 ? 'app' : 'apps'}
									{problemCount > 0 && ` · ${problemCount} with problems`}
									{apps.data.snapshotReceivedAt && ` · containers seen ${formatDate(apps.data.snapshotReceivedAt)}`}
								</Typography>
							)}
						</Box>
						<Typography variant='body2' sx={{ color: '#3D4757', maxWidth: 760, lineHeight: 1.55 }}>
							What the AppOrchestrator installed: which use cases each app may use, the models it brings, and
							whether Keycloak, Kafka, the services and the PluginHost have what it declares.
						</Typography>
						{!isAdmin ? (
							<Paper variant='outlined' sx={{ borderRadius: '12px', borderStyle: 'dashed', px: 2, py: 1.75 }}>
								<Typography variant='body2' color='text.secondary'>
									Only admins see the apps of the environment.
								</Typography>
							</Paper>
						) : apps.isLoading ? (
							<Box sx={{ display: 'flex', justifyContent: 'center', py: 8 }}>
								<CircularProgress />
							</Box>
						) : apps.isError ? (
							<Typography color='error'>The apps could not be loaded: {apps.error.message}</Typography>
						) : (
							<>
								{apps.data?.pluginHostError && (
									<Alert severity='warning'>The PluginHost did not take the MFEs: {apps.data.pluginHostError}</Alert>
								)}
								{apps.data && !apps.data.kafkaEnabled && (
									<Alert severity='info'>No Kafka broker is configured: the server sets no Kafka rights.</Alert>
								)}
								{apps.data && !supported && rows.apps.some(row => row.useCases.kind !== 'noKafka') && (
									<Alert severity='info'>
										The PlatformConfig Server does not report which use cases the apps may use yet.
									</Alert>
								)}
								<Box sx={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: 1.5 }}>
									<TextField
										size='small'
										placeholder='Search apps, packages, clients, use cases'
										value={search}
										onChange={event => setSearch(event.target.value)}
										sx={{ flex: '1 1 260px', maxWidth: 420, bgcolor: 'background.paper' }}
										slotProps={{
											input: {
												startAdornment: (
													<InputAdornment position='start'>
														<SearchIcon fontSize='small' />
													</InputAdornment>
												),
											},
										}}
									/>
									<TextField
										select
										size='small'
										value={state}
										onChange={event => setState(event.target.value as AppStateFilter)}
										sx={{ minWidth: 180, bgcolor: 'background.paper' }}
									>
										{STATE_FILTERS.map(option => (
											<MenuItem key={option.value} value={option.value}>
												{option.label}
											</MenuItem>
										))}
									</TextField>
									<FormControlLabel
										control={
											<Switch size='small' checked={onlyProblems} onChange={event => setOnlyProblems(event.target.checked)} />
										}
										label={<Typography variant='body2'>Only problems</Typography>}
									/>
								</Box>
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
										<span>App</span>
										<Box component='span' sx={{ display: { xs: 'none', md: 'block' } }}>
											Use cases
										</Box>
										<Box component='span' sx={{ display: { xs: 'none', md: 'block' } }}>
											Data model
										</Box>
										<span>State</span>
									</Box>
									{shown.length === 0 && shownPlatform.length === 0 ? (
										<Typography variant='body2' color='text.secondary' sx={{ px: 2.25, py: 2 }}>
											{filtered
												? 'No app matches.'
												: 'No app is registered yet. Install one with the AppOrchestrator.'}
										</Typography>
									) : (
										<Box component='ul' sx={{ m: 0, p: 0, listStyle: 'none' }}>
											{shown.map(row => renderRow(row))}
											{shownPlatform.length > 0 && (
												<Box component='li' sx={{ borderTop: shown.length > 0 ? 1 : 0, borderColor: '#EEF1F6' }}>
													<ButtonBase
														onClick={() => setPlatformOpen(open => !open)}
														aria-expanded={platformShown}
														sx={{
															width: '100%',
															display: 'flex',
															justifyContent: 'flex-start',
															gap: 1,
															px: 2.25,
															py: 1.25,
															bgcolor: '#FAFBFC',
														}}
													>
														<ExpandMoreIcon
															sx={{
																fontSize: 20,
																color: 'text.secondary',
																transform: platformShown ? undefined : 'rotate(-90deg)',
																transition: 'transform 120ms',
															}}
														/>
														<Typography sx={{ fontSize: 13, fontWeight: 700 }}>
															Platform ({shownPlatform.length})
														</Typography>
														{shownPlatform.some(row => row.problems.count > 0) && (
															<ErrorOutlineIcon sx={{ fontSize: 16, color: '#8A4B00' }} />
														)}
													</ButtonBase>
													{platformShown && (
														<Box component='ul' sx={{ m: 0, p: 0, listStyle: 'none', borderTop: 1, borderColor: '#EEF1F6' }}>
															{shownPlatform.map(row => renderRow(row, true))}
														</Box>
													)}
												</Box>
											)}
										</Box>
									)}
								</Paper>
							</>
						)}
					</>
				</SidePanelLayout>
			</Box>
		</ThemeProvider>
	)
}

export default AppsPage
