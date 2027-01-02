/**
 * Drawn tooltips (`data-tooltip`). Servo never displays native HTML `title` tooltips, so elements
 * that explain themselves carry `data-tooltip` and this module renders a tooltip on pointer hover
 * and on keyboard or controller focus alike.
 *
 * The tooltip is appended inside the open `<dialog>` that holds its element (or `root` otherwise),
 * because a modal dialog sits in the top layer and anything outside it would render beneath.
 */
export interface TooltipOptions {
  readonly className?: string;
  /** Attribute holding tooltip text. Defaults to `data-tooltip`. */
  readonly attribute?: string;
}

export interface MountedTooltips {
  readonly element: HTMLElement;
  /** Hides any currently visible tooltip. */
  hide(): void;
  dispose(): void;
}

export function mountTooltips(root: HTMLElement, options: TooltipOptions = {}): MountedTooltips {
  const doc = root.ownerDocument;
  const view = doc.defaultView;
  const attribute = options.attribute ?? 'data-tooltip';
  const selector = `[${attribute}]`;

  const tip = doc.createElement('div');
  tip.className = options.className ?? 'worlds-tooltip';
  tip.setAttribute('role', 'tooltip');
  tip.hidden = true;
  let shownFor: Element | null = null;

  const ObserverCtor = view?.MutationObserver ?? globalThis.MutationObserver;

  const hide = (target: Element | null): void => {
    if (target !== null && target !== shownFor) return;
    shownFor = null;
    watch?.disconnect();
    gone?.disconnect();
    tip.hidden = true;
  };

  // Follow live attribute updates or removals on the active target.
  const watch = ObserverCtor
    ? new ObserverCtor(() => {
        if (shownFor === null) return;
        const text = shownFor.getAttribute(attribute);
        if (!text || shownFor.isConnected === false) hide(null);
        else tip.textContent = text;
      })
    : null;

  // Closing a screen can hide or detach a focused control without firing focusout first.
  const gone = ObserverCtor
    ? new ObserverCtor(() => {
        if (
          shownFor !== null
          && (shownFor.isConnected === false || shownFor.closest?.('[hidden]') !== null || !root.contains(shownFor))
        ) {
          hide(null);
        }
      })
    : null;

  const show = (target: Element): void => {
    const text = target.getAttribute(attribute);
    if (!text) return;
    shownFor = target;
    watch?.disconnect();
    watch?.observe(target, { attributes: true, attributeFilter: [attribute] });
    gone?.disconnect();
    gone?.observe(root, { subtree: true, childList: true, attributes: true, attributeFilter: ['hidden'] });
    tip.textContent = text;
    (target.closest?.('dialog[open]') ?? root).append(tip);
    tip.hidden = false;

    const rect = target.getBoundingClientRect();
    const tipRect = tip.getBoundingClientRect();
    const vw = view && view.innerWidth > 0 ? view.innerWidth : 1920;
    const vh = view && view.innerHeight > 0 ? view.innerHeight : 1080;
    const maxLeft = Math.max(4, vw - tipRect.width - 8);
    const left = Math.min(Math.max(4, rect.left), maxLeft);
    const rectBottom = rect.bottom ?? rect.top + rect.height;
    let top = rectBottom + 6;
    if (tipRect.height > 0 && top + tipRect.height > vh - 8 && rect.top - tipRect.height - 6 >= 4) {
      top = rect.top - tipRect.height - 6;
    }
    tip.style.left = `${left}px`;
    tip.style.top = `${Math.max(4, top)}px`;
  };

  const owner = (event: Event): Element | null => {
    const raw = event.target as (Element & { closest?: (sel: string) => Element | null }) | null;
    const target = raw && typeof raw.closest === 'function' ? raw.closest(selector) : null;
    return target !== null && (typeof root.contains === 'function' ? root.contains(target) : true) ? target : null;
  };

  const onOver = (event: Event): void => {
    const target = owner(event);
    if (target !== null && target !== shownFor) show(target);
  };

  const onOut = (event: Event): void => {
    const target = owner(event);
    const next = (event as PointerEvent | FocusEvent).relatedTarget as Node | null;
    if (target !== null && !(typeof target.contains === 'function' && target.contains(next))) hide(target);
  };

  const onLeave = (): void => hide(null);

  root.addEventListener('pointerover', onOver);
  root.addEventListener('pointerout', onOut);
  root.addEventListener('focusin', onOver);
  root.addEventListener('focusout', onOut);
  view?.addEventListener('blur', onLeave);

  return {
    element: tip,
    hide: () => hide(null),
    dispose() {
      root.removeEventListener?.('pointerover', onOver);
      root.removeEventListener?.('pointerout', onOut);
      root.removeEventListener?.('focusin', onOver);
      root.removeEventListener?.('focusout', onOut);
      view?.removeEventListener?.('blur', onLeave);
      watch?.disconnect();
      gone?.disconnect();
      if (tip.parentElement) tip.remove();
    },
  };
}
