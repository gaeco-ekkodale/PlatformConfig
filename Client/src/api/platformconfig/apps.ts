// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { requestJson, type ApiTarget } from '../http.ts'
import type { AppUseCasesStatus, AvailableUseCase } from './useCases.ts'

/** The PlatformConfig Server: the apps of the environment, as it registered them. */
export const PlatformConfigAPI: ApiTarget = { BASE: '' }

/** A client as the labels declare it and, where read, as Keycloak and Kafka have it. */
export type AppClientStatus = {
	clientId: string
	backendServices: string[]
	mfe: boolean
	kafka: boolean
	inbox: boolean
	roles: Record<string, string>
	audiences: string[]
	inboxTopic?: string | null
	/** Null when Keycloak could not be read. */
	exists?: boolean | null
	enabled?: boolean | null
	serviceAccount?: boolean | null
	kafkaScope?: boolean | null
	missingRoles: string[]
	missingAcls: string[]
	/** The use cases a Kafka client may read and write; absent while the server does not send it. Read it through useCases.ts. */
	useCases?: AppUseCasesStatus | null
}

export type AppModelStatus = {
	path: string
	kind: 'Ontology' | 'Guideline'
	modelId?: string | null
	identifier?: string | null
	archived: boolean
	uploaded: boolean
	owner?: string | null
	archivedFrom?: string | null
	name?: string | null
	error?: string | null
}

export type AppMfeStatus = {
	client?: string | null
	displayName?: string | null
	route?: string | null
	exposedModule?: string | null
	viewerTitle?: string | null
	state?: string | null
}

export type AppPackageStatus = {
	packageId: string
	state: 'installed' | 'prepared' | 'uninstalled' | 'observed' | 'platform'
	stack?: string | null
	updatedAt?: string | null
	clients: AppClientStatus[]
	models: AppModelStatus[]
	mfes: AppMfeStatus[]
	problems: string[]
}

export type AppsOverview = {
	packages: AppPackageStatus[]
	snapshotReceivedAt?: string | null
	pluginHostError?: string | null
	kafkaEnabled: boolean
	/** The use cases the server knows; absent while it does not send them. Read it through useCases.ts. */
	useCases?: AvailableUseCase[] | null
}

export const getApps = () => requestJson<AppsOverview>(PlatformConfigAPI, 'GET', 'apps')

export const repairApp = (packageId: string) =>
	requestJson<{ errors: string[] }>(PlatformConfigAPI, 'POST', `apps/${encodeURIComponent(packageId)}/repair`)
