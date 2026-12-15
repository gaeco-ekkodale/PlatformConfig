// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useLayoutEffect, useRef, useState, type ReactNode, type RefObject } from 'react'
import { Box } from '@mui/material'

/** The height of the sticky page header. */
const HEADER_HEIGHT = 60

/** The bottom of the visible area: the nearest scrolling ancestor's, else the window's. */
const visibleBottom = (element: HTMLElement) => {
	for (let parent = element.parentElement; parent; parent = parent.parentElement) {
		const overflow = getComputedStyle(parent).overflowY
		if ((overflow === 'auto' || overflow === 'scroll') && parent.scrollHeight > parent.clientHeight)
			return Math.min(parent.getBoundingClientRect().bottom, window.innerHeight)
	}
	return window.innerHeight
}

/**
 * The height from the element's top to the bottom of the visible area, kept up to date while the page scrolls or
 * resizes. The host may put its own bars around the page, so the window height alone does not fit.
 */
const useVisibleHeight = (ref: RefObject<HTMLElement | null>, active: boolean) => {
	const [height, setHeight] = useState<number>()
	useLayoutEffect(() => {
		const element = ref.current
		if (!active || !element) return
		let frame = 0
		const update = () => {
			cancelAnimationFrame(frame)
			frame = requestAnimationFrame(() => {
				const top = Math.max(element.getBoundingClientRect().top, 0)
				setHeight(Math.max(240, Math.floor(visibleBottom(element) - top)))
			})
		}
		update()
		window.addEventListener('resize', update)
		window.addEventListener('scroll', update, true)
		const observer = new ResizeObserver(update)
		observer.observe(document.body)
		return () => {
			cancelAnimationFrame(frame)
			window.removeEventListener('resize', update)
			window.removeEventListener('scroll', update, true)
			observer.disconnect()
		}
	}, [ref, active])
	return height
}

/**
 * A page body with an optional side panel docked to the right edge, filling the visible height below the header and
 * scrolling on its own. The main column keeps its width limit and centres in the space left; on narrow screens the
 * panel follows below. Cards placed directly in the panel lose their frame, the panel is theirs.
 */
const SidePanelLayout = ({ children, side, width = 440 }: { children: ReactNode; side?: ReactNode; width?: number }) => {
	const panel = useRef<HTMLElement>(null)
	const height = useVisibleHeight(panel, !!side)
	return (
		<Box sx={{ display: { lg: 'flex' }, alignItems: 'flex-start' }}>
			<Box sx={{ flex: 1, minWidth: 0 }}>
				<Box
					sx={{
						maxWidth: 1360,
						mx: 'auto',
						px: { xs: 2, md: 5 },
						py: 3.5,
						display: 'flex',
						flexDirection: 'column',
						gap: 2,
					}}
				>
					{children}
				</Box>
			</Box>
			{side && (
				<Box
					ref={panel}
					component='aside'
					sx={{
						width: { lg: width },
						flexShrink: 0,
						position: { lg: 'sticky' },
						top: { lg: HEADER_HEIGHT },
						height: { lg: height ?? `calc(100vh - ${HEADER_HEIGHT}px)` },
						overflowY: { lg: 'auto' },
						overscrollBehavior: 'contain',
						bgcolor: 'background.paper',
						borderLeft: { lg: 1 },
						borderTop: { xs: 1, lg: 0 },
						borderColor: 'divider',
						px: { xs: 2, md: 3 },
						py: 3,
						display: 'flex',
						flexDirection: 'column',
						gap: 2.5,
						// With a fixed height the content scrolls instead of shrinking.
						'& > *': { flexShrink: 0 },
						'& > .MuiPaper-outlined': { border: 0, borderRadius: 0, px: 0, py: 0, bgcolor: 'transparent' },
					}}
				>
					{side}
				</Box>
			)}
		</Box>
	)
}

export default SidePanelLayout
