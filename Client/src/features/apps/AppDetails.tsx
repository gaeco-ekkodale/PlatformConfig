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
import { Box, Button, ButtonBase, Chip, CircularProgress, Paper, Tooltip, Typography } from '@mui/material'
import BuildOutlinedIcon from '@mui/icons-material/BuildOutlined'
import CheckCircleOutlineIcon from '@mui/icons-material/CheckCircleOutlined'
import ErrorOutlineIcon from '@mui/icons-material/ErrorOutlined'
import type { AppClientStatus, AppModelStatus } from '@api/platformconfig/apps'
import KindBadge from '../dataModel/KindBadge'
import { formatDate, ownerText } from '../dataModel/modelFiles'
import type { UseCaseItem } from '../useCases/catalog'
import { STATE_LABEL, repairable, type AppRow } from './appRows'
import UseCaseAssignment from './UseCaseAssignment'

const Section = ({ title, hint, children }: { title: string; hint?: string; children: ReactNode }) => (
	<Box sx={{ pt: 1.75, mt: 1.75, borderTop: 1, borderColor: '#EEF1F6' }}>
		<Typography sx={{ fontSize: 12, fontWeight: 600, color: 'text.secondary', mb: hint ? 0.25 : 0.75 }}>
			{title}
		</Typography>
		{hint && (
			<Typography variant='caption' color='text.secondary' component='div' sx={{ mb: 0.75 }}>
				{hint}
			</Typography>
		)}
		{children}
	</Box>
)

const Fact = ({ label, value }: { label: string; value: string }) => (
	<Box sx={{ display: 'flex', gap: 2, py: 0.25 }}>
		<Typography variant='body2' color='text.secondary' sx={{ width: 90, flex: 'none' }}>
			{label}
		</Typography>
		<Typography variant='body2' sx={{ minWidth: 0, overflowWrap: 'anywhere' }}>
			{value}
		</Typography>
	</Box>
)

/** What is wrong, in amber, where it belongs. */
export const Problems = ({ problems }: { problems: string[] }) =>
	problems.length === 0 ? null : (
		<Box sx={{ display: 'flex', gap: 0.5, color: '#8A4B00', mt: 0.25 }}>
			<ErrorOutlineIcon sx={{ fontSize: 16, mt: 0.25 }} />
			<Box sx={{ minWidth: 0 }}>
				{problems.map(problem => (
					<Typography key={problem} variant='body2' sx={{ overflowWrap: 'anywhere' }}>
						{problem}
					</Typography>
				))}
			</Box>
		</Box>
	)

const ClientAccess = ({ client, problems }: { client: AppClientStatus; problems: string[] }) => {
	const what = [
		client.backendServices.length > 0 ? `Backend (${client.backendServices.join(', ')})` : undefined,
		client.mfe ? 'MFE' : undefined,
		client.kafka ? 'Kafka' : undefined,
		client.inboxTopic ? `Inbox ${client.inboxTopic}` : undefined,
	].filter(Boolean)
	const roles = Object.entries(client.roles)
	return (
		<Box sx={{ py: 0.75, '&:not(:last-of-type)': { borderBottom: 1, borderColor: '#F2F4F7' } }}>
			<Box sx={{ display: 'flex', alignItems: 'center', gap: 0.75 }}>
				<Typography sx={{ fontSize: 14, fontWeight: 600, minWidth: 0 }} noWrap>
					{client.clientId}
				</Typography>
				{problems.length === 0 && client.exists != null && (
					<Tooltip title='In place in Keycloak and Kafka'>
						<CheckCircleOutlineIcon sx={{ fontSize: 16, color: 'success.main' }} />
					</Tooltip>
				)}
			</Box>
			<Typography variant='caption' color='text.secondary' component='div'>
				{what.join(' · ') || 'No backend, no MFE'}
			</Typography>
			{roles.length > 0 && (
				<Typography variant='body2' sx={{ color: '#3D4757' }}>
					Roles:{' '}
					{roles.map(([role, description], index) => (
						<Tooltip key={role} title={description}>
							<span>
								{index > 0 && ', '}
								{role}
							</span>
						</Tooltip>
					))}
				</Typography>
			)}
			{client.audiences.length > 0 && (
				<Typography variant='body2' sx={{ color: '#3D4757' }}>
					Calls: {client.audiences.join(', ')}
				</Typography>
			)}
			<Problems problems={problems} />
		</Box>
	)
}

const ModelLine = ({
	model,
	problem,
	onOpen,
}: {
	model: AppModelStatus
	problem?: string
	onOpen?: () => void
}) => {
	const content = (
		<Box sx={{ display: 'flex', alignItems: 'center', gap: 1.25, minWidth: 0, width: '100%' }}>
			<KindBadge kind={model.kind === 'Guideline' ? 'guideline' : 'ontology'} size={28} />
			<Box sx={{ minWidth: 0, flex: 1 }}>
				<Typography sx={{ fontSize: 14, fontWeight: 600, color: onOpen ? 'primary.main' : undefined }} noWrap>
					{model.name || model.path}
				</Typography>
				<Typography variant='caption' color='text.secondary' component='div' noWrap>
					{model.path}
					{(model.archivedFrom || model.archived) &&
						` · ${ownerText({ owner: model.owner ?? undefined, archivedFrom: model.archivedFrom ?? undefined })}`}
				</Typography>
			</Box>
		</Box>
	)
	return (
		<Box sx={{ py: 0.5 }}>
			{onOpen ? (
				<ButtonBase onClick={onOpen} sx={{ width: '100%', textAlign: 'left', borderRadius: 1 }}>
					{content}
				</ButtonBase>
			) : (
				content
			)}
			<Problems problems={problem ? [problem] : []} />
		</Box>
	)
}

/**
 * The chosen app: its package and state, which use cases it may use, its access (clients, roles, calls, Kafka,
 * inbox), its interface (MFEs and viewers) and its models, each with its problems.
 */
const AppDetails = ({
	row,
	useCases,
	isAdmin,
	repairing,
	onRepair,
	onOpenModel,
	onOpenUseCases,
}: {
	row: AppRow
	useCases: UseCaseItem[]
	isAdmin: boolean
	repairing: boolean
	onRepair: () => void
	onOpenModel: (kind: 'guideline' | 'ontology', id: string) => void
	onOpenUseCases: () => void
}) => {
	const { item, problems } = row
	const kafkaClients = item.clients.filter(client => client.kafka)
	return (
		<Paper variant='outlined' sx={{ borderRadius: '12px', px: 2.5, py: 2.25 }}>
			<Box sx={{ display: 'flex', alignItems: 'flex-start', gap: 1 }}>
				<Box sx={{ flex: 1, minWidth: 0 }}>
					<Typography sx={{ fontSize: 11.5, fontWeight: 600, letterSpacing: '0.6px', color: 'text.secondary' }}>
						APP
					</Typography>
					<Typography component='h2' sx={{ fontSize: 18, fontWeight: 700, lineHeight: 1.3, overflowWrap: 'anywhere' }}>
						{row.name}
					</Typography>
				</Box>
				{isAdmin && repairable(item, problems) && (
					<Button
						size='small'
						variant='outlined'
						startIcon={repairing ? <CircularProgress size={14} /> : <BuildOutlinedIcon />}
						disabled={repairing}
						onClick={onRepair}
					>
						Repair
					</Button>
				)}
			</Box>
			<Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 0.75, mt: 1 }}>
				<Chip size='small' variant='outlined' label={STATE_LABEL[item.state]} />
				{problems.count === 0 ? (
					<Chip size='small' variant='outlined' color='success' label='In place' />
				) : (
					<Chip
						size='small'
						variant='outlined'
						color='warning'
						label={`${problems.count} ${problems.count === 1 ? 'problem' : 'problems'}`}
					/>
				)}
			</Box>
			<Box sx={{ mt: 1.25 }}>
				{item.state !== 'observed' && <Fact label='Package' value={item.packageId} />}
				{item.stack && <Fact label='Stack' value={item.stack} />}
				{item.updatedAt && <Fact label='Updated' value={formatDate(item.updatedAt)} />}
			</Box>
			<Problems problems={problems.package} />

			<Section
				title='Use cases'
				hint={kafkaClients.length > 0 ? 'Which use cases the app may read and write on Kafka.' : undefined}
			>
				{kafkaClients.length === 0 ? (
					<Typography variant='body2' color='text.secondary'>
						The app uses no Kafka, so it has no use cases.
					</Typography>
				) : (
					kafkaClients.map(client => (
						<UseCaseAssignment
							key={client.clientId}
							client={client}
							useCases={useCases}
							isAdmin={isAdmin}
							label={kafkaClients.length > 1 ? client.clientId : undefined}
							onOpenUseCases={onOpenUseCases}
						/>
					))
				)}
			</Section>

			<Section title='Access'>
				{item.clients.length === 0 ? (
					<Typography variant='body2' color='text.secondary'>
						No clients.
					</Typography>
				) : (
					item.clients.map(client => (
						<ClientAccess key={client.clientId} client={client} problems={problems.clients[client.clientId] ?? []} />
					))
				)}
			</Section>

			<Section title='Interface'>
				{item.mfes.length === 0 ? (
					<Typography variant='body2' color='text.secondary'>
						No MFE or viewer.
					</Typography>
				) : (
					item.mfes.map(mfe => (
						<Typography
							key={`${mfe.client}/${mfe.exposedModule}/${mfe.viewerTitle}`}
							variant='body2'
							sx={{ color: '#3D4757', py: 0.25 }}
						>
							{mfe.viewerTitle
								? `Viewer ${mfe.viewerTitle}`
								: `${mfe.displayName ?? mfe.exposedModule}${mfe.route ? ` · ${mfe.route}` : ''}`}{' '}
							<Box component='span' sx={{ color: 'text.secondary' }}>
								({mfe.exposedModule}
								{mfe.state && mfe.state !== 'running' ? `, ${mfe.state}` : ''})
							</Box>
						</Typography>
					))
				)}
			</Section>

			<Section title='Data model'>
				{item.models.length === 0 ? (
					<Typography variant='body2' color='text.secondary'>
						The app brings no models.
					</Typography>
				) : (
					item.models.map(model => (
						<ModelLine
							key={model.path}
							model={model}
							problem={problems.models[model.path]}
							onOpen={
								model.modelId
									? () => onOpenModel(model.kind === 'Guideline' ? 'guideline' : 'ontology', model.modelId!)
									: undefined
							}
						/>
					))
				)}
			</Section>
		</Paper>
	)
}

export default AppDetails
