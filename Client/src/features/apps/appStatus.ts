// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { AppClientStatus, AppModelStatus, AppPackageStatus } from '@api/platformconfig/apps'

/** An uninstalled package has its clients disabled on purpose. */
export const packageIsOff = (item: AppPackageStatus) => item.state === 'uninstalled'

/** What Keycloak and Kafka lack of what the client declares; empty when it is in place or could not be read. */
export const clientProblems = (client: AppClientStatus, off = false): string[] => {
	if (client.exists == null) return []
	if (!client.exists) return [`${client.clientId} is missing in Keycloak`]
	const problems: string[] = []
	if (!off && client.enabled === false) problems.push(`${client.clientId} is disabled`)
	if (client.backendServices.length > 0 && client.serviceAccount === false)
		problems.push(`${client.clientId} has no service account`)
	if (client.kafka && client.kafkaScope === false) problems.push(`${client.clientId} lacks the scope kafka`)
	if (client.missingRoles.length > 0) problems.push(`Roles missing: ${client.missingRoles.join(', ')}`)
	if (client.missingAcls.length > 0)
		problems.push(
			`${client.missingAcls.length} Kafka ${client.missingAcls.length === 1 ? 'right' : 'rights'} missing`,
		)
	return problems
}

/** What is wrong with a model, or undefined when the service has it as declared. */
export const modelProblem = (model: AppModelStatus): string | undefined => {
	if (model.error) return model.error
	if (model.archived) return model.archivedFrom || !model.owner ? undefined : 'Not archived yet'
	if (!model.uploaded) return 'Not uploaded yet'
	if (model.modelId && !model.owner && !model.name) return 'Missing in its service'
	return undefined
}
