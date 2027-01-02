/**
 * Builds rich showcase RPG data for Crossroads' Character Sheet, Quest Journal, Save Slots,
 * Settings (wired to all 6 shared Worlds controls), and Controls & Help overview, reflecting
 * live scene/time/pack/worn-gear facts published by Crossroads.
 */
import type { CharacterFacts } from './worlds/worlds-character.js';
import type { ControlHelpGroup, GameSettingsTab, SaveSlotEntry } from './worlds/worlds-game-menu.js';
import type { JournalQuestFacts } from './worlds/worlds-journal.js';
import type { PackFacts } from './worlds/worlds-pack.js';
import type { WorldsContrastMode, WorldsMotionMode, WorldsPresetName } from './worlds/worlds-theme.js';

export interface CrossroadsUiPrefs {
  preset: WorldsPresetName;
  textScale: number;
  contrast: WorldsContrastMode;
  motion: WorldsMotionMode;
  customCursor: boolean;
  cursorSize: number;
  showWedges: boolean;
  showQuestTracker: boolean;
  masterVolume: number;
  musicVolume: number;
  worldFov: number;
  autosaveMinutes: number;
  resolutionPreset: string;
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
  masterVolume: 85,
  musicVolume: 65,
  worldFov: 75,
  autosaveMinutes: 2,
  resolutionPreset: 'native',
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
      id: 'q-fallen-bridge',
      title: 'Toll-Bridge Escort',
      status: 'failed',
      giver: 'Road Factor',
      location: 'Causeway',
      summary: 'The bridge shutter closed before the convoy departed during the storm.',
      objectives: [
        { text: 'Meet the wagon at the north causeway before sundown', status: 'failed' },
      ],
      chronicle: [
        { date: 'Day 0 · Dusk', text: 'Heavy rain washed out the detour; the factor cancelled the run.' },
      ],
    },
  ];
}

export function buildCharacterFacts(
  sceneName: string,
  timeText: string,
  pack: PackFacts | null,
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

  const load = pack?.sides?.own?.load;
  return {
    name: 'Wayfarer',
    subtitle: place,
    levelText: timeText || 'First Watch',
    portrait: 'product-content/ui-art/portrait-wayfarer.png',
    portraitAlt: 'Wayfarer',
    weight: load ? `Carry ${load.has.toFixed(1)} / ${load.most.toFixed(1)} kg` : 'Pack Ready',
    currency: pack?.sides?.own?.currency || '42 silver',
    vitals: [
      { id: 'health', label: 'Vitality', value: 92, max: 100, text: '92 / 100', tone: 'health', marker: 'Steady', tooltip: 'Health restores slowly while rested and warm.' },
      { id: 'stamina', label: 'Stamina', value: 78, max: 100, text: '78 / 100', tone: 'stamina', marker: 'Ready', tooltip: 'Spent by heavy strikes, guarding, and sprinting.' },
      { id: 'food', label: 'Sustenance', value: 68, max: 100, text: '68 / 100', tone: 'warn', marker: 'Well-fed', tooltip: 'Eat bread, apples, or cooked meat from the pack or hotbar.' },
      { id: 'warmth', label: 'Warmth', value: 84, max: 100, text: '84 / 100', tone: 'info', marker: 'Dry', tooltip: 'Rain and soaked clothes reduce warmth until sheltered.' },
    ],
    attributes: [
      { label: 'Strength', value: '12', mod: '+1', modTone: 'pos', tooltip: 'Melee damage and carry limit.\nBase 11 + Ready 1' },
      { label: 'Endurance', value: '11', tooltip: 'Stamina pool and cold resistance.\nBase 11' },
      { label: 'Agility', value: '10', tooltip: 'Footwork pace and recovery speed.\nBase 10' },
      { label: 'Awareness', value: '13', mod: '+2', modTone: 'pos', tooltip: 'Compass clarity and noticing clues.\nBase 11 + Lantern 2' },
    ],
    derived: [
      { label: 'Armour', value: '6', tooltip: 'Mitigates slashing and blunt strikes.' },
      { label: 'Reach', value: '1.8 m', tooltip: 'Equipped melee weapon threat envelope.' },
      { label: 'Pace', value: '4.6 m/s', tooltip: 'Brisk walking pace on firm road.' },
      { label: 'Light Radius', value: '9 m', tooltip: 'Active lantern illumination radius.' },
      { label: 'Carry Capacity', value: load ? `${load.most.toFixed(1)} kg` : '20.0 kg', tooltip: 'Coat pockets expand maximum load.' },
    ],
    gear,
    effects: [
      { id: 'e-rested', name: 'Well Rested', kind: 'buff', duration: '4h left', note: 'Steady stamina recovery on the road.' },
      { id: 'e-watch', name: 'Lantern Bearer', kind: 'buff', badge: 'Passive', note: 'Dark passages and cellar corners stay readable.' },
      { id: 'e-chill', name: 'Evening Damp', kind: 'need', badge: 'Mild', note: 'Light chill after dusk outdoors.', remedy: 'Step near a hearth or wear a dry coat.' },
    ],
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
  prefs: CrossroadsUiPrefs,
  apply: (patch: Partial<CrossroadsUiPrefs>) => void,
  openEngineOptions: () => void,
  resetPrefs: () => void,
): readonly GameSettingsTab[] {
  return [
    {
      id: 'gameplay',
      label: 'Gameplay',
      items: [
        {
          kind: 'stepper',
          id: 'autosave',
          label: 'Autosave Interval (min)',
          description: 'How often Crossroads writes an automatic save slot.',
          min: 1,
          max: 30,
          value: prefs.autosaveMinutes,
          onChange: (v) => apply({ autosaveMinutes: v }),
        },
        {
          kind: 'cycler',
          id: 'wedges',
          label: 'Radial Wedge Ring',
          description: 'Show ornamental SVG wedge highlights on the Q command wheel.',
          value: prefs.showWedges ? 'on' : 'off',
          options: [
            { id: 'on', label: 'Shown' },
            { id: 'off', label: 'Minimal' },
          ],
          onChange: (v) => apply({ showWedges: v === 'on' }),
        },
        {
          kind: 'cycler',
          id: 'tracker',
          label: 'HUD Quest Tracker',
          description: 'Display pinned objective beside the top-right clock.',
          value: prefs.showQuestTracker ? 'on' : 'off',
          options: [
            { id: 'on', label: 'Shown' },
            { id: 'off', label: 'Hidden' },
          ],
          onChange: (v) => apply({ showQuestTracker: v === 'on' }),
        },
        {
          kind: 'button',
          id: 'engine-opts',
          label: 'Engine Options & Keybindings',
          description: 'Open Rusty Engine’s persistent video, audio, and rebinding menu.',
          buttonLabel: 'Open Engine Options',
          onPress: openEngineOptions,
        },
      ],
      onReset: () => apply({ autosaveMinutes: DEFAULT_CROSSROADS_PREFS.autosaveMinutes, showWedges: true, showQuestTracker: true }),
    },
    {
      id: 'graphics',
      label: 'Graphics',
      items: [
        {
          kind: 'range',
          id: 'fov',
          label: 'Field of View',
          description: 'Vertical world camera field of view (preview).',
          min: 55,
          max: 110,
          step: 5,
          value: prefs.worldFov,
          format: (v) => `${v}°`,
          onChange: (v) => apply({ worldFov: v }),
        },
        {
          kind: 'select',
          id: 'res-preset',
          label: 'UI Scaling Target',
          description: 'Preview resolution profile for multi-res layout auditing.',
          value: prefs.resolutionPreset,
          options: [
            { value: 'native', label: 'Native Window (Auto)' },
            { value: '1080p', label: '1080p · Compact' },
            { value: '1440p', label: '1440p · Balanced' },
            { value: '4k', label: '4K · High-DPI' },
            { value: 'locked', label: 'Ultrawide (coming soon)', disabled: true },
          ],
          onChange: (v) => apply({ resolutionPreset: v }),
        },
        {
          kind: 'info',
          id: 'backend',
          label: 'Renderer',
          value: 'Vulkan · Servo UI',
          description: 'All UI overlays render through the Engine’s Servo composition surface.',
        },
      ],
      onReset: () => apply({ worldFov: DEFAULT_CROSSROADS_PREFS.worldFov, resolutionPreset: 'native' }),
    },
    {
      id: 'audio',
      label: 'Audio',
      items: [
        {
          kind: 'range',
          id: 'master-vol',
          label: 'Master Volume',
          description: 'Overall sound level for gameplay and interface cues.',
          min: 0,
          max: 100,
          step: 5,
          value: prefs.masterVolume,
          format: (v) => `${v}%`,
          onChange: (v) => apply({ masterVolume: v }),
        },
        {
          kind: 'range',
          id: 'music-vol',
          label: 'Ambience & Music',
          description: 'Weather, hearth ambience, and environmental soundbed.',
          min: 0,
          max: 100,
          step: 5,
          value: prefs.musicVolume,
          format: (v) => `${v}%`,
          onChange: (v) => apply({ musicVolume: v }),
        },
        {
          kind: 'cycler',
          id: 'ui-audio',
          label: 'UI Click Feedback',
          description: 'Audio cues for menu navigation are disabled while muted.',
          value: 'soft',
          disabled: true,
          restriction: 'Audio cues require Engine audio mixer binding.',
          options: [
            { id: 'soft', label: 'Subtle' },
            { id: 'off', label: 'Off' },
          ],
          onChange: () => {},
        },
      ],
      onReset: () => apply({ masterVolume: DEFAULT_CROSSROADS_PREFS.masterVolume, musicVolume: DEFAULT_CROSSROADS_PREFS.musicVolume }),
    },
    {
      id: 'accessibility',
      label: 'Accessibility & Skin',
      items: [
        {
          kind: 'cycler',
          id: 'skin',
          label: 'UI Theme Skin',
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
          id: 'text-scale',
          label: 'Text Size',
          description: 'Independent text scale (0.85× to 1.40×) across all Worlds screens.',
          min: 0.85,
          max: 1.4,
          step: 0.05,
          value: prefs.textScale,
          format: (v) => `${Math.round(v * 100)}%`,
          onChange: (v) => apply({ textScale: v }),
        },
        {
          kind: 'cycler',
          id: 'contrast',
          label: 'Contrast Mode',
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
          id: 'motion',
          label: 'Reduced Motion',
          description: 'Eliminate UI transitions and radial/hover animation scaling.',
          value: prefs.motion,
          options: [
            { id: 'normal', label: 'Standard' },
            { id: 'reduced', label: 'Reduced' },
          ],
          onChange: (v) => apply({ motion: v as WorldsMotionMode }),
        },
        {
          kind: 'cycler',
          id: 'cursor-enabled',
          label: 'Custom Skinned Cursor',
          description: 'Hide OS cursor inside window and render painted gauntleted-dagger & glove cursors.',
          value: prefs.customCursor ? 'on' : 'off',
          options: [
            { id: 'on', label: 'Skinned' },
            { id: 'off', label: 'OS Default' },
          ],
          onChange: (v) => apply({ customCursor: v === 'on' }),
        },
        {
          kind: 'range',
          id: 'cursor-size',
          label: 'Cursor Scale',
          description: 'Adjust custom in-app cursor size in pixels.',
          min: 28,
          max: 52,
          step: 2,
          value: prefs.cursorSize,
          format: (v) => `${v}px`,
          onChange: (v) => apply({ cursorSize: v }),
        },
      ],
      onReset: resetPrefs,
    },
  ];
}

export const CROSSROADS_CONTROLS_GROUPS: readonly ControlHelpGroup[] = Object.freeze([
  {
    title: 'Movement & Camera',
    device: 'keyboard',
    rows: [
      { action: 'Move', keys: 'W · A · S · D' },
      { action: 'Look', keys: 'Mouse' },
      { action: 'Jump / Crouch', keys: 'Space / C' },
      { action: 'Interact (Hold for radial)', keys: 'E' },
    ],
  },
  {
    title: 'RPG Screens & Actions',
    device: 'keyboard',
    rows: [
      { action: 'Game Menu (Save, Load, Settings)', keys: 'Esc' },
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
