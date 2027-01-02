/**
 * Crossroads showcase page displaying all six shared RustyWorlds page controls together:
 * range, cycler, stepper, select-list (normal and closed action picker), scrollbar, and tooltip.
 *
 * Toggleable from the developer menu's "Page controls" page or via `ui.controls on` / `ui.controls off`,
 * and closed cleanly via the Close button or Escape (`back()`).
 */
import { mountRangeInput, type RangeInputPort } from './worlds/range.js';
import { createCycler, type CyclerOption } from './worlds/cycler.js';
import { createStepper } from './worlds/stepper.js';
import { mountScrollbar } from './worlds/scrollbar.js';
import { mountSelectList, type SelectListInputPort } from './worlds/select-list.js';
import { mountTooltips } from './worlds/tooltip.js';

export const CONTROLS_INTENT = 'crossroads.controls';
export const CONTROLS_CONTRACT = 'crossroads.controls.v1';

export interface ControlsShowcaseOptions {
  readonly input?: RangeInputPort & SelectListInputPort;
  readonly opened: (open: boolean) => void;
  readonly close: () => void;
}

export interface ControlsShowcase {
  /** Updates visibility from published Crossroads state. */
  show(open: boolean): void;
  /** Resets tracked state when the game restarts. */
  reset(): void;
  /** Closes an open select listbox first, or closes the showcase page. False when already closed. */
  back(): boolean;
  dispose(): void;
}

const STYLE = `
  .crossroads-controls[hidden], .crossroads-controls [hidden] { display: none !important; }
  .crossroads-controls {
    position: fixed;
    inset: 0;
    z-index: var(--worlds-z-menu, 60);
    display: flex;
    justify-content: center;
    align-items: center;
    padding: 18px;
    box-sizing: border-box;
    background: var(--worlds-bg-scrim, rgb(8 12 16 / .62));
    color: var(--worlds-ink, #f2eee4);
    font: var(--worlds-font-size-md, max(14px, 1.35vh))/var(--worlds-line-height, 1.4) var(--worlds-font-body, system-ui, sans-serif);
    pointer-events: auto;
    cursor: default;
  }
  .crossroads-controls__panel {
    width: min(68em, 94vw);
    max-height: 94vh;
    display: flex;
    flex-direction: column;
    gap: 10px;
    padding: 14px 18px;
    box-sizing: border-box;
    background: var(--worlds-bg-panel, rgb(16 22 28 / .97));
    border: var(--worlds-border-width, 1px) solid var(--worlds-accent-border, #8a6a3a);
    border-radius: var(--worlds-radius-lg, 8px);
    box-shadow: var(--worlds-shadow-lg, 0 18px 48px rgb(0 0 0 / .6));
    overflow: hidden;
  }
  .crossroads-controls__head {
    display: flex;
    align-items: center;
    gap: 12px;
    padding-bottom: 8px;
    border-bottom: 1px solid var(--worlds-border-subtle, #333e47);
  }
  .crossroads-controls__heading {
    flex: 1;
    min-width: 0;
  }
  .crossroads-controls__title {
    margin: 0;
    font-family: var(--worlds-font-display, Georgia, serif);
    font-size: var(--worlds-font-size-lg, 1.22em);
    font-weight: 600;
    color: var(--worlds-accent-bright, #f0c987);
  }
  .crossroads-controls__subtitle {
    margin: 2px 0 0;
    font-size: var(--worlds-font-size-xs, .84em);
    color: var(--worlds-ink-muted, #a9a69d);
  }
  .crossroads-controls__close {
    padding: 5px 14px;
    font: inherit;
    color: var(--worlds-ink, #f2eee4);
    background: var(--worlds-bg-slot, #2b353e);
    border: var(--worlds-border-width, 1px) solid var(--worlds-border-strong, #596570);
    border-radius: var(--worlds-radius-sm, 5px);
    cursor: pointer;
  }
  .crossroads-controls__close:hover,
  .crossroads-controls__close:focus {
    background: var(--worlds-bg-elevated, #3a4652);
    border-color: var(--worlds-accent, #d8a657);
    outline: none;
  }
  .crossroads-controls__grid {
    flex: 1;
    min-height: 0;
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: 10px;
    overflow: auto;
  }
  @media (max-width: 780px) {
    .crossroads-controls__grid {
      grid-template-columns: 1fr;
    }
  }
  .crossroads-controls__card {
    display: flex;
    flex-direction: column;
    gap: 6px;
    padding: 10px 13px;
    box-sizing: border-box;
    background: var(--worlds-bg-elevated, #1a222a);
    border: var(--worlds-border-width, 1px) solid var(--worlds-border-subtle, #323c45);
    border-radius: var(--worlds-radius-md, 6px);
  }
  .crossroads-controls__card-head {
    display: flex;
    align-items: baseline;
    justify-content: space-between;
    gap: 8px;
  }
  .crossroads-controls__card-title {
    margin: 0;
    font-size: var(--worlds-font-size-md, .96em);
    font-weight: 600;
    color: var(--worlds-accent-bright, #f0c987);
  }
  .crossroads-controls__tag {
    padding: 1px 7px;
    font-size: var(--worlds-font-size-xs, .74em);
    font-family: var(--worlds-font-mono, ui-monospace, SFMono-Regular, Menlo, monospace);
    color: var(--worlds-ink, #d5d1c6);
    background: var(--worlds-bg, #10161c);
    border: 1px solid var(--worlds-border, #3b444c);
    border-radius: var(--worlds-radius-sm, 4px);
  }
  .crossroads-controls__row {
    display: flex;
    align-items: center;
    gap: 10px;
    flex-wrap: wrap;
  }
  .crossroads-controls__label {
    min-width: 8.2em;
    color: var(--worlds-ink, #d5d1c6);
    font-size: var(--worlds-font-size-sm, .9em);
  }
  .crossroads-controls__readout {
    margin: 0;
    font-size: var(--worlds-font-size-xs, .84em);
    color: var(--worlds-ink-muted, #a9a69d);
  }
  .crossroads-controls__badge {
    min-width: 3.4em;
    padding: 2px 8px;
    text-align: center;
    font-weight: 600;
    color: var(--worlds-accent-bright, #f0c987);
    background: var(--worlds-bg, #10161c);
    border: 1px solid var(--worlds-border, #45515c);
    border-radius: var(--worlds-radius-sm, 4px);
  }

  /* 1. Range */
  .crossroads-controls__range {
    flex: 1;
    min-width: 10em;
    height: 24px;
    margin: 0;
    accent-color: var(--worlds-accent, #d8a657);
    cursor: ew-resize;
  }

  /* 2. Cycler */
  .crossroads-controls .worlds-cycler {
    display: inline-flex;
    align-items: center;
    gap: 6px;
  }
  .crossroads-controls .worlds-cycler-step {
    width: 2em;
    height: 2em;
    padding: 0;
    font: inherit;
    font-size: 1.05em;
    color: var(--worlds-ink, #f2eee4);
    background: var(--worlds-bg-slot, #2b353e);
    border: var(--worlds-border-width, 1px) solid var(--worlds-border, #525e68);
    border-radius: var(--worlds-radius-sm, 4px);
    cursor: pointer;
  }
  .crossroads-controls .worlds-cycler-step:hover,
  .crossroads-controls .worlds-cycler-step:focus {
    background: var(--worlds-bg-elevated, #3a4652);
    border-color: var(--worlds-accent, #d8a657);
    outline: none;
  }
  .crossroads-controls .worlds-cycler-step:disabled {
    opacity: .42;
    cursor: default;
  }
  .crossroads-controls .worlds-cycler-value {
    min-width: 9.5em;
    padding: 4px 12px;
    text-align: center;
    font-weight: 600;
    color: var(--worlds-ink, #f2eee4);
    background: var(--worlds-bg, #10161c);
    border: 1px solid var(--worlds-border, #45515c);
    border-radius: var(--worlds-radius-sm, 4px);
  }
  .crossroads-controls .worlds-cycler-value[data-tooltip] {
    border-bottom: 2px dashed var(--worlds-accent, #d8a657);
    cursor: help;
  }
  .crossroads-controls .worlds-cycler-value:focus {
    outline: 2px solid var(--worlds-focus-ring, #d8a657);
    outline-offset: 1px;
  }

  /* 3. Stepper */
  .crossroads-controls .worlds-stepper {
    display: inline-flex;
    align-items: center;
    gap: 5px;
  }
  .crossroads-controls .worlds-stepper-step {
    width: 2em;
    height: 2em;
    padding: 0;
    font: inherit;
    font-weight: 700;
    color: var(--worlds-ink, #f2eee4);
    background: var(--worlds-bg-slot, #2b353e);
    border: var(--worlds-border-width, 1px) solid var(--worlds-border, #525e68);
    border-radius: var(--worlds-radius-sm, 4px);
    cursor: pointer;
  }
  .crossroads-controls .worlds-stepper-step:hover,
  .crossroads-controls .worlds-stepper-step:focus {
    background: var(--worlds-bg-elevated, #3a4652);
    border-color: var(--worlds-accent, #d8a657);
    outline: none;
  }
  .crossroads-controls .worlds-stepper-step:disabled {
    opacity: .42;
    cursor: default;
  }
  .crossroads-controls .worlds-stepper input[type="number"] {
    width: 4.4em;
    padding: 4px 6px;
    box-sizing: border-box;
    text-align: center;
    font: inherit;
    font-weight: 600;
    color: var(--worlds-ink, #f2eee4);
    background: var(--worlds-bg, #10161c);
    border: 1px solid var(--worlds-border, #525e68);
    border-radius: var(--worlds-radius-sm, 4px);
  }
  .crossroads-controls .worlds-stepper input[type="number"]:focus {
    border-color: var(--worlds-accent, #d8a657);
    outline: none;
  }

  /* 4. Select-list */
  .crossroads-controls__select {
    flex: 1;
    min-width: 12em;
    padding: 5px 10px;
    font: inherit;
    color: var(--worlds-ink, #f2eee4);
    background: var(--worlds-bg, #10161c);
    border: 1px solid var(--worlds-border, #525e68);
    border-radius: var(--worlds-radius-sm, 4px);
    cursor: pointer;
  }
  .crossroads-controls__select:hover,
  .crossroads-controls__select:focus {
    border-color: var(--worlds-accent, #d8a657);
    outline: none;
  }
  .crossroads-controls .worlds-select-list {
    position: fixed;
    margin: 0;
    padding: 4px;
    box-sizing: border-box;
    overflow-y: auto;
    background: var(--worlds-bg-recessed, #141c24);
    color: var(--worlds-ink, #f2eee4);
    border: var(--worlds-border-width, 1px) solid var(--worlds-accent, #d8a657);
    border-radius: var(--worlds-radius-md, 6px);
    box-shadow: var(--worlds-shadow-md, 0 10px 28px rgb(0 0 0 / .68));
    font: var(--worlds-font-size-md, max(14px, 1.35vh))/var(--worlds-line-height, 1.4) var(--worlds-font-body, system-ui, sans-serif);
  }
  .crossroads-controls .worlds-select-list::backdrop {
    background: transparent;
  }
  .crossroads-controls .worlds-select-group {
    padding: 5px 8px 2px;
    font-size: var(--worlds-font-size-xs, .76em);
    font-weight: 700;
    letter-spacing: .04em;
    text-transform: uppercase;
    color: var(--worlds-accent, #d8a657);
  }
  .crossroads-controls .worlds-select-option {
    padding: 5px 10px;
    border-radius: var(--worlds-radius-sm, 4px);
    cursor: pointer;
    outline: none;
  }
  .crossroads-controls .worlds-select-option:hover,
  .crossroads-controls .worlds-select-option:focus {
    background: var(--worlds-bg-slot, #2b3844);
  }
  .crossroads-controls .worlds-select-option[aria-selected="true"] {
    background: var(--worlds-accent-soft, rgb(216 166 87 / .28));
    color: var(--worlds-ink-strong, #fff);
    font-weight: 600;
  }
  .crossroads-controls .worlds-select-option[aria-disabled="true"] {
    opacity: .45;
    cursor: not-allowed;
  }

  /* 5. Scrollbar */
  .crossroads-controls__scrollbox {
    position: relative;
    height: 7.4em;
    overflow-y: auto;
    padding: 5px 20px 5px 8px;
    box-sizing: border-box;
    background: var(--worlds-bg, #10161c);
    border: 1px solid var(--worlds-border-subtle, #323c45);
    border-radius: var(--worlds-radius-sm, 5px);
    scrollbar-width: none;
  }
  .crossroads-controls__scrollbox::-webkit-scrollbar {
    display: none;
  }
  .crossroads-controls__log-item {
    display: flex;
    justify-content: space-between;
    gap: 8px;
    padding: 4px 6px;
    border-bottom: 1px solid var(--worlds-border-subtle, #1e2831);
    font-size: var(--worlds-font-size-sm, .88em);
  }
  .crossroads-controls__log-item:last-of-type {
    border-bottom: none;
  }
  .crossroads-controls__log-note {
    color: var(--worlds-ink-muted, #a9a69d);
  }
  .crossroads-controls .worlds-scrollbar {
    position: absolute;
    top: 0;
    right: 3px;
    width: 10px;
    z-index: 2;
    border-radius: 5px;
    background: rgb(255 255 255 / .1);
    pointer-events: auto;
  }
  .crossroads-controls .worlds-scrollbar-thumb {
    width: 100%;
    border-radius: 5px;
    background: var(--worlds-accent-border, #9f7c46);
    cursor: grab;
  }
  .crossroads-controls .worlds-scrollbar-thumb:hover,
  .crossroads-controls .worlds-scrollbar-thumb.is-dragging {
    background: var(--worlds-accent, #d8a657);
    cursor: grabbing;
  }

  /* 6. Tooltip */
  .crossroads-controls__chips {
    display: flex;
    flex-wrap: wrap;
    gap: 8px;
  }
  .crossroads-controls__chip {
    padding: 5px 10px;
    font: inherit;
    font-size: var(--worlds-font-size-sm, .88em);
    color: var(--worlds-ink, #f2eee4);
    background: var(--worlds-bg-slot, #232d36);
    border: var(--worlds-border-width, 1px) solid var(--worlds-border, #525e68);
    border-bottom: 2px dashed var(--worlds-accent, #d8a657);
    border-radius: var(--worlds-radius-sm, 5px);
    cursor: help;
  }
  .crossroads-controls__chip:hover,
  .crossroads-controls__chip:focus {
    background: var(--worlds-bg-elevated, #2f3b47);
    border-color: var(--worlds-accent, #d8a657);
    outline: none;
  }
  .crossroads-controls .worlds-tooltip {
    position: fixed;
    z-index: var(--worlds-z-tooltip, 100);
    max-width: 24em;
    padding: 6px 10px;
    box-sizing: border-box;
    background: var(--worlds-bg-recessed, #0d1218);
    color: var(--worlds-ink, #f6efe0);
    border: var(--worlds-border-width, 1px) solid var(--worlds-accent, #d8a657);
    border-radius: var(--worlds-radius-sm, 5px);
    box-shadow: var(--worlds-shadow-md, 0 8px 22px rgb(0 0 0 / .72));
    font: var(--worlds-font-size-sm, max(13px, 1.25vh))/1.35 var(--worlds-font-body, system-ui, sans-serif);
    pointer-events: none;
  }

  .crossroads-controls__foot {
    padding-top: 6px;
    border-top: 1px solid var(--worlds-border-subtle, #333e47);
    font-size: var(--worlds-font-size-xs, .82em);
    color: var(--worlds-ink-muted, #a9a69d);
  }
`;

const SCROLL_ENTRIES: readonly (readonly [string, string])[] = [
  ['01 · Room', 'Lamp lit beside the eastern doorway'],
  ['02 · Street', 'Watchman pacing by the bakery shutters'],
  ['03 · Yard', 'Cart shafts stacked against the shed'],
  ['04 · Market', 'Three stalls open before the noon bell'],
  ['05 · Parish', 'Bell-rope coiled behind the vestry door'],
  ['06 · Village', 'Well-chain oiled; smithy hearth banked'],
  ['07 · Causeway', 'Rain squall gathering past the culvert'],
  ['08 · Island', 'Ferry skiff moored above the tideline'],
  ['09 · Harbour', 'Lantern hoisted on the outer stone pier'],
  ['10 · Gate', 'Timber bar checked across the archway'],
  ['11 · Barrels', 'Dry powder casks counted in the store'],
  ['12 · Breach', 'Sandbags stacked along the north wall'],
  ['13 · Field', 'Survey stakes set across the upper ridge'],
  ['14 · Ring', 'Practice weapons racked on the east rail'],
];

export function mountControls(root: HTMLElement, options: ControlsShowcaseOptions): ControlsShowcase {
  const doc = root.ownerDocument;
  const view = doc.defaultView;

  const overlay = doc.createElement('div');
  overlay.className = 'crossroads-controls';
  overlay.hidden = true;
  overlay.setAttribute('role', 'dialog');
  overlay.setAttribute('aria-label', 'Shared Page Controls Showcase');
  overlay.setAttribute('data-rusty-ui-interactive', '');

  const style = doc.createElement('style');
  style.textContent = STYLE;
  overlay.append(style);

  const panel = doc.createElement('div');
  panel.className = 'crossroads-controls__panel';
  overlay.append(panel);

  // Header
  const head = doc.createElement('div');
  head.className = 'crossroads-controls__head';
  const heading = doc.createElement('div');
  heading.className = 'crossroads-controls__heading';
  const title = doc.createElement('h2');
  title.className = 'crossroads-controls__title';
  title.textContent = 'Shared Page Controls';
  const subtitle = doc.createElement('p');
  subtitle.className = 'crossroads-controls__subtitle';
  subtitle.textContent = 'RustyWorlds · range, cycler, stepper, select-list, scrollbar, and tooltip on one page';
  heading.append(title, subtitle);

  const closeButton = doc.createElement('button');
  closeButton.type = 'button';
  closeButton.className = 'crossroads-controls__close';
  closeButton.textContent = 'Close';
  closeButton.setAttribute('data-tooltip', 'Close the controls showcase (Escape)');
  head.append(heading, closeButton);
  panel.append(head);

  const grid = doc.createElement('div');
  grid.className = 'crossroads-controls__grid';
  panel.append(grid);

  const makeCard = (cardTitle: string, moduleName: string): { card: HTMLElement; header: HTMLElement } => {
    const card = doc.createElement('section');
    card.className = 'crossroads-controls__card';
    const cardHead = doc.createElement('div');
    cardHead.className = 'crossroads-controls__card-head';
    const h = doc.createElement('h3');
    h.className = 'crossroads-controls__card-title';
    h.textContent = cardTitle;
    const tag = doc.createElement('span');
    tag.className = 'crossroads-controls__tag';
    tag.textContent = moduleName;
    cardHead.append(h, tag);
    card.append(cardHead);
    grid.append(card);
    return { card, header: cardHead };
  };

  // 1. Range (mountRangeInput)
  const rangeCard = makeCard('1. Range', 'worlds/range.ts').card;
  const rangeRow = doc.createElement('div');
  rangeRow.className = 'crossroads-controls__row';
  const rangeLabel = doc.createElement('label');
  rangeLabel.className = 'crossroads-controls__label';
  rangeLabel.textContent = 'Lantern brightness';
  const rangeInput = doc.createElement('input');
  rangeInput.type = 'range';
  rangeInput.className = 'crossroads-controls__range';
  rangeInput.min = '0';
  rangeInput.max = '100';
  rangeInput.step = '5';
  rangeInput.value = '65';
  rangeInput.setAttribute('aria-label', 'Lantern brightness');
  rangeInput.setAttribute('data-tooltip', 'Drag along the track or press Left / Right / Home / End while focused.');
  const rangeBadge = doc.createElement('span');
  rangeBadge.className = 'crossroads-controls__badge';
  rangeBadge.textContent = '65%';
  rangeRow.append(rangeLabel, rangeInput, rangeBadge);
  const rangeReadout = doc.createElement('p');
  rangeReadout.className = 'crossroads-controls__readout';
  let rangeCommitted = '65';
  const syncRange = (): void => {
    rangeBadge.textContent = `${rangeInput.value}%`;
    rangeReadout.textContent = `Live: ${rangeInput.value}% · Committed: ${rangeCommitted}% (min 0, max 100, step 5)`;
  };
  const onRangeInput = (): void => syncRange();
  const onRangeChange = (): void => {
    rangeCommitted = rangeInput.value;
    syncRange();
  };
  rangeInput.addEventListener('input', onRangeInput);
  rangeInput.addEventListener('change', onRangeChange);
  syncRange();
  rangeCard.append(rangeRow, rangeReadout);

  // 2. Cycler (createCycler)
  const cyclerCard = makeCard('2. Cycler', 'worlds/cycler.ts').card;
  const cyclerRow = doc.createElement('div');
  cyclerRow.className = 'crossroads-controls__row';
  const cyclerLabel = doc.createElement('span');
  cyclerLabel.className = 'crossroads-controls__label';
  cyclerLabel.textContent = 'Travel pace';
  const cyclerReadout = doc.createElement('p');
  cyclerReadout.className = 'crossroads-controls__readout';
  const cyclerOptions: readonly CyclerOption[] = [
    {
      id: 'steady',
      label: 'Steady',
      available: true,
      restriction: 'Default travel pace. Unavailable "Forced march" is skipped automatically.',
    },
    {
      id: 'brisk',
      label: 'Brisk',
      available: true,
      restriction: 'Faster stride; tires sooner on steep or flooded ground.',
    },
    {
      id: 'forced',
      label: 'Forced march',
      available: false,
      restriction: 'Unavailable in camp — skipped by createCycler.',
    },
    {
      id: 'cautious',
      label: 'Cautious',
      available: true,
    },
  ];
  const updateCyclerReadout = (id: string): void => {
    const picked = cyclerOptions.find((item) => item.id === id);
    const note = picked?.restriction ? 'Hover/focus value for restriction tooltip.' : 'No restriction note on this option.';
    cyclerReadout.textContent = `Selected: ${picked?.label ?? id} (${id}) · 1 unavailable skipped · ${note}`;
  };
  const cycler = createCycler('Travel pace', cyclerOptions, 'steady', updateCyclerReadout, { document: doc });
  cycler.output.tabIndex = 0;
  cyclerRow.append(cyclerLabel, cycler.element);
  updateCyclerReadout(cycler.value());
  cyclerCard.append(cyclerRow, cyclerReadout);

  // 3. Stepper (createStepper)
  const stepperCard = makeCard('3. Stepper', 'worlds/stepper.ts').card;
  const stepperRow = doc.createElement('div');
  stepperRow.className = 'crossroads-controls__row';
  const stepperLabel = doc.createElement('span');
  stepperLabel.className = 'crossroads-controls__label';
  stepperLabel.textContent = 'Rations to pack';
  const stepper = createStepper('Rations to pack', { document: doc });
  stepper.limit(1, 24, 6);
  stepper.element.setAttribute('data-tooltip', 'Bounded stepper (1–24): click − / + or press Left / Right arrows.');
  const stepperBadge = doc.createElement('span');
  stepperBadge.className = 'crossroads-controls__badge';
  const stepperReadout = doc.createElement('p');
  stepperReadout.className = 'crossroads-controls__readout';
  const syncStepper = (): void => {
    const count = stepper.value();
    stepperBadge.textContent = `${count} / 24`;
    stepperReadout.textContent = `Amount: ${count} · Clamped to [1, 24], step 1`;
  };
  stepper.input.addEventListener('input', syncStepper);
  syncStepper();
  stepperRow.append(stepperLabel, stepper.element, stepperBadge);
  stepperCard.append(stepperRow, stepperReadout);

  // 4. Select-list (mountSelectList)
  const selectCard = makeCard('4. Select-list', 'worlds/select-list.ts').card;

  const destinationRow = doc.createElement('div');
  destinationRow.className = 'crossroads-controls__row';
  const destinationLabel = doc.createElement('label');
  destinationLabel.className = 'crossroads-controls__label';
  destinationLabel.textContent = 'Destination';
  const destinationSelect = doc.createElement('select');
  destinationSelect.className = 'crossroads-controls__select';
  destinationSelect.setAttribute('aria-label', 'Destination');
  destinationSelect.setAttribute('data-tooltip', 'Normal skinned select list with option groups and a disabled choice.');

  const settlements = doc.createElement('optgroup');
  settlements.label = 'Settlements';
  for (const [value, text, disabled] of [
    ['inn', 'Crossroads Inn', false],
    ['old-village', 'Old Village', false],
    ['walled-town', 'Walled Town (gates shut)', true],
  ] as const) {
    const opt = doc.createElement('option');
    opt.value = value;
    opt.textContent = text;
    opt.disabled = disabled;
    settlements.append(opt);
  }
  const landmarks = doc.createElement('optgroup');
  landmarks.label = 'Landmarks';
  for (const [value, text] of [
    ['causeway', 'Stone Causeway'],
    ['harbour', 'Harbour Pier'],
  ] as const) {
    const opt = doc.createElement('option');
    opt.value = value;
    opt.textContent = text;
    landmarks.append(opt);
  }
  destinationSelect.append(settlements, landmarks);
  destinationRow.append(destinationLabel, destinationSelect);

  const bindingRow = doc.createElement('div');
  bindingRow.className = 'crossroads-controls__row';
  const bindingLabel = doc.createElement('label');
  bindingLabel.className = 'crossroads-controls__label';
  bindingLabel.textContent = 'Action picker';
  const bindingSelect = doc.createElement('select');
  bindingSelect.className = 'crossroads-controls__select';
  bindingSelect.setAttribute('aria-label', 'Action picker');
  bindingSelect.setAttribute('data-no-step', '');
  bindingSelect.setAttribute('data-tooltip', 'Closed action picker (data-no-step): typing keys while closed never alters the binding.');
  for (const [value, text] of [
    ['lantern', 'Slot 1 · Lantern'],
    ['compass', 'Slot 2 · Compass'],
    ['rope', 'Slot 3 · Rope'],
    ['rations', 'Slot 4 · Rations'],
  ] as const) {
    const opt = doc.createElement('option');
    opt.value = value;
    opt.textContent = text;
    bindingSelect.append(opt);
  }
  bindingRow.append(bindingLabel, bindingSelect);

  const selectReadout = doc.createElement('p');
  selectReadout.className = 'crossroads-controls__readout';
  let blockedKeyNote = '';
  const syncSelectReadout = (): void => {
    const destText = destinationSelect.options[destinationSelect.selectedIndex]?.textContent ?? destinationSelect.value;
    const bindText = bindingSelect.options[bindingSelect.selectedIndex]?.textContent ?? bindingSelect.value;
    const suffix = blockedKeyNote !== '' ? ` · ${blockedKeyNote}` : ' · data-no-step blocks closed typing';
    selectReadout.textContent = `${destText} · Binding: ${bindText}${suffix}`;
  };
  const onDestinationChange = (): void => syncSelectReadout();
  const onBindingChange = (): void => {
    blockedKeyNote = '';
    syncSelectReadout();
  };
  const onBindingKeyDown = (event: KeyboardEvent): void => {
    if (event.defaultPrevented && !selectList.isOpen() && (event.key.length === 1 || event.code === 'Home' || event.code === 'End')) {
      blockedKeyNote = `Closed key "${event.key}" blocked`;
      syncSelectReadout();
    }
  };
  destinationSelect.addEventListener('change', onDestinationChange);
  bindingSelect.addEventListener('change', onBindingChange);
  bindingSelect.addEventListener('keydown', onBindingKeyDown);
  selectCard.append(destinationRow, bindingRow, selectReadout);

  // 5. Scrollbar (mountScrollbar)
  const scrollCard = makeCard('5. Scrollbar', 'worlds/scrollbar.ts').card;
  const scrollBox = doc.createElement('div');
  scrollBox.className = 'crossroads-controls__scrollbox';
  scrollBox.tabIndex = 0;
  scrollBox.setAttribute('aria-label', 'Field ledger scroll region');
  scrollBox.setAttribute('data-tooltip', 'Custom drawn scrollbar: drag the thumb, click the track, or scroll the list.');
  for (const [place, note] of SCROLL_ENTRIES) {
    const item = doc.createElement('div');
    item.className = 'crossroads-controls__log-item';
    const left = doc.createElement('span');
    left.textContent = place;
    const right = doc.createElement('span');
    right.className = 'crossroads-controls__log-note';
    right.textContent = note;
    item.append(left, right);
    scrollBox.append(item);
  }
  const scrollReadout = doc.createElement('p');
  scrollReadout.className = 'crossroads-controls__readout';
  const syncScrollReadout = (): void => {
    const travel = Math.max(0, scrollBox.scrollHeight - scrollBox.clientHeight);
    const pct = travel > 0 ? Math.round((scrollBox.scrollTop / travel) * 100) : 0;
    scrollReadout.textContent = `Scroll position: ${pct}% · ${SCROLL_ENTRIES.length} entries (custom thumb & track on right)`;
  };
  scrollBox.addEventListener('scroll', syncScrollReadout, { passive: true });
  scrollCard.append(scrollBox, scrollReadout);

  // 6. Tooltip (mountTooltips)
  const tooltipCard = makeCard('6. Tooltip', 'worlds/tooltip.ts').card;
  const tooltipChips = doc.createElement('div');
  tooltipChips.className = 'crossroads-controls__chips';
  const tooltipReadout = doc.createElement('p');
  tooltipReadout.className = 'crossroads-controls__readout';
  tooltipReadout.textContent = 'Hover or focus any control with a dashed gold underline or data-tooltip.';
  for (const [label, tip] of [
    ['Hover or focus me', 'Drawn by mountTooltips(overlay) — works on both mouse hover and keyboard focus in Servo.'],
    ['Restriction hint', 'Cycler restriction notes set data-tooltip automatically instead of native title.'],
    ['Top-layer safe', 'Appends inside open <dialog> elements so tooltips never fall behind modals.'],
  ] as const) {
    const chip = doc.createElement('button');
    chip.type = 'button';
    chip.className = 'crossroads-controls__chip';
    chip.textContent = label;
    chip.setAttribute('data-tooltip', tip);
    tooltipChips.append(chip);
  }
  tooltipCard.append(tooltipChips, tooltipReadout);

  // Footer
  const foot = doc.createElement('div');
  foot.className = 'crossroads-controls__foot';
  foot.textContent = 'Tab between controls · Left/Right on range & stepper · Enter/Space opens select lists · Escape or Close exits';
  panel.append(foot);

  root.append(overlay);

  // Mount shared RustyWorlds behaviours on this showcase.
  const rangeController = mountRangeInput(overlay, { input: options.input });
  const selectList = mountSelectList(overlay, () => {}, { scope: panel, input: options.input });
  const scrollbar = mountScrollbar(scrollBox);
  const tooltips = mountTooltips(overlay);

  syncSelectReadout();
  syncScrollReadout();

  const onTooltipFocusOrOver = (event: Event): void => {
    const target = (event.target as HTMLElement | null)?.closest?.('[data-tooltip]');
    const text = target?.getAttribute('data-tooltip');
    if (text) tooltipReadout.textContent = `Active tooltip: "${text}"`;
  };
  overlay.addEventListener('pointerover', onTooltipFocusOrOver);
  overlay.addEventListener('focusin', onTooltipFocusOrOver);

  let isOpen = false;
  let lastPublished = false;
  let rafId: number | null = null;

  const setOpen = (open: boolean): void => {
    if (isOpen === open) return;
    isOpen = open;
    overlay.hidden = !open;
    if (!open) {
      if (rafId !== null) {
        view?.cancelAnimationFrame?.(rafId);
        rafId = null;
      }
      selectList.close();
      tooltips.hide();
    } else {
      scrollbar.update();
      syncScrollReadout();
      if (view?.requestAnimationFrame) {
        rafId = view.requestAnimationFrame(() => {
          rafId = null;
          scrollbar.update();
          syncScrollReadout();
        });
      }
    }
    options.opened(open);
  };

  const requestClose = (): void => {
    if (!isOpen) return;
    setOpen(false);
    options.close();
  };

  closeButton.addEventListener('click', requestClose);

  return {
    show(open) {
      if (open === lastPublished) return;
      lastPublished = open;
      setOpen(open);
    },
    reset() {
      lastPublished = false;
      setOpen(false);
    },
    back() {
      if (!isOpen) return false;
      if (selectList.isOpen()) {
        selectList.close();
        return true;
      }
      requestClose();
      return true;
    },
    dispose() {
      if (rafId !== null) view?.cancelAnimationFrame?.(rafId);
      closeButton.removeEventListener('click', requestClose);
      overlay.removeEventListener('pointerover', onTooltipFocusOrOver);
      overlay.removeEventListener('focusin', onTooltipFocusOrOver);
      rangeInput.removeEventListener('input', onRangeInput);
      rangeInput.removeEventListener('change', onRangeChange);
      stepper.input.removeEventListener('input', syncStepper);
      destinationSelect.removeEventListener('change', onDestinationChange);
      bindingSelect.removeEventListener('change', onBindingChange);
      bindingSelect.removeEventListener('keydown', onBindingKeyDown);
      scrollBox.removeEventListener('scroll', syncScrollReadout);
      rangeController.dispose();
      cycler.dispose();
      stepper.dispose();
      selectList.dispose();
      scrollbar.dispose();
      tooltips.dispose();
      overlay.remove();
    },
  };
}
