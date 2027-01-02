/**
 * Painted Nano Banana 3 gauntleted-dagger & armored-glove RPG cursors for Crossroads (all 12
 * semantic states), backed by crisp antique-brass SVG states where semantic vector icons shine.
 */
import type { CursorArt, CursorState } from './worlds/worlds-cursor.js';

export const DEFAULT_CROSSROADS_CURSOR_SIZE = 38;

export function buildCrossroadsCursorArt(size = DEFAULT_CROSSROADS_CURSOR_SIZE): Readonly<Record<CursorState, CursorArt>> {
  const half = Math.round(size / 2);
  const tip = Math.max(1, Math.round((size / 38) * 1));
  return Object.freeze({
    default: {
      imageUrl: 'product-content/ui-art/cursors/cursor-default.png',
      hotspot: [tip, tip],
      size,
    },
    pointer: {
      imageUrl: 'product-content/ui-art/cursors/cursor-pointer.png',
      hotspot: [tip, tip],
      size,
    },
    grab: {
      imageUrl: 'product-content/ui-art/cursors/cursor-grab.png',
      hotspot: [half, half],
      size,
    },
    grabbing: {
      imageUrl: 'product-content/ui-art/cursors/cursor-grabbing.png',
      hotspot: [half, half],
      size,
    },
    interact: {
      imageUrl: 'product-content/ui-art/cursors/cursor-interact.png',
      hotspot: [half, half],
      size,
    },
    attack: {
      imageUrl: 'product-content/ui-art/cursors/cursor-attack.png',
      hotspot: [half, half],
      size,
    },
    invalid: {
      imageUrl: 'product-content/ui-art/cursors/cursor-invalid.png',
      hotspot: [half, half],
      size,
    },
    talk: {
      hotspot: [Math.round(size * 0.31), Math.round(size * 0.81)],
      size,
      svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
        <path d="M5 9.5A5.5 5.5 0 0 1 10.5 4h11A5.5 5.5 0 0 1 27 9.5v8a5.5 5.5 0 0 1-5.5 5.5H14l-5.8 5.2V23H10.5A5.5 5.5 0 0 1 5 17.5v-8Z" fill="#f2e4bf" stroke="#14100a" stroke-width="2" stroke-linejoin="round"/>
        <circle cx="11.5" cy="13.5" r="1.8" fill="#4f3714"/>
        <circle cx="16" cy="13.5" r="1.8" fill="#4f3714"/>
        <circle cx="20.5" cy="13.5" r="1.8" fill="#4f3714"/>
      </svg>`,
    },
    inspect: {
      hotspot: [Math.round(size * 0.41), Math.round(size * 0.41)],
      size,
      svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
        <circle cx="13" cy="13" r="8.2" fill="rgb(24 38 48 / .62)" stroke="#e5b864" stroke-width="2.5"/>
        <circle cx="13" cy="13" r="5.8" stroke="#fff7df" stroke-width=".9" opacity=".6"/>
        <path d="M19 19l8.2 8.2" stroke="#14100a" stroke-width="4.4" stroke-linecap="round"/>
        <path d="M19 19l8.2 8.2" stroke="#c89a4a" stroke-width="2.2" stroke-linecap="round"/>
        <path d="M9.5 10.2a4.5 4.5 0 0 1 3.4-1.8" stroke="#ffffff" stroke-width="1.6" stroke-linecap="round" opacity=".8"/>
      </svg>`,
    },
    target: {
      hotspot: [half, half],
      size,
      svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
        <circle cx="16" cy="16" r="10.5" stroke="#e05d44" stroke-width="2"/>
        <circle cx="16" cy="16" r="6" stroke="#f5ebd1" stroke-width="1" opacity=".6"/>
        <path d="M16 2.5v6.5M16 23v6.5M2.5 16H9M23 16h6.5" stroke="#f5ebd1" stroke-width="2.2" stroke-linecap="round"/>
        <circle cx="16" cy="16" r="2.2" fill="#e05d44"/>
      </svg>`,
    },
    text: {
      hotspot: [half, half],
      size: Math.max(26, size - 4),
      svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
        <path d="M11 6h10M11 26h10M16 6v20" stroke="#14100a" stroke-width="4.6" stroke-linecap="round"/>
        <path d="M11 6h10M11 26h10M16 6v20" stroke="#f8eed3" stroke-width="2" stroke-linecap="round"/>
        <path d="M13 16h6" stroke="#e5b864" stroke-width="1.6" stroke-linecap="round"/>
      </svg>`,
    },
    disabled: {
      imageUrl: 'product-content/ui-art/cursors/cursor-invalid.png',
      hotspot: [half, half],
      size: Math.max(28, size - 4),
    },
  });
}

export const CROSSROADS_CURSOR_ART: Readonly<Record<CursorState, CursorArt>> = buildCrossroadsCursorArt();
