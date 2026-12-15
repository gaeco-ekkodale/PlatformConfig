// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import {
	Alert,
	Box,
	Button,
	CircularProgress,
	InputAdornment,
	Paper,
	TextField,
	ThemeProvider,
	Typography,
} from '@mui/material'
import AddIcon from '@mui/icons-material/Add'
import SearchIcon from '@mui/icons-material/Search'
import { assignmentsSupported } from '@api/platformconfig/useCases'
import PageHeader from '../../components/PageHeader'
import SidePanelLayout from '../../components/SidePanelLayout'
import { useOpenView, useSelectionParam } from '../../components/viewParams'
import { createBaseTheme } from '../../styles/theme'
import { appRows, type AppRow } from '../apps/appRows'
import { useApps } from '../apps/useApps'
import { useIsAdmin } from '../dataModel/useIsAdmin'
import { useUseCaseProgress } from '../PublicationProgress/useUseCaseProgress'
import ProgressSnackbar from '../progress/ProgressSnackbar'
import Tour from '../tour/Tour'
import { TOUR_MODULE_NAME, USE_CASES_TOUR_KEY, USE_CASES_TOUR_PANELS } from '../tour/tourContent'
import { appsWithUseCase, filterUseCases, type UseCaseItem } from './catalog'
import CreateUseCaseDialog from './CreateUseCaseDialog'
import DeleteUseCaseDialog from './DeleteUseCaseDialog'
import DiscardDialog from './DiscardDialog'
import AppsOfUseCase, { type AppsState } from './AppsOfUseCase'
import UseCaseDetails from './UseCaseDetails'
import UseCaseList from './UseCaseList'
import { useUseCaseCatalog } from './useUseCases'

/** A state of the list in its place: loading failed, or no use case yet. */
const pageState = {
	borderRadius: '12px',
	px: 2.25,
	py: 2,
	display: 'flex',
	flexDirection: 'column',
	gap: 1.25,
	alignItems: 'flex-start',
} as const

/**
 * The use cases of the platform as the UseCase Service has them: the list on the left, the chosen one in the panel on
 * the right (?usecase=<id>), the first listed while none is chosen. An admin creates use cases here, edits name and
 * description in the panel, adds and removes the apps that have it and deletes it there.
 */
const UseCasesPage = ({ nav }: { nav?: ReactNode }) => {
	const theme = useMemo(() => createBaseTheme(), [])
	const isAdmin = useIsAdmin()
	const apps = useApps(isAdmin)
	const catalog = useUseCaseCatalog(apps.data)
	// What the UseCase Service publishes, also after leaving and coming back.
	const activities = useUseCaseProgress()
	const [chosenId, setChosenId] = useSelectionParam('usecase')
	const openView = useOpenView()
	const [search, setSearch] = useState('')
	const [unsavedId, setUnsavedId] = useState<string>()
	// What waits for the answer to the discard dialog.
	const [pending, setPending] = useState<() => void>()
	const [creating, setCreating] = useState(false)
	const [deleting, setDeleting] = useState<UseCaseItem>()
	const searchField = useRef<HTMLInputElement>(null)

	// Ctrl+K (Cmd+K) goes to the search.
	useEffect(() => {
		const onKey = (event: KeyboardEvent) => {
			if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') {
				event.preventDefault()
				searchField.current?.focus()
			}
		}
		window.addEventListener('keydown', onKey)
		return () => window.removeEventListener('keydown', onKey)
	}, [])

	const { query, items } = catalog
	const rows = useMemo(() => {
		const { apps: own, platform } = appRows(apps.data)
		return [...own, ...platform]
	}, [apps.data])
	// Which apps have a use case needs the apps and their assignments, which only admins read.
	const showApps = !!apps.data && assignmentsSupported(apps.data)
	// The UseCase Service decides; while it does not answer, the names come from the apps overview and stay as they are.
	const mayChange = isAdmin && !query.isError
	// Unsaved changes of a use case that is gone are gone with it.
	const unsaved = unsavedId && items.some(item => item.id === unsavedId) ? unsavedId : undefined

	const listed = filterUseCases(items, search)
	// The one with unsaved changes, else the chosen one while the list shows it, else the first listed.
	const opened = items.find(item => item.id === (unsaved ?? chosenId))
	const selected = opened && (listed.includes(opened) || opened.id === unsaved) ? opened : listed[0]

	/** Runs what leaves the use case being edited; asks first if it has unsaved changes. */
	const guard = (leave: () => void) => {
		if (unsaved) setPending(() => leave)
		else leave()
	}

	const choose = (item: UseCaseItem) => {
		if (item.id !== selected?.id) guard(() => setChosenId(item.id))
	}

	const deleted = (gone: UseCaseItem) => {
		const at = listed.findIndex(item => item.id === gone.id)
		const next = listed[at + 1] ?? listed[at - 1]
		setChosenId(next?.id)
		if (gone.id === unsaved) setUnsavedId(undefined)
		setDeleting(undefined)
	}

	const appsState: AppsState = !isAdmin
		? { kind: 'adminOnly' }
		: apps.isPending
			? { kind: 'loading' }
			: apps.isError
				? { kind: 'error', message: apps.error.message }
				: showApps
					? { kind: 'ready', rows }
					: { kind: 'unsupported' }

	const openApp = (row: AppRow) => guard(() => openView('apps', { app: row.key }))

	const appsOf = showApps
		? (item: UseCaseItem) =>
				appsWithUseCase(rows, item.id)
					.map(row => (row.useCases.kind === 'all' ? `${row.name} (all)` : row.name))
					.join(', ') || '—'
		: undefined

	const content = () => {
		if (query.isPending && items.length === 0)
			return (
				<Box sx={{ display: 'flex', justifyContent: 'center', py: 8 }}>
					<CircularProgress />
				</Box>
			)
		if (query.isError && items.length === 0)
			return (
				<Paper variant='outlined' sx={pageState}>
					<Typography color='error'>The use cases could not be loaded: {query.error.message}</Typography>
					<Button variant='outlined' disabled={query.isFetching} onClick={() => query.refetch()}>
						{query.isFetching ? 'Trying…' : 'Try again'}
					</Button>
				</Paper>
			)
		if (items.length === 0)
			return (
				<Paper variant='outlined' sx={pageState}>
					<Typography sx={{ fontWeight: 600 }}>No use case yet</Typography>
					<Typography variant='body2' color='text.secondary'>
						A use case is the context data is seen and edited in; apps read and write only the data of theirs.
					</Typography>
					{mayChange && (
						<Button variant='contained' startIcon={<AddIcon />} onClick={() => setCreating(true)}>
							Create the first use case
						</Button>
					)}
				</Paper>
			)
		return (
			<>
				{query.isError && (
					<Alert severity='warning'>
						The UseCase Service did not answer ({query.error.message}). These are the use cases the PlatformConfig
						Server knows; they cannot be changed now.
					</Alert>
				)}
				<TextField
					size='small'
					placeholder='Search use cases (Ctrl K)'
					value={search}
					inputRef={searchField}
					onChange={event => setSearch(event.target.value)}
					onKeyDown={event => {
						if (event.key === 'Escape') setSearch('')
					}}
					sx={{ maxWidth: 420, bgcolor: 'background.paper' }}
					slotProps={{
						input: {
							startAdornment: (
								<InputAdornment position='start'>
									<SearchIcon fontSize='small' />
								</InputAdornment>
							),
						},
						htmlInput: { 'aria-label': 'Search use cases' },
					}}
				/>
				<UseCaseList
					items={listed}
					selectedId={selected?.id}
					unsavedId={unsaved}
					appsOf={appsOf}
					search={search}
					onSelect={choose}
					onClearSearch={() => setSearch('')}
				/>
				{!showApps && (!isAdmin || apps.data) && (
					<Typography variant='caption' color='text.secondary'>
						{isAdmin
							? 'Which apps use each use case shows once the PlatformConfig Server reports the assignments.'
							: 'Only admins see which apps use each use case.'}
					</Typography>
				)}
			</>
		)
	}

	return (
		<ThemeProvider theme={theme}>
			<Tour tourKey={USE_CASES_TOUR_KEY} moduleName={TOUR_MODULE_NAME} panels={USE_CASES_TOUR_PANELS} />
			<Box sx={{ minHeight: '100%', bgcolor: 'background.default' }}>
				<PageHeader nav={nav}>
					{mayChange && (
						<Button
							variant='contained'
							startIcon={<AddIcon />}
							onClick={() => setCreating(true)}
							sx={{ whiteSpace: 'nowrap' }}
						>
							New use case
						</Button>
					)}
				</PageHeader>
				<SidePanelLayout
					side={
						selected && (
							<UseCaseDetails
								key={selected.id}
								useCase={selected}
								useCases={items}
								mayChange={mayChange}
								apps={
									<AppsOfUseCase
										useCaseId={selected.id}
										useCaseName={selected.name}
										state={appsState}
										mayChange={isAdmin}
										onOpenApp={openApp}
									/>
								}
								onUnsavedChange={changed => setUnsavedId(changed ? selected.id : undefined)}
								onDelete={() => setDeleting(selected)}
							/>
						)
					}
				>
					<Box sx={{ display: 'flex', alignItems: 'baseline', gap: 1.5 }}>
						<Typography component='h1' sx={{ fontSize: 22, fontWeight: 700 }}>
							Use cases
						</Typography>
						{items.length > 0 && (
							<Typography variant='body2' color='text.secondary'>
								{items.length} {items.length === 1 ? 'use case' : 'use cases'}
							</Typography>
						)}
					</Box>
					<Typography variant='body2' sx={{ color: '#3D4757', maxWidth: 760, lineHeight: 1.55 }}>
						A use case is a view on the shared data: an app reads and writes only the data of the use cases it is
						assigned to. Choose one to see it on the right.
					</Typography>
					{content()}
				</SidePanelLayout>
			</Box>
			{creating && (
				<CreateUseCaseDialog
					useCases={items}
					onClose={() => setCreating(false)}
					onCreated={id => {
						setCreating(false)
						setSearch('')
						if (id) guard(() => setChosenId(id))
					}}
				/>
			)}
			{deleting && (
				<DeleteUseCaseDialog
					useCase={deleting}
					assigned={
						showApps
							? rows.filter(row => row.useCases.kind === 'some' && row.useCases.ids.includes(deleting.id))
							: undefined
					}
					onClose={() => setDeleting(undefined)}
					onDeleted={() => deleted(deleting)}
				/>
			)}
			<ProgressSnackbar activities={activities} locale='en-US' />
			{pending && (
				<DiscardDialog
					name={selected?.name ?? ''}
					onKeep={() => setPending(undefined)}
					onDiscard={() => {
						setUnsavedId(undefined)
						setPending(undefined)
						pending()
					}}
				/>
			)}
		</ThemeProvider>
	)
}

export default UseCasesPage
