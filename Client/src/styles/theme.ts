// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { alpha, createTheme, type Theme } from '@mui/material'

/**
 * A colour the PluginHost sets on the root for every module, so that all share one scheme; the
 * host's own default when the module runs on its own.
 */
const hostColour = (name: string, fallback: string) => {
	if (typeof document === 'undefined') return fallback
	return getComputedStyle(document.documentElement).getPropertyValue(name).trim() || fallback
}

/**
 * The theme of the module in the colours of the host. Made when the module mounts rather than
 * when it is loaded: MUI computes shades from the colours, so it needs them as values, and the
 * host's stylesheet is applied by then.
 */
export const createBaseTheme = () =>
	createTheme({
		palette: {
			primary: { main: hostColour('--app-color-primary', '#0d0599') },
			secondary: { main: hostColour('--app-color-secondary', '#98cdfa') },
			background: { default: hostColour('--app-color-light', '#f5f7f9') },
		},
		typography: {
			fontFamily: ['Roboto', '"Helvetica Neue"', 'Arial', 'sans-serif'].join(','),
		},
		// The buttons of every gaeco module look the same: flat, rounded, in sentence case.
		components: {
			MuiButton: {
				defaultProps: { disableElevation: true },
				styleOverrides: {
					root: { textTransform: 'none', fontWeight: 600, borderRadius: 8 },
					sizeMedium: { minHeight: 36 },
					// Contained keeps MUI's own hover, the primary colour a shade darker.
					outlined: ({ ownerState, theme }) =>
						ownerState.color === 'error'
							? {}
							: {
									color: theme.palette.text.primary,
									borderColor: '#D5DAE3',
									'&:hover': { borderColor: '#9AA3B2', backgroundColor: '#F8F9FB' },
								},
				},
			},
		},
	})

/** A light tint of the host's primary colour, for the chosen entry. */
export const primaryTint = (theme: Theme) => alpha(theme.palette.primary.main, 0.07)
