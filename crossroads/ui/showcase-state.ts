/**
 * Builds rich RPG data for Crossroads' Character Sheet, Quest Journal, Save Slots,
 * real Rusty Engine Settings (Graphics, Audio, Controls keybindings + Crossroads Gameplay & Accessibility/Skin),
 * and Controls & Help overview, reflecting live scene/time/pack/vitals facts published by Crossroads.
 */
import type { CharacterFacts } from './worlds/worlds-character.js';
import {
  buildEngineSettingsTabs,
  type EnginePageOptionsLike,
} from './worlds/worlds-engine-options.js';
import type { ControlHelpGroup, GameSettingsTab, SaveSlotEntry } from './worlds/worlds-game-menu.js';
import type { JournalQuestFacts } from './worlds/worlds-journal.js';
import type { PackFacts } from './worlds/worlds-pack.js';
import type { WorldsContrastMode, WorldsMotionMode, WorldsPresetName } from './worlds/worlds-theme.js';
import type { VitalsFacts } from './worlds/worlds-vitals.js';

export interface CrossroadsUiPrefs {
  preset: WorldsPresetName;
  textScale: number;
  contrast: WorldsContrastMode;
  motion: WorldsMotionMode;
  customCursor: boolean;
  cursorSize: number;
  showWedges: boolean;
  showQuestTracker: boolean;
  autosaveMinutes: number;
}

export const DEFAULT_CROSSROADS_PREFS: Readonly<CrossroadsUiPrefs> = Object.freeze({
  preset: 'tavern',
  textScale: 1,
  contrast: 'normal',
  motion: 'normal',
  customCursor: true,
  cursorSize: 38,
  showWedges: true,
  showQuestTracker: true,
  autosaveMinutes: 2,
});

export function buildCrossroadsQuests(sceneName: string): readonly JournalQuestFacts[] {
  const place = sceneName ? sceneName[0]!.toUpperCase() + sceneName.slice(1) : 'Crossroads';
  return [
    {
      id: 'q-crossroads-bell',
      title: 'Keepers of the Crossroads',
      status: 'active',
      giver: 'Village Bailiff',
      location: place,
      deadline: 'Before dusk',
      reward: '45 silver · Tavern lodging',
      summary: 'Survey the settlement roads, verify provisions in the pack and roadside barrel, and light the evening watch lantern.',
      objectives: [
        { text: `Arrive at ${place} and inspect the settlement square`, status: 'completed' },
        { text: 'Check your pack (I) and arrange quick slots on the hotbar', status: 'active' },
        { text: 'Equip or stow carried gear via drag-and-drop', status: 'active' },
        { text: 'Read the inn ledger or notice board for local rumors', status: 'optional' },
      ],
      chronicle: [
        { date: 'Day 1 · Morning', text: 'Set out onto the Crossroads with provisions packed and the watch bell quiet.' },
        { date: 'Day 1 · Midday', text: `Reached ${place}. Traders requested a check on spare lanterns and dry goods.` },
      ],
    },
    {
      id: 'q-parish-chart',
      title: 'Charting the Old Cellar',
      status: 'active',
      giver: 'Parish Clerk',
      location: 'Parish & Cellar',
      reward: '20 silver · Inked map',
      summary: 'Open the parish map (M) and mark any safe crossings or hazards discovered beneath the cottage.',
      objectives: [
        { text: 'Open the local map from the radial wheel (Q) or M key', status: 'active' },
        { text: 'Leave a compass mark near the cellar entrance', status: 'optional' },
      ],
      chronicle: [
        { date: 'Day 1', text: 'The clerk lent a blank sheet of parchment to trace the cellar passages.' },
      ],
    },
    {
      id: 'q-road-supplies',
      title: 'Provisions for the Inn',
      status: 'completed',
      giver: 'Innkeeper',
      location: 'Street',
      reward: '15 silver · Warm meal',
      summary: 'Confirmed dry bread, oil, and apples reached the inn cellar safely before the rain squall arrived.',
      objectives: [
        { text: 'Count the loaves and oil flasks at the roadside barrel', status: 'completed' },
        { text: 'Report the tally to the innkeeper', status: 'completed' },
      ],
      chronicle: [
        { date: 'Day 0', text: 'Tally matched the wagon manifest. The innkeeper poured a mug in thanks.' },
      ],
    },
    {
      id: 'q-moor-robber',
      title: 'Smoke on the Moor',
      status: 'failed',
      giver: 'Gate Watch',
      location: 'Village Moor',
      summary: 'The robber’s camp moved on before nightfall after the moor patrol was delayed.',
      objectives: [
        { text: 'Track the smoke beyond the village gateway before dusk', status: 'failed' },
      ],
      chronicle: [
        { date: 'Day 0 · Dusk', text: 'Heavy rain masked the trail across the moor.' },
      ],
    },
  ];
}

type CharacterVitalEntry = CharacterFacts['vitals'][number];

function mapVitalTone(tone?: string): CharacterVitalEntry['tone'] {
  if (tone === 'health') return 'health';
  if (tone === 'stamina') return 'stamina';
  if (tone === 'sustenance') return 'warn';
  if (tone === 'warmth' || tone === 'air') return 'info';
  return 'default';
}

export function buildCharacterFacts(
  sceneName: string,
  timeText: string,
  pack: PackFacts | null,
  liveVitals: VitalsFacts | null = null,
): CharacterFacts {
  const place = sceneName ? sceneName[0]!.toUpperCase() + sceneName.slice(1) : 'Crossroads';
  const wornPlaces = pack?.sides?.worn?.places ?? [];
  const gear = wornPlaces.length > 0
    ? wornPlaces.map((slot) => ({
        id: slot.id,
        slotLabel: slot.name,
        itemName: slot.holds?.text ?? null,
        summary: slot.holds?.about || undefined,
        tooltip: slot.holds?.tooltip || `${slot.name}: ${slot.holds?.text ?? 'Empty — open Pack (I) to equip.'}`,
      }))
    : [
        { id: 'body', slotLabel: 'Body', itemName: 'Traveller’s Coat', summary: 'Light weather protection', tooltip: 'Body slot · Protects against rain chill and wind.' },
        { id: 'right-hand', slotLabel: 'Right hand', itemName: 'Arming Sword', summary: 'Melee · Balanced reach', tooltip: 'Right hand · Draw or swap from Inventory.' },
        { id: 'left-hand', slotLabel: 'Left hand', itemName: 'Brass Lantern', summary: 'Warm light · Oil-fed', tooltip: 'Left hand · Lights dark rooms and cellars.' },
      ];

  const vitals: readonly CharacterVitalEntry[] = liveVitals && liveVitals.gauges.length > 0
    ? liveVitals.gauges
        .filter((g) => !g.hidden)
        .map((g) => ({
          id: g.id,
          label: g.label,
          value: g.value,
          max: g.max,
          text: g.text ?? `${Math.round(g.value)} / ${Math.round(g.max)}`,
          tone: mapVitalTone(g.tone),
          marker: g.exhausted ? 'Exhausted' : g.draining ? 'Draining' : g.low ? 'Low' : 'Steady',
          tooltip: g.tooltip,
        }))
    : [
        { id: 'health', label: 'Vitality', value: 100, max: 100, text: '100 / 100', tone: 'health', marker: 'Steady', tooltip: 'Health — keep above zero to stay on your feet.' },
        { id: 'stamina', label: 'Stamina', value: 100, max: 100, text: '100 / 100', tone: 'stamina', marker: 'Ready', tooltip: 'Spent by sprinting (Shift) and heavy combat strikes.' },
      ];

  const liveEffects = liveVitals?.effects && liveVitals.effects.length > 0
    ? liveVitals.effects.map((ef) => ({
        id: ef.id,
        name: ef.label,
        kind: ef.kind,
        badge: ef.badge || undefined,
        note: ef.tooltip || undefined,
      }))
    : [
        { id: 'e-rested', name: 'Well Rested', kind: 'buff' as const, duration: 'Active', note: 'Full stamina recovery while walking or standing.' },
        { id: 'e-watch', name: 'Lantern Bearer', kind: 'buff' as const, badge: 'Passive', note: 'Dark passages and cellar corners stay readable.' },
      ];

  const load = pack?.sides?.own?.load;
  return {
    name: 'Wayfarer',
    subtitle: place,
    levelText: timeText || 'First Watch',
    portrait: 'product-content/ui-art/portrait-wayfarer.png',
    portraitAlt: 'Wayfarer',
    weight: load ? `Carry ${load.has.toFixed(1)} / ${load.most.toFixed(1)} kg` : 'Pack Ready',
    currency: pack?.sides?.own?.currency || '42 silver',
    vitals,
    attributes: [
      { label: 'Strength', value: '12', mod: '+1', modTone: 'pos', tooltip: 'Melee damage and carry limit.\nBase 11 + Ready 1' },
      { label: 'Endurance', value: '11', tooltip: 'Stamina pool and cold resistance.\nBase 11' },
      { label: 'Agility', value: '10', tooltip: 'Footwork pace and sprint recovery.\nBase 10' },
      { label: 'Awareness', value: '13', mod: '+2', modTone: 'pos', tooltip: 'Compass clarity and noticing clues.\nBase 11 + Lantern 2' },
    ],
    derived: [
      { label: 'Armour', value: '6', tooltip: 'Mitigates slashing and blunt strikes.' },
      { label: 'Reach', value: '1.8 m', tooltip: 'Equipped melee weapon threat envelope.' },
      { label: 'Walk / Sprint', value: '4.5 / 7.2 m/s', tooltip: 'Hold Shift to sprint while stamina remains.' },
      { label: 'Light Radius', value: '9 m', tooltip: 'Active lantern illumination radius.' },
      { label: 'Carry Capacity', value: load ? `${load.most.toFixed(1)} kg` : '20.0 kg', tooltip: 'Coat pockets expand maximum load.' },
    ],
    gear,
    effects: liveEffects,
    keyHint: 'Hover or focus any stat for breakdown · Click a gear slot to open Pack · Y / Esc: close',
  };
}

export function buildSaveSlots(sceneName: string, timeText: string): readonly SaveSlotEntry[] {
  const place = sceneName ? sceneName[0]!.toUpperCase() + sceneName.slice(1) : 'Crossroads';
  return [
    { id: 'mine', label: 'Manual Save', kind: 'manual', scene: place, summary: timeText || 'Active watch', timestamp: 'Current slot', canLoad: true, canDelete: false, canOverwrite: true },
    { id: 'auto-1', label: 'Autosave · Latest', kind: 'auto', scene: place, summary: 'Entered square', timestamp: 'Auto', canLoad: true, canOverwrite: false },
    { id: 'auto-2', label: 'Autosave · Prior', kind: 'auto', scene: 'Street', summary: 'Near inn barrel', timestamp: 'Auto', canLoad: true, canOverwrite: false },
    { id: 'slot-free', label: 'Reserve Slot', kind: 'empty', canOverwrite: true },
  ];
}

export function buildSettingsTabs(
  pageOptions: EnginePageOptionsLike,
  prefs: CrossroadsUiPrefs,
  apply: (patch: Partial<CrossroadsUiPrefs>) => void,
  resetPrefs: () => void,
  onEngineUpdated?: () => void,
): readonly GameSettingsTab[] {
  return buildEngineSettingsTabs(pageOptions, {
    labels: {
      accessibility: 'Accessibility & Skin',
    },
    appendToTab: {
      gameplay: [
        {
          kind: 'stepper',
          id: 'crossroads-autosave',
          label: 'Autosave Interval (min)',
          group: 'Crossroads HUD & Saves',
          description: 'How often Crossroads writes an automatic save slot.',
          min: 1,
          max: 30,
          value: prefs.autosaveMinutes,
          onChange: (v) => apply({ autosaveMinutes: v }),
        },
        {
          kind: 'toggle',
          id: 'crossroads-wedges',
          label: 'Radial Wedge Ring',
          group: 'Crossroads HUD & Saves',
          description: 'Show ornamental SVG wedge highlights on the Q command wheel.',
          value: prefs.showWedges,
          onLabel: 'Shown',
          offLabel: 'Minimal',
          onChange: (v) => apply({ showWedges: v }),
        },
        {
          kind: 'toggle',
          id: 'crossroads-tracker',
          label: 'HUD Quest Tracker',
          group: 'Crossroads HUD & Saves',
          description: 'Display pinned objective beside the top-right clock.',
          value: prefs.showQuestTracker,
          onLabel: 'Shown',
          offLabel: 'Hidden',
          onChange: (v) => apply({ showQuestTracker: v }),
        },
      ],
      accessibility: [
        {
          kind: 'cycler',
          id: 'crossroads-skin',
          label: 'UI Theme Skin',
          group: 'Interface & Skin',
          description: 'Live-swap --worlds-* tokens with zero reload or forked code.',
          value: prefs.preset,
          options: [
            { id: 'tavern', label: 'Tavern Brass (Crossroads)', restriction: 'Default Crossroads showcase skin.' },
            { id: 'stone', label: 'Dark Stone (Dagger)', restriction: 'Dagger-inspired dark stone & antique gold.' },
            { id: 'frontier', label: 'Sunlit Frontier (Wandering)', restriction: 'Wandering-inspired cedar, sage & linen.' },
          ],
          onChange: (v) => apply({ preset: v as WorldsPresetName }),
        },
        {
          kind: 'range',
          id: 'crossroads-text-scale',
          label: 'UI Text Scale',
          group: 'Interface & Skin',
          description: 'Independent text scale (85% to 140%) across all Worlds screens.',
          min: 0.85,
          max: 1.4,
          step: 0.05,
          value: prefs.textScale,
          format: (v) => `${Math.round(v * 100)}%`,
          onChange: (v) => apply({ textScale: v }),
        },
        {
          kind: 'cycler',
          id: 'crossroads-contrast',
          label: 'Contrast Mode',
          group: 'Interface & Skin',
          description: 'High Contrast boosts borders, focus outlines, and text legibility.',
          value: prefs.contrast,
          options: [
            { id: 'normal', label: 'Standard' },
            { id: 'high', label: 'High Contrast' },
          ],
          onChange: (v) => apply({ contrast: v as WorldsContrastMode }),
        },
        {
          kind: 'cycler',
          id: 'crossroads-motion',
          label: 'Reduced Motion',
          group: 'Interface & Skin',
          description: 'Eliminate UI transitions and radial/hover animation scaling.',
          value: prefs.motion,
          options: [
            { id: 'normal', label: 'Standard' },
            { id: 'reduced', label: 'Reduced' },
          ],
          onChange: (v) => apply({ motion: v as WorldsMotionMode }),
        },
        {
          kind: 'toggle',
          id: 'crossroads-cursor-enabled',
          label: 'Custom Skinned Cursor',
          group: 'Pointer & Cursor',
          description: 'Hide OS cursor inside window and render painted gauntleted-dagger & glove cursors.',
          value: prefs.customCursor,
          onLabel: 'Skinned',
          offLabel: 'OS Default',
          onChange: (v) => apply({ customCursor: v }),
        },
        {
          kind: 'range',
          id: 'crossroads-cursor-size',
          label: 'Cursor Scale',
          group: 'Pointer & Cursor',
          description: 'Adjust custom in-app cursor size in pixels.',
          min: 28,
          max: 52,
          step: 2,
          value: prefs.cursorSize,
          format: (v) => `${v}px`,
          onChange: (v) => apply({ cursorSize: v }),
        },
      ],
    },
    extraTabs: [
      {
        id: 'accessibility',
        label: 'Accessibility & Skin',
        items: [],
        onReset: resetPrefs,
      },
    ],
    onUpdated: () => onEngineUpdated?.(),
    onDismissClash: () => onEngineUpdated?.(),
  });
}

export const CROSSROADS_CONTROLS_GROUPS: readonly ControlHelpGroup[] = Object.freeze([
  {
    title: 'Movement & Camera',
    device: 'keyboard',
    rows: [
      { action: 'Move', keys: 'W · A · S · D' },
      { action: 'Sprint (drains Stamina)', keys: 'Left Shift' },
      { action: 'Look', keys: 'Mouse' },
      { action: 'Jump / Crouch', keys: 'Space / C' },
      { action: 'Interact (Hold for radial)', keys: 'E' },
    ],
  },
  {
    title: 'RPG Screens & Actions',
    device: 'keyboard',
    rows: [
      { action: 'Game Menu (Save, Load, Settings, Quit)', keys: 'Esc' },
      { action: 'Quick Command Radial', keys: 'Q', note: 'Hold, point & release — or tap to toggle.' },
      { action: 'Inventory & Equipment', keys: 'I' },
      { action: 'Character Sheet', keys: 'Y / F2' },
      { action: 'Quest Journal & Books', keys: 'J / F3' },
      { action: 'Map', keys: 'M' },
      { action: 'Hotbar Slots', keys: '1 – 9' },
      { action: 'Developer Menu / Command Line', keys: '` / /' },
    ],
  },
  {
    title: 'Inventory & Drag-and-Drop',
    device: 'keyboard',
    rows: [
      { action: 'Drag to move / swap / equip', keys: 'Left Drag' },
      { action: 'Pick up half stack', keys: 'Right Click' },
      { action: 'Custom stack split dialog', keys: 'Shift + Left Click' },
      { action: 'Cancel active drag safely', keys: 'Esc / Tab / Right Click' },
      { action: 'Sort pack', keys: 'Z' },
    ],
  },
  {
    title: 'Controller',
    device: 'gamepad',
    rows: [
      { action: 'Move / Look', keys: 'Left Stick / Right Stick' },
      { action: 'Quick Radial', keys: 'L3 (Hold + Point)' },
      { action: 'Interact / Hold radial', keys: 'X (Square)' },
      { action: 'Confirm / Pick up', keys: 'A (Cross)' },
      { action: 'Back / Cancel drag / Close', keys: 'B (Circle)' },
      { action: 'Previous / Next Tab', keys: 'LB / RB' },
    ],
  },
]);
