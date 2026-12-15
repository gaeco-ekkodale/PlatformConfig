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
import { Route, Routes } from 'react-router-dom'
import { useLayoutEffect } from 'react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import ProgressSnackbar from './features/progress/ProgressSnackbar'
import ConfigPage from './pages/ConfigPage'
import { OpenAPI as GuidelineAPI } from '@api/guideline/core/OpenAPI'
import { OpenAPI as OntologyAPI } from '@api/ontology/core/OpenAPI'
import { PlatformConfigAPI } from '@api/platformconfig/apps'
import { OpenAPI as UseCaseAPI } from '@api/usecase/core/OpenAPI'
import './index.css'

// set API-URLs from environment variables
OntologyAPI.BASE = import.meta.env.VITE_ONTOLOGY_API_URL
GuidelineAPI.BASE = import.meta.env.VITE_GUIDELINE_API_URL
PlatformConfigAPI.BASE = import.meta.env.VITE_PLATFORMCONFIG_API_URL
UseCaseAPI.BASE = import.meta.env.VITE_USECASE_API_URL

const setTokens = (value: string | undefined) => {
	OntologyAPI.TOKEN = value
	GuidelineAPI.TOKEN = value
	PlatformConfigAPI.TOKEN = value
	UseCaseAPI.TOKEN = value
}

// One client for the module, so the cache survives re-renders of App.
const queryClient = new QueryClient()

function App() {
	const auth = useAuth()
	const accessToken = auth.user?.access_token || undefined

	// A layout effect, not a plain effect: it runs before the passive effects of the whole
	// tree, and React Query only starts fetching from those - so even the very first
	// requests carry the token. (Assigning it during render would mutate a global there.)
	useLayoutEffect(() => {
		setTokens(accessToken)
	}, [accessToken])

	return (
		<QueryClientProvider client={queryClient}>
			<ProgressSnackbar locale='en-US' />
			{/* No wrapper element: the page's minHeight: 100% refers to the host's plugin area. */}
			<Routes>
				<Route path='/*' element={<ConfigPage />} />
			</Routes>
		</QueryClientProvider>
	)
}

export default App
