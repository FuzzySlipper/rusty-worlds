/**
 * Painted gilded-brass circular radial medallions (Nano Banana 3) and equipment slot silhouettes
 * for Crossroads' Pillars of Eternity II x Stoneshard CRPG interface.
 */

const RADIAL_MEDALLION_FILES: Readonly<Record<string, string>> = Object.freeze({
  character: 'character',
  door: 'door',
  hotbar: 'hotbar',
  inventory: 'inventory',
  journal: 'journal',
  look: 'look',
  map: 'map',
  more: 'more',
  pause: 'pause',
  rest: 'rest',
  skills: 'skills',
  take: 'take',
  talk: 'talk',
  world: 'world',
  // Semantic aliases mapped to fitting medallions
  scene: 'map',
  log: 'journal',
  back: 'more',
  kick: 'skills',
});

/** Resolves a radial/command icon key to its painted Nano Banana 3 medallion URL. */
export function radialArtUrl(key: string): string {
  const file = RADIAL_MEDALLION_FILES[key] ?? 'skills';
  return `product-content/ui-art/radial/${file}.png`;
}

/** Infers the best icon key for a Crossroads radial slice or command hotbar slot from its label text. */
export function inferRadialIcon(label: string): string {
  const s = label.toLowerCase();
  if (s.includes('character') || s.includes('stats')) return 'character';
  if (s.includes('pack') || s.includes('inventory')) return 'inventory';
  if (s.includes('journal') || s.includes('quest') || s.includes('read')) return 'journal';
  if (s.includes('map')) return 'map';
  if (s.includes('rest') || s.includes('sleep') || s.includes('camp')) return 'rest';
  if (s.includes('hotbar') || s.includes('fill')) return 'hotbar';
  if (s.includes('pause') || s.includes('menu')) return 'pause';
  if (s.includes('world') || s.includes('wait')) return 'world';
  if (s.includes('more')) return 'more';
  if (s.includes('take') || s.includes('steal') || s.includes('lift') || s.includes('pick up') || s.includes('buy')) return 'take';
  if (s.includes('look') || s.includes('search') || s.includes('inspect')) return 'look';
  if (s.includes('shut') || s.includes('open') || s.includes('unlock') || s.includes('lock') || s.includes('bar')) return 'door';
  if (s.includes('talk') || s.includes('ask') || s.includes('knock')) return 'talk';
  if (s.includes('kick') || s.includes('shove') || s.includes('break') || s.includes('strike') || s.includes('shoot')) return 'kick';
  if (s.includes('scene') || s.includes('restart')) return 'scene';
  if (s.includes('log')) return 'log';
  if (s.includes('back')) return 'back';
  return 'skills';
}

export function renderCrossroadsIcon(key: string, host: HTMLElement): void {
  const doc = host.ownerDocument;
  const img = doc.createElement('img');
  const src = radialArtUrl(key);
  img.src = src;
  img.setAttribute('src', src);
  img.alt = '';
  img.setAttribute('alt', '');
  img.draggable = false;
  img.setAttribute('draggable', 'false');
  Object.assign(img.style, {
    width: '100%',
    height: '100%',
    objectFit: 'contain',
    display: 'block',
    pointerEvents: 'none',
  });
  host.replaceChildren(img);
}

/** Equipment slot empty silhouettes encoded as CSS data URIs for crisp scaling across resolutions. */
export const EQUIP_SILHOUETTES = Object.freeze({
  body: `url("data:image/svg+xml,${encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" fill="none" stroke="#d9a44b" stroke-width="2.4" opacity="0.45"><path d="M22 10l10 6 10-6 10 10-8 10v24H20V30l-8-10 10-10z" fill="#d9a44b" fill-opacity="0.12"/></svg>')}")`,
  'right-hand': `url("data:image/svg+xml,${encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" fill="none" stroke="#d9a44b" stroke-width="2.4" opacity="0.45"><path d="M46 10L24 32m-6-6l20 20m-14-4L12 54m10-12l-6 6" stroke-linecap="round"/></svg>')}")`,
  'left-hand': `url("data:image/svg+xml,${encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" fill="none" stroke="#d9a44b" stroke-width="2.4" opacity="0.45"><path d="M22 16h20l-2 30H24L22 16z" fill="#d9a44b" fill-opacity="0.12"/><path d="M26 16v-4a6 6 0 0 1 12 0v4M24 46h16"/></svg>')}")`,
});

/** Sculpted hammered-gold compass rose cradling a glowing frontier lantern (256x256 RGBA PNG). */
export const CROSSROADS_EMBLEM_URL = 'product-content/ui-art/title-crest.png';
