/**
 * Escape and a controller's Back close whatever is on top, one step at a time, and let the Engine's options menu open only
 * when nothing is open.
 *
 * Mount this before `addOptionsMenu`. In a browser an Escape that leaves pointer lock fires `pointerlockchange` instead of
 * `keydown`, so hearing that first lets an open overlay (such as the developer menu left open beside the game) close without
 * also opening the options menu. Holding Escape closes only the first thing and never falls through on repeat.
 */

export interface EscapeLayer {
  /** Takes one step back on this layer, or closes it. True when this layer was open and handled the press. */
  back(): boolean;
}

export interface EscapeUiPort {
  active(): boolean;
  interactionMode(): string;
  cursorMode(): string;
}

export interface EscapeInputObservation {
  readonly fact: {
    readonly kind: string;
    readonly button?: string;
    readonly edge?: string;
  };
}

export interface EscapeInputPort {
  subscribe(observer: (input: EscapeInputObservation) => void): () => void;
}

export interface EscapeOptions {
  /** Ordered topmost to bottommost. The first layer whose `back()` returns true wins. */
  readonly layers: readonly EscapeLayer[];
  /** True while a higher modal (such as the Engine's options menu) is open, so nothing beneath it hears Escape. */
  readonly paused?: () => boolean;
  /** The Engine's `context.ui`, for pointer-lock Escape when an overlay stays open beside the game. */
  readonly ui?: EscapeUiPort;
  /** The Engine's `context.input`, for controller Back (`button-1`) while in interface mode. */
  readonly input?: EscapeInputPort;
}

export interface MountedEscape {
  /** Steps back on the topmost open layer, returning true when one handled it. */
  back(): boolean;
  dispose(): void;
}

/** The controller button for Back on a standard gamepad (B / Circle). */
const BACK_BUTTON = 'button-1';

export function mountEscape(root: HTMLElement, options: EscapeOptions): MountedEscape {
  const document = root.ownerDocument;
  const view = document.defaultView;
  // Once Escape has closed one layer, repeats of the same held press do nothing until it comes up.
  let handledHeld = false;
  // Closing the last screen via Escape re-requests pointer lock; Chromium can immediately drop that
  // freshly acquired lock while the same Escape press is still settling. Swallow that one bounce so
  // the options menu never pops up on the Escape that just closed a game screen.
  let suppressLockUntil = 0;
  const now = (): number => view?.performance?.now?.() ?? Date.now();

  const stepBack = (): boolean => {
    for (const layer of options.layers) if (layer.back()) return true;
    return false;
  };

  const onKeyDown = (event: KeyboardEvent): void => {
    if (event.key !== 'Escape' || event.defaultPrevented || event.isComposing || options.paused?.() === true) return;
    if (event.repeat) {
      if (handledHeld) {
        event.preventDefault();
        event.stopImmediatePropagation();
      }
      return;
    }
    handledHeld = stepBack();
    if (!handledHeld) {
      suppressLockUntil = 0;
      return;
    }
    suppressLockUntil = now() + 400;
    event.preventDefault();
    event.stopImmediatePropagation();
  };

  const onKeyUp = (event: KeyboardEvent): void => {
    if (event.key === 'Escape') handledHeld = false;
  };

  const onBlur = (): void => {
    handledHeld = false;
    suppressLockUntil = 0;
  };

  // In a browser, pressing Escape while pointer-locked exits pointer lock without firing keydown.
  // Registered before `addOptionsMenu`, this catches that loss and closes the topmost open overlay first.
  const onPointerLockChange = (event: Event): void => {
    if (document.pointerLockElement != null || options.paused?.() === true) return;
    const ui = options.ui;
    if (ui === undefined || !ui.active() || ui.interactionMode() !== 'gameplay' || ui.cursorMode() !== 'pointer-lock') return;
    if (stepBack()) {
      event.stopImmediatePropagation();
      return;
    }
    if (handledHeld || now() < suppressLockUntil) {
      suppressLockUntil = 0;
      event.stopImmediatePropagation();
    }
  };

  document.addEventListener('keydown', onKeyDown, true);
  document.addEventListener('keyup', onKeyUp, true);
  document.addEventListener('pointerlockchange', onPointerLockChange);
  view?.addEventListener('blur', onBlur);

  const unsubscribe = options.input?.subscribe(({ fact }) => {
    if (options.paused?.() === true) return;
    if (fact.kind === 'controller-button' && fact.button === BACK_BUTTON && fact.edge === 'pressed') stepBack();
  });

  return {
    back: stepBack,
    dispose() {
      document.removeEventListener('keydown', onKeyDown, true);
      document.removeEventListener('keyup', onKeyUp, true);
      document.removeEventListener('pointerlockchange', onPointerLockChange);
      view?.removeEventListener('blur', onBlur);
      unsubscribe?.();
    },
  };
}
