/**
 * Bespoke duotone antique-brass & ivory SVG iconography for Crossroads radial slices, menus,
 * and empty equipment slot silhouettes.
 */

export const CROSSROADS_ICONS: Readonly<Record<string, string>> = Object.freeze({
  character: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="8" r="4" fill="currentColor" fill-opacity=".22"/><path d="M4.5 20c0-4 3.4-6.5 7.5-6.5s7.5 2.5 7.5 6.5"/></svg>`,
  inventory: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M7 8V6a5 5 0 0 1 10 0v2"/><rect x="4" y="8" width="16" height="12" rx="2.5" fill="currentColor" fill-opacity=".2"/><path d="M4 13h16M10 13v2.5h4V13"/></svg>`,
  journal: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M5 4.5A2.5 2.5 0 0 1 7.5 2H19v18H7.5A2.5 2.5 0 0 0 5 22V4.5Z" fill="currentColor" fill-opacity=".18"/><path d="M5 19.5A2.5 2.5 0 0 1 7.5 17H19M9 7h6M9 10.5h6M9 14h4"/></svg>`,
  map: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><polygon points="3 6 9 3 15 6 21 3 21 18 15 21 9 18 3 21" fill="currentColor" fill-opacity=".18"/><path d="M9 3v15M15 6v15"/></svg>`,
  skills: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M14.5 17.5 3 6V3h3l11.5 11.5M13 19l6-6M16 16l4 4M19 21l2-2M9.5 6.5 14 2h3v3l-4.5 4.5M5 14l4 4M3 19l2 2"/></svg>`,
  rest: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M12 3c1.5 3 4 4.5 4 8a4 4 0 1 1-8 0c0-2 .9-3.6 2-5 .3 1.4 1.1 2.2 2 2.2C12 6.5 12 4.7 12 3Z" fill="currentColor" fill-opacity=".28"/><path d="M4 20l16-4M4 16l16 4"/></svg>`,
  hotbar: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><rect x="2.5" y="7" width="19" height="10" rx="2" fill="currentColor" fill-opacity=".18"/><path d="M8.8 7v10M15.2 7v10"/></svg>`,
  pause: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><rect x="6" y="4" width="4.5" height="16" rx="1" fill="currentColor" fill-opacity=".25"/><rect x="13.5" y="4" width="4.5" height="16" rx="1" fill="currentColor" fill-opacity=".25"/></svg>`,
  world: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="9" fill="currentColor" fill-opacity=".16"/><path d="M12 7v5l3.5 2"/></svg>`,
  more: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><polygon points="12 2 14.8 9.2 22 12 14.8 14.8 12 22 9.2 14.8 2 12 9.2 9.2" fill="currentColor" fill-opacity=".22"/></svg>`,
  take: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M12 3v12m0 0-4-4m4 4 4-4M4 17v2a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-2"/></svg>`,
  scene: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="9"/><path d="m16.2 7.8-2.1 6.3-6.3 2.1 2.1-6.3Z" fill="currentColor" fill-opacity=".28"/></svg>`,
  log: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M4 6h16M4 12h16M4 18h10"/></svg>`,
  back: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M9 14 4 9l5-5"/><path d="M4 9h10.5a5.5 5.5 0 0 1 0 11H11"/></svg>`,
});

/** Infers the best icon key for a Crossroads radial slice from its label text. */
export function inferRadialIcon(label: string): string {
  const s = label.toLowerCase();
  if (s.includes('character') || s.includes('stats')) return 'character';
  if (s.includes('pack') || s.includes('inventory')) return 'inventory';
  if (s.includes('journal') || s.includes('quest')) return 'journal';
  if (s.includes('map')) return 'map';
  if (s.includes('rest') || s.includes('sleep') || s.includes('camp')) return 'rest';
  if (s.includes('hotbar') || s.includes('fill')) return 'hotbar';
  if (s.includes('pause') || s.includes('menu')) return 'pause';
  if (s.includes('world') || s.includes('wait')) return 'world';
  if (s.includes('more')) return 'more';
  if (s.includes('take')) return 'take';
  if (s.includes('scene') || s.includes('restart')) return 'scene';
  if (s.includes('log')) return 'log';
  if (s.includes('back')) return 'back';
  return 'skills';
}

export function renderCrossroadsIcon(key: string, host: HTMLElement): void {
  const svg = CROSSROADS_ICONS[key] ?? CROSSROADS_ICONS.skills!;
  host.innerHTML = svg;
}

/** Equipment slot empty silhouettes encoded as CSS data URIs for crisp scaling across resolutions. */
export const EQUIP_SILHOUETTES = Object.freeze({
  body: `url("data:image/svg+xml,${encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" fill="none" stroke="#d9a44b" stroke-width="2.4" opacity="0.45"><path d="M22 10l10 6 10-6 10 10-8 10v24H20V30l-8-10 10-10z" fill="#d9a44b" fill-opacity="0.12"/></svg>')}")`,
  'right-hand': `url("data:image/svg+xml,${encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" fill="none" stroke="#d9a44b" stroke-width="2.4" opacity="0.45"><path d="M46 10L24 32m-6-6l20 20m-14-4L12 54m10-12l-6 6" stroke-linecap="round"/></svg>')}")`,
  'left-hand': `url("data:image/svg+xml,${encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" fill="none" stroke="#d9a44b" stroke-width="2.4" opacity="0.45"><path d="M22 16h20l-2 30H24L22 16z" fill="#d9a44b" fill-opacity="0.12"/><path d="M26 16v-4a6 6 0 0 1 12 0v4M24 46h16"/></svg>')}")`,
});
