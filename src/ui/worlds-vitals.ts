/**
 * Allocation-light, 100% skinnable gameplay Vitals HUD (`mountVitals`).
 *
 * Designed for 60 FPS live gameplay updates:
 * - Reuses DOM nodes per gauge ID and effect ID (zero DOM thrash when updating values/states).
 * - Fixed non-blocking overlay (`pointer-events: none` on the outer container).
 * - Driven purely by `--worlds-*` tokens in `worlds-theme.ts` so games can reskin without forks.
 */

export type VitalGaugeTone = 'health' | 'stamina' | 'sustenance' | 'warmth' | 'air' | 'mana' | 'default';

export interface VitalGaugeFacts {
  readonly id: string;
  readonly label: string;
  readonly value: number;
  readonly max: number;
  readonly text?: string;
  readonly tone?: VitalGaugeTone;
  readonly low?: boolean;
  readonly exhausted?: boolean;
  readonly draining?: boolean;
  readonly hidden?: boolean;
  readonly tooltip?: string;
}

export interface VitalEffectFacts {
  readonly id: string;
  readonly label: string;
  readonly kind: 'buff' | 'ailment' | 'need';
  readonly badge?: string;
  readonly tooltip?: string;
}

export interface VitalsFacts {
  readonly gauges: readonly VitalGaugeFacts[];
  readonly effects?: readonly VitalEffectFacts[];
  readonly portrait?: string;
  readonly caption?: string;
}

export interface VitalsOptions {
  readonly position?: 'bottom-left' | 'top-left' | 'bottom-center';
  readonly compact?: boolean;
}

export interface MountedVitals {
  readonly element: HTMLElement;
  show(facts: VitalsFacts | null): void;
  dispose(): void;
}

interface GaugeRecord {
  readonly root: HTMLElement;
  readonly labelEl: HTMLElement;
  readonly valueEl: HTMLElement;
  readonly trackEl: HTMLElement;
  readonly fillEl: HTMLElement;
  label: string;
  text: string;
  width: string;
  maxText: string;
  valText: string;
  tone: string;
  low: boolean;
  exhausted: boolean;
  draining: boolean;
  hidden: boolean;
  tooltip: string | undefined;
}

interface EffectRecord {
  readonly root: HTMLElement;
  readonly glyphEl: HTMLElement;
  readonly labelEl: HTMLElement;
  readonly badgeEl: HTMLElement;
  label: string;
  kind: VitalEffectFacts['kind'];
  badge: string;
  tooltip: string | undefined;
}

function effectGlyph(kind: VitalEffectFacts['kind']): string {
  if (kind === 'buff') return '▲';
  if (kind === 'ailment') return '▼';
  return '◆';
}

function syncOrder(container: HTMLElement, ordered: readonly HTMLElement[]): void {
  const kids = container.children;
  let same = kids.length === ordered.length;
  if (same) {
    for (let i = 0; i < ordered.length; i++) {
      if (kids[i] !== ordered[i]) {
        same = false;
        break;
      }
    }
  }
  if (same) return;
  if (typeof container.insertBefore === 'function') {
    for (let i = 0; i < ordered.length; i++) {
      const node = ordered[i]!;
      if (container.children[i] !== node) {
        container.insertBefore(node, container.children[i] ?? null);
      }
    }
  } else {
    container.replaceChildren(...ordered);
  }
}

export function mountVitals(root: HTMLElement, options: VitalsOptions = {}): MountedVitals {
  const doc = root.ownerDocument;
  const el = <K extends keyof HTMLElementTagNameMap>(
    tag: K,
    className: string,
    parent?: HTMLElement,
  ): HTMLElementTagNameMap[K] => {
    const node = doc.createElement(tag);
    node.className = className;
    parent?.append(node);
    return node;
  };

  const pos = options.position ?? 'bottom-left';
  const positionClass = pos === 'top-left'
    ? 'is-top-left'
    : pos === 'bottom-center'
      ? 'is-bottom-center'
      : 'is-bottom-left';

  const container = el(
    'section',
    options.compact ? `worlds-vitals ${positionClass} is-compact` : `worlds-vitals ${positionClass}`,
  );
  container.hidden = true;
  container.style.pointerEvents = 'none';
  container.setAttribute('aria-label', 'Vitals');

  const frame = el('div', 'worlds-vitals__frame', container);

  const portraitWrap = el('div', 'worlds-vitals__portrait', frame);
  portraitWrap.hidden = true;
  const portraitImg = el('img', 'worlds-vitals__portrait-img', portraitWrap);
  portraitImg.setAttribute('alt', '');
  portraitImg.setAttribute('draggable', 'false');
  portraitImg.hidden = true;
  const captionEl = el('span', 'worlds-vitals__caption', portraitWrap);
  captionEl.hidden = true;

  const content = el('div', 'worlds-vitals__content', frame);
  const gaugesWrap = el('div', 'worlds-vitals__gauges', content);
  const effectsWrap = el('div', 'worlds-vitals__effects', content);
  effectsWrap.hidden = true;

  root.append(container);

  const gaugeMap = new Map<string, GaugeRecord>();
  const effectMap = new Map<string, EffectRecord>();
  const gaugeIds = new Set<string>();
  const effectIds = new Set<string>();
  const orderedGauges: HTMLElement[] = [];
  const orderedEffects: HTMLElement[] = [];

  let lastPortrait: string | undefined;
  let lastCaption: string | undefined;

  const ensureGauge = (id: string): GaugeRecord => {
    let rec = gaugeMap.get(id);
    if (rec) return rec;
    const row = el('div', 'worlds-vitals__gauge', gaugesWrap);
    row.setAttribute('data-gauge-id', id);
    row.setAttribute('data-tone', 'default');

    const head = el('div', 'worlds-vitals__gauge-head', row);
    const labelEl = el('span', 'worlds-vitals__label', head);
    const valueEl = el('span', 'worlds-vitals__value', head);

    const trackEl = el('div', 'worlds-vitals__track', row);
    trackEl.setAttribute('role', 'progressbar');
    trackEl.setAttribute('aria-valuemin', '0');
    const fillEl = el('div', 'worlds-vitals__fill', trackEl);
    fillEl.style.width = '0.00%';

    rec = {
      root: row,
      labelEl,
      valueEl,
      trackEl,
      fillEl,
      label: '',
      text: '',
      width: '0.00%',
      maxText: '',
      valText: '',
      tone: 'default',
      low: false,
      exhausted: false,
      draining: false,
      hidden: false,
      tooltip: undefined,
    };
    gaugeMap.set(id, rec);
    return rec;
  };

  const ensureEffect = (id: string, kind: VitalEffectFacts['kind']): EffectRecord => {
    let rec = effectMap.get(id);
    if (rec) return rec;
    const chip = el('span', `worlds-vitals__effect is-${kind}`, effectsWrap);
    chip.setAttribute('data-effect-id', id);
    const glyphEl = el('span', 'worlds-vitals__effect-glyph', chip);
    glyphEl.setAttribute('aria-hidden', 'true');
    glyphEl.textContent = effectGlyph(kind);
    const labelEl = el('span', 'worlds-vitals__effect-label', chip);
    const badgeEl = el('span', 'worlds-vitals__effect-badge', chip);
    badgeEl.hidden = true;

    rec = {
      root: chip,
      glyphEl,
      labelEl,
      badgeEl,
      label: '',
      kind,
      badge: '',
      tooltip: undefined,
    };
    effectMap.set(id, rec);
    return rec;
  };

  return {
    element: container,
    show(facts) {
      if (facts === null) {
        if (!container.hidden) container.hidden = true;
        return;
      }
      if (container.hidden) container.hidden = false;

      // Portrait & caption
      const nextPortrait = facts.portrait || undefined;
      const nextCaption = facts.caption || undefined;
      if (nextPortrait !== lastPortrait) {
        lastPortrait = nextPortrait;
        if (nextPortrait) {
          portraitImg.setAttribute('src', nextPortrait);
          portraitImg.hidden = false;
        } else {
          portraitImg.removeAttribute('src');
          portraitImg.hidden = true;
        }
      }
      if (nextCaption !== lastCaption) {
        lastCaption = nextCaption;
        captionEl.textContent = nextCaption ?? '';
        captionEl.hidden = !nextCaption;
      }
      const hidePortrait = !nextPortrait && !nextCaption;
      if (portraitWrap.hidden !== hidePortrait) portraitWrap.hidden = hidePortrait;

      // Gauges (reusing DOM nodes per gauge ID)
      gaugeIds.clear();
      orderedGauges.length = 0;
      for (let i = 0; i < facts.gauges.length; i++) {
        const g = facts.gauges[i]!;
        gaugeIds.add(g.id);
        const rec = ensureGauge(g.id);
        orderedGauges.push(rec.root);

        const safeMax = Number.isFinite(g.max) && g.max > 0 ? g.max : 0;
        const safeVal = Number.isFinite(g.value) ? Math.max(0, Math.min(safeMax > 0 ? safeMax : g.value, g.value)) : 0;
        const pct = safeMax > 0 ? Math.min(100, Math.max(0, (safeVal / safeMax) * 100)) : 0;
        const width = `${pct.toFixed(2)}%`;
        const text = g.text ?? `${Math.round(safeVal)} / ${Math.round(safeMax)}`;
        const tone = g.tone ?? 'default';
        const maxText = String(safeMax);
        const valText = String(Number(safeVal.toFixed(2)));
        const low = g.low === true;
        const exhausted = g.exhausted === true;
        const draining = g.draining === true;
        const hidden = g.hidden === true;
        const tooltip = g.tooltip || undefined;

        if (rec.label !== g.label) {
          rec.label = g.label;
          rec.labelEl.textContent = g.label;
          rec.trackEl.setAttribute('aria-label', g.label);
        }
        if (rec.text !== text) {
          rec.text = text;
          rec.valueEl.textContent = text;
          rec.trackEl.setAttribute('aria-valuetext', text);
        }
        if (rec.width !== width) {
          rec.width = width;
          rec.fillEl.style.width = width;
        }
        if (rec.maxText !== maxText) {
          rec.maxText = maxText;
          rec.trackEl.setAttribute('aria-valuemax', maxText);
        }
        if (rec.valText !== valText) {
          rec.valText = valText;
          rec.trackEl.setAttribute('aria-valuenow', valText);
        }
        if (rec.tone !== tone) {
          rec.tone = tone;
          rec.root.setAttribute('data-tone', tone);
        }
        if (rec.low !== low) {
          rec.low = low;
          rec.root.classList.toggle('is-low', low);
        }
        if (rec.exhausted !== exhausted) {
          rec.exhausted = exhausted;
          rec.root.classList.toggle('is-exhausted', exhausted);
        }
        if (rec.draining !== draining) {
          rec.draining = draining;
          rec.root.classList.toggle('is-draining', draining);
        }
        if (rec.hidden !== hidden) {
          rec.hidden = hidden;
          rec.root.hidden = hidden;
        }
        if (rec.tooltip !== tooltip) {
          rec.tooltip = tooltip;
          if (tooltip) rec.root.setAttribute('data-tooltip', tooltip);
          else rec.root.removeAttribute('data-tooltip');
        }
      }
      for (const [id, rec] of gaugeMap) {
        if (!gaugeIds.has(id)) {
          rec.root.remove();
          gaugeMap.delete(id);
        }
      }
      syncOrder(gaugesWrap, orderedGauges);

      // Effects (reusing DOM nodes per effect ID)
      const effects = facts.effects ?? [];
      effectIds.clear();
      orderedEffects.length = 0;
      for (let i = 0; i < effects.length; i++) {
        const ef = effects[i]!;
        effectIds.add(ef.id);
        const rec = ensureEffect(ef.id, ef.kind);
        orderedEffects.push(rec.root);

        if (rec.kind !== ef.kind) {
          rec.root.classList.remove(`is-${rec.kind}`);
          rec.kind = ef.kind;
          rec.root.classList.add(`is-${ef.kind}`);
          rec.glyphEl.textContent = effectGlyph(ef.kind);
        }
        if (rec.label !== ef.label) {
          rec.label = ef.label;
          rec.labelEl.textContent = ef.label;
        }
        const badge = ef.badge ?? '';
        if (rec.badge !== badge) {
          rec.badge = badge;
          rec.badgeEl.textContent = badge;
          rec.badgeEl.hidden = badge === '';
        }
        const tooltip = ef.tooltip || undefined;
        if (rec.tooltip !== tooltip) {
          rec.tooltip = tooltip;
          if (tooltip) rec.root.setAttribute('data-tooltip', tooltip);
          else rec.root.removeAttribute('data-tooltip');
        }
      }
      for (const [id, rec] of effectMap) {
        if (!effectIds.has(id)) {
          rec.root.remove();
          effectMap.delete(id);
        }
      }
      syncOrder(effectsWrap, orderedEffects);
      const hideEffects = effects.length === 0;
      if (effectsWrap.hidden !== hideEffects) effectsWrap.hidden = hideEffects;
    },
    dispose() {
      gaugeMap.clear();
      effectMap.clear();
      container.remove();
    },
  };
}
