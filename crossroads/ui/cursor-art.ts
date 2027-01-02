/**
 * Bespoke antique-brass & ivory RPG cursor artwork for Crossroads (all 12 semantic states).
 * Crisp vector SVGs stay razor-sharp at 1080p, 1440p, and 4K and respect `--worlds-cursor-*` tokens.
 */
import type { CursorArt, CursorState } from './worlds/worlds-cursor.js';

export const CROSSROADS_CURSOR_ART: Readonly<Record<CursorState, CursorArt>> = Object.freeze({
  default: {
    hotspot: [4, 3],
    size: 32,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <defs>
        <linearGradient id="crCurBody" x1="4" y1="3" x2="22" y2="25" gradientUnits="userSpaceOnUse">
          <stop offset="0" stop-color="#fff8e3"/>
          <stop offset="0.52" stop-color="var(--worlds-cursor-color,#f3e5be)"/>
          <stop offset="1" stop-color="#c99c4d"/>
        </linearGradient>
      </defs>
      <path d="M4.5 3L25.5 14L15.8 16.9L12.6 27.5L4.5 3Z" fill="url(#crCurBody)" stroke="var(--worlds-cursor-outline,#14100a)" stroke-width="2" stroke-linejoin="round"/>
      <path d="M7.2 6.8L18.8 13L13.5 14.6L11.8 20.4L7.2 6.8Z" fill="var(--worlds-cursor-accent,#e5b864)" opacity=".55"/>
      <path d="M5.5 4.4L12.2 14.5" stroke="#ffffff" stroke-width="1.1" stroke-linecap="round" opacity=".7"/>
      <circle cx="13.5" cy="14.6" r="1.4" fill="#14100a" opacity=".55"/>
    </svg>`,
  },
  pointer: {
    hotspot: [5, 3],
    size: 32,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <defs>
        <linearGradient id="crCurGlow" x1="5" y1="3" x2="24" y2="27" gradientUnits="userSpaceOnUse">
          <stop offset="0" stop-color="#fff3c4"/>
          <stop offset="0.55" stop-color="var(--worlds-cursor-accent,#e5b864)"/>
          <stop offset="1" stop-color="#b47e2d"/>
        </linearGradient>
      </defs>
      <path d="M4.8 3L26.2 13.8L16.3 17.1L12.9 27.6L4.8 3Z" fill="url(#crCurGlow)" stroke="var(--worlds-cursor-outline,#14100a)" stroke-width="2" stroke-linejoin="round"/>
      <path d="M23.5 2L24.5 5.2L27.7 6.2L24.5 7.2L23.5 10.4L22.5 7.2L19.3 6.2L22.5 5.2L23.5 2Z" fill="#fff8de" stroke="#14100a" stroke-width="1"/>
    </svg>`,
  },
  grab: {
    hotspot: [15, 13],
    size: 32,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <path d="M10.2 14.5V9.4a1.9 1.9 0 0 1 3.8 0V13m0-3.5V6.8a1.9 1.9 0 0 1 3.8 0V13m0-4.3a1.9 1.9 0 0 1 3.8 0v6.1m0-3.3a1.9 1.9 0 0 1 3.7 0v7.6c0 5-3.4 9-8.4 9h-2.1c-3.5 0-5.9-2.1-7.7-5.7L5.8 18.7a2 2 0 0 1 3.3-2l1.1 1" fill="var(--worlds-cursor-color,#f5ebd1)" stroke="var(--worlds-cursor-outline,#14100a)" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"/>
      <path d="M11 23.5h8.2" stroke="#b68a42" stroke-width="1.6" stroke-linecap="round"/>
    </svg>`,
  },
  grabbing: {
    hotspot: [15, 15],
    size: 32,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <path d="M9.2 14.8c0-2 1.8-3 3.4-2.5v-.4a2 2 0 0 1 4 0 2 2 0 0 1 4 0v.8a2 2 0 0 1 3.7 1v5.6c0 4.7-3.3 8.4-7.9 8.4h-2c-3.4 0-5.8-2-7.3-5.2l-1.3-2.9a2 2 0 0 1 3.2-2.2l.2-2.6Z" fill="var(--worlds-cursor-accent,#e5b864)" stroke="var(--worlds-cursor-outline,#14100a)" stroke-width="2" stroke-linejoin="round"/>
      <path d="M12.6 13.8v4.2M16.5 13.4v4.6M20.4 14.3v3.7" stroke="var(--worlds-cursor-outline,#14100a)" stroke-width="1.6" stroke-linecap="round"/>
      <path d="M11.5 23.2h8.6" stroke="#fff6d6" stroke-width="1.3" stroke-linecap="round" opacity=".65"/>
    </svg>`,
  },
  interact: {
    hotspot: [16, 16],
    size: 34,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <polygon points="16,3 29,16 16,29 3,16" fill="rgb(18 16 14 / .78)" stroke="var(--worlds-cursor-accent,#e5b864)" stroke-width="2.2" stroke-linejoin="round"/>
      <polygon points="16,9 23,16 16,23 9,16" fill="none" stroke="var(--worlds-cursor-color,#f5ebd1)" stroke-width="1.2" opacity=".75"/>
      <circle cx="16" cy="16" r="2.8" fill="var(--worlds-cursor-color,#f5ebd1)"/>
    </svg>`,
  },
  talk: {
    hotspot: [10, 26],
    size: 32,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <path d="M5 9.5A5.5 5.5 0 0 1 10.5 4h11A5.5 5.5 0 0 1 27 9.5v8a5.5 5.5 0 0 1-5.5 5.5H14l-5.8 5.2V23H10.5A5.5 5.5 0 0 1 5 17.5v-8Z" fill="#f2e4bf" stroke="var(--worlds-cursor-outline,#14100a)" stroke-width="2" stroke-linejoin="round"/>
      <circle cx="11.5" cy="13.5" r="1.8" fill="#4f3714"/>
      <circle cx="16" cy="13.5" r="1.8" fill="#4f3714"/>
      <circle cx="20.5" cy="13.5" r="1.8" fill="#4f3714"/>
    </svg>`,
  },
  inspect: {
    hotspot: [13, 13],
    size: 34,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <circle cx="13" cy="13" r="8.2" fill="rgb(24 38 48 / .62)" stroke="var(--worlds-cursor-accent,#e5b864)" stroke-width="2.5"/>
      <circle cx="13" cy="13" r="5.8" stroke="#fff7df" stroke-width=".9" opacity=".6"/>
      <path d="M19 19l8.2 8.2" stroke="var(--worlds-cursor-outline,#14100a)" stroke-width="4.4" stroke-linecap="round"/>
      <path d="M19 19l8.2 8.2" stroke="#c89a4a" stroke-width="2.2" stroke-linecap="round"/>
      <path d="M9.5 10.2a4.5 4.5 0 0 1 3.4-1.8" stroke="#ffffff" stroke-width="1.6" stroke-linecap="round" opacity=".8"/>
    </svg>`,
  },
  attack: {
    hotspot: [5, 5],
    size: 34,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <path d="M5 5l15.5 15.5L23 18l-1.8-1.8L5 5Z" fill="#f0d5cf" stroke="#180b08" stroke-width="1.8" stroke-linejoin="round"/>
      <path d="M5 5l14.5 14.5" stroke="var(--worlds-cursor-danger,#e05d44)" stroke-width="2.4" stroke-linecap="round"/>
      <path d="M17 22.5l5.5-5.5M20 20l6.2 6.2" stroke="#e5b864" stroke-width="2.4" stroke-linecap="round"/>
      <path d="M27 5L11.5 20.5" stroke="#180b08" stroke-width="2" stroke-linecap="round" opacity=".55"/>
    </svg>`,
  },
  target: {
    hotspot: [16, 16],
    size: 34,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <circle cx="16" cy="16" r="10.5" stroke="var(--worlds-cursor-danger,#e05d44)" stroke-width="2"/>
      <circle cx="16" cy="16" r="6" stroke="#f5ebd1" stroke-width="1" opacity=".6"/>
      <path d="M16 2.5v6.5M16 23v6.5M2.5 16H9M23 16h6.5" stroke="#f5ebd1" stroke-width="2.2" stroke-linecap="round"/>
      <circle cx="16" cy="16" r="2.2" fill="var(--worlds-cursor-danger,#e05d44)"/>
    </svg>`,
  },
  text: {
    hotspot: [16, 16],
    size: 30,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <path d="M11 6h10M11 26h10M16 6v20" stroke="#14100a" stroke-width="4.6" stroke-linecap="round"/>
      <path d="M11 6h10M11 26h10M16 6v20" stroke="#f8eed3" stroke-width="2" stroke-linecap="round"/>
      <path d="M13 16h6" stroke="#e5b864" stroke-width="1.6" stroke-linecap="round"/>
    </svg>`,
  },
  disabled: {
    hotspot: [16, 16],
    size: 30,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <circle cx="16" cy="16" r="10" fill="rgb(18 20 22 / .78)" stroke="#9e9b92" stroke-width="2.4"/>
      <path d="M9.4 22.6l13.2-13.2" stroke="#9e9b92" stroke-width="2.4" stroke-linecap="round"/>
    </svg>`,
  },
  invalid: {
    hotspot: [16, 16],
    size: 32,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <circle cx="16" cy="16" r="10.5" fill="rgb(38 11 9 / .86)" stroke="var(--worlds-cursor-danger,#e05d44)" stroke-width="2.6"/>
      <path d="M9.5 22.5l13-13" stroke="#ff957d" stroke-width="2.8" stroke-linecap="round"/>
    </svg>`,
  },
});
