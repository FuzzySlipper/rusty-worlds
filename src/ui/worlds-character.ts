/**
 * Skinnable RPG Character Sheet displaying identity, vitals, attributes & derived stats with rich
 * breakdown tooltips, worn equipment slots integrated with inventory, and active ailments / buffs /
 * needs indicators with remaining duration and remedy hints.
 */
import { mountScrollbar } from './scrollbar.js';
import { mountTooltips } from './tooltip.js';

export interface CharacterVitalFacts {
  readonly id: string;
  readonly label: string;
  /** Value between `0` and `max`. */
  readonly value: number;
  readonly max: number;
  readonly text?: string;
  readonly tone?: 'health' | 'stamina' | 'warn' | 'info' | 'default';
  readonly marker?: string;
  readonly tooltip?: string;
}

export interface CharacterStatFacts {
  readonly label: string;
  readonly value: string;
  readonly mod?: string;
  readonly modTone?: 'pos' | 'neg' | 'neutral';
  readonly tooltip?: string;
}

export interface CharacterGearSlotFacts {
  readonly id: string;
  readonly slotLabel: string;
  readonly itemName: string | null;
  readonly summary?: string;
  readonly tooltip?: string;
}

export interface CharacterEffectFacts {
  readonly id: string;
  readonly name: string;
  readonly kind: 'buff' | 'ailment' | 'need';
  readonly badge?: string;
  readonly duration?: string;
  readonly note?: string;
  readonly remedy?: string;
}

export interface CharacterFacts {
  readonly name: string;
  readonly subtitle?: string;
  readonly levelText?: string;
  /** Optional portrait image URL displayed in a framed container beside the identity header. */
  readonly portrait?: string;
  /** Accessible alt text for the portrait image (defaults to `name`). */
  readonly portraitAlt?: string;
  readonly currency?: string;
  readonly weight?: string;
  readonly vitals: readonly CharacterVitalFacts[];
  readonly attributes: readonly CharacterStatFacts[];
  readonly derived: readonly CharacterStatFacts[];
  readonly gear: readonly CharacterGearSlotFacts[];
  readonly effects: readonly CharacterEffectFacts[];
  readonly keyHint?: string;
}

export interface CharacterOptions {
  readonly opened?: (open: boolean) => void;
  readonly onClose?: () => void;
  readonly onSelectGear?: (slotId: string) => void;
  readonly onOpenInventory?: () => void;
}

export interface MountedCharacter {
  readonly element: HTMLElement;
  isOpen(): boolean;
  show(facts: CharacterFacts | null): void;
  back(): boolean;
  dispose(): void;
}

export function mountCharacter(root: HTMLElement, options: CharacterOptions = {}): MountedCharacter {
  const doc = root.ownerDocument;
  const view = doc.defaultView;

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

  const overlay = el('div', 'worlds-character');
  overlay.hidden = true;
  overlay.setAttribute('role', 'dialog');
  overlay.setAttribute('aria-modal', 'true');
  overlay.setAttribute('aria-label', 'Character Sheet');
  overlay.setAttribute('data-rusty-ui-interactive', '');

  const panel = el('div', 'worlds-character__panel', overlay);
  const head = el('header', 'worlds-character__head', panel);
  const portraitWrap = el('div', 'worlds-character__portrait', head);
  portraitWrap.hidden = true;
  const portraitImg = el('img', 'worlds-character__portrait-img', portraitWrap);
  portraitImg.draggable = false;
  portraitImg.setAttribute('draggable', 'false');
  const identity = el('div', 'worlds-character__identity', head);
  const nameEl = el('h2', 'worlds-character__name', identity);
  const metaEl = el('p', 'worlds-character__meta', identity);
  const invBtn = el('button', 'worlds-game-menu__btn worlds-game-menu__btn-small', head);
  invBtn.type = 'button';
  invBtn.textContent = 'Open Pack';
  invBtn.hidden = !options.onOpenInventory;
  invBtn.addEventListener('click', () => options.onOpenInventory?.());
  const closeBtn = el('button', 'worlds-game-menu__btn worlds-game-menu__btn-small', head);
  closeBtn.type = 'button';
  closeBtn.textContent = 'Close';
  closeBtn.addEventListener('click', () => options.onClose?.());

  const divider = el('div', 'worlds-ornament-divider', panel);
  divider.setAttribute('aria-hidden', 'true');

  const body = el('div', 'worlds-character__body', panel);
  const foot = el('footer', 'worlds-character__foot', panel);
  const loadEl = el('span', '', foot);
  const hintEl = el('span', '', foot);

  root.append(overlay);

  const scrollbar = mountScrollbar(body);
  const tooltips = mountTooltips(overlay);

  let open = false;

  const renderCard = (title: string): HTMLElement => {
    const card = el('section', 'worlds-character__card');
    const h = el('h3', 'worlds-character__card-title', card);
    h.textContent = title;
    return card;
  };

  const renderStatsList = (card: HTMLElement, rows: readonly CharacterStatFacts[]): void => {
    for (const row of rows) {
      const line = el('div', 'worlds-character__stat-row', card);
      if (row.tooltip) {
        line.tabIndex = 0;
        line.setAttribute('data-tooltip', row.tooltip);
      }
      const label = el('span', '', line);
      label.textContent = row.label;
      const right = el('span', 'worlds-character__stat-value', line);
      right.textContent = row.value;
      if (row.mod) {
        const mod = el('span', 'worlds-character__stat-mod', right);
        mod.textContent = ` ${row.mod}`;
        if (row.modTone === 'pos') mod.classList.add('is-pos');
        else if (row.modTone === 'neg') mod.classList.add('is-neg');
      }
    }
  };

  const show = (facts: CharacterFacts | null): void => {
    const was = open;
    open = facts !== null;
    overlay.hidden = !open;
    if (!facts) {
      tooltips.hide();
      if (was) options.opened?.(false);
      return;
    }

    nameEl.textContent = facts.name;
    metaEl.textContent = [facts.subtitle, facts.levelText].filter(Boolean).join(' · ');
    if (facts.portrait) {
      portraitImg.src = facts.portrait;
      portraitImg.setAttribute('src', facts.portrait);
      const altText = facts.portraitAlt ?? facts.name;
      portraitImg.alt = altText;
      portraitImg.setAttribute('alt', altText);
      portraitWrap.hidden = false;
    } else {
      portraitImg.removeAttribute('src');
      portraitImg.alt = '';
      portraitImg.setAttribute('alt', '');
      portraitWrap.hidden = true;
    }
    loadEl.textContent = [facts.weight, facts.currency].filter(Boolean).join(' · ');
    hintEl.textContent = facts.keyHint ?? 'Hover or focus any stat for breakdown · Esc: close';

    // Column 1: Vitals + Primary Attributes
    const col1 = el('div', '');
    col1.style.display = 'flex';
    col1.style.flexDirection = 'column';
    col1.style.gap = 'var(--worlds-space-3)';

    const vitalsCard = renderCard('Vitals & Needs');
    for (const v of facts.vitals) {
      const wrap = el('div', 'worlds-character__vital', vitalsCard);
      if (v.tooltip) {
        wrap.tabIndex = 0;
        wrap.setAttribute('data-tooltip', v.tooltip);
      }
      const vHead = el('div', 'worlds-character__vital-head', wrap);
      const vLabel = el('span', '', vHead);
      vLabel.textContent = v.marker ? `${v.label} · ${v.marker}` : v.label;
      const vVal = el('span', '', vHead);
      vVal.textContent = v.text ?? `${Math.round(v.value)} / ${Math.round(v.max)}`;
      const bar = el('div', 'worlds-character__bar', wrap);
      if (v.tone && v.tone !== 'default') bar.classList.add(`is-${v.tone}`);
      bar.setAttribute('role', 'progressbar');
      bar.setAttribute('aria-label', v.label);
      bar.setAttribute('aria-valuemin', '0');
      bar.setAttribute('aria-valuemax', String(v.max));
      bar.setAttribute('aria-valuenow', String(Math.min(v.max, Math.max(0, v.value))));
      const fill = el('div', 'worlds-character__bar-fill', bar);
      const pct = v.max > 0 ? Math.min(100, Math.max(0, (v.value / v.max) * 100)) : 0;
      fill.style.width = `${pct.toFixed(1)}%`;
    }
    col1.append(vitalsCard);

    if (facts.attributes.length > 0) {
      const attrCard = renderCard('Attributes');
      renderStatsList(attrCard, facts.attributes);
      col1.append(attrCard);
    }

    // Column 2: Derived Stats + Active Effects
    const col2 = el('div', '');
    col2.style.display = 'flex';
    col2.style.flexDirection = 'column';
    col2.style.gap = 'var(--worlds-space-3)';

    if (facts.derived.length > 0) {
      const derivedCard = renderCard('Combat & Survival');
      renderStatsList(derivedCard, facts.derived);
      col2.append(derivedCard);
    }

    const effectsCard = renderCard('Conditions & Effects');
    if (facts.effects.length === 0) {
      const none = el('p', 'worlds-character__effect-note', effectsCard);
      none.textContent = 'No active ailments or temporary effects.';
    } else {
      for (const eff of facts.effects) {
        const box = el('div', `worlds-character__effect is-${eff.kind}`, effectsCard);
        if (eff.remedy || eff.note) {
          box.tabIndex = 0;
          box.setAttribute('data-tooltip', [eff.note, eff.remedy ? `Remedy: ${eff.remedy}` : ''].filter(Boolean).join('\n'));
        }
        const eHead = el('div', 'worlds-character__effect-head', box);
        const prefix = eff.kind === 'buff' ? '▲ ' : eff.kind === 'ailment' ? '▼ ' : '◆ ';
        const eName = el('span', '', eHead);
        eName.textContent = `${prefix}${eff.name}`;
        if (eff.duration || eff.badge) {
          const eRight = el('span', 'worlds-character__effect-note', eHead);
          eRight.textContent = eff.duration ?? eff.badge ?? '';
        }
        if (eff.note) {
          const eNote = el('span', 'worlds-character__effect-note', box);
          eNote.textContent = eff.note;
        }
      }
    }
    col2.append(effectsCard);

    // Column 3: Worn Equipment
    const gearCard = renderCard('Worn Equipment');
    if (facts.gear.length === 0) {
      const none = el('p', 'worlds-character__effect-note', gearCard);
      none.textContent = 'No equipment slots in this scene.';
    } else {
      for (const slot of facts.gear) {
        const btn = el('button', slot.itemName ? 'worlds-character__gear-slot' : 'worlds-character__gear-slot is-empty', gearCard);
        btn.type = 'button';
        btn.setAttribute('data-equip-slot', slot.id);
        if (slot.tooltip) btn.setAttribute('data-tooltip', slot.tooltip);
        const textWrap = el('div', '', btn);
        textWrap.style.flex = '1';
        const slotHead = el('div', '', textWrap);
        slotHead.style.fontSize = 'var(--worlds-font-size-xs)';
        slotHead.style.color = 'var(--worlds-accent)';
        slotHead.textContent = slot.slotLabel;
        const itemEl = el('div', '', textWrap);
        itemEl.style.fontWeight = '600';
        itemEl.textContent = slot.itemName ?? 'Empty';
        if (slot.summary) {
          const sum = el('div', 'worlds-character__effect-note', textWrap);
          sum.textContent = slot.summary;
        }
        btn.addEventListener('click', () => options.onSelectGear?.(slot.id));
      }
    }

    body.replaceChildren(col1, col2, gearCard);
    if (scrollbar.track.parentElement !== body) body.append(scrollbar.track);
    scrollbar.update();
    if (!was) {
      closeBtn.focus?.({ preventScroll: true });
      options.opened?.(true);
    }
  };

  const onResize = (): void => {
    if (open) scrollbar.update();
  };
  view?.addEventListener('resize', onResize);

  return {
    element: overlay,
    isOpen: () => open,
    show,
    back() {
      if (!open) return false;
      options.onClose?.();
      return true;
    },
    dispose() {
      view?.removeEventListener('resize', onResize);
      scrollbar.dispose();
      tooltips.dispose();
      overlay.remove();
    },
  };
}
