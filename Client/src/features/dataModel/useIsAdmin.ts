// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useAuth } from 'react-oidc-context'

/** The client role of an admin, as the Guideline and Ontology Services check it. */
const ADMIN_ROLE = 'admin'

type TokenClaims = {
	azp?: string
	resource_access?: Record<string, { roles?: string[] }>
}

const claimsOf = (token: string): TokenClaims | undefined => {
	try {
		const payload = token.split('.')[1]
		const json = atob(payload.replace(/-/g, '+').replace(/_/g, '/'))
		return JSON.parse(json) as TokenClaims
	} catch {
		return undefined
	}
}

/**
 * The realm client whose roles count in the PluginHost. The shell exchanges the token through its
 * own client (that one is the azp) for this client as the audience; the services read the role
 * here too (Keycloak:ClientId).
 */
const PLATFORM_CONFIG_CLIENT = 'core-platform-config'

/**
 * Whether the user may change the data model: the access token lists the role admin among the
 * roles of the platform config client - or, on its own, of the client the app logged in as. The
 * services decide the same way and refuse anyone else; this only hides what would be refused.
 */
export const useIsAdmin = () => {
	const token = useAuth().user?.access_token
	const claims = token ? claimsOf(token) : undefined
	const clients = [PLATFORM_CONFIG_CLIENT, claims?.azp]
	return clients.some(
		client => !!client && !!claims?.resource_access?.[client]?.roles?.includes(ADMIN_ROLE),
	)
}
