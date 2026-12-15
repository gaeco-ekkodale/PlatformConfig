// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useMemo, useRef, useState, type ReactNode } from 'react'
import {
	Box,
	Button,
	CircularProgress,
	InputAdornment,
	Paper,
	TextField,
	ThemeProvider,
	ToggleButton,
	ToggleButtonGroup,
	Typography,
} from '@mui/material'
import BuildOutlinedIcon from '@mui/icons-material/BuildOutlined'
import ErrorOutlineIcon from '@mui/icons-material/ErrorOutlined'
import LockOutlinedIcon from '@mui/icons-material/LockOutlined'
import SearchIcon from '@mui/icons-material/Search'
import UploadFileOutlinedIcon from '@mui/icons-material/UploadFileOutlined'
import PageHeader from '../../components/PageHeader'
import SidePanelLayout from '../../components/SidePanelLayout'
import { useOpenView, useSelectionParam } from '../../components/viewParams'
import { appPackageIds, modelPackageProblems, type ModelPackageProblems } from '../apps/appRows'
import { useApps, useRepairApp } from '../apps/useApps'
import { notify } from '../progress/progressBoard'
import { createBaseTheme } from '../../styles/theme'
import { publicationActivities } from '../PublicationProgress/publicationActivities'
import { useServiceProgress } from '../PublicationProgress/useServiceProgress'
import ProgressSnackbar from '../progress/ProgressSnackbar'
import Tour from '../tour/Tour'
import { TOUR_KEY, TOUR_MODULE_NAME, TOUR_PANELS } from '../tour/tourContent'
import BatchCard from './BatchCard'
import BatchFileDetails from './BatchFileDetails'
import DeleteModelDialog from './DeleteModelDialog'
import KindBadge from './KindBadge'
import ModelDetails from './ModelDetails'
import ModelDrop from './ModelDrop'
import ModelGroupList from './ModelGroupList'
import { groupModels, modelParam, parseModelParam, type KindFilter, type ModelOrigin } from './modelGroups'
import { ACCEPTED_EXTENSIONS, KIND_LABEL, counted, type ModelEntry, type ModelKind } from './modelFiles'
import { useBatch } from './useBatch'
import { useDataModel, useGuidelineClasses, useOntologyCoverage } from './useDataModel'
import { useIsAdmin } from './useIsAdmin'

/** What the empty data model asks for. */
const KINDS: { kind: ModelKind; text: string; extension: string }[] = [
	{
		kind: 'guideline',
		text: 'The classes you work with, such as building, floor and space, and the properties each carries.',
		extension: '.guideline',
	},
	{
		kind: 'ontology',
		text: 'Which relations are allowed between those classes, for example that a building has floors.',
		extension: '.ttl or .rdf',
	},
]

const ChooseFiles = () => (
	<Box component='span' sx={{ color: 'primary.main', fontWeight: 600, textDecoration: 'underline' }}>
		choose files
	</Box>
)

const KIND_FILTERS: { value: KindFilter; label: string }[] = [
	{ value: 'all', label: 'All' },
	{ value: 'guideline', label: 'Guidelines' },
	{ value: 'ontology', label: 'Ontologies' },
]

/** The problems of the packages that only bring models, each with Repair for an admin. */
const PackageProblems = ({
	packages,
	repairing,
	onRepair,
}: {
	packages: ModelPackageProblems[]
	repairing?: string
	onRepair: (packageId: string) => void
}) => (
	<Box
		sx={{
			display: 'flex',
			flexDirection: 'column',
			gap: 1,
			px: 2.25,
			py: 1.25,
			bgcolor: '#FFF8EC',
			borderBottom: 1,
			borderColor: '#F3DDB8',
		}}
	>
		{packages.map(({ item, lines, repairable }) => (
			<Box key={item.packageId} sx={{ display: 'flex', alignItems: 'flex-start', gap: 1, color: '#8A4B00' }}>
				<ErrorOutlineIcon sx={{ fontSize: 16, mt: 0.25 }} />
				<Box sx={{ flex: 1, minWidth: 0 }}>
					<Typography variant='body2' sx={{ fontWeight: 600 }}>
						{item.packageId}
					</Typography>
					{lines.map(line => (
						<Typography key={line} variant='body2' sx={{ overflowWrap: 'anywhere' }}>
							{line}
						</Typography>
					))}
				</Box>
				{repairable && (
					<Button
						size='small'
						variant='outlined'
						startIcon={repairing === item.packageId ? <CircularProgress size={14} /> : <BuildOutlinedIcon />}
						disabled={repairing === item.packageId}
						onClick={() => onRepair(item.packageId)}
					>
						Repair
					</Button>
				)}
			</Box>
		))}
	</Box>
)

/**
 * The data model of the platform on one page: the guidelines and ontologies, one drop for both,
 * the dropped files as one batch, and the chosen entry or file beside them. It shows only what
 * this module holds; what a change means for the data of other modules, each of them shows itself.
 */
const DataModelPage = ({ nav }: { nav?: ReactNode }) => {
	const theme = useMemo(() => createBaseTheme(), [])
	const { guidelines, ontologies, isLoading, isError } = useDataModel()
	const published = useGuidelineClasses(!isLoading && !isError)
	const coverage = useOntologyCoverage(ontologies, published)
	// Only admins change the data model; everyone else sees and downloads it.
	const isAdmin = useIsAdmin()
	const progress = useServiceProgress()
	const context = useMemo(() => ({ guidelines, ontologies, published }), [guidelines, ontologies, published])
	const batch = useBatch(context, progress.tracks, ignored =>
		notify({
			severity: 'warning',
			title:
				ignored.length === 1
					? `${ignored[0].name} is ignored: ${ignored[0].why}.`
					: `${ignored.map(file => file.name).join(', ')} are ignored: no guideline (.guideline) or ontology (.ttl, .rdf).`,
		}),
	)
	// The chosen entry is in the URL (?model=<kind>:<id>), a chosen line of the batch is not.
	const [chosenModel, setChosenModel] = useSelectionParam('model')
	const [chosenLineKey, setChosenLineKey] = useState<string>()
	const [search, setSearch] = useState('')
	const [kind, setKind] = useState<KindFilter>('all')
	const openView = useOpenView()
	// Whether an owner is an app or only brings models comes from the apps, which only admins read.
	const apps = useApps(isAdmin)
	const appIds = useMemo(() => (apps.data ? appPackageIds(apps.data) : undefined), [apps.data])
	const repair = useRepairApp()
	const [deleting, setDeleting] = useState<ModelEntry>()
	const upload = useRef<HTMLInputElement>(null)

	const entries = [...guidelines, ...ontologies]
	const open = batch.phase === 'open' && batch.lines.length > 0
	const running = batch.phase === 'publishing'
	const shown = batch.files.length > 0
	const chosenLine = open && chosenLineKey ? batch.lines.find(line => line.file.key === chosenLineKey) : undefined
	const wanted = parseModelParam(chosenModel)
	const chosenEntry = wanted ? entries.find(entry => entry.kind === wanted.kind && entry.id === wanted.id) : undefined
	const groups = groupModels(entries, appIds, { search, kind })
	const filtered = search.trim() !== '' || kind !== 'all'
	const problems = modelPackageProblems(apps.data)
	const notices: Partial<Record<ModelOrigin, ReactNode>> = {}
	for (const origin of ['platform', 'modelPackages'] as const) {
		const own = problems.filter(entry => (entry.item.state === 'platform' ? 'platform' : 'modelPackages') === origin)
		if (own.length > 0)
			notices[origin] = (
				<PackageProblems
					packages={own}
					repairing={repair.isPending ? repair.variables : undefined}
					onRepair={packageId => repair.mutate(packageId)}
				/>
			)
	}
	const choose = (entry: ModelEntry) => {
		setChosenLineKey(undefined)
		setChosenModel(modelParam(entry))
	}
	const selectedEntry = chosenLine ? undefined : (chosenEntry ?? (shown ? undefined : entries[0]))
	const empty = !isLoading && !isError && entries.length === 0

	const take = (files: File[], how: { dropped?: boolean; replacing?: ModelEntry } = {}) => {
		const keys = batch.add(files, how)
		// A new batch, or a file for Replace, shows its first line beside the lists.
		if (keys.length > 0 && (!chosenLine || how.replacing)) setChosenLineKey(keys[0])
	}

	// What the GuidelineService and the OntologyService publish, also after leaving and coming back.
	const streams = progress.current
	const activities = useMemo(
		() =>
			publicationActivities(
				streams,
				(kind, id) => [...guidelines, ...ontologies].find(entry => entry.kind === kind && entry.id === id)?.name,
			),
		[streams, guidelines, ontologies],
	)

	const drop = isAdmin && !(empty && !shown) && (
		<ModelDrop
			title={running ? 'Publishing' : open ? 'Drop more to add them' : 'Drop guidelines and ontologies'}
			hint={
				running ? (
					'Drop more files when it is done.'
				) : open ? (
					'A file with a name already listed takes its line.'
				) : (
					<>
						As many as you like, together. Or <ChooseFiles />.
						<br />
						Nothing changes before you publish.
					</>
				)
			}
			compact={shown}
			height={190}
			onFiles={files => take(files, { dropped: true })}
			disabled={isLoading || isError || running}
		/>
	)

	return (
		<ThemeProvider theme={theme}>
			<Tour tourKey={TOUR_KEY} moduleName={TOUR_MODULE_NAME} panels={TOUR_PANELS} />
			<Box sx={{ minHeight: '100%', bgcolor: 'background.default' }}>
				<PageHeader
					nav={
						nav ?? (
							<Typography variant='body2' color='text.secondary' noWrap>
								The data model of the platform
							</Typography>
						)
					}
				>
					{isAdmin ? (
						<>
							<input
								ref={upload}
								type='file'
								multiple
								hidden
								accept={ACCEPTED_EXTENSIONS.join(',')}
								onChange={event => {
									take(Array.from(event.target.files ?? []))
									event.target.value = ''
								}}
							/>
							<Button
								variant='contained'
								startIcon={<UploadFileOutlinedIcon />}
								disabled={isLoading || isError || running}
								onClick={() => upload.current?.click()}
								sx={{ whiteSpace: 'nowrap' }}
							>
								Upload model file
							</Button>
						</>
					) : (
						<Typography
							variant='body2'
							color='text.secondary'
							noWrap
							sx={{ display: 'flex', alignItems: 'center', gap: 0.75 }}
						>
							<LockOutlinedIcon sx={{ fontSize: 16 }} />
							View only · admins change the data model
						</Typography>
					)}
				</PageHeader>
				<SidePanelLayout
					side={
						(drop || selectedEntry || chosenLine) && (
							<>
								{drop}
								{chosenLine ? (
									<BatchFileDetails
										line={chosenLine}
										lines={batch.lines}
										onRetry={() => batch.retry(chosenLine.file.key)}
									/>
								) : (
									selectedEntry && (
										<ModelDetails
											entry={selectedEntry}
											mayChange={isAdmin && !running}
											onReplace={(entry, file) => take([file], { replacing: entry })}
											onDelete={setDeleting}
											coverage={selectedEntry.kind === 'ontology' ? coverage[selectedEntry.id] : undefined}
										/>
									)
								)}
							</>
						)
					}
				>
					<>
						<Box sx={{ display: 'flex', alignItems: 'baseline', gap: 1.5 }}>
							<Typography component='h1' sx={{ fontSize: 22, fontWeight: 700 }}>
								{empty && isAdmin && !shown ? 'Set up the data model' : 'Data model'}
							</Typography>
							{!isLoading && !isError && !empty && (
								<Typography variant='body2' color='text.secondary'>
									{counted(guidelines.length, 'guideline')} ·{' '}
									{counted(ontologies.length, 'ontology', 'ontologies')}
								</Typography>
							)}
						</Box>
						{!shown && (
							<Typography variant='body2' sx={{ color: '#3D4757', maxWidth: 760, lineHeight: 1.55 }}>
								{empty
									? 'Everything in gaeco refers to it, so it comes first: the classes, their properties and how they may be related.'
									: 'Which kinds of object exist, which properties they carry and how they may be related.'}
							</Typography>
						)}

						{shown && (
							<BatchCard
								batch={batch}
								ontologies={ontologies}
								declaredCount={published?.size}
								selected={chosenLine?.file.key}
								onSelect={key => setChosenLineKey(key)}
							/>
						)}

						{isLoading ? (
							<Box sx={{ display: 'flex', justifyContent: 'center', py: 8 }}>
								<CircularProgress />
							</Box>
						) : isError ? (
							<Typography color='error'>The data model could not be loaded. Reload the page to try again.</Typography>
						) : empty && !shown ? (
							isAdmin ? (
								<>
									<ModelDrop
										title='Drop the guidelines and the ontologies together'
										hint={
											<>
												They are published in the right order: guidelines first, then the ontologies that relate
												their classes. Or <ChooseFiles />. Nothing changes before you publish.
											</>
										}
										onFiles={files => take(files, { dropped: true })}
									/>
									<Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', sm: '1fr 1fr' }, gap: 1.75 }}>
										{KINDS.map(step => (
											<Paper
												key={step.kind}
												variant='outlined'
												sx={{ display: 'flex', gap: 1.5, px: 2, py: 1.75, borderRadius: '10px' }}
											>
												<KindBadge kind={step.kind} />
												<Box>
													<Typography sx={{ fontSize: 14, fontWeight: 600 }}>
														{KIND_LABEL[step.kind]}{' '}
														<Box component='span' sx={{ fontWeight: 400, color: 'text.secondary', fontSize: 12.5 }}>
															· {step.extension}
														</Box>
													</Typography>
													<Typography sx={{ fontSize: 12.5, color: '#3D4757', lineHeight: 1.45, mt: 0.375 }}>
														{step.text}
													</Typography>
												</Box>
											</Paper>
										))}
									</Box>
								</>
							) : (
								<Paper
									variant='outlined'
									sx={{ borderRadius: '12px', borderStyle: 'dashed', px: 2, py: 1.75, color: 'text.secondary' }}
								>
									<Typography variant='body2'>No data model yet. An admin sets it up here.</Typography>
								</Paper>
							)
						) : (
							!empty && (
								<>
									<Box sx={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: 1.5 }}>
										<TextField
											size='small'
											placeholder='Search models, packages, apps'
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
										<ToggleButtonGroup
											size='small'
											exclusive
											value={kind}
											onChange={(_, next: KindFilter | null) => next && setKind(next)}
											sx={{
												bgcolor: 'background.paper',
												'& .MuiToggleButton-root': { textTransform: 'none', px: 1.5 },
											}}
										>
											{KIND_FILTERS.map(option => (
												<ToggleButton key={option.value} value={option.value}>
													{option.label}
												</ToggleButton>
											))}
										</ToggleButtonGroup>
									</Box>
									<ModelGroupList
										groups={groups}
										apps={appIds}
										selected={selectedEntry}
										onSelect={choose}
										onOpenApp={packageId => openView('apps', { app: packageId })}
										coverage={coverage}
										filtered={filtered}
										notices={notices}
									/>
								</>
							)
						)}
					</>
				</SidePanelLayout>
			</Box>
			{deleting && (
				<DeleteModelDialog
					entry={deleting}
					ontologies={ontologies}
					onClose={() => setDeleting(undefined)}
					onDeleted={() => {
						setDeleting(undefined)
						setChosenLineKey(undefined)
						setChosenModel(undefined)
					}}
				/>
			)}
			<ProgressSnackbar activities={activities} locale='en-US' />
		</ThemeProvider>
	)
}

export default DataModelPage
