/**
 * Skinnable Mount & Blade-style Overland Travel HUD (`mountTravel`).
 *
 * Consumes projections written by `RustyWorlds.Presentation.TravelPage` (`worlds.travel.v1`).
 * Designed for zero-fork adoption across games:
 * - Styled exclusively via `--worlds-*` / `--worlds-travel-*` tokens in `worlds-theme.ts`.
 * - Reuses DOM nodes per marker, spotted party, gauge, speed/pace option, and SVG route line
 *   so 60 FPS overland marching causes zero DOM thrash.
 * - Full pointer, keyboard, and controller parity (click/hover 3D terrain, left-drag pan,
 *   right-drag orbit, wheel zoom, Space pause/resume, 1-4 speed, [ ] pace, C camp, arrows
 *   cycle landmarks, Enter travel, M/Tab/Esc step into world).
 * - Compatible with Servo 0.7.0 (no `::backdrop`, explicit scrim on encounter modals).
 */

export const TRAVEL_INTENT = 'worlds.travel';
export const TRAVEL_CONTRACT = 'worlds.travel.v1';

export interface TravelTimeOption {
  readonly id: string;
  readonly label: string;
  readonly scale: number;
  readonly hint: string | null;
}

export interface TravelPaceOption {
  readonly id: string;
  readonly label: string;
  readonly speedFactor: number;
  readonly summary: string | null;
  readonly costHint: string | null;
}

export interface TravelActionOption {
  readonly id: string;
  readonly label: string;
  readonly enabled: boolean;
  readonly hint: string | null;
  readonly tone: string | null;
  readonly reason: string | null;
  readonly icon: string | null;
}

export interface TravelGaugeFacts {
  readonly id: string;
  readonly label: string;
  readonly value: number;
  readonly max: number;
  readonly text: string | null;
  readonly tone: string;
  readonly low: boolean;
  readonly tooltip: string | null;
}

export interface TravelScreenPoint {
  readonly x: number;
  readonly y: number;
}

export interface TravelMapMarker {
  readonly id: string;
  readonly name: string;
  readonly kind: string;
  readonly x: number;
  readonly z: number;
  readonly screenX: number | null;
  readonly screenY: number | null;
  readonly distanceMetres: number | null;
  readonly disposition: string | null;
  readonly subtitle: string | null;
  readonly selected: boolean;
  readonly highlighted: boolean;
  readonly clickable: boolean;
  readonly icon: string | null;
  readonly isParty: boolean;
  readonly stale: boolean;
}

export interface TravelSpottedParty {
  readonly id: string;
  readonly name: string;
  readonly kind: string;
  readonly disposition: string;
  readonly bearing: string;
  readonly distanceMetres: number;
  readonly status: string;
  readonly detail: string | null;
  readonly icon: string | null;
  readonly stale: boolean;
  readonly actions: readonly TravelActionOption[];
}

export interface TravelEncounterFacts {
  readonly id: string;
  readonly title: string;
  readonly kind: string;
  readonly disposition: string;
  readonly summary: string;
  readonly speaker: string | null;
  readonly distanceLabel: string | null;
  readonly forced: boolean;
  readonly icon: string | null;
  readonly bannerNote: string | null;
  readonly actions: readonly TravelActionOption[];
}

export interface TravelRouteCostFacts {
  readonly kind: string;
  readonly amount: number;
}

export interface TravelRouteFacts {
  readonly destination: string;
  readonly distanceMetres: number;
  readonly estimatedHours: number;
  readonly terrainFactor: number;
  readonly weatherFactor: number;
  readonly costs: readonly TravelRouteCostFacts[];
  readonly conditionNote: string | null;
  readonly refusal: string | null;
  readonly screenPoints: readonly TravelScreenPoint[];
  readonly progressShare: number;
  readonly isPreview: boolean;
}

export interface TravelCameraFacts {
  readonly yawRadians: number;
  readonly pitchDegrees: number;
  readonly zoomShare: number;
  readonly canOrbit: boolean;
  readonly canZoom: boolean;
}

export interface TravelFacts {
  readonly title: string;
  readonly region: string;
  readonly timeLabel: string;
  readonly dayLabel: string;
  readonly weatherLabel: string;
  readonly phase: string;
  readonly isPaused: boolean;
  readonly timeScale: number;
  readonly timeOptions: readonly TravelTimeOption[];
  readonly paceId: string;
  readonly paceOptions: readonly TravelPaceOption[];
  readonly partyName: string;
  readonly partyStatus: string;
  readonly partyIcon: string | null;
  readonly speedMetresPerSecond: number;
  readonly headingDegrees: number;
  readonly positionX: number;
  readonly positionZ: number;
  readonly partyScreenX: number | null;
  readonly partyScreenY: number | null;
  readonly activeRoute: TravelRouteFacts | null;
  readonly hoverRoute: TravelRouteFacts | null;
  readonly gauges: readonly TravelGaugeFacts[];
  readonly markers: readonly TravelMapMarker[];
  readonly spotted: readonly TravelSpottedParty[];
  readonly encounter: TravelEncounterFacts | null;
  readonly selectedMarkerId: string | null;
  readonly canCamp: boolean;
  readonly campLabel: string;
  readonly canStepIntoWorld: boolean;
  readonly stepIntoWorldLabel: string;
  readonly canHaltOrResume: boolean;
  readonly refusal: string | null;
  readonly statusMessage: string;
  readonly keysHelp: string;
  readonly showLandmarks: boolean;
  readonly camera: TravelCameraFacts;
}

export interface TravelRequest {
  readonly act:
    | 'speed'
    | 'pace'
    | 'camp'
    | 'step-in'
    | 'halt'
    | 'resume'
    | 'reverse'
    | 'select-marker'
    | 'travel-marker'
    | 'hover-marker'
    | 'map-click'
    | 'map-hover'
    | 'camera-drag'
    | 'camera-orbit'
    | 'camera-zoom'
    | 'party-action'
    | 'encounter-action'
    | 'close';
  readonly id?: string;
  readonly action?: string;
  readonly value?: number;
  readonly x?: number;
  readonly y?: number;
  readonly dx?: number;
  readonly dy?: number;
  readonly steps?: number;
  readonly number?: number;
}

export interface TravelLabels {
  readonly speed: string;
  readonly pace: string;
  readonly places: string;
  readonly spotted: string;
  readonly noSpotted: string;
  readonly activeRoute: string;
  readonly previewRoute: string;
  readonly idleHint: string;
  readonly halt: string;
  readonly resume: string;
  readonly terrain: string;
  readonly weather: string;
  readonly distance: string;
  readonly eta: string;
  readonly costs: string;
  readonly stale: string;
  readonly forcedBadge: string;
}

export interface TravelOptions {
  readonly ask: (request: TravelRequest) => void;
  readonly opened?: (open: boolean) => void;
  readonly labels?: Partial<TravelLabels>;
  /** Attach document keydown handler while visible (defaults to true). */
  readonly handleKeyboard?: boolean;
}

export interface MountedTravel {
  readonly element: HTMLElement;
  show(facts: TravelFacts | null): void;
  /** Processes one keyboard event while overland travel is active. Returns true when handled. */
  handleKey(event: KeyboardEvent): boolean;
  /** Takes one step back (dismisses non-forced encounter, clears selection, or steps into world). */
  back(): boolean;
  dispose(): void;
}

const SVG_NS = 'http://www.w3.org/2000/svg';
const DRAG_THRESHOLD_PX = 6;
const WHEEL_NOTCH = 50;
const HOVER_MIN_DELTA = 0.004;

export function formatTravelDistance(metres: number): string {
  if (!Number.isFinite(metres) || metres <= 0) return '0 m';
  if (metres < 1000) return `${Math.round(metres)} m`;
  return `${(metres / 1000).toFixed(1)} km`;
}

export function formatTravelDuration(hours: number): string {
  if (!Number.isFinite(hours) || hours <= 0) return '0m';
  const totalMinutes = Math.max(1, Math.round(hours * 60));
  const h = Math.floor(totalMinutes / 60);
  const m = totalMinutes % 60;
  if (h === 0) return `${m}m`;
  if (m === 0) return `${h}h`;
  return `${h}h ${m}m`;
}

function dispositionSymbol(disposition: string | null | undefined): string {
  const lower = (disposition ?? '').toLowerCase();
  if (lower === 'hostile' || lower === 'enemy') return '▲';
  if (lower === 'friendly' || lower === 'allied') return '◆';
  return '●';
}

function formatFactor(label: string, factor: number): string {
  const pct = Math.round(factor * 100);
  return `${label} ${pct}%`;
}

function setText(el: HTMLElement, text: string): void {
  if (el.textContent !== text) el.textContent = text;
}

function pointsAttr(pts: readonly TravelScreenPoint[]): string {
  let out = '';
  for (let i = 0; i < pts.length; i++) {
    const p = pts[i]!;
    if (i > 0) out += ' ';
    out += `${(p.x * 1000).toFixed(1)},${(p.y * 1000).toFixed(1)}`;
  }
  return out;
}

interface MarkerNode {
  readonly root: HTMLButtonElement;
  readonly iconEl: HTMLImageElement;
  readonly dotEl: HTMLElement;
  readonly nameEl: HTMLElement;
  readonly subEl: HTMLElement;
  kind: string;
  disposition: string;
  icon: string;
  name: string;
  sub: string;
}

interface LandmarkRowNode {
  readonly root: HTMLButtonElement;
  readonly badgeEl: HTMLElement;
  readonly nameEl: HTMLElement;
  readonly distEl: HTMLElement;
  name: string;
  dist: string;
  kind: string;
}

interface SpottedNode {
  readonly root: HTMLElement;
  readonly headEl: HTMLElement;
  readonly iconEl: HTMLImageElement;
  readonly badgeEl: HTMLElement;
  readonly nameEl: HTMLElement;
  readonly metaEl: HTMLElement;
  readonly statusEl: HTMLElement;
  readonly detailEl: HTMLElement;
  readonly actionsEl: HTMLElement;
  readonly actionMap: Map<string, HTMLButtonElement>;
  name: string;
  meta: string;
  status: string;
  detail: string;
  disposition: string;
  icon: string;
}

interface GaugeNode {
  readonly root: HTMLElement;
  readonly labelEl: HTMLElement;
  readonly valueEl: HTMLElement;
  readonly fillEl: HTMLElement;
  label: string;
  valueText: string;
  width: string;
  tone: string;
  low: boolean;
  tooltip: string;
}

export function mountTravel(root: HTMLElement, options: TravelOptions): MountedTravel {
  const doc = root.ownerDocument;
  const view = doc.defaultView;
  const labels: TravelLabels = {
    speed: 'Speed',
    pace: 'Pace',
    places: 'Landmarks',
    spotted: 'Spotted Nearby',
    noSpotted: 'Roads appear clear',
    activeRoute: 'En Route',
    previewRoute: 'Route Preview',
    idleHint: 'Click terrain or select a landmark to plot a route',
    halt: 'Halt',
    resume: 'Resume',
    terrain: 'Terrain',
    weather: 'Weather',
    distance: 'Distance',
    eta: 'ETA',
    costs: 'Est. Cost',
    stale: 'Last seen',
    forcedBadge: 'AMBUSH',
    ...options.labels,
  };

  const make = <K extends keyof HTMLElementTagNameMap>(
    tag: K,
    className: string,
    parent?: HTMLElement,
  ): HTMLElementTagNameMap[K] => {
    const node = doc.createElement(tag);
    node.className = className;
    parent?.append(node);
    return node;
  };
  const makeSvg = (tag: string, className: string, parent: Element): SVGElement => {
    const node = doc.createElementNS(SVG_NS, tag) as SVGElement;
    node.setAttribute('class', className);
    parent.append(node);
    return node;
  };

  let facts: TravelFacts | null = null;
  let sent = 0;
  let lastNonZeroScale = 1;
  let lastHoverX = -1;
  let lastHoverY = -1;
  let wheelAccum = 0;
  let drag: {
    readonly pointerId: number;
    readonly button: number;
    readonly startX: number;
    readonly startY: number;
    lastX: number;
    lastY: number;
    moved: boolean;
  } | null = null;

  const ask = (act: TravelRequest['act'], extra: Omit<TravelRequest, 'act' | 'number'> = {}): void => {
    options.ask({ act, number: ++sent, ...extra });
  };

  // Root shell (fixed full-viewport overlay with transparent center over the 3D world)
  const element = make('section', 'worlds-travel');
  element.setAttribute('role', 'region');
  element.setAttribute('aria-label', 'Overland Travel');
  element.setAttribute('data-rusty-ui-interactive', '');
  element.hidden = true;

  // 1. Real 3D canvas hit surface behind all panels
  const canvasHit = make('div', 'worlds-travel__canvas-hit', element);
  canvasHit.setAttribute('data-travel-hit', '');

  // 2. Projected SVG route overlay
  const routeSvg = makeSvg('svg', 'worlds-travel__route-svg', element);
  routeSvg.setAttribute('viewBox', '0 0 1000 1000');
  routeSvg.setAttribute('preserveAspectRatio', 'none');
  routeSvg.setAttribute('aria-hidden', 'true');
  const activeRouteLine = makeSvg('polyline', 'worlds-travel__route-line is-active', routeSvg);
  const hoverRouteLine = makeSvg('polyline', 'worlds-travel__route-line is-preview', routeSvg);
  const activeGoalDot = makeSvg('circle', 'worlds-travel__route-goal is-active', routeSvg);
  activeGoalDot.setAttribute('r', '7');
  const hoverGoalDot = makeSvg('circle', 'worlds-travel__route-goal is-preview', routeSvg);
  hoverGoalDot.setAttribute('r', '6');

  // 3. Projected 3D markers & player party pin
  const markersLayer = make('div', 'worlds-travel__markers', element);
  const partyPin = make('div', 'worlds-travel__party-pin', markersLayer);
  partyPin.hidden = true;
  const partyArrow = make('span', 'worlds-travel__party-arrow', partyPin);
  partyArrow.setAttribute('aria-hidden', 'true');
  const partyIcon = make('img', 'worlds-travel__party-icon', partyPin);
  partyIcon.setAttribute('alt', '');
  partyIcon.hidden = true;
  const partyLabel = make('span', 'worlds-travel__party-label', partyPin);

  // 4. Top bar: Title/Clock/Weather | Speed & Pace | Compact Vitals/Supplies
  const topBar = make('header', 'worlds-travel__top', element);
  const topInfo = make('div', 'worlds-travel__info', topBar);
  const titleEl = make('h2', 'worlds-travel__title', topInfo);
  const metaRow = make('div', 'worlds-travel__meta', topInfo);
  const regionEl = make('span', 'worlds-travel__region', metaRow);
  const dayEl = make('span', 'worlds-travel__day', metaRow);
  const timeEl = make('span', 'worlds-travel__clock', metaRow);
  const weatherEl = make('span', 'worlds-travel__weather', metaRow);
  const partyStatusEl = make('span', 'worlds-travel__party-status', metaRow);

  const controlsWrap = make('div', 'worlds-travel__controls', topBar);
  const speedGroup = make('div', 'worlds-travel__speed-group', controlsWrap);
  speedGroup.setAttribute('role', 'group');
  speedGroup.setAttribute('aria-label', labels.speed);
  const speedLabelEl = make('span', 'worlds-travel__control-label', speedGroup);
  setText(speedLabelEl, labels.speed);
  const speedButtonsWrap = make('div', 'worlds-travel__speed-bar', speedGroup);

  const paceGroup = make('div', 'worlds-travel__pace-group', controlsWrap);
  paceGroup.setAttribute('role', 'group');
  paceGroup.setAttribute('aria-label', labels.pace);
  const paceLabelEl = make('span', 'worlds-travel__control-label', paceGroup);
  setText(paceLabelEl, labels.pace);
  const paceButtonsWrap = make('div', 'worlds-travel__pace-bar', paceGroup);
  const paceHintEl = make('span', 'worlds-travel__pace-hint', paceGroup);

  const gaugesWrap = make('div', 'worlds-travel__gauges', topBar);

  // 5. Left Landmarks panel (keyboard/controller/click friendly)
  const leftRail = make('aside', 'worlds-travel__rail is-left', element);
  const leftTitle = make('div', 'worlds-travel__rail-title', leftRail);
  setText(leftTitle, labels.places);
  const landmarksList = make('div', 'worlds-travel__landmarks', leftRail);

  // 6. Right Spotted Travellers panel
  const rightRail = make('aside', 'worlds-travel__rail is-right', element);
  const rightTitle = make('div', 'worlds-travel__rail-title', rightRail);
  setText(rightTitle, labels.spotted);
  const spottedList = make('div', 'worlds-travel__spotted', rightRail);
  const noSpottedEl = make('p', 'worlds-travel__empty', rightRail);
  setText(noSpottedEl, labels.noSpotted);

  // 7. Bottom Route Card + Primary Action Dock
  const bottomBar = make('footer', 'worlds-travel__bottom', element);
  const routeCard = make('div', 'worlds-travel__route-card', bottomBar);
  const routeHead = make('div', 'worlds-travel__route-head', routeCard);
  const routeKindEl = make('span', 'worlds-travel__route-kind', routeHead);
  const routeDestEl = make('strong', 'worlds-travel__route-dest', routeHead);
  const routeStatsEl = make('div', 'worlds-travel__route-stats', routeCard);
  const routeDistEl = make('span', 'worlds-travel__route-stat', routeStatsEl);
  const routeEtaEl = make('span', 'worlds-travel__route-stat', routeStatsEl);
  const routeTerrainEl = make('span', 'worlds-travel__route-pill', routeStatsEl);
  const routeWeatherEl = make('span', 'worlds-travel__route-pill', routeStatsEl);
  const routeCondEl = make('span', 'worlds-travel__route-cond', routeStatsEl);
  const routeCostsEl = make('div', 'worlds-travel__route-costs', routeCard);
  const routeProgressWrap = make('div', 'worlds-travel__progress', routeCard);
  const routeProgressFill = make('div', 'worlds-travel__progress-fill', routeProgressWrap);
  const routeIdleEl = make('p', 'worlds-travel__route-idle', routeCard);
  setText(routeIdleEl, labels.idleHint);
  const routeRefusalEl = make('p', 'worlds-travel__refusal', routeCard);
  routeRefusalEl.setAttribute('role', 'alert');

  const statusLine = make('p', 'worlds-travel__status', bottomBar);
  statusLine.setAttribute('role', 'status');

  const actionsDock = make('div', 'worlds-travel__actions', bottomBar);
  const haltBtn = make('button', 'worlds-travel__btn is-secondary', actionsDock);
  haltBtn.type = 'button';
  haltBtn.addEventListener('click', () => {
    if (!facts) return;
    ask(facts.phase === 'moving' ? 'halt' : 'resume');
  });
  const campBtn = make('button', 'worlds-travel__btn is-secondary', actionsDock);
  campBtn.type = 'button';
  campBtn.addEventListener('click', () => ask('camp'));
  const stepInBtn = make('button', 'worlds-travel__btn is-primary', actionsDock);
  stepInBtn.type = 'button';
  stepInBtn.addEventListener('click', () => ask('step-in'));

  const keysEl = make('p', 'worlds-travel__keys', bottomBar);

  // 8. Encounter Decision Banner / Modal (explicit scrim for Servo compatibility)
  const encounterScrim = make('div', 'worlds-travel__encounter-scrim', element);
  encounterScrim.hidden = true;
  const encounterCard = make('div', 'worlds-travel__encounter', encounterScrim);
  encounterCard.setAttribute('role', 'dialog');
  encounterCard.setAttribute('aria-modal', 'true');
  const encounterHead = make('div', 'worlds-travel__encounter-head', encounterCard);
  const encounterIcon = make('img', 'worlds-travel__encounter-icon', encounterHead);
  encounterIcon.setAttribute('alt', '');
  encounterIcon.hidden = true;
  const encounterTitleWrap = make('div', 'worlds-travel__encounter-title-wrap', encounterHead);
  const encounterBadge = make('span', 'worlds-travel__disposition-badge', encounterTitleWrap);
  const encounterTitle = make('h3', 'worlds-travel__encounter-title', encounterTitleWrap);
  const encounterSpeaker = make('span', 'worlds-travel__encounter-speaker', encounterTitleWrap);
  const encounterDist = make('span', 'worlds-travel__encounter-dist', encounterHead);
  const encounterSummary = make('p', 'worlds-travel__encounter-summary', encounterCard);
  const encounterNote = make('p', 'worlds-travel__encounter-note', encounterCard);
  const encounterActions = make('div', 'worlds-travel__encounter-actions', encounterCard);

  root.append(element);

  // Reused DOM registries
  const speedBtnMap = new Map<string, HTMLButtonElement>();
  const paceBtnMap = new Map<string, HTMLButtonElement>();
  const gaugeMap = new Map<string, GaugeNode>();
  const markerMap = new Map<string, MarkerNode>();
  const landmarkMap = new Map<string, LandmarkRowNode>();
  const spottedMap = new Map<string, SpottedNode>();
  const encounterBtnMap = new Map<string, HTMLButtonElement>();
  let lastEncounterId = '';

  const normalizedPoint = (clientX: number, clientY: number): { x: number; y: number } => {
    const rect = canvasHit.getBoundingClientRect();
    const w = rect.width > 0 ? rect.width : 1;
    const h = rect.height > 0 ? rect.height : 1;
    return {
      x: Math.max(0, Math.min(1, (clientX - rect.left) / w)),
      y: Math.max(0, Math.min(1, (clientY - rect.top) / h)),
    };
  };

  const onPointerDown = (event: PointerEvent): void => {
    if (!facts || facts.encounter) return;
    if (event.button !== 0 && event.button !== 2) return;
    event.preventDefault();
    drag = {
      pointerId: event.pointerId,
      button: event.button,
      startX: event.clientX,
      startY: event.clientY,
      lastX: event.clientX,
      lastY: event.clientY,
      moved: false,
    };
    canvasHit.setPointerCapture?.(event.pointerId);
  };

  const onPointerMove = (event: PointerEvent): void => {
    if (!facts || facts.encounter) return;
    if (drag && drag.pointerId === event.pointerId) {
      const dxPx = event.clientX - drag.lastX;
      const dyPx = event.clientY - drag.lastY;
      if (!drag.moved && Math.hypot(event.clientX - drag.startX, event.clientY - drag.startY) >= DRAG_THRESHOLD_PX) {
        drag.moved = true;
        canvasHit.classList.add('is-dragging');
      }
      if (drag.moved && (dxPx !== 0 || dyPx !== 0)) {
        const rect = canvasHit.getBoundingClientRect();
        const w = rect.width > 0 ? rect.width : 1280;
        const h = rect.height > 0 ? rect.height : 720;
        if (drag.button === 2 && facts.camera.canOrbit) {
          ask('camera-orbit', { dx: dxPx / w, dy: dyPx / h });
        } else if (drag.button === 0) {
          ask('camera-drag', { dx: dxPx / w, dy: dyPx / h });
        }
      }
      drag.lastX = event.clientX;
      drag.lastY = event.clientY;
      return;
    }
    const pt = normalizedPoint(event.clientX, event.clientY);
    if (Math.hypot(pt.x - lastHoverX, pt.y - lastHoverY) >= HOVER_MIN_DELTA) {
      lastHoverX = pt.x;
      lastHoverY = pt.y;
      ask('map-hover', { x: pt.x, y: pt.y });
    }
  };

  const onPointerUp = (event: PointerEvent): void => {
    if (!drag || drag.pointerId !== event.pointerId) return;
    const was = drag;
    drag = null;
    canvasHit.classList.remove('is-dragging');
    if (canvasHit.hasPointerCapture?.(was.pointerId)) canvasHit.releasePointerCapture(was.pointerId);
    if (!was.moved && was.button === 0 && facts && !facts.encounter) {
      const pt = normalizedPoint(event.clientX, event.clientY);
      ask('map-click', { x: pt.x, y: pt.y });
    }
  };

  const onPointerCancel = (): void => {
    if (!drag) return;
    const was = drag;
    drag = null;
    canvasHit.classList.remove('is-dragging');
    if (canvasHit.hasPointerCapture?.(was.pointerId)) canvasHit.releasePointerCapture(was.pointerId);
  };

  const onWheel = (event: WheelEvent): void => {
    if (!facts || facts.encounter || !facts.camera.canZoom) return;
    event.preventDefault();
    event.stopPropagation();
    const delta = event.deltaY * (event.deltaMode === 0 ? 1 : WHEEL_NOTCH);
    wheelAccum = Math.abs(delta) >= WHEEL_NOTCH ? delta : wheelAccum + delta;
    if (Math.abs(wheelAccum) < WHEEL_NOTCH) return;
    const steps = wheelAccum < 0 ? 1 : -1;
    wheelAccum = 0;
    ask('camera-zoom', { steps });
  };

  const onContextMenu = (event: Event): void => event.preventDefault();

  canvasHit.addEventListener('pointerdown', onPointerDown);
  canvasHit.addEventListener('pointermove', onPointerMove);
  canvasHit.addEventListener('pointerup', onPointerUp);
  canvasHit.addEventListener('pointercancel', onPointerCancel);
  canvasHit.addEventListener('wheel', onWheel as EventListener, { passive: false });
  canvasHit.addEventListener('contextmenu', onContextMenu);
  element.addEventListener('contextmenu', onContextMenu);

  const cycleMarker = (delta: number): void => {
    if (!facts) return;
    const selectable = facts.markers.filter((m) => m.clickable);
    if (selectable.length === 0) return;
    const idx = selectable.findIndex((m) => m.id === facts!.selectedMarkerId);
    const nextIdx = idx < 0 ? 0 : (idx + delta + selectable.length) % selectable.length;
    ask('select-marker', { id: selectable[nextIdx]!.id });
  };

  const handleKey = (event: KeyboardEvent): boolean => {
    if (!facts || event.isComposing || event.defaultPrevented) return false;
    const target = event.target as HTMLElement | null;
    if (target && (target.tagName === 'INPUT' || target.tagName === 'TEXTAREA')) return false;
    if (event.code === 'Backquote' || event.code === 'Slash') return false;

    const enc = facts.encounter;
    if (enc) {
      if (event.repeat) return true;
      if (event.code.startsWith('Digit')) {
        const idx = Number.parseInt(event.code.slice(5), 10) - 1;
        const opt = enc.actions[idx];
        if (opt && opt.enabled) {
          event.preventDefault();
          event.stopPropagation();
          ask('encounter-action', { id: enc.id, action: opt.id });
          return true;
        }
      }
      if (event.code === 'Escape') {
        event.preventDefault();
        event.stopPropagation();
        if (!enc.forced) ask('encounter-action', { id: enc.id, action: 'dismiss' });
        return true;
      }
      return false;
    }

    if (event.code === 'Space') {
      event.preventDefault();
      event.stopPropagation();
      if (event.repeat) return true;
      if (facts.isPaused || facts.timeScale <= 0) {
        ask('speed', { value: lastNonZeroScale || 1 });
      } else {
        ask('speed', { value: 0, id: 'pause' });
      }
      return true;
    }
    if (event.code === 'Digit1' || event.code === 'Digit2' || event.code === 'Digit3' || event.code === 'Digit4') {
      const idx = Number.parseInt(event.code.slice(5), 10) - 1;
      const opt = facts.timeOptions[idx];
      if (opt) {
        event.preventDefault();
        event.stopPropagation();
        if (event.repeat) return true;
        if (opt.scale > 0) lastNonZeroScale = opt.scale;
        ask('speed', { id: opt.id, value: opt.scale });
        return true;
      }
    }
    if (event.code === 'BracketLeft' || event.code === 'BracketRight') {
      const idx = facts.paceOptions.findIndex((p) => p.id === facts!.paceId);
      if (facts.paceOptions.length > 0) {
        const delta = event.code === 'BracketRight' ? 1 : -1;
        const next = facts.paceOptions[(Math.max(0, idx) + delta + facts.paceOptions.length) % facts.paceOptions.length]!;
        event.preventDefault();
        event.stopPropagation();
        if (event.repeat) return true;
        ask('pace', { id: next.id, value: next.speedFactor });
        return true;
      }
    }
    if (event.code === 'KeyC' && facts.canCamp) {
      event.preventDefault();
      event.stopPropagation();
      if (event.repeat) return true;
      ask('camp');
      return true;
    }
    if (event.code === 'ArrowUp' || event.code === 'ArrowDown') {
      event.preventDefault();
      event.stopPropagation();
      cycleMarker(event.code === 'ArrowDown' ? 1 : -1);
      return true;
    }
    if (event.code === 'Enter' && facts.selectedMarkerId) {
      event.preventDefault();
      event.stopPropagation();
      if (event.repeat) return true;
      ask('travel-marker', { id: facts.selectedMarkerId });
      return true;
    }
    if (event.code === 'Equal' || event.code === 'NumpadAdd') {
      event.preventDefault();
      event.stopPropagation();
      ask('camera-zoom', { steps: 1 });
      return true;
    }
    if (event.code === 'Minus' || event.code === 'NumpadSubtract') {
      event.preventDefault();
      event.stopPropagation();
      ask('camera-zoom', { steps: -1 });
      return true;
    }
    if (event.code === 'KeyQ' || event.code === 'KeyR') {
      event.preventDefault();
      event.stopPropagation();
      ask('camera-orbit', { dx: event.code === 'KeyQ' ? -0.06 : 0.06, dy: 0 });
      return true;
    }
    if (event.code === 'KeyW' || event.code === 'KeyS' || event.code === 'KeyA' || event.code === 'KeyD') {
      event.preventDefault();
      event.stopPropagation();
      const step = 0.045;
      ask('camera-drag', {
        dx: event.code === 'KeyA' ? step : event.code === 'KeyD' ? -step : 0,
        dy: event.code === 'KeyW' ? step : event.code === 'KeyS' ? -step : 0,
      });
      return true;
    }
    if ((event.code === 'KeyM' || event.code === 'Tab' || event.code === 'Escape') && facts.canStepIntoWorld) {
      event.preventDefault();
      event.stopPropagation();
      if (event.repeat) return true;
      ask('close');
      return true;
    }
    return false;
  };

  const attachKey = options.handleKeyboard !== false;
  const onDocKeyDown = (event: KeyboardEvent): void => {
    if (!facts) return;
    handleKey(event);
  };
  if (attachKey) doc.addEventListener('keydown', onDocKeyDown);
  const onWindowBlur = (): void => onPointerCancel();
  view?.addEventListener('blur', onWindowBlur);

  const syncRouteSvg = (line: SVGElement, dot: SVGElement, route: TravelRouteFacts | null): void => {
    if (!route || !route.screenPoints || route.screenPoints.length < 2) {
      line.setAttribute('points', '');
      line.style.display = 'none';
      dot.style.display = 'none';
      return;
    }
    line.setAttribute('points', pointsAttr(route.screenPoints));
    line.style.display = '';
    const last = route.screenPoints[route.screenPoints.length - 1]!;
    dot.setAttribute('cx', (last.x * 1000).toFixed(1));
    dot.setAttribute('cy', (last.y * 1000).toFixed(1));
    dot.style.display = '';
  };

  const syncSpeedOptions = (now: TravelFacts): void => {
    const keep = new Set<string>();
    for (let i = 0; i < now.timeOptions.length; i++) {
      const opt = now.timeOptions[i]!;
      keep.add(opt.id);
      let btn = speedBtnMap.get(opt.id);
      if (!btn) {
        btn = make('button', 'worlds-travel__chip', speedButtonsWrap);
        btn.type = 'button';
        btn.setAttribute('data-speed-id', opt.id);
        btn.addEventListener('click', () => {
          const cur = facts?.timeOptions.find((x) => x.id === opt.id);
          if (!cur) return;
          if (cur.scale > 0) lastNonZeroScale = cur.scale;
          ask('speed', { id: cur.id, value: cur.scale });
        });
        speedBtnMap.set(opt.id, btn);
      }
      setText(btn, opt.label);
      const isSelected = (opt.scale === 0 && (now.isPaused || now.timeScale === 0))
        || (opt.scale > 0 && !now.isPaused && Math.abs(now.timeScale - opt.scale) < 1e-4);
      btn.classList.toggle('is-active', isSelected);
      btn.setAttribute('aria-pressed', isSelected ? 'true' : 'false');
      if (opt.hint) btn.setAttribute('title', opt.hint);
      else btn.removeAttribute('title');
      if (speedButtonsWrap.children[i] !== btn) speedButtonsWrap.insertBefore(btn, speedButtonsWrap.children[i] ?? null);
    }
    for (const [id, btn] of speedBtnMap) {
      if (!keep.has(id)) {
        btn.remove();
        speedBtnMap.delete(id);
      }
    }
  };

  const syncPaceOptions = (now: TravelFacts): void => {
    const keep = new Set<string>();
    let activeHint = '';
    for (let i = 0; i < now.paceOptions.length; i++) {
      const opt = now.paceOptions[i]!;
      keep.add(opt.id);
      let btn = paceBtnMap.get(opt.id);
      if (!btn) {
        btn = make('button', 'worlds-travel__chip', paceButtonsWrap);
        btn.type = 'button';
        btn.setAttribute('data-pace-id', opt.id);
        btn.addEventListener('click', () => {
          const cur = facts?.paceOptions.find((x) => x.id === opt.id);
          if (cur) ask('pace', { id: cur.id, value: cur.speedFactor });
        });
        paceBtnMap.set(opt.id, btn);
      }
      setText(btn, opt.label);
      const isSelected = opt.id === now.paceId;
      btn.classList.toggle('is-active', isSelected);
      btn.setAttribute('aria-pressed', isSelected ? 'true' : 'false');
      const tip = [opt.summary, opt.costHint].filter(Boolean).join(' · ');
      if (tip) btn.setAttribute('title', tip);
      else btn.removeAttribute('title');
      if (isSelected) activeHint = tip;
      if (paceButtonsWrap.children[i] !== btn) paceButtonsWrap.insertBefore(btn, paceButtonsWrap.children[i] ?? null);
    }
    for (const [id, btn] of paceBtnMap) {
      if (!keep.has(id)) {
        btn.remove();
        paceBtnMap.delete(id);
      }
    }
    setText(paceHintEl, activeHint);
    paceHintEl.hidden = activeHint.length === 0;
  };

  const syncGauges = (gauges: readonly TravelGaugeFacts[]): void => {
    const keep = new Set<string>();
    for (let i = 0; i < gauges.length; i++) {
      const g = gauges[i]!;
      keep.add(g.id);
      let rec = gaugeMap.get(g.id);
      if (!rec) {
        const gRoot = make('div', 'worlds-travel__gauge', gaugesWrap);
        gRoot.setAttribute('data-gauge-id', g.id);
        const head = make('div', 'worlds-travel__gauge-head', gRoot);
        const labelEl = make('span', 'worlds-travel__gauge-label', head);
        const valueEl = make('span', 'worlds-travel__gauge-value', head);
        const track = make('div', 'worlds-travel__gauge-track', gRoot);
        const fillEl = make('div', 'worlds-travel__gauge-fill', track);
        rec = { root: gRoot, labelEl, valueEl, fillEl, label: '', valueText: '', width: '', tone: '', low: false, tooltip: '' };
        gaugeMap.set(g.id, rec);
      }
      const pct = g.max > 0 ? Math.min(100, Math.max(0, (g.value / g.max) * 100)) : 0;
      const width = `${pct.toFixed(1)}%`;
      const valText = g.text ?? `${Math.round(g.value)} / ${Math.round(g.max)}`;
      if (rec.label !== g.label) {
        rec.label = g.label;
        setText(rec.labelEl, g.label);
      }
      if (rec.valueText !== valText) {
        rec.valueText = valText;
        setText(rec.valueEl, valText);
      }
      if (rec.width !== width) {
        rec.width = width;
        rec.fillEl.style.width = width;
      }
      if (rec.tone !== g.tone) {
        rec.tone = g.tone;
        rec.root.setAttribute('data-tone', g.tone);
      }
      if (rec.low !== g.low) {
        rec.low = g.low;
        rec.root.classList.toggle('is-low', g.low);
      }
      const tip = g.tooltip ?? '';
      if (rec.tooltip !== tip) {
        rec.tooltip = tip;
        if (tip) rec.root.setAttribute('title', tip);
        else rec.root.removeAttribute('title');
      }
      if (gaugesWrap.children[i] !== rec.root) gaugesWrap.insertBefore(rec.root, gaugesWrap.children[i] ?? null);
    }
    for (const [id, rec] of gaugeMap) {
      if (!keep.has(id)) {
        rec.root.remove();
        gaugeMap.delete(id);
      }
    }
    gaugesWrap.hidden = gauges.length === 0;
  };

  const syncMarkers = (now: TravelFacts): void => {
    const keep = new Set<string>();
    const keepLandmarks = new Set<string>();
    let landmarkIndex = 0;

    for (let i = 0; i < now.markers.length; i++) {
      const m = now.markers[i]!;
      keep.add(m.id);

      let rec = markerMap.get(m.id);
      if (!rec) {
        const btn = make('button', 'worlds-travel__marker', markersLayer);
        btn.type = 'button';
        btn.setAttribute('data-marker-id', m.id);
        const iconEl = make('img', 'worlds-travel__marker-icon', btn);
        iconEl.setAttribute('alt', '');
        iconEl.hidden = true;
        const dotEl = make('span', 'worlds-travel__marker-dot', btn);
        const textWrap = make('span', 'worlds-travel__marker-label', btn);
        const nameEl = make('span', 'worlds-travel__marker-name', textWrap);
        const subEl = make('span', 'worlds-travel__marker-sub', textWrap);
        btn.addEventListener('click', (ev) => {
          ev.stopPropagation();
          ask('travel-marker', { id: m.id });
        });
        btn.addEventListener('pointerenter', () => ask('hover-marker', { id: m.id }));
        btn.addEventListener('pointerleave', () => ask('hover-marker'));
        rec = { root: btn, iconEl, dotEl, nameEl, subEl, kind: '', disposition: '', icon: '', name: '', sub: '' };
        markerMap.set(m.id, rec);
      }

      const visible = m.screenX !== null && m.screenY !== null
        && m.screenX >= -0.05 && m.screenX <= 1.05
        && m.screenY >= -0.05 && m.screenY <= 1.05;
      rec.root.hidden = !visible;
      if (visible) {
        rec.root.style.left = `${(m.screenX! * 100).toFixed(2)}%`;
        rec.root.style.top = `${(m.screenY! * 100).toFixed(2)}%`;
      }
      if (rec.kind !== m.kind) {
        rec.kind = m.kind;
        rec.root.setAttribute('data-kind', m.kind);
      }
      const disp = m.disposition ?? '';
      if (rec.disposition !== disp) {
        rec.disposition = disp;
        if (disp) rec.root.setAttribute('data-disposition', disp);
        else rec.root.removeAttribute('data-disposition');
      }
      const iconUrl = m.icon ?? '';
      if (rec.icon !== iconUrl) {
        rec.icon = iconUrl;
        if (iconUrl) {
          rec.iconEl.setAttribute('src', iconUrl);
          rec.iconEl.hidden = false;
          rec.dotEl.hidden = true;
        } else {
          rec.iconEl.removeAttribute('src');
          rec.iconEl.hidden = true;
          rec.dotEl.hidden = false;
        }
      }
      if (rec.name !== m.name) {
        rec.name = m.name;
        setText(rec.nameEl, m.name);
      }
      const subText = m.subtitle ?? (m.distanceMetres !== null ? formatTravelDistance(m.distanceMetres) : '');
      if (rec.sub !== subText) {
        rec.sub = subText;
        setText(rec.subEl, subText);
        rec.subEl.hidden = subText.length === 0;
      }
      rec.root.classList.toggle('is-party', m.isParty);
      rec.root.classList.toggle('is-selected', m.selected || m.id === now.selectedMarkerId);
      rec.root.classList.toggle('is-highlighted', m.highlighted);
      rec.root.classList.toggle('is-stale', m.stale);
      rec.root.disabled = !m.clickable;

      // Non-party landmarks also populate the keyboard/controller-friendly left rail.
      if (now.showLandmarks && !m.isParty) {
        keepLandmarks.add(m.id);
        let row = landmarkMap.get(m.id);
        if (!row) {
          const btn = make('button', 'worlds-travel__landmark', landmarksList);
          btn.type = 'button';
          btn.setAttribute('data-landmark-id', m.id);
          const badgeEl = make('span', 'worlds-travel__landmark-badge', btn);
          const nameEl = make('span', 'worlds-travel__landmark-name', btn);
          const distEl = make('span', 'worlds-travel__landmark-dist', btn);
          btn.addEventListener('click', () => ask('travel-marker', { id: m.id }));
          btn.addEventListener('pointerenter', () => ask('hover-marker', { id: m.id }));
          btn.addEventListener('pointerleave', () => ask('hover-marker'));
          row = { root: btn, badgeEl, nameEl, distEl, name: '', dist: '', kind: '' };
          landmarkMap.set(m.id, row);
        }
        if (row.kind !== m.kind) {
          row.kind = m.kind;
          row.root.setAttribute('data-kind', m.kind);
          setText(row.badgeEl, m.kind === 'walled-village' ? '♜' : m.kind === 'village' ? '⌂' : m.kind === 'shelter' ? '▲' : m.kind === 'bridge' ? '═' : '◆');
        }
        if (row.name !== m.name) {
          row.name = m.name;
          setText(row.nameEl, m.name);
        }
        const dText = m.distanceMetres !== null ? formatTravelDistance(m.distanceMetres) : '';
        if (row.dist !== dText) {
          row.dist = dText;
          setText(row.distEl, dText);
        }
        row.root.classList.toggle('is-selected', m.selected || m.id === now.selectedMarkerId);
        row.root.disabled = !m.clickable;
        if (landmarksList.children[landmarkIndex] !== row.root) {
          landmarksList.insertBefore(row.root, landmarksList.children[landmarkIndex] ?? null);
        }
        landmarkIndex++;
      }
    }

    for (const [id, rec] of markerMap) {
      if (!keep.has(id)) {
        rec.root.remove();
        markerMap.delete(id);
      }
    }
    for (const [id, row] of landmarkMap) {
      if (!keepLandmarks.has(id)) {
        row.root.remove();
        landmarkMap.delete(id);
      }
    }
    leftRail.hidden = !now.showLandmarks || keepLandmarks.size === 0;
  };

  const syncSpotted = (spotted: readonly TravelSpottedParty[]): void => {
    const keep = new Set<string>();
    for (let i = 0; i < spotted.length; i++) {
      const p = spotted[i]!;
      keep.add(p.id);
      let rec = spottedMap.get(p.id);
      if (!rec) {
        const card = make('article', 'worlds-travel__party-card', spottedList);
        card.setAttribute('data-party-id', p.id);
        const headEl = make('div', 'worlds-travel__party-card-head', card);
        const iconEl = make('img', 'worlds-travel__party-card-icon', headEl);
        iconEl.setAttribute('alt', '');
        iconEl.hidden = true;
        const badgeEl = make('span', 'worlds-travel__disposition-badge', headEl);
        const nameEl = make('strong', 'worlds-travel__party-card-name', headEl);
        const metaEl = make('div', 'worlds-travel__party-card-meta', card);
        const statusEl = make('div', 'worlds-travel__party-card-status', card);
        const detailEl = make('div', 'worlds-travel__party-card-detail', card);
        const actionsEl = make('div', 'worlds-travel__party-card-actions', card);
        rec = {
          root: card,
          headEl,
          iconEl,
          badgeEl,
          nameEl,
          metaEl,
          statusEl,
          detailEl,
          actionsEl,
          actionMap: new Map(),
          name: '',
          meta: '',
          status: '',
          detail: '',
          disposition: '',
          icon: '',
        };
        spottedMap.set(p.id, rec);
      }
      rec.root.classList.toggle('is-stale', p.stale);
      if (rec.disposition !== p.disposition) {
        rec.disposition = p.disposition;
        rec.root.setAttribute('data-disposition', p.disposition);
        rec.badgeEl.setAttribute('data-disposition', p.disposition);
        setText(rec.badgeEl, `${dispositionSymbol(p.disposition)} ${p.disposition}`);
      }
      const iconUrl = p.icon ?? '';
      if (rec.icon !== iconUrl) {
        rec.icon = iconUrl;
        if (iconUrl) {
          rec.iconEl.setAttribute('src', iconUrl);
          rec.iconEl.hidden = false;
        } else {
          rec.iconEl.removeAttribute('src');
          rec.iconEl.hidden = true;
        }
      }
      if (rec.name !== p.name) {
        rec.name = p.name;
        setText(rec.nameEl, p.name);
      }
      const metaText = `${formatTravelDistance(p.distanceMetres)} ${p.bearing}${p.stale ? ` · ${labels.stale}` : ''}`;
      if (rec.meta !== metaText) {
        rec.meta = metaText;
        setText(rec.metaEl, metaText);
      }
      if (rec.status !== p.status) {
        rec.status = p.status;
        setText(rec.statusEl, p.status);
      }
      const det = p.detail ?? '';
      if (rec.detail !== det) {
        rec.detail = det;
        setText(rec.detailEl, det);
        rec.detailEl.hidden = det.length === 0;
      }

      const keepActs = new Set<string>();
      for (let aIdx = 0; aIdx < p.actions.length; aIdx++) {
        const act = p.actions[aIdx]!;
        keepActs.add(act.id);
        let btn = rec.actionMap.get(act.id);
        if (!btn) {
          btn = make('button', 'worlds-travel__mini-btn', rec.actionsEl);
          btn.type = 'button';
          btn.setAttribute('data-action-id', act.id);
          btn.addEventListener('click', () => ask('party-action', { id: p.id, action: act.id }));
          rec.actionMap.set(act.id, btn);
        }
        setText(btn, act.label);
        btn.disabled = !act.enabled;
        btn.setAttribute('data-tone', act.tone ?? 'default');
        const tip = act.reason || act.hint || '';
        if (tip) btn.setAttribute('title', tip);
        else btn.removeAttribute('title');
        if (rec.actionsEl.children[aIdx] !== btn) rec.actionsEl.insertBefore(btn, rec.actionsEl.children[aIdx] ?? null);
      }
      for (const [aid, btn] of rec.actionMap) {
        if (!keepActs.has(aid)) {
          btn.remove();
          rec.actionMap.delete(aid);
        }
      }
      rec.actionsEl.hidden = p.actions.length === 0;

      if (spottedList.children[i] !== rec.root) spottedList.insertBefore(rec.root, spottedList.children[i] ?? null);
    }
    for (const [id, rec] of spottedMap) {
      if (!keep.has(id)) {
        rec.root.remove();
        spottedMap.delete(id);
      }
    }
    noSpottedEl.hidden = spotted.length > 0;
  };

  const syncRouteCard = (now: TravelFacts): void => {
    const shown = now.hoverRoute ?? now.activeRoute;
    const isIdle = !shown;
    routeHead.hidden = isIdle;
    routeStatsEl.hidden = isIdle;
    routeCostsEl.hidden = isIdle || shown.costs.length === 0;
    routeProgressWrap.hidden = !shown || shown.isPreview;
    routeIdleEl.hidden = !isIdle;

    if (shown) {
      setText(routeKindEl, shown.isPreview ? labels.previewRoute : labels.activeRoute);
      routeKindEl.classList.toggle('is-preview', shown.isPreview);
      setText(routeDestEl, shown.destination);
      setText(routeDistEl, `${labels.distance}: ${formatTravelDistance(shown.distanceMetres)}`);
      setText(routeEtaEl, `${labels.eta}: ${formatTravelDuration(shown.estimatedHours)}`);
      setText(routeTerrainEl, formatFactor(labels.terrain, shown.terrainFactor));
      setText(routeWeatherEl, formatFactor(labels.weather, shown.weatherFactor));
      const cond = shown.conditionNote ?? '';
      setText(routeCondEl, cond);
      routeCondEl.hidden = cond.length === 0;
      const costText = shown.costs.map((c) => `${c.kind} ${Math.round(c.amount * 10) / 10}`).join(' · ');
      setText(routeCostsEl, costText ? `${labels.costs}: ${costText}` : '');
      routeProgressFill.style.width = `${(Math.min(1, Math.max(0, shown.progressShare)) * 100).toFixed(1)}%`;
    }

    const refusalText = shown?.refusal || now.refusal || '';
    setText(routeRefusalEl, refusalText);
    routeRefusalEl.hidden = refusalText.length === 0;
  };

  const syncEncounter = (enc: TravelEncounterFacts | null): void => {
    encounterScrim.hidden = enc === null;
    if (!enc) {
      lastEncounterId = '';
      return;
    }
    encounterCard.classList.toggle('is-forced', enc.forced);
    encounterCard.setAttribute('data-disposition', enc.disposition);
    encounterCard.setAttribute('aria-label', enc.title);
    setText(encounterBadge, enc.forced ? `${dispositionSymbol(enc.disposition)} ${labels.forcedBadge}` : `${dispositionSymbol(enc.disposition)} ${enc.disposition}`);
    encounterBadge.setAttribute('data-disposition', enc.disposition);
    setText(encounterTitle, enc.title);
    setText(encounterSpeaker, enc.speaker ?? '');
    encounterSpeaker.hidden = !enc.speaker;
    setText(encounterDist, enc.distanceLabel ?? '');
    encounterDist.hidden = !enc.distanceLabel;
    setText(encounterSummary, enc.summary);
    setText(encounterNote, enc.bannerNote ?? '');
    encounterNote.hidden = !enc.bannerNote;
    if (enc.icon) {
      encounterIcon.setAttribute('src', enc.icon);
      encounterIcon.hidden = false;
    } else {
      encounterIcon.removeAttribute('src');
      encounterIcon.hidden = true;
    }

    if (lastEncounterId !== enc.id) {
      lastEncounterId = enc.id;
      for (const btn of encounterBtnMap.values()) btn.remove();
      encounterBtnMap.clear();
    }
    const keep = new Set<string>();
    for (let i = 0; i < enc.actions.length; i++) {
      const act = enc.actions[i]!;
      keep.add(act.id);
      let btn = encounterBtnMap.get(act.id);
      if (!btn) {
        btn = make('button', 'worlds-travel__encounter-btn', encounterActions);
        btn.type = 'button';
        btn.setAttribute('data-action-id', act.id);
        btn.addEventListener('click', () => ask('encounter-action', { id: enc.id, action: act.id }));
        encounterBtnMap.set(act.id, btn);
      }
      const keyPrefix = i < 9 ? `[${i + 1}] ` : '';
      setText(btn, `${keyPrefix}${act.label}`);
      btn.disabled = !act.enabled;
      btn.setAttribute('data-tone', act.tone ?? 'default');
      const tip = act.reason || act.hint || '';
      if (tip) btn.setAttribute('title', tip);
      else btn.removeAttribute('title');
      if (encounterActions.children[i] !== btn) encounterActions.insertBefore(btn, encounterActions.children[i] ?? null);
    }
    for (const [aid, btn] of encounterBtnMap) {
      if (!keep.has(aid)) {
        btn.remove();
        encounterBtnMap.delete(aid);
      }
    }
  };

  return {
    element,
    show(now) {
      const wasOpen = facts !== null;
      facts = now;
      if (now === null) {
        if (!element.hidden) element.hidden = true;
        onPointerCancel();
        encounterScrim.hidden = true;
        if (wasOpen) options.opened?.(false);
        return;
      }
      if (element.hidden) element.hidden = false;
      if (!wasOpen) options.opened?.(true);
      if (now.timeScale > 0) lastNonZeroScale = now.timeScale;

      element.setAttribute('data-phase', now.phase);
      setText(titleEl, now.title);
      setText(regionEl, now.region);
      regionEl.hidden = now.region.length === 0;
      setText(dayEl, now.dayLabel);
      dayEl.hidden = now.dayLabel.length === 0;
      setText(timeEl, now.timeLabel);
      timeEl.hidden = now.timeLabel.length === 0;
      setText(weatherEl, now.weatherLabel);
      weatherEl.hidden = now.weatherLabel.length === 0;
      setText(partyStatusEl, now.partyStatus);
      partyStatusEl.hidden = now.partyStatus.length === 0;

      syncSpeedOptions(now);
      syncPaceOptions(now);
      syncGauges(now.gauges);

      syncRouteSvg(activeRouteLine, activeGoalDot, now.activeRoute);
      syncRouteSvg(hoverRouteLine, hoverGoalDot, now.hoverRoute);

      const showParty = now.partyScreenX !== null && now.partyScreenY !== null
        && now.partyScreenX >= -0.05 && now.partyScreenX <= 1.05
        && now.partyScreenY >= -0.05 && now.partyScreenY <= 1.05;
      partyPin.hidden = !showParty;
      if (showParty) {
        partyPin.style.left = `${(now.partyScreenX! * 100).toFixed(2)}%`;
        partyPin.style.top = `${(now.partyScreenY! * 100).toFixed(2)}%`;
        partyArrow.style.transform = `rotate(${now.headingDegrees.toFixed(1)}deg)`;
        if (now.partyIcon) {
          partyIcon.setAttribute('src', now.partyIcon);
          partyIcon.hidden = false;
        } else {
          partyIcon.removeAttribute('src');
          partyIcon.hidden = true;
        }
        setText(partyLabel, now.partyName);
      }

      syncMarkers(now);
      syncSpotted(now.spotted);
      syncRouteCard(now);

      setText(haltBtn, now.phase === 'moving' ? labels.halt : labels.resume);
      haltBtn.hidden = !now.canHaltOrResume;
      setText(campBtn, now.campLabel);
      campBtn.disabled = !now.canCamp;
      setText(stepInBtn, now.stepIntoWorldLabel);
      stepInBtn.disabled = !now.canStepIntoWorld;

      setText(statusLine, now.statusMessage);
      statusLine.hidden = now.statusMessage.length === 0;
      setText(keysEl, now.keysHelp);
      keysEl.hidden = now.keysHelp.length === 0;

      syncEncounter(now.encounter);
    },
    handleKey,
    back() {
      if (!facts) return false;
      if (facts.encounter) {
        if (!facts.encounter.forced) {
          ask('encounter-action', { id: facts.encounter.id, action: 'dismiss' });
        }
        return true;
      }
      if (facts.canStepIntoWorld) {
        ask('close');
        return true;
      }
      return false;
    },
    dispose() {
      onPointerCancel();
      if (attachKey) doc.removeEventListener('keydown', onDocKeyDown);
      view?.removeEventListener('blur', onWindowBlur);
      speedBtnMap.clear();
      paceBtnMap.clear();
      gaugeMap.clear();
      markerMap.clear();
      landmarkMap.clear();
      spottedMap.clear();
      encounterBtnMap.clear();
      element.remove();
    },
  };
}
