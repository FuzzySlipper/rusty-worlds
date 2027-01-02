/**
 * Shared Engine Options & Keybindings adapter for `worlds-game-menu.ts`.
 *
 * Uses pure structural TypeScript types matching `@rusty-engine/options-menu`'s `PageOptions`,
 * `Catalogue`, `PlayerOption`, `PlayerAction`, and `OptionsChange` so games pass
 * `readPlayerOptions(context)` directly with zero cast friction while keeping Worlds UI tests
 * independent of Engine packages.
 */
import type {
  GameSettingItem,
  GameSettingsTab,
  KeybindClashPrompt,
  KeybindSlot,
} from './worlds-game-menu.js';

export type EngineOptionValue = number | boolean | string;

export interface EngineOptionChoice {
  readonly value: string;
  readonly label: string;
}

export interface EngineOptionAbout {
  readonly id: string;
  readonly label: string;
  readonly description: string;
  readonly tab: string;
  readonly group: string;
  readonly value: EngineOptionValue;
  readonly requested?: EngineOptionValue;
  readonly gameDefault: EngineOptionValue;
  readonly chosen: boolean;
  readonly cost?: string;
  readonly refused?: string | null;
  readonly pending?: string | null;
}

export type EnginePlayerOption = EngineOptionAbout & (
  | {
      readonly kind: 'range';
      readonly min: number;
      readonly max: number;
      readonly step: number;
      readonly unit: string;
    }
  | {
      readonly kind: 'toggle';
    }
  | {
      readonly kind: 'choice';
      readonly choices: readonly EngineOptionChoice[];
    }
);

export interface EngineActionControl {
  readonly control: string;
  readonly label: string;
}

export interface EngineActionSlots {
  readonly keys: readonly (EngineActionControl | null)[];
  readonly button: EngineActionControl | null;
}

export interface EnginePlayerAction {
  readonly id: string;
  readonly label: string;
  readonly group: string;
  readonly now: EngineActionSlots;
  readonly gameDefault: EngineActionSlots;
  readonly chosen: boolean;
  readonly missing: boolean;
  readonly fixed: string | null;
  readonly switched: boolean | null;
}

export interface EngineControlHolder {
  readonly id: string;
  readonly label: string;
}

export interface EngineControlClash {
  readonly action: string;
  readonly slot: number;
  readonly control: string;
  readonly label: string;
  readonly holders: readonly EngineControlHolder[];
  readonly swap: string | null;
}

export interface EngineResetClash {
  readonly reset: readonly string[];
  readonly label: string;
  readonly holders: readonly EngineControlHolder[];
}

export interface EngineOptionsCatalogue {
  readonly stored: boolean;
  readonly presets: readonly { readonly id: string; readonly label: string }[] | null;
  readonly options: readonly EnginePlayerOption[];
  readonly actions: readonly EnginePlayerAction[];
  readonly clash?: EngineControlClash | EngineResetClash | null;
}

export type EngineOptionsChange =
  | { readonly choose: { readonly id: string; readonly value: EngineOptionValue } }
  | { readonly forget: string | readonly string[] | null }
  | { readonly preset: string }
  | {
      readonly bind: {
        readonly action: string;
        readonly slot: number;
        readonly control: string;
        readonly clash?: 'ask' | 'take' | 'swap';
      };
    }
  | { readonly unbind: { readonly action: string; readonly control: string } }
  | { readonly switch: { readonly action: string; readonly switched: boolean } }
  | { readonly forgetKeys: string | readonly string[] | null };

export interface EnginePageOptionsLike {
  catalogue(): EngineOptionsCatalogue | null;
  change(change: EngineOptionsChange): Promise<EngineOptionsCatalogue>;
  refresh?(): Promise<void>;
  subscribe?(listener: (catalogue: EngineOptionsCatalogue) => void): () => void;
}

export interface EngineSettingsBuildOptions {
  /** Option IDs, action IDs, group names, or `'presets'` to exclude. */
  readonly hide?: readonly string[];
  /** Custom display labels for tabs, groups, options, or actions. */
  readonly labels?: Readonly<Record<string, string>>;
  /** Override which tab an option ID, action ID, or group belongs to. */
  readonly place?: Readonly<Record<string, string>>;
  /** Extra game-supplied tabs (merged if ID matches an existing tab, otherwise added). */
  readonly extraTabs?: readonly GameSettingsTab[];
  /** Extra game-supplied setting items appended to a tab by tab ID (accepts canonical or Engine tab IDs). */
  readonly appendToTab?: Readonly<Record<string, readonly GameSettingItem[]>>;
  /** Extra game-supplied setting items prepended to a tab by tab ID (accepts canonical or Engine tab IDs). */
  readonly prependToTab?: Readonly<Record<string, readonly GameSettingItem[]>>;
  /** Called whenever a `pageOptions.change(...)` resolves with an updated catalogue. */
  readonly onUpdated?: (catalogue: EngineOptionsCatalogue) => void;
  /** Called whenever `pageOptions.change(...)` rejects. */
  readonly onError?: (error: unknown) => void;
  /** Called whenever a keybind clash is returned by `pageOptions.change(...)`. */
  readonly onClash?: (clash: EngineControlClash | EngineResetClash) => void;
  /** Called when the player cancels/dismisses an active keybind clash prompt. */
  readonly onDismissClash?: () => void;
  /** Force showing or hiding controller button slots on keybind rows (defaults to auto-detecting from catalogue). */
  readonly includeControllerSlots?: boolean;
  /** Explicit catalogue snapshot (defaults to `pageOptions.catalogue()`). */
  readonly catalogue?: EngineOptionsCatalogue | null;
}

const MOUSE_CONTROLS: readonly string[] = [
  'mouse-primary',
  'mouse-middle',
  'mouse-secondary',
  'mouse-back',
  'mouse-forward',
];

/**
 * Converts a DOM `KeyboardEvent.code` into the Engine's canonical control name:
 * `KeyW` -> `key-w`, `ShiftLeft` -> `shift-left`, `Digit1` -> `digit-1`,
 * `ArrowUp` -> `arrow-up`, `Space` -> `space`, `F1` -> `f1`.
 */
export function codeToEngineControl(code: string): string {
  if (!code) return '';
  return /^F\d+$/u.test(code)
    ? code.toLowerCase()
    : code.replace(/([a-z])([A-Z0-9])/gu, '$1-$2').toLowerCase();
}

/**
 * Converts a DOM `MouseEvent.button` / `PointerEvent.button` index into the Engine's
 * canonical mouse control name (`0` -> `mouse-primary`, `1` -> `mouse-middle`,
 * `2` -> `mouse-secondary`, `3` -> `mouse-back`, `4` -> `mouse-forward`).
 */
export function mouseButtonToEngineControl(button: number): string | null {
  return Number.isInteger(button) && button >= 0 && button < MOUSE_CONTROLS.length
    ? MOUSE_CONTROLS[button]!
    : null;
}

/** Formats an Engine range option value with matching step precision and unit. */
export function formatEngineRangeValue(value: number, step: number, unit: string): string {
  const decimals = Math.min(4, (String(step).split('.')[1] ?? '').length);
  const formatted = value.toFixed(decimals);
  if (!unit) return formatted;
  return /^[%°x×]/u.test(unit) ? `${formatted}${unit}` : `${formatted} ${unit}`;
}

const CANONICAL_TAB_ID: Readonly<Record<string, string>> = {
  video: 'graphics',
  graphics: 'graphics',
  display: 'display',
  sound: 'audio',
  audio: 'audio',
  controls: 'controls',
  game: 'gameplay',
  gameplay: 'gameplay',
  accessibility: 'accessibility',
};

const DEFAULT_TAB_LABEL: Readonly<Record<string, string>> = {
  graphics: 'Graphics',
  display: 'Display',
  audio: 'Audio',
  controls: 'Controls',
  gameplay: 'Gameplay',
  accessibility: 'Accessibility',
};

const TAB_ALIASES: Readonly<Record<string, readonly string[]>> = {
  graphics: ['graphics', 'video'],
  display: ['display'],
  audio: ['audio', 'sound'],
  controls: ['controls'],
  gameplay: ['gameplay', 'game'],
  accessibility: ['accessibility'],
};

const NATURAL_TAB_ORDER: readonly string[] = [
  'graphics',
  'display',
  'audio',
  'controls',
  'gameplay',
  'accessibility',
];

function normalizeTabId(raw: string): string {
  const lower = raw.trim().toLowerCase();
  return CANONICAL_TAB_ID[lower] ?? (lower || 'gameplay');
}

function titleCase(id: string): string {
  if (!id) return '';
  return id.charAt(0).toUpperCase() + id.slice(1);
}

function tabLabel(tabId: string, rawTab: string, labels: Readonly<Record<string, string>>): string {
  if (labels[tabId]) return labels[tabId]!;
  for (const alias of TAB_ALIASES[tabId] ?? []) {
    if (labels[alias]) return labels[alias]!;
  }
  if (labels[rawTab]) return labels[rawTab]!;
  return DEFAULT_TAB_LABEL[tabId] ?? titleCase(rawTab || tabId);
}

function collectExtraItems(
  map: Readonly<Record<string, readonly GameSettingItem[]>> | undefined,
  tabId: string,
  rawTab: string,
): GameSettingItem[] {
  if (!map) return [];
  const seen = new Set<string>();
  const out: GameSettingItem[] = [];
  const keys = [tabId, ...(TAB_ALIASES[tabId] ?? []), rawTab];
  for (const k of keys) {
    if (!k || seen.has(k)) continue;
    seen.add(k);
    const items = map[k];
    if (items) out.push(...items);
  }
  return out;
}

function isLiveRangeOption(opt: EnginePlayerOption): boolean {
  return opt.requested === undefined && opt.id !== 'interfaceSize' && opt.id !== 'textSize';
}

interface MutableTabBucket {
  readonly id: string;
  readonly rawTab: string;
  label: string;
  readonly items: GameSettingItem[];
  readonly optionIds: string[];
  readonly actionIds: string[];
  hasModifiedOption: boolean;
  hasModifiedAction: boolean;
  clash?: KeybindClashPrompt | null;
  extraReset?: () => void;
}

/**
 * Converts an Engine `PageOptions` catalogue into `GameSettingsTab[]` ready for `mountGameMenu`,
 * including Graphics presets, range/toggle/choice options, interactive Controls keybind rows,
 * clash resolution (Swap / Take / Cancel), per-item and per-tab Reset, and game-supplied tab merges.
 */
export function buildEngineSettingsTabs(
  pageOptions: EnginePageOptionsLike,
  options: EngineSettingsBuildOptions = {},
): GameSettingsTab[] {
  const catalogue = options.catalogue !== undefined ? options.catalogue : pageOptions.catalogue();
  const hide = new Set(options.hide ?? []);
  const labels = options.labels ?? {};
  const place = options.place ?? {};

  const send = (change: EngineOptionsChange): void => {
    pageOptions.change(change).then(
      (updated) => {
        if (updated?.clash) options.onClash?.(updated.clash);
        options.onUpdated?.(updated);
      },
      (err) => {
        options.onError?.(err);
      },
    );
  };

  const buckets = new Map<string, MutableTabBucket>();
  const ensureBucket = (rawTab: string): MutableTabBucket => {
    const id = normalizeTabId(rawTab);
    let bucket = buckets.get(id);
    if (!bucket) {
      bucket = {
        id,
        rawTab,
        label: tabLabel(id, rawTab, labels),
        items: [],
        optionIds: [],
        actionIds: [],
        hasModifiedOption: false,
        hasModifiedAction: false,
      };
      buckets.set(id, bucket);
    }
    return bucket;
  };

  if (catalogue) {
    // 1. Quality presets bar on Graphics tab
    if (catalogue.presets && catalogue.presets.length > 0 && !hide.has('presets')) {
      const graphics = ensureBucket('video');
      graphics.items.push({
        kind: 'presets',
        id: 'engine-presets',
        label: labels.presets ?? 'Quality Preset',
        group: labels.Quality ?? 'Quality',
        presets: catalogue.presets,
        onSelect: (presetId) => send({ preset: presetId }),
      });
    }

    // 2. Engine & game-declared options
    for (const opt of catalogue.options) {
      if (hide.has(opt.id) || (opt.group && hide.has(opt.group))) continue;
      const targetTab = place[opt.id] ?? (opt.group ? place[opt.group] : undefined) ?? opt.tab;
      const bucket = ensureBucket(targetTab);
      bucket.optionIds.push(opt.id);
      if (opt.chosen) bucket.hasModifiedOption = true;

      const label = labels[opt.id] ?? opt.label;
      const group = opt.group ? (labels[opt.group] ?? opt.group) : undefined;
      const baseMeta = {
        id: opt.id,
        label,
        description: opt.description || undefined,
        group,
        cost: opt.cost || undefined,
        pending: opt.pending || undefined,
        refused: opt.refused || undefined,
        modified: opt.chosen,
        onReset: opt.chosen ? () => send({ forget: opt.id }) : undefined,
      };

      if (opt.kind === 'range') {
        const live = isLiveRangeOption(opt);
        bucket.items.push({
          ...baseMeta,
          kind: 'range',
          min: opt.min,
          max: opt.max,
          step: opt.step,
          value: Number(opt.requested ?? opt.value),
          format: (v) => formatEngineRangeValue(v, opt.step, opt.unit),
          onChange: (value, committed) => {
            if (committed || live) send({ choose: { id: opt.id, value } });
          },
        });
      } else if (opt.kind === 'toggle') {
        const current = (opt.refused ? opt.value : (opt.requested ?? opt.value)) === true;
        bucket.items.push({
          ...baseMeta,
          kind: 'toggle',
          value: current,
          disabled: Boolean(opt.refused),
          restriction: opt.refused || undefined,
          onChange: (value) => send({ choose: { id: opt.id, value } }),
        });
      } else {
        const current = String(opt.requested ?? opt.value);
        if (opt.choices.length <= 4) {
          bucket.items.push({
            ...baseMeta,
            kind: 'cycler',
            value: current,
            options: opt.choices.map((c) => ({ id: c.value, label: c.label })),
            onChange: (value) => send({ choose: { id: opt.id, value } }),
          });
        } else {
          bucket.items.push({
            ...baseMeta,
            kind: 'select',
            value: current,
            options: opt.choices.map((c) => ({ value: c.value, label: c.label })),
            onChange: (value) => send({ choose: { id: opt.id, value } }),
          });
        }
      }
    }

    // 3. Engine actions -> Controls tab keybind rows
    const showController = options.includeControllerSlots
      ?? catalogue.actions.some((a) => a.gameDefault.button !== null || a.now.button !== null);

    for (const act of catalogue.actions) {
      const groupKey = act.group || 'Keys';
      if (hide.has(act.id) || hide.has(groupKey)) continue;
      const targetTab = place[act.id] ?? place[groupKey] ?? 'controls';
      const bucket = ensureBucket(targetTab);
      bucket.actionIds.push(act.id);
      if (act.chosen) bucket.hasModifiedAction = true;

      const slots: KeybindSlot[] = [
        {
          slotIndex: 0,
          label: act.now.keys[0]?.label ?? '—',
          control: act.now.keys[0]?.control ?? null,
          isController: false,
        },
        {
          slotIndex: 1,
          label: act.now.keys[1]?.label ?? '—',
          control: act.now.keys[1]?.control ?? null,
          isController: false,
        },
      ];
      if (showController) {
        slots.push({
          slotIndex: 0,
          label: act.now.button?.label ?? '—',
          control: act.now.button?.control ?? null,
          isController: true,
        });
      }

      bucket.items.push({
        kind: 'keybind',
        id: act.id,
        label: labels[act.id] ?? act.label,
        group: labels[groupKey] ?? groupKey,
        slots,
        fixed: act.fixed,
        missing: act.missing,
        switched: act.switched,
        modified: act.chosen,
        onBind: (slotIndex, control) => send({ bind: { action: act.id, slot: slotIndex, control } }),
        onUnbind: (control) => send({ unbind: { action: act.id, control } }),
        onSwitch: act.switched !== null
          ? (switched) => send({ switch: { action: act.id, switched } })
          : undefined,
        onReset: act.chosen ? () => send({ forgetKeys: act.id }) : undefined,
      });
    }

    // 4. Keybind clash prompt (Swap / Take / Cancel or Reset clash)
    if (catalogue.clash) {
      const controlsBucket = ensureBucket('controls');
      const clash = catalogue.clash;
      const holderNames = clash.holders.map((h) => labels[h.id] ?? h.label).join(' and ');

      if ('reset' in clash) {
        controlsBucket.clash = {
          message: `"${clash.label}" is currently used by ${holderNames}.`,
          actions: [
            {
              label: `Reset ${holderNames} too`,
              kind: 'primary',
              onChoose: () => send({ forgetKeys: clash.reset }),
            },
            {
              label: 'Cancel',
              kind: 'secondary',
              onChoose: () => {
                options.onDismissClash?.();
                pageOptions.refresh?.().catch(() => {});
              },
            },
          ],
        };
      } else {
        const actionLabel = labels[clash.action]
          ?? catalogue.actions.find((a) => a.id === clash.action)?.label
          ?? clash.action;
        const clashActions: {
          readonly label: string;
          readonly kind?: 'primary' | 'danger' | 'secondary';
          readonly onChoose: () => void;
        }[] = [];

        if (clash.swap !== null) {
          clashActions.push({
            label: `Swap (${holderNames} gets ${clash.swap})`,
            kind: 'primary',
            onChoose: () => send({
              bind: {
                action: clash.action,
                slot: clash.slot,
                control: clash.control,
                clash: 'swap',
              },
            }),
          });
        }
        clashActions.push({
          label: `Take for ${actionLabel}`,
          kind: clash.swap === null ? 'primary' : 'danger',
          onChoose: () => send({
            bind: {
              action: clash.action,
              slot: clash.slot,
              control: clash.control,
              clash: 'take',
            },
          }),
        });
        clashActions.push({
          label: 'Cancel',
          kind: 'secondary',
          onChoose: () => {
            options.onDismissClash?.();
            pageOptions.refresh?.().catch(() => {});
          },
        });

        controlsBucket.clash = {
          message: `"${clash.label}" is already bound to ${holderNames}.`,
          actions: clashActions,
        };
      }
    }
  }

  // 5. Merge prependToTab / appendToTab for tabs that don't yet exist
  for (const map of [options.prependToTab, options.appendToTab]) {
    if (!map) continue;
    for (const [key, items] of Object.entries(map)) {
      if (items.length > 0) ensureBucket(key);
    }
  }

  // Apply prepend/append items per bucket
  for (const bucket of buckets.values()) {
    const pre = collectExtraItems(options.prependToTab, bucket.id, bucket.rawTab);
    const app = collectExtraItems(options.appendToTab, bucket.id, bucket.rawTab);
    if (pre.length > 0) bucket.items.unshift(...pre);
    if (app.length > 0) bucket.items.push(...app);
  }

  // 6. Merge extraTabs (merging into existing tab if ID matches, or creating a new tab)
  for (const extra of options.extraTabs ?? []) {
    const id = normalizeTabId(extra.id);
    const existing = buckets.get(id);
    if (existing) {
      existing.items.push(...extra.items);
      if (extra.clash && !existing.clash) existing.clash = extra.clash;
      if (extra.onReset) {
        const prev = existing.extraReset;
        existing.extraReset = () => {
          prev?.();
          extra.onReset?.();
        };
      }
    } else {
      buckets.set(id, {
        id: extra.id,
        rawTab: extra.id,
        label: extra.label,
        items: [...extra.items],
        optionIds: [],
        actionIds: [],
        hasModifiedOption: false,
        hasModifiedAction: false,
        clash: extra.clash,
        extraReset: extra.onReset,
      });
    }
  }

  // 7. Sort tabs in natural RPG order, preserving extra game-declared tabs in insertion order
  const orderedBuckets = [...buckets.values()].sort((a, b) => {
    const ai = NATURAL_TAB_ORDER.indexOf(normalizeTabId(a.id));
    const bi = NATURAL_TAB_ORDER.indexOf(normalizeTabId(b.id));
    const ar = ai < 0 ? NATURAL_TAB_ORDER.length : ai;
    const br = bi < 0 ? NATURAL_TAB_ORDER.length : bi;
    return ar - br;
  });

  // 8. Finalize GameSettingsTab[]
  const result: GameSettingsTab[] = [];
  for (const bucket of orderedBuckets) {
    if (bucket.items.length === 0 && !bucket.clash) continue;
    const canResetEngine = bucket.optionIds.length > 0 || bucket.actionIds.length > 0;
    const onReset = (canResetEngine || bucket.extraReset)
      ? () => {
          if (bucket.optionIds.length > 0) send({ forget: bucket.optionIds });
          if (bucket.actionIds.length > 0) send({ forgetKeys: bucket.actionIds });
          bucket.extraReset?.();
        }
      : undefined;

    result.push({
      id: bucket.id,
      label: bucket.label,
      items: bucket.items,
      clash: bucket.clash,
      onReset,
    });
  }
  return result;
}
