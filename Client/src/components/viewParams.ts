// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useCallback } from 'react'
import { useSearchParams } from 'react-router-dom'

/** The views of the module, as the search parameter view names them. */
export type View = 'usecases' | 'apps' | 'model'

/** The parameters a view keeps its selection in: ?app=<packageId>, ?model=<kind>:<id>, ?usecase=<id>. */
const SELECTIONS = ['app', 'model', 'usecase'] as const

export const viewOf = (value: string | null): View =>
	value === 'apps' || value === 'usecases' ? value : 'model'

/**
 * A selection kept in the URL, so a link opens it: its value, and a setter that replaces the entry in the history
 * (choosing a row is no step back).
 */
export const useSelectionParam = (name: (typeof SELECTIONS)[number]) => {
	const [params, setParams] = useSearchParams()
	const value = params.get(name) ?? undefined
	const set = useCallback(
		(next: string | undefined) =>
			setParams(
				current => {
					const updated = new URLSearchParams(current)
					if (next) updated.set(name, next)
					else updated.delete(name)
					return updated
				},
				{ replace: true },
			),
		[name, setParams],
	)
	return [value, set] as const
}

/** Opens a view, with a selection in it if one is given; a new entry in the history, so back returns. */
export const useOpenView = () => {
	const [, setParams] = useSearchParams()
	return useCallback(
		(view: View, selection?: Partial<Record<(typeof SELECTIONS)[number], string>>, replace = false) =>
			setParams(
				current => {
					const updated = new URLSearchParams(current)
					updated.set('view', view)
					for (const name of SELECTIONS) updated.delete(name)
					for (const name of SELECTIONS) {
						const value = selection?.[name]
						if (value) updated.set(name, value)
					}
					return updated
				},
				{ replace },
			),
		[setParams],
	)
}
