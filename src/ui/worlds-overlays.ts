/** What this needs of the Engine's live debug link. */
export interface OverlayLink {
  execute(command: string): Promise<{ readonly succeeded: boolean; readonly message: string }>;
}

/**
 * Has the Engine show the overlays that a developer has switched on in the game (`Overlays.On`), and hide them again. The game works out
 * what is in them, but only the Engine's inspection can have them drawn. Tell it what is on with every projection.
 *
 * A game whose host takes no developer commands never has one on, and nothing is asked of it.
 */
export function followOverlays(link: OverlayLink, warn: (message: string) => void = console.warn): (on: readonly string[]) => void {
  const shown = new Set<string>();
  let turn: Promise<unknown> = Promise.resolve();
  const tell = (mode: 'show' | 'hide', name: string): void => {
    turn = turn
      .then(() => link.execute(`engine.inspect.overlay ${mode} set ${name}`))
      .then((answer) => {
        if (!answer.succeeded) warn(`The overlay '${name}' can't be shown: ${answer.message}`);
      })
      .catch((wrong: unknown) => warn(`The overlay '${name}' can't be shown: ${String(wrong)}`));
  };
  return (on) => {
    for (const name of [...shown]) {
      if (on.includes(name)) continue;
      shown.delete(name);
      tell('hide', name);
    }
    for (const name of on) {
      if (shown.has(name)) continue;
      shown.add(name);
      tell('show', name);
    }
  };
}
