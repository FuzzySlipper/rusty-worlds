/**
 * Skinnable Escape / Pause / Game Menu built on the six shared Rusty Worlds controls
 * (`range`, `cycler`, `stepper`, `scrollbar`, `select-list`, `tooltip`).
 *
 * Hierarchy:
 * - `main`: Resume, Save Game, Load Game, Settings, Controls & Help, optional custom entries,
 *           Return to Title / Quit (with unsaved-progress confirmation).
 * - `save` / `load`: Slot cards with timestamps, scene/place summary, empty states, and
 *                    confirmation modal (defaulting focus to Cancel) before overwrite/delete.
 * - `settings`: Tabbed (Gameplay, Graphics, Audio, Controls, Accessibility — or game-defined)
 *               wired to the 6 shared controls with restriction tooltips on disabled items.
 * - `controls`: Keyboard + Mouse / Controller reference sections with `<kbd>` keycap badges.
 * - `confirm`: Reusable modal confirmation defaulting focus to Cancel (`docs/screens.md` rule 10).
 *
 * Escape stack (`back()`):
 * 1. Closes an open `select-list` popup.
 * 2. Cancels an open confirmation dialog.
 * 3. Returns from `save`, `load`, `settings`, or `controls` back to `main`.
 * 4. Closes the Game Menu and resumes play cleanly.
 */
import { createCycler, type Cycler, type CyclerOption } from './cycler.js';
import { mountRangeInput, type RangeInputPort } from './range.js';
import { mountScrollbar, type Scrollbar } from './scrollbar.js';
import { mountSelectList, type SelectListInputPort } from './select-list.js';
import { createStepper, type Stepper } from './stepper.js';
import { mountTooltips } from './tooltip.js';
import { codeToEngineControl, mouseButtonToEngineControl } from './worlds-engine-options.js';

export type GameMenuView = 'main' | 'save' | 'load' | 'settings' | 'controls';

export interface SaveSlotEntry {
  readonly id: string;
  readonly label: string;
  readonly kind: 'manual' | 'auto' | 'empty';
  readonly scene?: string;
  readonly summary?: string;
  readonly timestamp?: string;
  readonly canLoad?: boolean;
  readonly canDelete?: boolean;
  readonly canOverwrite?: boolean;
}

export interface SettingOption {
  readonly value: string;
  readonly label: string;
  readonly disabled?: boolean;
  readonly restriction?: string;
}

export interface GameSettingItemMeta {
  readonly group?: string;
  readonly cost?: string;
  readonly pending?: string;
  readonly refused?: string;
  readonly modified?: boolean;
  readonly onReset?: () => void;
}

export interface KeybindSlot {
  readonly slotIndex: number;
  readonly label: string;
  readonly control: string | null;
  readonly isController?: boolean;
}

export interface KeybindClashPrompt {
  readonly message: string;
  readonly actions: readonly {
    readonly label: string;
    readonly kind?: 'primary' | 'danger' | 'secondary';
    readonly onChoose: () => void;
  }[];
}

export type GameSettingItem =
  | (GameSettingItemMeta & {
      readonly kind: 'range';
      readonly id: string;
      readonly label: string;
      readonly description?: string;
      readonly min: number;
      readonly max: number;
      readonly step: number;
      readonly value: number;
      readonly format?: (value: number) => string;
      readonly disabled?: boolean;
      readonly restriction?: string;
      readonly onChange: (value: number, committed: boolean) => void;
    })
  | (GameSettingItemMeta & {
      readonly kind: 'toggle';
      readonly id: string;
      readonly label: string;
      readonly description?: string;
      readonly value: boolean;
      readonly onLabel?: string;
      readonly offLabel?: string;
      readonly disabled?: boolean;
      readonly restriction?: string;
      readonly onChange: (value: boolean) => void;
    })
  | (GameSettingItemMeta & {
      readonly kind: 'presets';
      readonly id: string;
      readonly label: string;
      readonly description?: string;
      readonly presets: readonly { readonly id: string; readonly label: string }[];
      readonly activeId?: string;
      readonly disabled?: boolean;
      readonly restriction?: string;
      readonly onSelect: (presetId: string) => void;
    })
  | (GameSettingItemMeta & {
      readonly kind: 'keybind';
      readonly id: string;
      readonly label: string;
      readonly description?: string;
      readonly slots: readonly KeybindSlot[];
      readonly fixed?: string | null;
      readonly missing?: boolean;
      readonly switched?: boolean | null;
      readonly disabled?: boolean;
      readonly restriction?: string;
      readonly onBind: (slotIndex: number, control: string, isController: boolean) => void;
      readonly onUnbind: (control: string) => void;
      readonly onSwitch?: (switched: boolean) => void;
    })
  | (GameSettingItemMeta & {
      readonly kind: 'cycler';
      readonly id: string;
      readonly label: string;
      readonly description?: string;
      readonly value: string;
      readonly options: readonly CyclerOption[];
      readonly disabled?: boolean;
      readonly restriction?: string;
      readonly onChange: (value: string) => void;
    })
  | (GameSettingItemMeta & {
      readonly kind: 'stepper';
      readonly id: string;
      readonly label: string;
      readonly description?: string;
      readonly min: number;
      readonly max: number;
      readonly value: number;
      readonly disabled?: boolean;
      readonly restriction?: string;
      readonly onChange: (value: number) => void;
    })
  | (GameSettingItemMeta & {
      readonly kind: 'select';
      readonly id: string;
      readonly label: string;
      readonly description?: string;
      readonly value: string;
      readonly options: readonly SettingOption[];
      readonly blockClosedTyping?: boolean;
      readonly disabled?: boolean;
      readonly restriction?: string;
      readonly onChange: (value: string) => void;
    })
  | (GameSettingItemMeta & {
      readonly kind: 'button';
      readonly id: string;
      readonly label: string;
      readonly buttonLabel: string;
      readonly description?: string;
      readonly disabled?: boolean;
      readonly restriction?: string;
      readonly onPress: () => void;
    })
  | (GameSettingItemMeta & {
      readonly kind: 'info';
      readonly id: string;
      readonly label: string;
      readonly value: string;
      readonly description?: string;
    });

export interface GameSettingsTab {
  readonly id: string;
  readonly label: string;
  readonly items: readonly GameSettingItem[];
  readonly clash?: KeybindClashPrompt | null;
  readonly onReset?: () => void;
}

export interface ControlHelpGroup {
  readonly title: string;
  readonly device: 'keyboard' | 'gamepad' | 'all';
  readonly rows: readonly { readonly action: string; readonly keys: string; readonly note?: string }[];
}

export interface GameMenuExtraAction {
  readonly id: string;
  readonly label: string;
  readonly hint?: string;
  readonly danger?: boolean;
  readonly onPress: () => void;
}

export interface GameMenuState {
  readonly title?: string;
  readonly subtitle?: string;
  readonly hasUnsaved?: boolean;
  readonly slots?: readonly SaveSlotEntry[];
  readonly settingsTabs?: readonly GameSettingsTab[];
  readonly clash?: KeybindClashPrompt | null;
  readonly controlsGroups?: readonly ControlHelpGroup[];
  readonly keyHint?: string;
  readonly statusMessage?: string;
  readonly canSave?: boolean;
  readonly saveDisabledReason?: string;
}

export interface GameMenuOptions {
  readonly input?: RangeInputPort & SelectListInputPort;
  readonly opened?: (open: boolean) => void;
  readonly onResume?: () => void;
  readonly onSave?: (slotId: string) => void;
  readonly onLoad?: (slotId: string) => void;
  readonly onDeleteSave?: (slotId: string) => void;
  readonly onReturnToTitle?: () => void;
  readonly onQuit?: () => void;
  readonly extraActions?: readonly GameMenuExtraAction[];
  readonly initialState?: GameMenuState;
}

export interface MountedGameMenu {
  readonly element: HTMLElement;
  isOpen(): boolean;
  view(): GameMenuView;
  activeSettingsTab(): string;
  open(view?: GameMenuView, settingsTab?: string): void;
  close(): void;
  back(): boolean;
  update(state: Partial<GameMenuState>): void;
  dispose(): void;
}

interface ConfirmRequest {
  readonly title: string;
  readonly body: string;
  readonly confirmLabel: string;
  readonly cancelLabel?: string;
  readonly danger?: boolean;
  readonly onConfirm: () => void;
}

export function mountGameMenu(root: HTMLElement, options: GameMenuOptions = {}): MountedGameMenu {
  const doc = root.ownerDocument;
  const view = doc.defaultView;

  let state: GameMenuState = {
    title: 'Paused',
    subtitle: '',
    hasUnsaved: false,
    slots: [],
    settingsTabs: [],
    controlsGroups: [],
    keyHint: 'Arrows / Tab: navigate · Enter: select · [ / ]: tabs · Esc: back',
    canSave: true,
    ...options.initialState,
  };

  let isOpen = false;
  let currentView: GameMenuView = 'main';
  let currentSettingsTab = state.settingsTabs?.[0]?.id ?? '';
  let controlsDevice: 'keyboard' | 'gamepad' = 'keyboard';
  let confirmState: ConfirmRequest | null = null;
  const activeCyclers: Cycler[] = [];
  const activeSteppers: Stepper[] = [];
  const activeSliderCleanups: (() => void)[] = [];
  const sliderSteppers = new WeakMap<HTMLElement, (dir: -1 | 1) => void>();
  let activeKeybindCancel: (() => void) | null = null;

  const el = <K extends keyof HTMLElementTagNameMap>(
    tag: K,
    className: string,
    parent?: HTMLElement,
  ): HTMLElementTagNameMap[K] => {
    const made = doc.createElement(tag);
    made.className = className;
    parent?.append(made);
    return made;
  };

  const overlay = el('div', 'worlds-game-menu is-main');
  overlay.hidden = true;
  overlay.setAttribute('role', 'dialog');
  overlay.setAttribute('aria-modal', 'true');
  overlay.setAttribute('aria-label', state.title ?? 'Game Menu');
  overlay.setAttribute('data-rusty-ui-interactive', '');

  const scrim = el('div', 'worlds-game-menu__scrim', overlay);
  const frame = el('div', 'worlds-game-menu__frame', overlay);

  const head = el('header', 'worlds-game-menu__head', frame);
  const heading = el('div', 'worlds-game-menu__heading', head);
  const titleEl = el('h2', 'worlds-game-menu__title', heading);
  const subtitleEl = el('p', 'worlds-game-menu__subtitle', heading);
  const unsavedBadge = el('span', 'worlds-game-menu__badge', head);
  unsavedBadge.textContent = 'Unsaved';
  const backBtn = el('button', 'worlds-game-menu__btn worlds-game-menu__btn-small', head);
  backBtn.type = 'button';
  backBtn.textContent = 'Back';
  backBtn.setAttribute('data-tooltip', 'Return to previous view (Escape)');

  const divider = el('div', 'worlds-ornament-divider', frame);
  divider.setAttribute('aria-hidden', 'true');

  const tabsRow = el('div', 'worlds-game-menu__tabs', frame);
  tabsRow.setAttribute('role', 'tablist');
  tabsRow.hidden = true;

  const body = el('div', 'worlds-game-menu__body', frame);
  body.tabIndex = -1;

  const foot = el('footer', 'worlds-game-menu__foot', frame);
  const statusEl = el('span', 'worlds-game-menu__status', foot);
  statusEl.setAttribute('role', 'status');
  const hintEl = el('span', 'worlds-game-menu__hint', foot);

  // Confirmation overlay (always defaults focus to Cancel).
  const confirmOverlay = el('div', 'worlds-game-menu__confirm', overlay);
  confirmOverlay.hidden = true;
  confirmOverlay.setAttribute('role', 'alertdialog');
  confirmOverlay.setAttribute('aria-modal', 'true');
  const confirmBox = el('div', 'worlds-game-menu__confirm-box', confirmOverlay);
  const confirmTitle = el('h3', 'worlds-game-menu__confirm-title', confirmBox);
  const confirmBody = el('p', 'worlds-game-menu__confirm-body', confirmBox);
  const confirmActs = el('div', 'worlds-game-menu__confirm-acts', confirmBox);
  const confirmCancelBtn = el('button', 'worlds-game-menu__btn worlds-game-menu__btn-small', confirmActs);
  confirmCancelBtn.type = 'button';
  const confirmOkBtn = el('button', 'worlds-game-menu__btn worlds-game-menu__btn-small', confirmActs);
  confirmOkBtn.type = 'button';

  root.append(overlay);

  // Wire all shared Worlds controls onto this menu surface.
  const rangeController = mountRangeInput(overlay, { input: options.input });
  const selectList = mountSelectList(overlay, () => {}, { scope: frame, input: options.input });
  const tooltips = mountTooltips(overlay);
  const scrollbar: Scrollbar = mountScrollbar(body);

  const unsubscribeSliderInput = options.input?.subscribe((observation) => {
    const fact = observation.fact;
    if (fact.kind !== 'controller-button' || fact.edge !== 'pressed') return;
    if (fact.button !== 'button-14' && fact.button !== 'button-15') return;
    const active = doc.activeElement as HTMLElement | null;
    if (!active) return;
    sliderSteppers.get(active)?.(fact.button === 'button-14' ? -1 : 1);
  });

  const disposeControls = (): void => {
    if (activeKeybindCancel) {
      const cancel = activeKeybindCancel;
      activeKeybindCancel = null;
      cancel();
    }
    while (activeCyclers.length > 0) activeCyclers.pop()!.dispose();
    while (activeSteppers.length > 0) activeSteppers.pop()!.dispose();
    while (activeSliderCleanups.length > 0) activeSliderCleanups.pop()!();
  };

  const closeConfirm = (): void => {
    confirmState = null;
    confirmOverlay.hidden = true;
  };

  const openConfirm = (req: ConfirmRequest): void => {
    confirmState = req;
    confirmTitle.textContent = req.title;
    confirmBody.textContent = req.body;
    confirmCancelBtn.textContent = req.cancelLabel ?? 'Cancel';
    confirmOkBtn.textContent = req.confirmLabel;
    confirmOkBtn.classList.toggle('is-danger', req.danger === true);
    confirmOkBtn.classList.toggle('is-primary', req.danger !== true);
    confirmOverlay.hidden = false;
    // Rule 10 (docs/screens.md): destructive/irreversible confirmation ALWAYS starts on Cancel/No.
    confirmCancelBtn.focus?.({ preventScroll: true });
  };

  const setView = (next: GameMenuView, settingsTab?: string): void => {
    currentView = next;
    if (settingsTab !== undefined) currentSettingsTab = settingsTab;
    if (next === 'settings' && !state.settingsTabs?.some((t) => t.id === currentSettingsTab)) {
      currentSettingsTab = state.settingsTabs?.[0]?.id ?? '';
    }
    selectList.close();
    tooltips.hide();
    closeConfirm();
    render();
    body.scrollTop = 0;
    scrollbar.update();
    const first = body.querySelector?.('button:not(:disabled), input:not(:disabled), select:not(:disabled), [role="slider"]:not([aria-disabled="true"])') as HTMLElement | null;
    first?.focus?.({ preventScroll: true });
  };

  const addMenuButton = (
    parent: HTMLElement,
    label: string,
    onClick: () => void,
    cfg: { primary?: boolean; danger?: boolean; hint?: string; disabled?: boolean; restriction?: string } = {},
  ): HTMLButtonElement => {
    const btn = el('button', 'worlds-game-menu__btn', parent);
    btn.type = 'button';
    if (cfg.primary) btn.classList.add('is-primary');
    if (cfg.danger) btn.classList.add('is-danger');
    if (cfg.disabled) {
      btn.setAttribute('aria-disabled', 'true');
      btn.classList.add('is-disabled');
    }
    if (cfg.restriction) btn.setAttribute('data-tooltip', cfg.restriction);
    const left = el('span', '', btn);
    left.textContent = label;
    if (cfg.hint) {
      const right = el('span', 'worlds-game-menu__setting-desc', btn);
      right.textContent = cfg.hint;
    }
    btn.addEventListener('click', () => {
      if (cfg.disabled) return;
      onClick();
    });
    return btn;
  };

  const renderMain = (): void => {
    const list = el('div', 'worlds-game-menu__actions');
    addMenuButton(list, 'Resume', () => {
      close();
      options.onResume?.();
    }, { primary: true, hint: 'Esc' });

    if (options.onSave) {
      const canSave = state.canSave !== false;
      addMenuButton(
        list,
        'Save Game',
        () => setView('save'),
        {
          disabled: !canSave,
          restriction: !canSave ? (state.saveDisabledReason ?? 'Saving is unavailable right now.') : undefined,
        },
      );
    }
    if (options.onLoad) {
      addMenuButton(list, 'Load Game', () => setView('load'), {
        hint: state.slots && state.slots.some((s) => s.kind !== 'empty')
          ? `${state.slots.filter((s) => s.kind !== 'empty').length} saved`
          : 'Empty',
      });
    }
    if (state.settingsTabs && state.settingsTabs.length > 0) {
      addMenuButton(list, 'Settings', () => setView('settings'));
    }
    if (state.controlsGroups && state.controlsGroups.length > 0) {
      addMenuButton(list, 'Controls & Help', () => setView('controls'));
    }
    for (const extra of options.extraActions ?? []) {
      addMenuButton(list, extra.label, extra.onPress, { hint: extra.hint, danger: extra.danger });
    }
    if (options.onReturnToTitle) {
      addMenuButton(list, 'Return to Title', () => {
        if (state.hasUnsaved) {
          openConfirm({
            title: 'Return to title?',
            body: 'Unsaved progress since your last save will be lost.',
            confirmLabel: 'Return to Title',
            cancelLabel: 'Keep Playing',
            danger: true,
            onConfirm: () => {
              close();
              options.onReturnToTitle?.();
            },
          });
        } else {
          close();
          options.onReturnToTitle?.();
        }
      }, { danger: true });
    }
    if (options.onQuit) {
      addMenuButton(list, 'Quit Game', () => {
        if (state.hasUnsaved) {
          openConfirm({
            title: 'Quit without saving?',
            body: 'Unsaved progress since your last save will be lost.',
            confirmLabel: 'Quit',
            cancelLabel: 'Cancel',
            danger: true,
            onConfirm: () => {
              close();
              options.onQuit?.();
            },
          });
        } else {
          options.onQuit?.();
        }
      }, { danger: true });
    }
    body.replaceChildren(list);
  };

  const renderSlots = (mode: 'save' | 'load'): void => {
    const wrap = el('div', 'worlds-game-menu__slots');
    const slots = state.slots ?? [];
    if (slots.length === 0) {
      const empty = el('p', 'worlds-game-menu__subtitle', wrap);
      empty.textContent = mode === 'save' ? 'No save slots configured.' : 'No saved games found yet.';
    }
    for (const slot of slots) {
      const card = el('section', slot.kind === 'empty' ? 'worlds-game-menu__slot is-empty' : 'worlds-game-menu__slot', wrap);
      const info = el('div', '', card);
      const title = el('h3', 'worlds-game-menu__slot-title', info);
      title.textContent = slot.label;
      if (slot.kind !== 'empty') {
        const tag = el('span', slot.kind === 'manual' ? 'worlds-game-menu__slot-tag is-manual' : 'worlds-game-menu__slot-tag', title);
        tag.textContent = slot.kind === 'manual' ? 'MANUAL' : 'AUTO';
      }
      const meta = el('p', 'worlds-game-menu__slot-meta', info);
      meta.textContent = slot.kind === 'empty'
        ? 'Empty slot'
        : [slot.scene, slot.summary, slot.timestamp].filter(Boolean).join(' · ');

      const acts = el('div', 'worlds-game-menu__slot-acts', card);
      if (mode === 'save' && options.onSave && slot.canOverwrite !== false) {
        const saveBtn = el('button', 'worlds-game-menu__btn worlds-game-menu__btn-small is-primary', acts);
        saveBtn.type = 'button';
        saveBtn.textContent = slot.kind === 'empty' ? 'Save Here' : 'Overwrite';
        saveBtn.addEventListener('click', () => {
          if (slot.kind === 'empty') {
            options.onSave?.(slot.id);
          } else {
            openConfirm({
              title: `Overwrite "${slot.label}"?`,
              body: `Replace the saved game from ${slot.timestamp ?? slot.scene ?? 'earlier'} with your current progress.`,
              confirmLabel: 'Overwrite',
              cancelLabel: 'Cancel',
              danger: true,
              onConfirm: () => options.onSave?.(slot.id),
            });
          }
        });
      }
      if (mode === 'load' && options.onLoad && slot.kind !== 'empty' && slot.canLoad !== false) {
        const loadBtn = el('button', 'worlds-game-menu__btn worlds-game-menu__btn-small is-primary', acts);
        loadBtn.type = 'button';
        loadBtn.textContent = 'Load';
        loadBtn.addEventListener('click', () => {
          if (state.hasUnsaved) {
            openConfirm({
              title: `Load "${slot.label}"?`,
              body: 'Unsaved progress since your last save will be lost.',
              confirmLabel: 'Load Save',
              cancelLabel: 'Cancel',
              danger: true,
              onConfirm: () => {
                close();
                options.onLoad?.(slot.id);
              },
            });
          } else {
            close();
            options.onLoad?.(slot.id);
          }
        });
      }
      if (options.onDeleteSave && slot.kind !== 'empty' && slot.canDelete === true) {
        const delBtn = el('button', 'worlds-game-menu__btn worlds-game-menu__btn-small is-danger', acts);
        delBtn.type = 'button';
        delBtn.textContent = 'Delete';
        delBtn.addEventListener('click', () => {
          openConfirm({
            title: `Delete "${slot.label}"?`,
            body: 'This save will be permanently removed.',
            confirmLabel: 'Delete',
            cancelLabel: 'Cancel',
            danger: true,
            onConfirm: () => options.onDeleteSave?.(slot.id),
          });
        });
      }
    }
    body.replaceChildren(wrap);
  };

  const renderSettings = (): void => {
    const tabs = state.settingsTabs ?? [];
    tabsRow.hidden = tabs.length === 0;
    tabsRow.replaceChildren(
      ...tabs.map((tab) => {
        const btn = el('button', 'worlds-game-menu__tab');
        btn.type = 'button';
        btn.setAttribute('role', 'tab');
        btn.setAttribute('aria-selected', String(tab.id === currentSettingsTab));
        btn.textContent = tab.label;
        btn.addEventListener('click', () => setView('settings', tab.id));
        return btn;
      }),
    );

    const activeTab = tabs.find((t) => t.id === currentSettingsTab) ?? tabs[0];
    const list = el('div', 'worlds-game-menu__settings-list');
    if (activeTab) {
      const activeClash = activeTab.clash ?? state.clash ?? null;
      if (activeClash) {
        const banner = el('div', 'worlds-keybind-clash', list);
        banner.setAttribute('role', 'alert');
        const msg = el('p', 'worlds-keybind-clash__message', banner);
        msg.textContent = activeClash.message;
        const acts = el('div', 'worlds-keybind-clash__actions', banner);
        for (const action of activeClash.actions) {
          const kindClass = action.kind === 'primary'
            ? ' is-primary'
            : action.kind === 'danger'
              ? ' is-danger'
              : '';
          const btn = el('button', `worlds-game-menu__btn worlds-game-menu__btn-small${kindClass}`, acts);
          btn.type = 'button';
          btn.textContent = action.label;
          btn.addEventListener('click', () => action.onChoose());
        }
      }

      let lastGroup: string | undefined;
      for (const item of activeTab.items) {
        if (item.group && item.group !== lastGroup) {
          const headingEl = el('h3', 'worlds-game-menu__group-heading', list);
          headingEl.textContent = item.group;
          lastGroup = item.group;
        }
        const disabled = item.kind !== 'info' && item.disabled === true;
        const row = el('div', disabled ? 'worlds-game-menu__setting-row is-disabled' : 'worlds-game-menu__setting-row', list);
        const tooltipText = (disabled && item.restriction) ? item.restriction : undefined;
        if (tooltipText) row.setAttribute('data-tooltip', tooltipText);

        const labelBox = el('div', 'worlds-game-menu__setting-label', row);
        const nameRow = el('div', 'worlds-game-menu__setting-head', labelBox);
        const nameEl = el('span', 'worlds-game-menu__setting-name', nameRow);
        nameEl.textContent = item.label;
        if (item.cost || item.pending) {
          const meta = el('span', 'worlds-setting-meta', nameRow);
          if (item.cost) {
            const costEl = el('span', 'worlds-setting-meta__badge is-cost', meta);
            costEl.textContent = item.cost;
          }
          if (item.pending) {
            const pendingEl = el('span', 'worlds-setting-meta__badge is-pending', meta);
            pendingEl.textContent = item.pending;
          }
        }
        if (item.description) {
          const desc = el('span', 'worlds-game-menu__setting-desc', labelBox);
          desc.textContent = item.description;
        }
        if (item.refused) {
          const refusedEl = el('span', 'worlds-setting-meta__refused is-refused', labelBox);
          refusedEl.textContent = item.refused;
        }
        const controlBox = el('div', 'worlds-game-menu__setting-control', row);

        if (item.kind === 'range') {
          const min = Number.isFinite(item.min) ? item.min : 0;
          const max = Math.max(min, Number.isFinite(item.max) ? item.max : 100);
          const step = Number.isFinite(item.step) && item.step > 0 ? item.step : 1;
          const pageStep = Math.max(step, Math.ceil(((max - min) / 10) / step) * step);
          const fmt = item.format ?? ((v: number) => String(v));
          const snap = (raw: number): number => {
            const clamped = Math.min(max, Math.max(min, raw));
            const snapped = min + Math.round((clamped - min) / step) * step;
            const bounded = Math.min(max, Math.max(min, snapped));
            const cleaned = Number(bounded.toFixed(9));
            return Object.is(cleaned, -0) ? 0 : cleaned;
          };

          let currentValue = snap(item.value);
          let dragging = false;
          let dragPointerId = -1;
          let dragChanged = false;

          const slider = el('div', disabled ? 'worlds-game-menu__range worlds-slider is-disabled' : 'worlds-game-menu__range worlds-slider', controlBox);
          slider.setAttribute('role', 'slider');
          slider.tabIndex = 0;
          slider.setAttribute('tabindex', '0');
          slider.setAttribute('aria-label', item.label);
          slider.setAttribute('aria-valuemin', String(min));
          slider.setAttribute('aria-valuemax', String(max));
          if (disabled) slider.setAttribute('aria-disabled', 'true');
          if (tooltipText) slider.setAttribute('data-tooltip', tooltipText);

          const track = el('div', 'worlds-slider__track', slider);
          const fill = el('div', 'worlds-slider__fill', track);
          const thumb = el('div', 'worlds-slider__thumb', track);
          const readout = el('span', 'worlds-game-menu__range-value', controlBox);

          const syncVisual = (): void => {
            const pct = max > min ? Math.min(100, Math.max(0, ((currentValue - min) / (max - min)) * 100)) : 0;
            const pctText = `${pct.toFixed(2)}%`;
            fill.style.width = pctText;
            thumb.style.left = pctText;
            const formatted = fmt(currentValue);
            readout.textContent = formatted;
            slider.setAttribute('aria-valuenow', String(currentValue));
            slider.setAttribute('aria-valuetext', formatted);
          };
          syncVisual();

          const applyValue = (nextRaw: number, committed: boolean): boolean => {
            if (disabled) return false;
            const next = snap(nextRaw);
            if (next === currentValue) return false;
            currentValue = next;
            syncVisual();
            item.onChange(currentValue, committed);
            return true;
          };

          const valueAtX = (clientX: number): number => {
            let box = track.getBoundingClientRect();
            if (box.width <= 0) box = slider.getBoundingClientRect();
            if (box.width <= 0) return currentValue;
            const fraction = Math.min(1, Math.max(0, (clientX - box.left) / box.width));
            return min + fraction * (max - min);
          };

          const finishDrag = (commit: boolean): void => {
            if (!dragging) return;
            const pid = dragPointerId;
            const hadChange = dragChanged;
            dragging = false;
            dragPointerId = -1;
            dragChanged = false;
            slider.classList.remove('is-dragging');
            if (pid >= 0 && (!slider.hasPointerCapture || slider.hasPointerCapture(pid))) {
              slider.releasePointerCapture?.(pid);
            }
            if (commit && hadChange) item.onChange(currentValue, true);
          };

          slider.addEventListener('pointerdown', (event: PointerEvent) => {
            if (disabled || event.button !== 0) return;
            event.preventDefault();
            slider.focus?.({ preventScroll: true });
            dragging = true;
            dragPointerId = event.pointerId;
            dragChanged = false;
            slider.classList.add('is-dragging');
            slider.setPointerCapture?.(event.pointerId);
            if (applyValue(valueAtX(event.clientX), false)) dragChanged = true;
          });

          slider.addEventListener('pointermove', (event: PointerEvent) => {
            if (!dragging || event.pointerId !== dragPointerId) return;
            if (typeof event.buttons === 'number' && (event.buttons & 1) === 0) {
              finishDrag(true);
              return;
            }
            if (applyValue(valueAtX(event.clientX), false)) dragChanged = true;
          });

          slider.addEventListener('pointerup', (event: PointerEvent) => {
            if (!dragging || event.pointerId !== dragPointerId) return;
            if (applyValue(valueAtX(event.clientX), false)) dragChanged = true;
            finishDrag(true);
          });

          slider.addEventListener('pointercancel', (event: PointerEvent) => {
            if (!dragging || event.pointerId !== dragPointerId) return;
            finishDrag(true);
          });

          slider.addEventListener('lostpointercapture', (event: Event) => {
            if (!dragging || (event as PointerEvent).pointerId !== dragPointerId) return;
            finishDrag(true);
          });

          slider.addEventListener('keydown', (event: KeyboardEvent) => {
            if (disabled || event.defaultPrevented || event.ctrlKey || event.altKey || event.metaKey) return;
            const key = event.key || event.code;
            let next: number | null = null;
            if (key === 'ArrowLeft' || key === 'ArrowDown') next = currentValue - step;
            else if (key === 'ArrowRight' || key === 'ArrowUp') next = currentValue + step;
            else if (key === 'PageDown') next = currentValue - pageStep;
            else if (key === 'PageUp') next = currentValue + pageStep;
            else if (key === 'Home') next = min;
            else if (key === 'End') next = max;
            if (next === null) return;
            event.preventDefault();
            event.stopPropagation();
            applyValue(next, true);
          });

          sliderSteppers.set(slider, (dir) => {
            applyValue(currentValue + dir * step, true);
          });

          const onBlur = (): void => finishDrag(true);
          view?.addEventListener('blur', onBlur);
          activeSliderCleanups.push(() => {
            finishDrag(false);
            view?.removeEventListener('blur', onBlur);
            sliderSteppers.delete(slider);
          });
        } else if (item.kind === 'toggle') {
          let checked = item.value === true;
          const onText = item.onLabel ?? 'On';
          const offText = item.offLabel ?? 'Off';
          const btn = el(
            'button',
            `worlds-toggle${checked ? ' is-on' : ''}${disabled ? ' is-disabled' : ''}`,
            controlBox,
          );
          btn.type = 'button';
          btn.setAttribute('role', 'switch');
          btn.setAttribute('aria-label', item.label);
          btn.setAttribute('aria-checked', String(checked));
          if (disabled) btn.setAttribute('aria-disabled', 'true');
          if (tooltipText) btn.setAttribute('data-tooltip', tooltipText);

          const track = el('span', 'worlds-toggle__track', btn);
          track.setAttribute('aria-hidden', 'true');
          el('span', 'worlds-toggle__thumb', track);
          const textEl = el('span', 'worlds-toggle__label', btn);
          textEl.textContent = checked ? onText : offText;

          const flip = (): void => {
            if (disabled) return;
            checked = !checked;
            btn.setAttribute('aria-checked', String(checked));
            btn.classList.toggle('is-on', checked);
            textEl.textContent = checked ? onText : offText;
            item.onChange(checked);
          };

          btn.addEventListener('click', flip);
          btn.addEventListener('keydown', (event: KeyboardEvent) => {
            if (disabled || event.defaultPrevented || event.ctrlKey || event.altKey || event.metaKey) return;
            if (event.key === ' ' || event.code === 'Space' || event.key === 'Enter' || event.code === 'Enter') {
              event.preventDefault();
              event.stopPropagation();
              flip();
            }
          });
        } else if (item.kind === 'presets') {
          const bar = el('div', 'worlds-presets', controlBox);
          bar.setAttribute('role', 'group');
          bar.setAttribute('aria-label', item.label);
          for (const preset of item.presets) {
            const isActive = item.activeId === preset.id;
            const btn = el(
              'button',
              `worlds-presets__btn${isActive ? ' is-active' : ''}${disabled ? ' is-disabled' : ''}`,
              bar,
            );
            btn.type = 'button';
            btn.textContent = preset.label;
            btn.setAttribute('aria-pressed', String(isActive));
            if (disabled) btn.setAttribute('aria-disabled', 'true');
            if (tooltipText) btn.setAttribute('data-tooltip', tooltipText);
            btn.addEventListener('click', () => {
              if (!disabled) item.onSelect(preset.id);
            });
          }
        } else if (item.kind === 'keybind') {
          const wrap = el('div', 'worlds-keybind', controlBox);
          const isFixed = Boolean(item.fixed);
          const slotDisabled = disabled || isFixed;
          const fixedTip = item.fixed ?? tooltipText;

          if (item.switched !== undefined && item.switched !== null && item.onSwitch) {
            const mannerBtn = el('button', 'worlds-keybind__manner', wrap);
            mannerBtn.type = 'button';
            mannerBtn.textContent = item.switched ? 'Switch' : 'Hold';
            mannerBtn.setAttribute(
              'aria-label',
              `${item.label}: ${item.switched ? 'pressed for on and off' : 'held down'}`,
            );
            if (disabled) mannerBtn.setAttribute('aria-disabled', 'true');
            mannerBtn.addEventListener('click', () => {
              if (!disabled) item.onSwitch?.(!item.switched);
            });
          }

          for (const slot of item.slots) {
            const isController = slot.isController === true;
            const isEmpty = slot.control === null;
            const isMissing = item.missing === true && !isController && slot.slotIndex === 0 && isEmpty;
            const idleText = isEmpty ? (isMissing ? 'Unbound' : '—') : slot.label;
            const btn = el(
              'button',
              `worlds-keybind__slot${isEmpty ? ' is-empty' : ''}${isMissing ? ' is-missing' : ''}${slotDisabled ? ' is-disabled' : ''}`,
              wrap,
            );
            btn.type = 'button';
            btn.textContent = idleText;
            btn.setAttribute('data-slot-index', String(slot.slotIndex));
            btn.setAttribute('data-device', isController ? 'controller' : 'keyboard');
            btn.setAttribute('aria-label', `${item.label}, ${isController ? 'controller' : `slot ${slot.slotIndex + 1}`}: ${isEmpty ? 'none' : slot.label}`);
            if (slotDisabled) btn.setAttribute('aria-disabled', 'true');
            if (fixedTip) btn.setAttribute('data-tooltip', fixedTip);

            const startListening = (): void => {
              if (slotDisabled) return;
              if (activeKeybindCancel) {
                const prev = activeKeybindCancel;
                activeKeybindCancel = null;
                prev();
              }

              btn.classList.add('is-listening');
              btn.textContent = isController ? 'Press a button…' : 'Press a key…';

              let unsubController: (() => void) | undefined;

              const cleanup = (): void => {
                if (activeKeybindCancel === cleanup) activeKeybindCancel = null;
                doc.removeEventListener('keydown', onCaptureKey, true);
                doc.removeEventListener('pointerdown', onCapturePointer, true);
                doc.removeEventListener('wheel', onCaptureWheel, true);
                unsubController?.();
                unsubController = undefined;
                btn.classList.remove('is-listening');
                btn.textContent = idleText;
              };

              const onCaptureKey = (event: KeyboardEvent): void => {
                event.preventDefault();
                event.stopPropagation();
                if (event.repeat) return;
                const code = event.code || '';
                const key = event.key || '';
                if (code === 'Escape' || key === 'Escape') {
                  cleanup();
                  return;
                }
                if (code === 'Delete' || code === 'Backspace' || key === 'Delete' || key === 'Backspace') {
                  cleanup();
                  if (slot.control !== null) item.onUnbind(slot.control);
                  return;
                }
                if (isController) return;
                const control = codeToEngineControl(code || key);
                cleanup();
                if (control) item.onBind(slot.slotIndex, control, false);
              };

              const onCapturePointer = (event: PointerEvent): void => {
                event.preventDefault();
                event.stopPropagation();
                if (isController) {
                  cleanup();
                  return;
                }
                const control = mouseButtonToEngineControl(event.button);
                cleanup();
                if (control) item.onBind(slot.slotIndex, control, false);
              };

              const onCaptureWheel = (event: WheelEvent): void => {
                if (isController || event.deltaY === 0) return;
                event.preventDefault();
                event.stopPropagation();
                const control = event.deltaY < 0 ? 'wheel-up' : 'wheel-down';
                cleanup();
                item.onBind(slot.slotIndex, control, false);
              };

              if (isController && options.input) {
                unsubController = options.input.subscribe((observation) => {
                  const fact = observation.fact;
                  if (fact.kind !== 'controller-button' || fact.edge !== 'pressed') return;
                  cleanup();
                  if (fact.button && fact.button !== 'button-9') {
                    item.onBind(slot.slotIndex, fact.button, true);
                  }
                });
              }

              doc.addEventListener('keydown', onCaptureKey, true);
              doc.addEventListener('pointerdown', onCapturePointer, true);
              doc.addEventListener('wheel', onCaptureWheel, true);
              activeKeybindCancel = cleanup;
            };

            btn.addEventListener('click', () => startListening());
            btn.addEventListener('keydown', (event: KeyboardEvent) => {
              if (slotDisabled || activeKeybindCancel !== null) return;
              if (event.code === 'Delete' || event.code === 'Backspace' || event.key === 'Delete' || event.key === 'Backspace') {
                if (slot.control !== null) {
                  event.preventDefault();
                  event.stopPropagation();
                  item.onUnbind(slot.control);
                }
              }
            });
          }
        } else if (item.kind === 'cycler') {
          const cycler = createCycler(item.label, item.options, item.value, (id) => {
            if (!disabled) item.onChange(id);
          }, { document: doc });
          cycler.output.tabIndex = 0;
          if (disabled) {
            cycler.previous.disabled = true;
            cycler.next.disabled = true;
            cycler.output.setAttribute('aria-disabled', 'true');
          }
          if (tooltipText && !cycler.output.hasAttribute('data-tooltip')) {
            cycler.output.setAttribute('data-tooltip', tooltipText);
          }
          activeCyclers.push(cycler);
          controlBox.append(cycler.element);
        } else if (item.kind === 'stepper') {
          const stepper = createStepper(item.label, { document: doc });
          stepper.limit(item.min, item.max, item.value);
          if (disabled) {
            stepper.down.disabled = true;
            stepper.up.disabled = true;
            stepper.input.disabled = true;
          }
          if (tooltipText) stepper.element.setAttribute('data-tooltip', tooltipText);
          stepper.input.addEventListener('input', () => {
            if (!disabled) item.onChange(stepper.value());
          });
          activeSteppers.push(stepper);
          controlBox.append(stepper.element);
        } else if (item.kind === 'select') {
          const select = el('select', 'worlds-game-menu__select', controlBox);
          select.setAttribute('aria-label', item.label);
          if (item.blockClosedTyping) select.setAttribute('data-no-step', '');
          if (disabled) select.disabled = true;
          if (tooltipText) select.setAttribute('data-tooltip', tooltipText);
          for (const opt of item.options) {
            const optionEl = el('option', '', select);
            optionEl.value = opt.value;
            optionEl.textContent = opt.label;
            optionEl.disabled = opt.disabled === true;
            optionEl.selected = opt.value === item.value;
          }
          select.addEventListener('change', () => {
            if (!disabled) item.onChange(select.value);
          });
        } else if (item.kind === 'button') {
          const btn = el('button', 'worlds-game-menu__btn worlds-game-menu__btn-small', controlBox);
          btn.type = 'button';
          btn.textContent = item.buttonLabel;
          if (disabled) {
            btn.setAttribute('aria-disabled', 'true');
            btn.classList.add('is-disabled');
          }
          if (tooltipText) btn.setAttribute('data-tooltip', tooltipText);
          btn.addEventListener('click', () => {
            if (!disabled) item.onPress();
          });
        } else {
          const val = el('span', 'worlds-game-menu__range-value', controlBox);
          val.textContent = item.value;
        }

        if (item.modified && item.onReset) {
          const resetRowBtn = el('button', 'worlds-game-menu__reset-btn', controlBox);
          resetRowBtn.type = 'button';
          resetRowBtn.textContent = 'Reset';
          resetRowBtn.setAttribute('aria-label', `Reset ${item.label}`);
          resetRowBtn.setAttribute('data-tooltip', `Reset ${item.label} to default`);
          resetRowBtn.addEventListener('click', () => item.onReset?.());
        }
      }
      if (activeTab.onReset) {
        const resetBtn = el('button', 'worlds-game-menu__btn worlds-game-menu__btn-small', list);
        resetBtn.type = 'button';
        resetBtn.textContent = `Reset ${activeTab.label} to defaults`;
        resetBtn.addEventListener('click', () => {
          openConfirm({
            title: `Reset ${activeTab.label}?`,
            body: `Restore default values for the ${activeTab.label} tab.`,
            confirmLabel: 'Reset Tab',
            cancelLabel: 'Cancel',
            danger: true,
            onConfirm: () => {
              activeTab.onReset?.();
              render();
            },
          });
        });
      }
    }
    body.replaceChildren(list);
  };

  const renderControls = (): void => {
    tabsRow.hidden = false;
    tabsRow.replaceChildren(
      ...(['keyboard', 'gamepad'] as const).map((device) => {
        const btn = el('button', 'worlds-game-menu__tab');
        btn.type = 'button';
        btn.setAttribute('role', 'tab');
        btn.setAttribute('aria-selected', String(controlsDevice === device));
        btn.textContent = device === 'keyboard' ? 'Keyboard & Mouse' : 'Controller';
        btn.addEventListener('click', () => {
          controlsDevice = device;
          render();
        });
        return btn;
      }),
    );

    const wrap = el('div', '');
    for (const group of state.controlsGroups ?? []) {
      if (group.device !== 'all' && group.device !== controlsDevice) continue;
      const section = el('section', 'worlds-game-menu__controls-group', wrap);
      const heading = el('h3', 'worlds-game-menu__controls-title', section);
      heading.textContent = group.title;
      for (const row of group.rows) {
        const line = el('div', 'worlds-game-menu__controls-row', section);
        const action = el('span', '', line);
        action.textContent = row.action;
        if (row.note) line.setAttribute('data-tooltip', row.note);
        const kbd = el('kbd', 'worlds-game-menu__kbd', line);
        kbd.textContent = row.keys;
      }
    }
    body.replaceChildren(wrap);
  };

  const render = (): void => {
    disposeControls();
    overlay.classList.toggle('is-main', currentView === 'main');
    const headingText = currentView === 'main'
      ? (state.title ?? 'Paused')
      : currentView === 'save'
        ? 'Save Game'
        : currentView === 'load'
          ? 'Load Game'
          : currentView === 'settings'
            ? 'Settings'
            : 'Controls & Help';
    titleEl.textContent = headingText;
    overlay.setAttribute('aria-label', headingText);
    subtitleEl.textContent = state.subtitle ?? '';
    subtitleEl.hidden = !state.subtitle;
    unsavedBadge.hidden = !state.hasUnsaved;
    backBtn.hidden = currentView === 'main';
    tabsRow.hidden = currentView !== 'settings' && currentView !== 'controls';
    statusEl.textContent = state.statusMessage ?? '';
    hintEl.textContent = state.keyHint ?? '';

    if (currentView === 'main') renderMain();
    else if (currentView === 'save') renderSlots('save');
    else if (currentView === 'load') renderSlots('load');
    else if (currentView === 'settings') renderSettings();
    else renderControls();

    // Ensure scrollbar lives inside scrolling body after replaceChildren.
    if (scrollbar.track.parentElement !== body) body.append(scrollbar.track);
    scrollbar.update();
  };

  const open = (nextView: GameMenuView = 'main', settingsTab?: string): void => {
    const was = isOpen;
    isOpen = true;
    overlay.hidden = false;
    setView(nextView, settingsTab);
    if (!was) {
      options.opened?.(true);
      focusItems()[0]?.focus?.();
    }
  };

  const close = (): void => {
    if (!isOpen) return;
    isOpen = false;
    selectList.close();
    tooltips.hide();
    closeConfirm();
    disposeControls();
    overlay.hidden = true;
    options.opened?.(false);
  };

  const stepTab = (dir: -1 | 1): void => {
    if (currentView === 'settings') {
      const tabs = state.settingsTabs ?? [];
      if (tabs.length < 2) return;
      const at = Math.max(0, tabs.findIndex((t) => t.id === currentSettingsTab));
      const next = tabs[(at + dir + tabs.length) % tabs.length]!;
      setView('settings', next.id);
    } else if (currentView === 'controls') {
      controlsDevice = controlsDevice === 'keyboard' ? 'gamepad' : 'keyboard';
      render();
    }
  };

  const back = (): boolean => {
    if (!isOpen) return false;
    if (activeKeybindCancel !== null) {
      const cancel = activeKeybindCancel;
      activeKeybindCancel = null;
      cancel();
      return true;
    }
    if (selectList.isOpen()) {
      selectList.close();
      return true;
    }
    if (confirmState !== null) {
      closeConfirm();
      return true;
    }
    if (currentView !== 'main') {
      setView('main');
      return true;
    }
    close();
    options.onResume?.();
    return true;
  };

  const focusItems = (): HTMLElement[] => {
    const out: HTMLElement[] = [];
    const walk = (parent: Element): void => {
      const children = parent.children;
      for (let i = 0; i < children.length; i++) {
        const node = children[i] as HTMLElement;
        if (node.hidden) continue;
        const tag = node.tagName;
        const tab = node.getAttribute?.('tabindex');
        const interactive = tag === 'BUTTON' || tag === 'INPUT' || tag === 'SELECT' || tab === '0' || node.tabIndex === 0;
        if (interactive && !(node as HTMLButtonElement).disabled && node.getAttribute?.('aria-disabled') !== 'true') {
          out.push(node);
        }
        walk(node);
      }
    };
    walk(body);
    return out;
  };

  const onKeyDown = (event: KeyboardEvent): void => {
    if (!isOpen || event.defaultPrevented || activeKeybindCancel !== null) return;
    const target = event.target as HTMLElement | null;
    if (target && (target.tagName === 'TEXTAREA' || (target.tagName === 'INPUT' && (target as HTMLInputElement).type === 'text'))) {
      return;
    }
    if (event.key === '[' || event.code === 'BracketLeft') {
      event.preventDefault();
      stepTab(-1);
      return;
    }
    if (event.key === ']' || event.code === 'BracketRight') {
      event.preventDefault();
      stepTab(1);
      return;
    }
    if (confirmState !== null || selectList.isOpen()) return;
    const inAdjustable = target !== null && (
      target.tagName === 'SELECT'
      || target.getAttribute?.('role') === 'slider'
      || (target.tagName === 'INPUT' && (target as HTMLInputElement).type === 'number')
    );
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp' || event.key === 'Home' || event.key === 'End') {
      if (inAdjustable) return;
      if (target !== null && target.tagName === 'INPUT' && (target as HTMLInputElement).type === 'range' && (event.key === 'Home' || event.key === 'End')) {
        return;
      }
      const items = focusItems();
      if (items.length === 0) return;
      event.preventDefault();
      const current = items.indexOf(doc.activeElement as HTMLElement);
      let next = 0;
      if (event.key === 'ArrowDown') next = current < 0 ? 0 : (current + 1) % items.length;
      else if (event.key === 'ArrowUp') next = current <= 0 ? items.length - 1 : current - 1;
      else if (event.key === 'Home') next = 0;
      else next = items.length - 1;
      items[next]?.focus?.();
    }
  };

  backBtn.addEventListener('click', () => back());
  scrim.addEventListener('click', () => {
    if (confirmState === null && !selectList.isOpen()) {
      close();
      options.onResume?.();
    }
  });
  confirmCancelBtn.addEventListener('click', () => closeConfirm());
  confirmOkBtn.addEventListener('click', () => {
    const fn = confirmState?.onConfirm;
    closeConfirm();
    fn?.();
  });
  overlay.addEventListener('keydown', onKeyDown);
  const onResize = (): void => {
    if (isOpen) scrollbar.update();
  };
  view?.addEventListener('resize', onResize);

  return {
    element: overlay,
    isOpen: () => isOpen,
    view: () => currentView,
    activeSettingsTab: () => currentSettingsTab,
    open,
    close,
    back,
    update(patch) {
      state = { ...state, ...patch };
      if (isOpen) render();
    },
    dispose() {
      close();
      overlay.removeEventListener('keydown', onKeyDown);
      view?.removeEventListener('resize', onResize);
      unsubscribeSliderInput?.();
      rangeController.dispose();
      selectList.dispose();
      scrollbar.dispose();
      tooltips.dispose();
      overlay.remove();
    },
  };
}
