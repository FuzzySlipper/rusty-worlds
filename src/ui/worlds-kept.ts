/** What a page says of a part that is sent only until it has it: that it has it, or that it lacks it. */
export interface KeptRequest {
  readonly act: 'have' | 'want';
  readonly revision?: number;
}

export interface KeptPart<T> {
  /** The part that belongs to this revision, whether it has just come or was here before, or null when this page lacks it. It asks for it then. */
  take(revision: number, part: T | null): T | null;
  forget(): void;
}

/** The page's side of `RustyWorlds.Presentation.KeptPart`. */
export function keepPart<T>(ask: (request: KeptRequest) => void): KeptPart<T> {
  let has: { readonly revision: number; readonly part: T } | null = null;
  return {
    take(revision, part) {
      if (part !== null) {
        has = { revision, part };
        ask({ act: 'have', revision });
      } else if (has?.revision !== revision) {
        // It was told to another page, or to this one before it was loaded again.
        ask({ act: 'want' });
        return null;
      }
      return has!.part;
    },
    forget() {
      has = null;
    },
  };
}
