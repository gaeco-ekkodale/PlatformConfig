// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useSearchParams } from 'react-router-dom'
import AppsPage from '../features/apps/AppsPage'
import DataModelPage from '../features/dataModel/DataModelPage'
import UseCasesPage from '../features/useCases/UseCasesPage'
import ViewTabs from '../components/ViewTabs'
import { useOpenView, viewOf } from '../components/viewParams'

/**
 * The use cases, the apps and the data model of the environment. The view and its selection are search parameters,
 * so they work under any route the host mounts the module at and links between the views keep them.
 */
const ConfigPage = () => {
	const [params] = useSearchParams()
	const openView = useOpenView()
	const view = viewOf(params.get('view'))
	const nav = <ViewTabs value={view} onChange={next => openView(next, undefined, true)} />
	return view === 'apps' ? (
		<AppsPage nav={nav} />
	) : view === 'usecases' ? (
		<UseCasesPage nav={nav} />
	) : (
		<DataModelPage nav={nav} />
	)
}

export default ConfigPage
