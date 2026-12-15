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
import { Box, Button, Checkbox, IconButton, Link, Menu, MenuItem, Paper, Tooltip, Typography, alpha } from '@mui/material'
import type { Theme } from '@mui/material/styles'
import ArrowDownwardIcon from '@mui/icons-material/ArrowDownward'
import CheckIcon from '@mui/icons-material/Check'
import CloseIcon from '@mui/icons-material/Close'
import InfoOutlinedIcon from '@mui/icons-material/InfoOutlined'
import PriorityHighIcon from '@mui/icons-material/PriorityHigh'
import { primaryTint } from '../../styles/theme'
import KindBadge from './KindBadge'
import {
	batchShare,
	changesText,
	linesText,
	publishButton,
	sentText,
	type BatchLine,
	type PublishState,
} from './batch'
import { counted, formatDate, formatSize, type ModelEntry } from './modelFiles'
import type { Batch } from './useBatch'

const TEXT = '#3D4757'
const MUTED = '#5B6576'
const FAINT = '#8A93A3'
const WARNING = '#8A4B00'
const ERROR = '#A3271F'
const ROW_BORDER = '#EEF1F6'

type Tone = 'grey' | 'green' | 'orange' | 'red' | 'blue'

const CHIP: Record<Tone, (theme: Theme) => { bgcolor: string; color: string }> = {
	grey: () => ({ bgcolor: '#EEF1F6', color: TEXT }),
	green: () => ({ bgcolor: '#E8F2EC', color: '#1E6B45' }),
	orange: () => ({ bgcolor: '#FFF1DD', color: WARNING }),
	red: () => ({ bgcolor: '#FBE7E5', color: ERROR }),
	blue: theme => ({ bgcolor: alpha(theme.palette.primary.main, 0.1), color: theme.palette.primary.main }),
}

const Chip = ({ tone, children }: { tone: Tone; children: ReactNode }) => (
	<Box
		component='span'
		sx={theme => ({
			justifySelf: 'start',
			fontSize: 12,
			fontWeight: 600,
			px: 1.25,
			py: 0.5,
			borderRadius: '12px',
			whiteSpace: 'nowrap',
			...CHIP[tone](theme),
		})}
	>
		{children}
	</Box>
)

const Bar = ({ value, height = 5 }: { value: number; height?: number }) => (
	<Box
		role='progressbar'
		aria-valuenow={Math.round(value * 100)}
		aria-valuemin={0}
		aria-valuemax={100}
		sx={{ height, mt: '6px', borderRadius: height / 2, bgcolor: '#E3E7EE', overflow: 'hidden' }}
	>
		<Box sx={{ width: `${Math.min(100, value * 100)}%`, height, bgcolor: 'primary.main', transition: 'width 0.3s ease' }} />
	</Box>
)

const SUB_COLOUR = { normal: MUTED, warning: WARNING, error: ERROR }

const STATE_CHIP: Record<BatchLine['state'], [Tone, string]> = {
	checking: ['grey', 'Checking'],
	ready: ['green', 'Ready'],
	note: ['orange', 'Ready · note'],
	'left-out': ['red', 'Left out'],
}

/** A small link-like button inside a line, which does not select the line. */
const LineLink = ({ onClick, children }: { onClick: (event: React.MouseEvent<HTMLButtonElement>) => void; children: ReactNode }) => (
	<Link
		component='button'
		type='button'
		underline='always'
		onClick={(event: React.MouseEvent<HTMLButtonElement>) => {
			event.stopPropagation()
			onClick(event)
		}}
		sx={{ fontSize: 12, fontWeight: 600, verticalAlign: 'baseline' }}
	>
		{children}
	</Link>
)

/** Change: which stored ontology a dropped one replaces, or none. */
const ChangeReplacement = ({ line, ontologies, onChoose }: { line: BatchLine; ontologies: ModelEntry[]; onChoose: (id: string | null) => void }) => {
	const [anchor, setAnchor] = useState<HTMLElement>()
	const pick = (id: string | null) => {
		setAnchor(undefined)
		onChoose(id)
	}
	return (
		<>
			<LineLink onClick={event => setAnchor(event.currentTarget)}>Change</LineLink>
			<Menu anchorEl={anchor} open={!!anchor} onClose={() => setAnchor(undefined)} onClick={event => event.stopPropagation()}>
				<MenuItem selected={!line.replaces} onClick={() => pick(null)}>
					A new ontology
				</MenuItem>
				{ontologies.map(ontology => (
					<MenuItem key={ontology.id} selected={line.replaces?.id === ontology.id} onClick={() => pick(ontology.id)}>
						Replaces {ontology.name}
					</MenuItem>
				))}
			</Menu>
		</>
	)
}

const OPEN_COLUMNS = '16px 36px minmax(0, 1fr) minmax(0, 1.55fr) 124px 32px'
const RUN_COLUMNS = '16px 32px minmax(0, 1fr) minmax(0, 1.4fr) 112px'

const Header = ({ title, subtitle, children }: { title: ReactNode; subtitle: ReactNode; children?: ReactNode }) => (
	<Box sx={{ display: 'flex', alignItems: 'center', gap: 1.5, px: 2.25, py: 1.75, borderBottom: 1, borderColor: 'divider' }}>
		<Box sx={{ flex: 1, minWidth: 0 }}>
			<Typography sx={{ fontSize: 16, fontWeight: 700 }}>{title}</Typography>
			<Typography sx={{ fontSize: 12.5, color: MUTED, mt: 0.25 }}>{subtitle}</Typography>
		</Box>
		{children}
	</Box>
)

const Strip = ({ icon, children }: { icon: ReactNode; children: ReactNode }) => (
	<Box
		sx={{
			display: 'flex',
			alignItems: 'center',
			gap: 1,
			px: 2.25,
			py: 1,
			bgcolor: '#FAFBFC',
			borderBottom: 1,
			borderColor: 'divider',
			fontSize: 12.5,
			color: MUTED,
		}}
	>
		{icon}
		<span>{children}</span>
	</Box>
)

interface BatchCardProps {
	batch: Batch
	ontologies: ModelEntry[]
	/** The classifications of the guidelines as published now, for the summary of an ontology. */
	declaredCount?: number
	selected?: string
	onSelect: (key: string) => void
}

/** The files of the batch before publishing: one line each, what it would do, and one button. */
const OpenBatch = ({ batch, ontologies, selected, onSelect }: BatchCardProps) => {
	const { lines, ignored, confirmed } = batch
	const button = publishButton(lines, confirmed)
	const guidelines = lines.filter(line => line.file.kind === 'guideline').length
	const checking = lines.some(line => line.state === 'checking')
	const withdrawal = button.withdrawal

	return (
		<>
			<Header
				title={`${counted(lines.length, 'file')} ${batch.dropped ? 'dropped' : 'chosen'}`}
				subtitle={[
					guidelines > 0 && counted(guidelines, 'guideline'),
					lines.length - guidelines > 0 && counted(lines.length - guidelines, 'ontology', 'ontologies'),
					!checking && lines.length > 1 && 'all checked',
					'nothing is published yet',
				]
					.filter(Boolean)
					.join(' · ')}
			/>
			{lines.length > 1 && (
				<Strip icon={<ArrowDownwardIcon sx={{ fontSize: 15, color: MUTED }} />}>
					Published top to bottom: the guidelines first, so the ontologies find their classes.
				</Strip>
			)}
			<Box component='ul' sx={{ m: 0, p: 0, listStyle: 'none' }}>
				{lines.map(line => {
					const chosen = line.file.key === selected
					const [tone, label] = STATE_CHIP[line.state]
					const leftOut = line.state === 'left-out'
					return (
						<Box
							component='li'
							key={line.file.key}
							role='button'
							tabIndex={0}
							aria-current={chosen ? 'true' : undefined}
							onClick={() => onSelect(line.file.key)}
							onKeyDown={event => {
								if (event.key === 'Enter' || event.key === ' ') {
									event.preventDefault()
									onSelect(line.file.key)
								}
							}}
							sx={theme => ({
								display: 'grid',
								gridTemplateColumns: { xs: '16px 36px minmax(0, 1fr) 32px', md: OPEN_COLUMNS },
								gap: 1.5,
								alignItems: 'center',
								py: 1.375,
								pl: 2.25,
								pr: 1.75,
								borderBottom: 1,
								borderColor: ROW_BORDER,
								cursor: 'pointer',
								outline: 'none',
								bgcolor: chosen ? (leftOut ? '#FDF6F5' : primaryTint(theme)) : undefined,
								boxShadow: chosen ? `inset 3px 0 0 ${leftOut ? ERROR : theme.palette.primary.main}` : undefined,
								'&:hover, &:focus-visible': { bgcolor: chosen ? undefined : 'action.hover' },
							})}
						>
							<Typography sx={{ fontSize: 12, fontWeight: 600, color: FAINT }}>{line.n}</Typography>
							<KindBadge kind={line.file.kind} />
							<Box sx={{ minWidth: 0 }}>
								<Typography sx={{ fontSize: 13.5, fontWeight: 600 }} noWrap title={line.file.file.name}>
									{line.file.file.name}
								</Typography>
								<Typography sx={{ fontSize: 12, color: MUTED, mt: 0.25 }}>{formatSize(line.file.file.size)}</Typography>
							</Box>
							<Box sx={{ minWidth: 0, gridColumn: { xs: '3 / 4', md: 'auto' } }}>
								<Typography sx={{ fontSize: 13, fontWeight: 600 }} noWrap title={line.what}>
									{line.what}
								</Typography>
								{line.sent !== undefined && <Bar value={line.sent} />}
								<Typography sx={{ fontSize: 12, color: SUB_COLOUR[line.tone], mt: 0.25 }} noWrap title={line.sub}>
									{line.sub}
									{line.file.kind === 'ontology' && line.check?.result.canPublish && (
										<>
											{' · '}
											<ChangeReplacement line={line} ontologies={ontologies} onChoose={id => batch.choose(line.file.key, id)} />
										</>
									)}
									{line.error && (
										<>
											{' · '}
											<LineLink onClick={() => batch.retry(line.file.key)}>Try again</LineLink>
										</>
									)}
								</Typography>
							</Box>
							<Box sx={{ display: { xs: 'none', md: 'block' } }}>
								<Chip tone={tone}>{label}</Chip>
							</Box>
							<Tooltip title='Remove from this batch'>
								<IconButton
									size='small'
									aria-label={`Remove ${line.file.file.name} from this batch`}
									onClick={event => {
										event.stopPropagation()
										batch.remove(line.file.key)
									}}
									sx={{ color: MUTED, gridColumn: { xs: '4', md: 'auto' }, gridRow: { xs: 1, md: 'auto' } }}
								>
									<CloseIcon fontSize='small' />
								</IconButton>
							</Tooltip>
						</Box>
					)
				})}
			</Box>
			{ignored.length > 0 && (
				<Strip icon={<InfoOutlinedIcon sx={{ fontSize: 15 }} />}>
					{ignored.map((file, index) => (
						<span key={file.name}>
							{index > 0 && ' '}
							<Box component='b' sx={{ fontWeight: 600, color: TEXT }}>
								{file.name}
							</Box>{' '}
							is ignored: {file.why}.
						</span>
					))}
				</Strip>
			)}
			<Box sx={{ display: 'flex', alignItems: 'center', flexWrap: 'wrap', gap: 1.25, px: 2.25, py: 1.5 }}>
				{button.reason && <Typography sx={{ fontSize: 13, color: MUTED }}>{button.reason}</Typography>}
				{withdrawal ? (
					<Box
						component='label'
						sx={{ display: 'flex', alignItems: 'flex-start', gap: 1, flex: 1, minWidth: 240, fontSize: 13, lineHeight: 1.45, color: TEXT, cursor: 'pointer' }}
					>
						<Checkbox
							size='small'
							checked={confirmed}
							onChange={event => batch.setConfirmed(event.target.checked)}
							sx={{ p: 0, mt: '1px' }}
						/>
						<span>
							I understand that {linesText(withdrawal.lines)} {withdrawal.lines.length === 1 ? 'removes' : 'remove'}{' '}
							{withdrawal.classCount > 0 && (
								<>
									<Box component='b' sx={{ fontWeight: 600, color: 'text.primary' }}>
										{counted(withdrawal.classCount, 'class', 'classes')}
									</Box>{' '}
									({withdrawal.classes.slice(0, 6).join(', ')}
									{withdrawal.classCount > 6 && ', …'})
								</>
							)}
							{withdrawal.classCount > 0 && withdrawal.properties > 0 && ' and '}
							{withdrawal.properties > 0 && (
								<Box component='b' sx={{ fontWeight: 600, color: 'text.primary' }}>
									{counted(withdrawal.properties, 'property', 'properties')}
								</Box>
							)}{' '}
							from the model.
						</span>
					</Box>
				) : (
					<Box sx={{ flex: 1 }} />
				)}
				<Button onClick={batch.close} sx={{ color: TEXT }}>
					Cancel
				</Button>
				<Button variant='contained' disabled={button.disabled} onClick={batch.publish}>
					{button.label}
				</Button>
			</Box>
		</>
	)
}

/** What a published or publishing line did, with the verb of its change. */
const verbOf = (line: BatchLine) => (line.replaces ? 'Replaced' : 'New')

const doneText = (line: BatchLine, declaredCount?: number): { text: string; colour: string } => {
	const result = line.check?.result
	if (line.check?.kind === 'guideline') {
		const r = line.check.result
		return {
			text: line.replaces
				? `Replaced · ${changesText(r)}`
				: `New · ${counted(r.classificationCount, 'class', 'classes')}, ${counted(r.propertyCount, 'property', 'properties')}`,
			colour: TEXT,
		}
	}
	if (line.unknown.length > 0)
		return {
			text: `${verbOf(line)} · ${counted(line.unknown.length, 'class it names is', 'classes it names are')} in no guideline yet`,
			colour: WARNING,
		}
	const named = result && 'classUris' in result ? result.classUris.length : 0
	return {
		text: `${verbOf(line)} · relates ${named.toLocaleString()}${declaredCount ? ` of ${counted(declaredCount, 'class', 'classes')}` : ' classes'}`,
		colour: TEXT,
	}
}

const runningText = (line: BatchLine, state: PublishState | undefined, waitingFor: BatchLine | undefined, guidelinesLeft: boolean) => {
	const verb = verbOf(line)
	switch (state?.status) {
		case 'sending':
			return `${verb} · sending ${sentText(state.sent, state.total)}`
		case 'publishing':
			if (state.total === 0) return `${verb} · stored, publishing`
			return state.retrying
				? `${verb} · stuck after ${state.applied.toLocaleString()} of ${counted(state.total, 'change')}, retrying`
				: `${verb} · ${state.applied.toLocaleString()} of ${counted(state.total, 'change')} sent`
		case 'published':
			return `${verb} · published`
		case 'failed':
			return `Not published: ${state.error}`
		default:
			if (line.file.kind === 'ontology' && guidelinesLeft) return 'Starts when the guidelines are done'
			return waitingFor ? `${verb} after line ${waitingFor.n}` : `${verb} next`
	}
}

const RUN_CHIP: Record<PublishState['status'], [Tone, string]> = {
	waiting: ['grey', 'Waiting'],
	sending: ['blue', 'Publishing'],
	publishing: ['blue', 'Publishing'],
	published: ['green', 'Published'],
	failed: ['red', 'Failed'],
}

const leftOutText = (line: BatchLine, done: boolean) =>
	line.error
		? `Not checked: ${line.error}${done ? ' · drop it again' : ''}`
		: `Not published: ${counted(line.issues.length, 'error')}${done ? ' · drop the fixed file' : ''}`

/** The batch while it is published, and the summary once it is through. */
const RunningBatch = ({ batch, declaredCount }: BatchCardProps) => {
	const { order, publishing, phase } = batch
	const done = phase === 'done'
	const leftOut = batch.atPublish.filter(line => !order.some(step => step.key === line.file.key))
	const states = order.map(step => publishing[step.key])
	const published = states.filter(state => state?.status === 'published').length
	const failed = states.filter(state => state?.status === 'failed').length
	const running = order.findIndex(step => {
		const status = publishing[step.key]?.status
		return status === 'sending' || status === 'publishing'
	})
	const share = batchShare(
		order.map(step => step.key),
		publishing,
	)
	const guidelinesLeft = order.some(
		step => step.line.file.kind === 'guideline' && !['published', 'failed'].includes(publishing[step.key]?.status ?? ''),
	)
	const title = done
		? [
				`${counted(published, 'file')} published`,
				failed > 0 && `${failed} failed`,
				leftOut.length > 0 && `${leftOut.length} left out`,
			]
				.filter(Boolean)
				.join(' · ')
		: `Publishing ${counted(order.length, 'file')}`

	return (
		<>
			{done ? (
				<Header
					title={title}
					subtitle={`${formatDate(batch.finishedAt?.toISOString())} · every module that uses the data model takes the change over on its own`}
				>
					<Box
						aria-hidden
						sx={{
							order: -1,
							display: 'grid',
							placeItems: 'center',
							width: 30,
							height: 30,
							flex: 'none',
							borderRadius: '50%',
							bgcolor: failed > 0 ? '#FFF1DD' : '#E8F2EC',
							color: failed > 0 ? WARNING : '#1E6B45',
						}}
					>
						{failed > 0 ? <PriorityHighIcon sx={{ fontSize: 17 }} /> : <CheckIcon sx={{ fontSize: 17 }} />}
					</Box>
					<Button variant='outlined' onClick={batch.close}>
						Done
					</Button>
				</Header>
			) : (
				<Box sx={{ px: 2.25, pt: 1.75, pb: 1.5, borderBottom: 1, borderColor: 'divider' }}>
					<Box sx={{ display: 'flex', alignItems: 'baseline', gap: 1.5, flexWrap: 'wrap' }}>
						<Typography sx={{ fontSize: 16, fontWeight: 700 }}>{title}</Typography>
						<Typography sx={{ fontSize: 12.5, color: MUTED, flex: 1 }}>
							line {Math.max(1, running + 1)} of {order.length} · you can keep working or leave the page
						</Typography>
						<Typography sx={{ fontSize: 13, fontWeight: 600, color: TEXT }}>{Math.round(share * 100)} %</Typography>
					</Box>
					<Bar value={share} height={8} />
				</Box>
			)}
			<Box component='ul' sx={{ m: 0, p: 0, listStyle: 'none' }}>
				{order.map((step, index) => {
					const state = publishing[step.key]
					const line = step.line
					const active = state?.status === 'sending' || state?.status === 'publishing'
					const [tone, label] = RUN_CHIP[state?.status ?? 'waiting']
					const firstWaiting = order.findIndex(other => (publishing[other.key]?.status ?? 'waiting') === 'waiting')
					const summary = done && state?.status === 'published' ? doneText(line, declaredCount) : undefined
					return (
						<Box
							component='li'
							key={step.key}
							sx={theme => ({
								display: 'grid',
								gridTemplateColumns: RUN_COLUMNS,
								gap: 1.5,
								alignItems: 'center',
								px: 2.25,
								py: 1,
								borderBottom: 1,
								borderColor: ROW_BORDER,
								bgcolor: active ? alpha(theme.palette.primary.main, 0.035) : undefined,
							})}
						>
							<Typography sx={{ fontSize: 12, fontWeight: 600, color: FAINT }}>{index + 1}</Typography>
							<KindBadge kind={line.file.kind} size={32} />
							<Typography sx={{ fontSize: 13.5, fontWeight: 600 }} noWrap title={line.file.file.name}>
								{line.name}
							</Typography>
							<Box sx={{ minWidth: 0 }}>
								<Typography
									sx={{ fontSize: 12.5, color: summary?.colour ?? (state?.status === 'failed' ? ERROR : TEXT) }}
									noWrap
								>
									{summary?.text ??
										runningText(line, state, index > firstWaiting && firstWaiting >= 0 ? order[index - 1].line : undefined, guidelinesLeft)}
									{state?.status === 'failed' && done && (
										<>
											{' · '}
											<LineLink onClick={() => batch.retryPublish(step.key)}>Try again</LineLink>
										</>
									)}
								</Typography>
								{state?.status === 'sending' && <Bar value={state.total ? state.sent / state.total : 0} height={4} />}
								{state?.status === 'publishing' && state.total > 0 && <Bar value={state.applied / state.total} height={4} />}
							</Box>
							<Chip tone={tone}>{label}</Chip>
						</Box>
					)
				})}
				{leftOut.map(line => (
					<Box
						component='li'
						key={line.file.key}
						sx={{
							display: 'grid',
							gridTemplateColumns: RUN_COLUMNS,
							gap: 1.5,
							alignItems: 'center',
							px: 2.25,
							py: 1,
							borderBottom: 1,
							borderColor: ROW_BORDER,
							color: FAINT,
						}}
					>
						<Typography sx={{ fontSize: 12, fontWeight: 600 }}>–</Typography>
						<KindBadge kind={line.file.kind} size={32} dim />
						<Typography sx={{ fontSize: 13.5, fontWeight: 600 }} noWrap>
							{line.file.file.name}
						</Typography>
						<Typography sx={{ fontSize: 12.5, color: ERROR }} noWrap>
							{leftOutText(line, done)}
						</Typography>
						<Chip tone='red'>Left out</Chip>
					</Box>
				))}
			</Box>
		</>
	)
}

/**
 * The files dropped or chosen, as one batch in one card: checked, published in order, summed up.
 */
const BatchCard = (props: BatchCardProps) => {
	const done = props.batch.phase === 'done'
	const failed = Object.values(props.batch.publishing).some(state => state.status === 'failed')
	return (
		<Paper
			component='section'
			aria-label={props.batch.phase === 'open' ? 'Files to publish' : done ? 'Result' : 'Publishing'}
			variant='outlined'
			sx={theme => ({
				borderRadius: '12px',
				overflow: 'hidden',
				borderColor: done && !failed ? '#BFDCCB' : alpha(theme.palette.primary.main, 0.22),
				boxShadow: done ? 'none' : `0 2px 10px ${alpha(theme.palette.primary.main, 0.07)}`,
			})}
		>
			{props.batch.phase === 'open' ? <OpenBatch {...props} /> : <RunningBatch {...props} />}
		</Paper>
	)
}

export default BatchCard
