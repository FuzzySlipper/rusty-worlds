import { createLiveDebugHttpTransport, mountDeveloperShell, mountLiveDebugPanel, mountTunablesPanel, type DeveloperShellPanel } from '@rusty-engine/live-debug';
import { addOptionsMenu, readPlayerOptions } from '@rusty-engine/options-menu';
import type { RustyApplicationUiMount } from '@rusty-engine/product-ui';
import { mountControls, CONTROLS_CONTRACT, CONTROLS_INTENT } from './controls.js';
import { buildCrossroadsCursorArt, CROSSROADS_CURSOR_ART } from './cursor-art.js';
import { mountHands } from './hands.js';
import { CROSSROADS_EMBLEM_URL, inferRadialIcon, radialArtUrl, renderCrossroadsIcon } from './icons.js';
import { mountTabbed } from './menu.js';
import { mountNight } from './night.js';
import { mountRing } from './ring.js';
import {
  buildCharacterFacts,
  buildCrossroadsQuests,
  buildSaveSlots,
  buildSettingsTabs,
  CROSSROADS_CONTROLS_GROUPS,
  DEFAULT_CROSSROADS_PREFS,
  type CrossroadsUiPrefs,
} from './showcase-state.js';
import { CROSSROADS_SKIN_CSS } from './theme.js';
import { mountWordsConsole, WORDS_CONTRACT, WORDS_INTENT, type WordsFacts } from './worlds/words-console.js';
import { linkHere } from './worlds/words-line.js';
import { mountCharacter } from './worlds/worlds-character.js';
import { COMMANDS_CONTRACT, COMMANDS_INTENT, mountCommands, type CommandsFacts } from './worlds/worlds-commands.js';
import { type CompassFacts, mountCompass } from './worlds/worlds-compass.js';
import { mountCursor } from './worlds/worlds-cursor.js';
import { mountDeveloperMenu } from './worlds/worlds-developer.js';
import { mountEscape, type EscapeLayer } from './worlds/worlds-escape.js';
import { mountGameMenu } from './worlds/worlds-game-menu.js';
import { HOTBAR_CONTRACT, HOTBAR_INTENT, mountHotbar, type HotbarFacts } from './worlds/worlds-hotbar.js';
import { type JournalFacts, JOURNAL_CONTRACT, JOURNAL_INTENT, mountJournal } from './worlds/worlds-journal.js';
import { keepPart } from './worlds/worlds-kept.js';
import { LOADING_CONTRACT, LOADING_INTENT, mountLoading, type LoadingFacts } from './worlds/worlds-loading.js';
import { MAP_CONTRACT, MAP_INTENT, mountMap, type MapFacts } from './worlds/worlds-map.js';
import { worldsNotice, type WorldsNoticeFacts } from './worlds/worlds-notice.js';
import { mountPack, PACK_CONTRACT, PACK_INTENT, type PackFacts } from './worlds/worlds-pack.js';
import { makePicture } from './worlds/worlds-pictures.js';
import { mountTalk, TALK_CONTRACT, TALK_INTENT, type TalkFacts } from './worlds/worlds-talk.js';
import { installWorldsTheme } from './worlds/worlds-theme.js';
import { mountTravel, TRAVEL_CONTRACT, TRAVEL_INTENT, type TravelFacts } from './worlds/worlds-travel.js';
import { mountVitals, type VitalsFacts } from './worlds/worlds-vitals.js';

/** The key left of the 1. What is printed on it nobody types, so that it opens and closes also from within a line. */
const LEFT_OF_ONE = 'Backquote';

/** What `CrossroadsProduct` publishes. */
interface CrossroadsFacts {
  readonly worlds: WorldsNoticeFacts;
  readonly scene?: string;
  readonly time: string;
  readonly notice: string;
  readonly panel: string;
  readonly saving: string;
  readonly use: string;
  readonly talk: TalkFacts | null;
  readonly pack: PackFacts | null;
  readonly packInMenu: boolean;
  readonly controlsPage: boolean;
  readonly commands: CommandsFacts | null;
  readonly filling: HotbarFacts | null;
  readonly compass: CompassFacts | null;
  readonly map: MapFacts | null;
  readonly travel?: TravelFacts | null;
  readonly journal: JournalFacts | null;
  readonly loading: LoadingFacts | null;
  readonly words: WordsFacts | null;
  readonly vitals?: VitalsFacts | null;
  readonly open: boolean;
  readonly hotbar: {
    readonly revision: number;
    readonly lies: readonly OnHotbar[] | null;
    readonly chosen: number;
    readonly whyNot: readonly string[];
  } | null;
  readonly typingKeys: readonly string[];
  readonly menuKeys: readonly string[];
  readonly typing: boolean;
}

interface OnHotbar {
  readonly text: string;
  readonly empty: boolean;
  readonly picture: string;
}

export const mountProductUi: RustyApplicationUiMount = (root, context) => {
  const document = root.ownerDocument;

  // 1. Skinnable --worlds-* token layer + Crossroads Tavern Brass reference skin
  const theme = installWorldsTheme(root, {
    preset: DEFAULT_CROSSROADS_PREFS.preset,
    extraCss: CROSSROADS_SKIN_CSS,
  });

  // 2. Live HUD preferences & real Rusty Engine options (editable inside Game Menu -> Settings)
  const pageOptions = readPlayerOptions(context);
  let prefs: CrossroadsUiPrefs = { ...DEFAULT_CROSSROADS_PREFS };
  let lastScene = 'street';
  let lastTime = '';
  let lastPack: PackFacts | null = null;
  let lastJournal: JournalFacts | null = null;
  let lastVitals: VitalsFacts | null = null;
  let lastCovered = false;
  let trackedQuestId: string | null = 'q-crossroads-bell';
  let characterOpen = false;
  let questOverlayOpen = false;
  let travelOpen = false;
  let draggingPack = false;
  let draggingHotbar = false;
  const isBusyDrag = (): boolean => draggingPack || draggingHotbar;

  // 3. HUD chrome
  const panel = document.createElement('div');
  panel.className = 'crossroads';
  const notice = worldsNotice(document);
  const aim = document.createElement('div');
  aim.className = 'aim';
  const use = document.createElement('p');
  use.className = 'use';
  const time = document.createElement('p');
  time.className = 'time';
  const saving = document.createElement('p');
  saving.className = 'saving';
  const words = document.createElement('p');
  words.className = 'notice';

  const questTracker = document.createElement('aside');
  questTracker.className = 'quest-tracker';
  const trackerLabel = document.createElement('div');
  trackerLabel.className = 'quest-tracker__label';
  trackerLabel.textContent = '★ Tracked Objective';
  const trackerTitle = document.createElement('p');
  trackerTitle.className = 'quest-tracker__title';
  const trackerObj = document.createElement('p');
  trackerObj.className = 'quest-tracker__obj';
  questTracker.append(trackerLabel, trackerTitle, trackerObj);

  const hotbar = document.createElement('ul');
  hotbar.className = 'hotbar';
  let onHotbar = '';
  const kept = keepPart<readonly OnHotbar[]>((data) => context.intents?.claim('crossroads.hotbar', { kind: 'product-payload', contract: 'crossroads.hotbar.v1', data: { ...data } }));
  const foot = document.createElement('div');
  foot.className = 'foot';
  foot.append(hotbar);
  panel.append(notice.element, words, aim, use, foot, time, saving, questTracker);
  const vitals = mountVitals(panel, { position: 'bottom-left' });
  root.append(panel);

  const syncVitals = (): void => {
    const hide = free || anyUiModal() || lastCovered || typedIn || loads || travelOpen;
    vitals.show(hide ? null : lastVitals);
  };

  const syncQuestTracker = (): void => {
    const quests = buildCrossroadsQuests(lastScene);
    const active = quests.find((q) => q.id === trackedQuestId);
    const hide = !prefs.showQuestTracker || !active || free || travelOpen;
    questTracker.hidden = hide;
    if (!active) return;
    trackerTitle.textContent = active.title;
    const nextObj = active.objectives.find((o) => o.status === 'active') ?? active.objectives[0];
    trackerObj.textContent = nextObj ? `• ${nextObj.text}` : '';
  };

  // Track keyboard/controller vs pointer mode for Servo focus rings
  const onPointerActivity = (): void => theme.setNavigationMode('pointer');
  const onKeyActivity = (event: KeyboardEvent): void => {
    if (event.key === 'Tab' || event.key.startsWith('Arrow')) theme.setNavigationMode('keyboard');
  };
  document.addEventListener('pointermove', onPointerActivity, { capture: true, passive: true });
  document.addEventListener('keydown', onKeyActivity, { capture: true, passive: true });

  const host = createLiveDebugHttpTransport(), link = linkHere(host);
  const runWordsCommand = (line: string): void => {
    context.intents?.claim(WORDS_INTENT, {
      kind: 'product-payload',
      contract: WORDS_CONTRACT,
      data: { act: 'type', line },
    });
  };

  const typing = mountWordsConsole(root, {
    ask: (data) => context.intents?.claim(WORDS_INTENT, { kind: 'product-payload', contract: WORDS_CONTRACT, data: { ...data } }),
    link,
    input: context.input,
    focusGame: (clicked) => {
      if (!context.ui.active() || !clicked && developer.takesBack()) return;
      context.ui.setInteractionMode('gameplay');
      if (!clicked) context.ui.focusGameplay();
    },
    leaveGame: () => context.ui.setInteractionMode('interface'),
    time: {
      runs: 'world runs',
      waits: 'world waits',
      pass: [
        { label: 'One step', line: 'wait step' },
        { label: '½ s', line: 'wait 0.5' },
        { label: 'Until ready', line: 'wait ready' },
        { label: 'Until news', line: 'wait news' },
      ],
    },
  });

  // 4. Custom skinned in-app cursor (OS cursor hidden cleanly when unlocked)
  const cursor = mountCursor(root, {
    art: CROSSROADS_CURSOR_ART,
    active: prefs.customCursor,
    isPointerLocked: () => context.ui.cursorMode() === 'pointer-lock',
  });

  const shown = new Set<string>();
  let free = false;
  let loads = false;
  const cover = (): void => typing.setCovered(loads || [...shown].some((name) => name !== 'talk'));
  const anyUiModal = (): boolean =>
    gameMenu.isOpen() || characterOpen || questOverlayOpen || developer.hasKeys() || typing.hasKeys() || menu.isOpen();
  const follow = (wantFocus = true): void => {
    cover();
    const shouldFree = shown.size > 0;
    if (free === shouldFree) return;
    free = shouldFree;
    typing.setUnlocked(free);
    context.ui.setCursorMode(free ? 'unlocked' : 'pointer-lock');
    if (free) {
      cursor.setActive(prefs.customCursor);
    } else {
      cursor.reset();
      cursor.setActive(false);
    }
    if (!free && wantFocus && context.ui.interactionMode() === 'gameplay' && context.ui.active()) {
      context.ui.focusGameplay();
    }
    syncQuestTracker();
    syncVitals();
  };
  const opened = (name: string) => (open: boolean): void => {
    if (open) shown.add(name);
    else shown.delete(name);
    follow();
  };
  const openedDeferred = (name: string) => (open: boolean): void => {
    if (open) shown.add(name);
    else shown.delete(name);
  };
  const exitInterface = (name: string): void => {
    shown.delete(name);
    const resumeGameplay = shown.size === 0 && !anyUiModal() && context.ui.active();
    if (resumeGameplay) {
      // Switch interaction mode BEFORE clearing free/pointer-lock so follow() calls focusGameplay() ONCE.
      context.ui.setInteractionMode('gameplay');
    }
    follow(resumeGameplay);
  };

  // 5. Hotbar, Pack, Equipment & Transfer (wired to custom cursor, compact 48-slot sockets & uniform hotbar)
  const paintPicture = (picture: string): string => {
    if (!picture) return '';
    const match = /^(?:\/?product-content\/)?pictures\/([a-z0-9-]+)\.svg$/i.exec(picture.trim());
    return match ? `product-content/ui-art/items/${match[1]}.png` : picture;
  };
  const inferHotbarArt = (text: string, picture: string): string => {
    const painted = paintPicture(picture);
    if (painted) return painted;
    return text.trim() ? radialArtUrl(inferRadialIcon(text)) : '';
  };
  const decoratePackSide = <T extends { readonly places: readonly ({ readonly picture: string } | null)[] }>(side: T | null): T | null => (
    side
      ? {
          ...side,
          places: side.places.map((p) => (p ? { ...p, picture: paintPicture(p.picture) } : null)),
        }
      : null
  );
  const decoratePack = (facts: PackFacts | null): PackFacts | null => {
    if (!facts || !facts.sides) return facts;
    return {
      ...facts,
      sides: {
        open: decoratePackSide(facts.sides.open),
        own: decoratePackSide(facts.sides.own)!,
        worn: facts.sides.worn
          ? {
              ...facts.sides.worn,
              places: facts.sides.worn.places.map((slot) => (
                slot.holds
                  ? { ...slot, holds: { ...slot.holds, picture: paintPicture(slot.holds.picture) } }
                  : slot
              )),
            }
          : facts.sides.worn,
      },
    };
  };
  const decorateHotbar = (facts: HotbarFacts | null): HotbarFacts | null => {
    if (!facts || !facts.lies) return facts;
    return {
      ...facts,
      lies: {
        rows: facts.lies.rows.map((row) => ({
          ...row,
          places: row.places.map((place) => ({
            ...place,
            picture: place.key !== null ? inferHotbarArt(place.text, place.picture) : '',
          })),
        })),
        carried: facts.lies.carried
          ? {
              ...facts.lies.carried,
              picture: inferHotbarArt(facts.lies.carried.words, facts.lies.carried.picture),
            }
          : null,
      },
    };
  };

  const filling = mountHotbar(root, {
    ask: (data) => context.intents?.claim(HOTBAR_INTENT, { kind: 'product-payload', contract: HOTBAR_CONTRACT, data: { ...data } }),
    opened: openedDeferred('filling'),
    cursor,
    clearOnDropOff: true,
    compactSlots: true,
    onDragState: (d) => { draggingHotbar = d; },
  });
  const pack = mountPack(root, {
    ask: (data) => context.intents?.claim(PACK_INTENT, { kind: 'product-payload', contract: PACK_CONTRACT, data: { ...data } }),
    opened: openedDeferred('pack'),
    onto: filling,
    cursor,
    enableSplitDialog: true,
    compactGrid: true,
    showMarks: false,
    onDragState: (d) => { draggingPack = d; },
  });
  const tabbed = mountTabbed(root, {
    ask: (data) => context.intents?.claim(PACK_INTENT, { kind: 'product-payload', contract: PACK_CONTRACT, data: { ...data } }),
    opened: openedDeferred('menu'),
  });
  const controls = mountControls(root, {
    input: context.input,
    opened: (open) => {
      if (open) {
        shown.add('controls');
        context.ui.setInteractionMode('interface');
        follow(false);
      } else {
        exitInterface('controls');
      }
    },
    close: () => {
      context.intents?.claim(CONTROLS_INTENT, {
        kind: 'product-payload',
        contract: CONTROLS_CONTRACT,
        data: { open: false },
      });
    },
  });

  const types = (on: boolean): void => {
    if (on) context.ui.setInteractionMode('interface');
    else if (context.ui.active()) {
      context.ui.setInteractionMode('gameplay');
      context.ui.focusGameplay();
    }
  };

  // 6. Enhanced Radial Menu with astrolabe metalwork, gilded medallions, SVG wedges, and drag-collision guard
  const applyRadialWedgeAttrs = (host: HTMLElement): void => {
    const paths = host.querySelectorAll('.wedges path');
    for (let i = 0; i < paths.length; i++) {
      const p = paths[i]!;
      const cls = p.getAttribute('class') ?? '';
      if (cls.includes('empty')) {
        p.setAttribute('fill', '#100d0a');
        p.setAttribute('fill-opacity', '0.28');
        p.setAttribute('stroke', '#8f6b32');
        p.setAttribute('stroke-opacity', '0.16');
        p.setAttribute('stroke-width', '0.7');
      } else if (cls.includes('chosen')) {
        p.setAttribute('fill', '#e5a93e');
        p.setAttribute('fill-opacity', '0.36');
        p.setAttribute('stroke', '#ffdfa0');
        p.setAttribute('stroke-opacity', '0.98');
        p.setAttribute('stroke-width', '2.1');
      } else if (cls.includes('minded')) {
        p.setAttribute('fill', '#c26928');
        p.setAttribute('fill-opacity', '0.28');
        p.setAttribute('stroke', '#e8a84a');
        p.setAttribute('stroke-opacity', '0.88');
        p.setAttribute('stroke-width', '1.3');
      } else if (cls.includes('cannot')) {
        p.setAttribute('fill', '#1a1513');
        p.setAttribute('fill-opacity', '0.52');
        p.setAttribute('stroke', '#6a5d4e');
        p.setAttribute('stroke-opacity', '0.28');
        p.setAttribute('stroke-width', '0.8');
      } else {
        p.setAttribute('fill', '#221c15');
        p.setAttribute('fill-opacity', '0.70');
        p.setAttribute('stroke', '#b88940');
        p.setAttribute('stroke-opacity', '0.42');
        p.setAttribute('stroke-width', '1.0');
      }
    }
  };
  const decorateCommands = (facts: CommandsFacts | null): CommandsFacts | null => {
    if (!facts) return null;
    return {
      ...facts,
      lines: facts.lines.map((line) => (
        line
          ? {
              ...line,
              icon: line.icon ?? inferRadialIcon(line.words),
              description: line.description ?? (line.whyNot !== '' ? line.whyNot : line.opens ? 'Open sub-ring' : undefined),
            }
          : null
      )),
    };
  };
  const commands = mountCommands(root, {
    ask: (data) => context.intents?.claim(COMMANDS_INTENT, { kind: 'product-payload', contract: COMMANDS_CONTRACT, data: { ...data } }),
    opened: openedDeferred('commands'),
    types,
    busy: () => menu.isOpen() || gameMenu.isOpen() || characterOpen || questOverlayOpen || typing.hasKeys() || developer.hasKeys(),
    onto: filling,
    letGo: () => context.intents?.claim(HOTBAR_INTENT, { kind: 'product-payload', contract: HOTBAR_CONTRACT, data: { act: 'let-go' } }),
    useWedges: true,
    renderIcon: renderCrossroadsIcon,
    cursor,
    isBusyDrag,
  });

  // 7. Compass, Map, Journal (live + standalone showcase Quest Journal overlay), Talk, Loading
  const compass = mountCompass(panel, { label: 'What lies where' });
  const map = mountMap(root, {
    ask: (data) => context.intents?.claim(MAP_INTENT, { kind: 'product-payload', contract: MAP_CONTRACT, data: { ...data } }),
    opened: openedDeferred('map'),
    types,
  });
  const travel = mountTravel(root, {
    ask: (data) => context.intents?.claim(TRAVEL_INTENT, { kind: 'product-payload', contract: TRAVEL_CONTRACT, data: { ...data } }),
    opened: (open) => {
      travelOpen = open;
      document.body.dataset.travelOpen = open ? 'true' : 'false';
      if (open) {
        shown.add('travel');
        context.ui.setInteractionMode('interface');
        follow(false);
      } else {
        exitInterface('travel');
      }
      syncQuestTracker();
      syncVitals();
    },
    labels: {
      activeRoute: 'Marching',
      previewRoute: 'Charted Way',
      idleHint: 'Click anywhere on the island or choose a landmark to set out',
    },
  });
  // Explicit SVG attributes guarantee clean dashed polylines in Servo 0.7.0 (no black default fill).
  const travelEl = root.querySelector('.worlds-travel');
  if (travelEl) {
    for (const poly of Array.from(travelEl.querySelectorAll('.worlds-travel__route-line'))) {
      poly.setAttribute('fill', 'none');
      poly.setAttribute('stroke-linecap', 'round');
      poly.setAttribute('stroke-linejoin', 'round');
      poly.setAttribute('stroke-width', '5');
      if (poly.classList.contains('is-active')) {
        poly.setAttribute('stroke', '#f7d58b');
        poly.setAttribute('stroke-dasharray', '18 12');
      } else {
        poly.setAttribute('stroke', '#98e0ff');
        poly.setAttribute('stroke-dasharray', '12 12');
      }
    }
  }

  const enrichJournal = (facts: JournalFacts | null): JournalFacts | null => {
    if (!facts) return null;
    return {
      ...facts,
      quests: facts.quests ?? buildCrossroadsQuests(lastScene),
      trackedQuestId,
    };
  };
  const journal = mountJournal(root, {
    ask: (data) => context.intents?.claim(JOURNAL_INTENT, { kind: 'product-payload', contract: JOURNAL_CONTRACT, data: { ...data } }),
    opened: openedDeferred('journal'),
    types,
    onPinQuest: (id) => {
      trackedQuestId = id;
      syncQuestTracker();
      if (lastJournal) journal.show(enrichJournal(lastJournal));
    },
  });

  const questOverlay = mountJournal(root, {
    ask: (data) => {
      if (data.act === 'close' || data.act === 'back') setQuestOverlay(false);
    },
    opened: (open) => {
      if (open) {
        shown.add('questOverlay');
        follow(false);
      } else {
        exitInterface('questOverlay');
      }
    },
    types,
    onPinQuest: (id) => {
      trackedQuestId = id;
      syncQuestTracker();
      if (questOverlayOpen) renderQuestOverlay();
    },
  });
  const renderQuestOverlay = (): void => {
    questOverlay.show({
      asked: 0,
      lines: [
        { id: 'note-1', name: 'Watchman’s Instructions', under: 'Notices' },
        { id: 'book-1', name: 'Crossroads Road Ledger', under: 'Books' },
      ],
      chosen: 'note-1',
      kind: 'text',
      asks: false,
      back: false,
      text: null,
      writing: null,
      said: '',
      keys: 'Click Active / Completed / Failed to filter · Search quests · Star to pin to HUD · J / F3 / Esc: close',
      quests: buildCrossroadsQuests(lastScene),
      trackedQuestId,
    });
  };
  const setQuestOverlay = (on: boolean): void => {
    if (questOverlayOpen === on) return;
    questOverlayOpen = on;
    if (on) {
      characterSheet.show(null);
      characterOpen = false;
      shown.delete('character');
      context.ui.setInteractionMode('interface');
      renderQuestOverlay();
    } else {
      questOverlay.show(null);
    }
  };

  // 8. Character Sheet (Y / F2 or Game Menu)
  const characterSheet = mountCharacter(root, {
    opened: (open) => {
      if (open) {
        shown.add('character');
        follow(false);
      } else {
        exitInterface('character');
      }
    },
    onClose: () => setCharacterOpen(false),
    onSelectGear: () => {
      setCharacterOpen(false);
      runWordsCommand('pack');
    },
    onOpenInventory: () => {
      setCharacterOpen(false);
      runWordsCommand('pack');
    },
  });
  const setCharacterOpen = (on: boolean): void => {
    if (characterOpen === on) return;
    characterOpen = on;
    if (on) {
      setQuestOverlay(false);
      context.ui.setInteractionMode('interface');
      characterSheet.show(buildCharacterFacts(lastScene, lastTime, lastPack, lastVitals));
    } else {
      characterSheet.show(null);
    }
  };

  const talk = mountTalk(root, {
    ask: (data) => context.intents?.claim(TALK_INTENT, { kind: 'product-payload', contract: TALK_CONTRACT, data: { ...data } }),
    opened: openedDeferred('talk'),
    scrollLog: (lines) => typing.scroll(lines),
    busy: () => menu.isOpen() || gameMenu.isOpen() || characterOpen || questOverlayOpen || typing.hasKeys() || developer.hasKeys(),
  });
  const loading = mountLoading(root, {
    ask: (data) => context.intents?.claim(LOADING_INTENT, { kind: 'product-payload', contract: LOADING_CONTRACT, data: { ...data } }),
    opened: openedDeferred('loading'),
    covers: (there) => {
      loads = there;
      cover();
    },
  });

  // 9. Escape / Game Menu (Resume, Save/Load, tabbed Settings on all 6 shared controls, Controls/Help, Quit)
  const applyPrefs = (patch: Partial<CrossroadsUiPrefs>): void => {
    prefs = { ...prefs, ...patch };
    if (patch.preset !== undefined) theme.setPreset(prefs.preset);
    if (patch.textScale !== undefined) theme.setTextScale(prefs.textScale);
    if (patch.contrast !== undefined) theme.setContrast(prefs.contrast);
    if (patch.motion !== undefined) theme.setMotion(prefs.motion);
    if (patch.cursorSize !== undefined) {
      theme.setTokens({ '--worlds-cursor-size': `${prefs.cursorSize}px` });
      cursor.setArt(buildCrossroadsCursorArt(prefs.cursorSize));
    }
    if (patch.customCursor !== undefined) cursor.setActive(prefs.customCursor && free);
    if (patch.showWedges !== undefined) {
      const wedgeEl = commands.element.querySelector('.wedges') as SVGElement | null;
      if (wedgeEl) wedgeEl.style.display = prefs.showWedges ? '' : 'none';
    }
    syncQuestTracker();
    syncGameMenuState();
  };
  const resetPrefs = (): void => applyPrefs(DEFAULT_CROSSROADS_PREFS);
  const syncGameMenuState = (): void => {
    const wasOpen = gameMenu.isOpen();
    const bodyEl = wasOpen ? (gameMenu.element.querySelector('.worlds-game-menu__body') as HTMLElement | null) : null;
    const prevScroll = bodyEl?.scrollTop ?? 0;
    const activeEl = wasOpen ? (document.activeElement as HTMLElement | null) : null;
    const focusInside = activeEl !== null && gameMenu.element.contains(activeEl);
    let focusIndex = -1;
    let focusRowText = '';
    if (focusInside && activeEl) {
      const items = Array.from(gameMenu.element.querySelectorAll<HTMLElement>('.worlds-game-menu__body button, .worlds-game-menu__body [tabindex="0"]'));
      focusIndex = items.indexOf(activeEl);
      focusRowText = activeEl.closest('.worlds-game-menu__setting-row')?.querySelector('.worlds-game-menu__setting-label')?.textContent ?? '';
    }
    gameMenu.update({
      title: 'Crossroads',
      subtitle: `${lastScene ? lastScene[0]!.toUpperCase() + lastScene.slice(1) : 'Crossroads'}${lastTime ? ` · ${lastTime}` : ''}`,
      hasUnsaved: true,
      slots: buildSaveSlots(lastScene, lastTime),
      settingsTabs: buildSettingsTabs(pageOptions, prefs, applyPrefs, resetPrefs, () => {
        if (gameMenu.isOpen()) syncGameMenuState();
      }),
      controlsGroups: CROSSROADS_CONTROLS_GROUPS,
    });
    if (wasOpen) {
      const nextBody = gameMenu.element.querySelector('.worlds-game-menu__body') as HTMLElement | null;
      if (nextBody && prevScroll > 0) nextBody.scrollTop = prevScroll;
      if (focusInside) {
        const items = Array.from(gameMenu.element.querySelectorAll<HTMLElement>('.worlds-game-menu__body button, .worlds-game-menu__body [tabindex="0"]'));
        let target: HTMLElement | undefined;
        if (focusRowText) {
          const row = Array.from(gameMenu.element.querySelectorAll<HTMLElement>('.worlds-game-menu__setting-row')).find(
            (r) => (r.querySelector('.worlds-game-menu__setting-label')?.textContent ?? '') === focusRowText,
          );
          target = row?.querySelector<HTMLElement>('button, [tabindex="0"]') ?? undefined;
        }
        if (!target && focusIndex >= 0 && focusIndex < items.length) target = items[focusIndex];
        target?.focus?.();
      }
    }
  };
  void pageOptions.refresh();
  const unsubscribeOptions = pageOptions.subscribe(() => {
    if (gameMenu.isOpen()) syncGameMenuState();
  });
  const gameMenu = mountGameMenu(root, {
    input: context.input,
    opened: (open) => {
      if (open) {
        shown.add('gameMenu');
        cursor.clearOverrides();
        context.ui.setInteractionMode('interface');
        follow(false);
        void pageOptions.refresh();
      } else {
        exitInterface('gameMenu');
      }
      syncVitals();
    },
    onResume: () => {},
    onSave: () => {
      runWordsCommand('save');
      gameMenu.update({ statusMessage: 'Saved to manual slot.' });
    },
    onLoad: (slotId) => {
      runWordsCommand(`load ${slotId}`);
    },
    extraActions: [
      { id: 'character', label: 'Character Sheet', hint: 'Y / F2', onPress: () => { gameMenu.close(); setCharacterOpen(true); } },
      { id: 'journal', label: 'Quest Journal', hint: 'J / F3', onPress: () => { gameMenu.close(); setQuestOverlay(true); } },
      { id: 'pack', label: 'Inventory & Pack', hint: 'I', onPress: () => { gameMenu.close(); runWordsCommand('pack'); } },
      { id: 'restart', label: 'Restart Scene', hint: 'R', danger: true, onPress: () => { gameMenu.close(); runWordsCommand('restart'); } },
    ],
    onReturnToTitle: () => {
      runWordsCommand('start street');
    },
    onQuit: () => {
      context.intents?.claim('crossroads.quit', {
        kind: 'product-payload',
        contract: 'crossroads.quit.v1',
        data: {},
      });
    },
    initialState: {
      title: 'Crossroads',
      subtitle: 'Tavern Brass Reference UI',
      hasUnsaved: true,
      slots: buildSaveSlots(lastScene, lastTime),
      settingsTabs: buildSettingsTabs(pageOptions, prefs, applyPrefs, resetPrefs, () => {
        if (gameMenu.isOpen()) syncGameMenuState();
      }),
      controlsGroups: CROSSROADS_CONTROLS_GROUPS,
    },
  });
  // Insert bespoke hammered-brass compass emblem into Game Menu header (data URI renders instantly in Servo & Chromium)
  const menuHead = gameMenu.element.querySelector('.worlds-game-menu__head') as HTMLElement | null;
  if (menuHead) {
    const crest = document.createElement('img');
    crest.className = 'worlds-game-menu__crest';
    crest.src = CROSSROADS_EMBLEM_URL;
    crest.alt = '';
    crest.draggable = false;
    menuHead.insertBefore(crest, menuHead.firstChild);
  }

  // Mounted before addOptionsMenu so Escape closes topmost layer first, then opens Game Menu.
  const escapeLayers: EscapeLayer[] = [];
  const escape = mountEscape(root, {
    layers: escapeLayers,
    paused: () => menu.isOpen(),
    ui: context.ui,
    input: context.input,
  });
  const menu = addOptionsMenu(root, { context, options: pageOptions });
  const hands = mountHands();
  const night = mountNight(root);
  const ring = mountRing(root, {
    mountSliders: (sliders) => mountTunablesPanel(sliders, { transport: link }),
    link,
    aim,
    under: words,
    over: foot,
    busy: () => menu.isOpen() || gameMenu.isOpen() || characterOpen || questOverlayOpen || typedIn || developer.hasKeys(),
    toGame: () => {
      context.ui.setInteractionMode('gameplay');
      context.ui.focusGameplay();
    },
    toPage: () => context.ui.setInteractionMode('interface'),
    closeLook: () => context.intents?.claim('crossroads.back', { kind: 'product-payload', contract: 'crossroads.back.v1', data: {} }),
  });
  const developer = mountDeveloperMenu<DeveloperShellPanel>(root, {
    mountShell: mountDeveloperShell,
    mountConsole: mountLiveDebugPanel,
    link,
    panels: link === host ? [{ kind: 'view', title: 'View', options: { viewport: context.viewport } }, { kind: 'scene', title: 'Objects' }, { kind: 'metrics', title: 'Drawing' }] : [{ kind: 'scene', title: 'Objects' }],
    focusGame: (clicked) => {
      if (!context.ui.active()) return;
      context.ui.setInteractionMode('gameplay');
      if (!clicked) context.ui.focusGameplay();
    },
    leaveGame: () => context.ui.setInteractionMode('interface'),
  });

  // Topmost to bottommost Escape stack
  escapeLayers.push(
    { back: () => typing.hasKeys() && typing.back() },
    { back: () => developer.hasKeys() && developer.close() },
    gameMenu,
    { back: () => characterOpen && (setCharacterOpen(false), true) },
    { back: () => questOverlayOpen && (setQuestOverlay(false), true) },
    controls,
    { back: () => developer.close() },
    { back: () => typing.back() },
    { back: () => ring.backSliders() },
    journal,
    map,
    travel,
    filling,
    commands,
    talk,
    tabbed,
    pack,
    { back: () => ring.backLook() },
    // When nothing else is open, Escape opens Crossroads' full polished Game Menu!
    {
      back: () => {
        if (menu.isOpen() || gameMenu.isOpen()) return false;
        syncGameMenuState();
        gameMenu.open('main');
        return true;
      },
    },
  );

  let typedIn = false;
  let typingKeys: readonly string[] = [], menuKeys: readonly string[] = [];
  const onKeyDown = (event: KeyboardEvent): void => {
    if (event.repeat || menu.isOpen() || gameMenu.isOpen()) return;
    const inField = event.target instanceof HTMLInputElement || event.target instanceof HTMLTextAreaElement;
    if (!inField && !typing.hasKeys() && !developer.hasKeys() && !travelOpen) {
      if (event.code === 'KeyY' || event.code === 'F2') {
        event.preventDefault();
        event.stopPropagation();
        setCharacterOpen(!characterOpen);
        return;
      }
      if (event.code === 'F3') {
        event.preventDefault();
        event.stopPropagation();
        setQuestOverlay(!questOverlayOpen);
        return;
      }
      if (event.code === 'F4') {
        event.preventDefault();
        event.stopPropagation();
        context.intents?.claim(CONTROLS_INTENT, {
          kind: 'product-payload',
          contract: CONTROLS_CONTRACT,
          data: { open: true },
        });
        return;
      }
    }
    const opens = menuKeys.includes(event.code) ? developer : typingKeys.includes(event.code) ? typing : null;
    if (opens === null) return;
    if (event.code !== LEFT_OF_ONE && event.key.length === 1 && inField) return;
    event.preventDefault();
    event.stopPropagation();
    void opens.toggle();
  };
  document.addEventListener('keydown', onKeyDown, true);

  const unsubscribe = context.projection?.subscribe((envelope) => {
    if (envelope === null) {
      pack.show(null);
      tabbed.show(null, '');
      controls.reset();
      commands.show(null);
      filling.show(null);
      map.show(null);
      travel.show(null);
      journal.show(null);
      setCharacterOpen(false);
      setQuestOverlay(false);
      gameMenu.close();
      talk.show(null);
      loading.show(null);
      typing.show(null);
      compass.show(null);
      lastVitals = null;
      lastCovered = false;
      vitals.show(null);
      cursor.reset();
      follow();
    }
    if (envelope?.stream !== 'crossroads') return;
    const facts = envelope.value as unknown as CrossroadsFacts;
    if (facts.scene) lastScene = facts.scene;
    lastTime = facts.time;
    lastPack = facts.pack;
    lastJournal = facts.journal;
    lastVitals = facts.vitals ?? null;
    lastCovered = facts.open;
    notice.show(facts.worlds);
    words.textContent = facts.notice;
    typedIn = facts.typing;
    const atNight = facts.panel.startsWith('{"scene":"night"');
    const atHands = facts.panel.startsWith('{"scene":"hands"');
    ring.show(atNight || atHands ? '' : facts.panel);
    night.show(atNight ? facts.panel : '');
    hands.show(atHands ? facts.panel : '');
    time.textContent = facts.time;
    saving.textContent = facts.saving;
    use.textContent = facts.use;
    talk.show(facts.talk);
    const paintedPack = decoratePack(facts.pack);
    pack.show(facts.packInMenu ? null : paintedPack);
    tabbed.show(facts.packInMenu ? paintedPack : null, facts.notice);
    controls.show(facts.controlsPage);
    commands.show(decorateCommands(facts.commands));
    if (facts.commands) {
      applyRadialWedgeAttrs(commands.element);
      document.defaultView?.requestAnimationFrame?.(() => applyRadialWedgeAttrs(commands.element));
    }
    filling.show(decorateHotbar(facts.filling));
    compass.show(facts.compass);
    map.show(facts.map);
    travel.show(facts.travel ?? null);
    journal.show(enrichJournal(facts.journal));
    loading.show(facts.loading, () => context.projection?.shown(envelope) ?? Promise.resolve());
    typing.show(facts.words);
    follow();
    aim.hidden = free || travelOpen;
    time.hidden = travelOpen;
    words.hidden = travelOpen;
    syncQuestTracker();
    syncVitals();
    if (characterOpen) {
      characterSheet.show(buildCharacterFacts(lastScene, lastTime, lastPack, lastVitals));
    }
    const row = facts.hotbar;
    hotbar.hidden = row === null;
    const all = row && kept.take(row.revision, row.lies);
    const places = all?.map((place, i) => ({ ...place, whyNot: row!.whyNot[i] ?? '', chosen: i === row!.chosen })).filter((place) => !place.empty || place.chosen);
    const lies = JSON.stringify(places);
    if (places && lies !== onHotbar) {
      onHotbar = lies;
      hotbar.replaceChildren(
        ...places.map((place) => {
          const line = document.createElement('li');
          makePicture(line).show(place.empty ? '' : inferHotbarArt(place.text, place.picture));
          const says = document.createElement('span');
          says.textContent = place.whyNot === '' ? place.text : `${place.text} (${place.whyNot})`;
          line.append(says);
          line.classList.toggle('cannot', place.whyNot !== '');
          line.classList.toggle('chosen', place.chosen);
          return line;
        }),
      );
    }
    ({ typingKeys, menuKeys } = facts);
    foot.hidden = use.hidden = facts.typing;
  });

  return {
    dispose() {
      unsubscribe?.();
      unsubscribeOptions();
      pageOptions.dispose();
      document.removeEventListener('keydown', onKeyDown, true);
      document.removeEventListener('pointermove', onPointerActivity, { capture: true } as EventListenerOptions);
      document.removeEventListener('keydown', onKeyActivity, { capture: true } as EventListenerOptions);
      escape.dispose();
      ring.dispose();
      night.dispose();
      hands.dispose();
      typing.dispose();
      developer.dispose();
      pack.dispose();
      tabbed.dispose();
      controls.dispose();
      commands.dispose();
      filling.dispose();
      map.dispose();
      travel.dispose();
      journal.dispose();
      questOverlay.dispose();
      characterSheet.dispose();
      gameMenu.dispose();
      talk.dispose();
      loading.dispose();
      compass.dispose();
      vitals.dispose();
      cursor.dispose();
      theme.dispose();
      menu.dispose();
      panel.remove();
    },
  };
};
