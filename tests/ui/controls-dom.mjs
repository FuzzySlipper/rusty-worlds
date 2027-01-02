/**
 * Lightweight DOM harness for testing `src/ui/` controls in Node without external dependencies.
 * Supports element trees, capture/bubble event dispatch, focus/activeElement, `<dialog>`, `<select>`,
 * `<option>`, `<optgroup>`, `<input>`, `ResizeObserver`, `MutationObserver`, and controller input ports.
 */
export class ControlElement {
  tagName;
  ownerDocument;
  parentElement = null;
  children = [];
  attributes = {};
  style = {};
  hidden = false;
  disabled = false;
  readOnly = false;
  textContent = '';
  title = '';
  value = '';
  type = '';
  min = '';
  max = '';
  step = '';
  inputMode = '';
  tabIndex = -1;
  label = '';
  multiple = false;
  size = 0;
  open = false;
  clientHeight = 0;
  scrollHeight = 0;
  scrollTop = 0;
  captured = null;
  box = { left: 0, top: 0, width: 0, height: 0, right: 0, bottom: 0 };
  #listeners = new Map();
  #classes = new Set();
  #selectedIndex = -1;
  #labels = [];

  constructor(document, tag = 'div') {
    this.ownerDocument = document;
    this.tagName = String(tag).toUpperCase();
    if (this.tagName === 'BUTTON' || this.tagName === 'INPUT' || this.tagName === 'SELECT') {
      this.tabIndex = 0;
    }
    this.classList = {
      add: (...names) => {
        for (const name of names) if (name) this.#classes.add(name);
      },
      remove: (...names) => {
        for (const name of names) this.#classes.delete(name);
      },
      contains: (name) => this.#classes.has(name),
      toggle: (name, force) => {
        const on = force === undefined ? !this.#classes.has(name) : Boolean(force);
        if (on) this.#classes.add(name);
        else this.#classes.delete(name);
        return on;
      },
    };
    Object.defineProperty(this, 'className', {
      get: () => [...this.#classes].join(' '),
      set: (value) => {
        this.#classes.clear();
        for (const name of String(value).split(/\s+/)) if (name) this.#classes.add(name);
      },
    });
  }

  get isConnected() {
    let cur = this;
    while (cur.parentElement) cur = cur.parentElement;
    return cur === this.ownerDocument.documentElement || cur === this.ownerDocument.body;
  }

  get labels() {
    return this.#labels;
  }

  set labels(value) {
    this.#labels = value;
  }

  get options() {
    if (this.tagName !== 'SELECT') return [];
    const list = [];
    for (const child of this.children) {
      if (child.tagName === 'OPTGROUP') {
        for (const nested of child.children) {
          if (nested.tagName === 'OPTION') list.push(nested);
        }
      } else if (child.tagName === 'OPTION') {
        list.push(child);
      }
    }
    list.forEach((opt, idx) => { opt.index = idx; });
    return list;
  }

  get selectedIndex() {
    if (this.tagName !== 'SELECT') return -1;
    const opts = this.options;
    if (opts.length === 0) return -1;
    if (this.#selectedIndex < 0) return 0;
    return Math.min(this.#selectedIndex, opts.length - 1);
  }

  set selectedIndex(value) {
    this.#selectedIndex = value;
    const opts = this.options;
    if (opts[value]) this.value = opts[value].value;
  }

  append(...nodes) {
    for (const node of nodes) {
      if (node.parentElement) node.remove();
      node.parentElement = this;
      this.children.push(node);
    }
    this.ownerDocument._notifyMutations('childList', this);
  }

  replaceChildren(...nodes) {
    for (const old of this.children) old.parentElement = null;
    this.children = [];
    this.append(...nodes);
  }

  remove() {
    if (!this.parentElement) return;
    const parent = this.parentElement;
    parent.children = parent.children.filter((child) => child !== this);
    this.parentElement = null;
    this.ownerDocument._notifyMutations('childList', parent);
  }

  contains(other) {
    for (let cur = other; cur; cur = cur.parentElement) {
      if (cur === this) return true;
    }
    return false;
  }

  setAttribute(name, value) {
    const text = String(value);
    this.attributes[name] = text;
    if (name === 'class') this.className = text;
    if (name === 'hidden') this.hidden = true;
    this.ownerDocument._notifyMutations('attributes', this, name);
  }

  getAttribute(name) {
    if (name === 'hidden' && this.hidden) return '';
    return name in this.attributes ? this.attributes[name] : null;
  }

  hasAttribute(name) {
    return this.getAttribute(name) !== null;
  }

  removeAttribute(name) {
    delete this.attributes[name];
    if (name === 'hidden') this.hidden = false;
    this.ownerDocument._notifyMutations('attributes', this, name);
  }

  matches(selector) {
    if (selector === 'select') return this.tagName === 'SELECT';
    if (selector === 'dialog') return this.tagName === 'DIALOG';
    if (selector === 'dialog[open]') return this.tagName === 'DIALOG' && this.open;
    if (selector === '[hidden]') return this.hidden || 'hidden' in this.attributes;
    const attrEq = /^\[([^=\]]+)="([^"]*)"\]$/.exec(selector);
    if (attrEq) return this.getAttribute(attrEq[1]) === attrEq[2];
    const attrHas = /^\[([^\]]+)\]$/.exec(selector);
    if (attrHas) return this.getAttribute(attrHas[1]) !== null;
    if (selector.startsWith('.')) return this.classList.contains(selector.slice(1));
    return this.tagName === selector.toUpperCase();
  }

  closest(selector) {
    for (let cur = this; cur; cur = cur.parentElement) {
      if (cur.matches(selector)) return cur;
    }
    return null;
  }

  querySelectorAll(selector) {
    const out = [];
    const walk = (node) => {
      for (const child of node.children) {
        if (child.matches(selector)) out.push(child);
        walk(child);
      }
    };
    walk(this);
    return out;
  }

  querySelector(selector) {
    return this.querySelectorAll(selector)[0] ?? null;
  }

  focus() {
    this.ownerDocument.activeElement = this;
  }

  blur() {
    if (this.ownerDocument.activeElement === this) this.ownerDocument.activeElement = null;
  }

  showModal() {
    this.open = true;
  }

  close() {
    if (!this.open) return;
    this.open = false;
    this.dispatchEvent(new this.ownerDocument.defaultView.Event('close'));
  }

  getBoundingClientRect() {
    return {
      ...this.box,
      right: this.box.right || this.box.left + this.box.width,
      bottom: this.box.bottom || this.box.top + this.box.height,
    };
  }

  setPointerCapture(id) {
    this.captured = id;
  }

  releasePointerCapture(id) {
    if (this.captured === id) this.captured = null;
  }

  addEventListener(type, fn, opts) {
    const capture = typeof opts === 'boolean' ? opts : Boolean(opts?.capture);
    const key = `${type}:${capture ? 'c' : 'b'}`;
    if (!this.#listeners.has(key)) this.#listeners.set(key, []);
    this.#listeners.get(key).push(fn);
  }

  removeEventListener(type, fn, opts) {
    const capture = typeof opts === 'boolean' ? opts : Boolean(opts?.capture);
    const key = `${type}:${capture ? 'c' : 'b'}`;
    const list = this.#listeners.get(key);
    if (!list) return;
    this.#listeners.set(key, list.filter((one) => one !== fn));
  }

  _handlers(type, capture) {
    return [...(this.#listeners.get(`${type}:${capture ? 'c' : 'b'}`) ?? [])];
  }

  dispatchEvent(event) {
    return this.ownerDocument._dispatch(this, event);
  }

  click(extra = {}) {
    const event = makeEvent('click', { bubbles: true, cancelable: true, button: 0, detail: 1, ...extra });
    return this.dispatchEvent(event);
  }
}

export function makeEvent(type, props = {}) {
  let defaultPrevented = false;
  let stopped = false;
  let stoppedImmediate = false;
  return {
    type,
    bubbles: Boolean(props.bubbles),
    cancelable: props.cancelable ?? true,
    button: 0,
    buttons: 0,
    detail: 0,
    clientX: 0,
    clientY: 0,
    pointerId: 1,
    key: '',
    code: '',
    ctrlKey: false,
    altKey: false,
    metaKey: false,
    shiftKey: false,
    repeat: false,
    relatedTarget: null,
    target: null,
    currentTarget: null,
    ...props,
    get defaultPrevented() { return defaultPrevented; },
    preventDefault() { defaultPrevented = true; },
    stopPropagation() { stopped = true; },
    stopImmediatePropagation() { stopped = true; stoppedImmediate = true; },
    get _stopped() { return stopped; },
    get _stoppedImmediate() { return stoppedImmediate; },
  };
}

export function createDom({ innerWidth = 1280, innerHeight = 720, rootFontSize = 16 } = {}) {
  const docListeners = new Map();
  const winListeners = new Map();
  const mutationObservers = new Set();
  const resizeObservers = new Set();

  const addMap = (map) => (type, fn, opts) => {
    const capture = typeof opts === 'boolean' ? opts : Boolean(opts?.capture);
    const key = `${type}:${capture ? 'c' : 'b'}`;
    if (!map.has(key)) map.set(key, []);
    map.get(key).push(fn);
  };
  const removeMap = (map) => (type, fn, opts) => {
    const capture = typeof opts === 'boolean' ? opts : Boolean(opts?.capture);
    const key = `${type}:${capture ? 'c' : 'b'}`;
    const list = map.get(key);
    if (!list) return;
    map.set(key, list.filter((one) => one !== fn));
  };

  class MockEvent {
    constructor(type, init = {}) {
      Object.assign(this, makeEvent(type, { bubbles: Boolean(init.bubbles), cancelable: Boolean(init.cancelable) }));
    }
  }

  class MockMutationObserver {
    #cb;
    #targets = [];
    constructor(cb) { this.#cb = cb; }
    observe(target, opts = {}) {
      this.#targets.push({ target, opts });
      mutationObservers.add(this);
    }
    disconnect() {
      this.#targets = [];
      mutationObservers.delete(this);
    }
    _check(kind, target, attrName) {
      for (const entry of this.#targets) {
        const matchNode = entry.target === target || (entry.opts.subtree && entry.target.contains(target));
        if (!matchNode) continue;
        if (kind === 'attributes' && entry.opts.attributes) {
          if (!entry.opts.attributeFilter || entry.opts.attributeFilter.includes(attrName)) {
            this.#cb([{ type: 'attributes', target, attributeName: attrName }], this);
            return;
          }
        }
        if (kind === 'childList' && entry.opts.childList) {
          this.#cb([{ type: 'childList', target }], this);
          return;
        }
      }
    }
  }

  class MockResizeObserver {
    #cb;
    #targets = new Set();
    constructor(cb) { this.#cb = cb; }
    observe(target) {
      this.#targets.add(target);
      resizeObservers.add(this);
    }
    disconnect() {
      this.#targets.clear();
      resizeObservers.delete(this);
    }
    _trigger(target) {
      if (this.#targets.has(target)) this.#cb([{ target }], this);
    }
  }

  const window = {
    innerWidth,
    innerHeight,
    Event: MockEvent,
    MutationObserver: MockMutationObserver,
    ResizeObserver: MockResizeObserver,
    getComputedStyle: () => ({ fontSize: `${rootFontSize}px` }),
    addEventListener: addMap(winListeners),
    removeEventListener: removeMap(winListeners),
    dispatchEvent(event) {
      for (const fn of [...(winListeners.get(`${event.type}:b`) ?? [])]) fn(event);
    },
    triggerResize(target) {
      for (const obs of [...resizeObservers]) obs._trigger(target);
    },
  };

  const document = {
    defaultView: window,
    activeElement: null,
    documentElement: null,
    body: null,
    createElement(tag) {
      return new ControlElement(document, tag);
    },
    createElementNS(_ns, tag) {
      return new ControlElement(document, tag);
    },
    addEventListener: addMap(docListeners),
    removeEventListener: removeMap(docListeners),
    _notifyMutations(kind, target, attrName) {
      for (const obs of [...mutationObservers]) obs._check(kind, target, attrName);
    },
    _dispatch(target, event) {
      event.target = target;
      const chain = [];
      for (let cur = target; cur; cur = cur.parentElement) chain.push(cur);
      const ancestors = chain.slice().reverse();

      // Capture phase: document -> ancestors (including target)
      for (const fn of [...(docListeners.get(`${event.type}:c`) ?? [])]) {
        event.currentTarget = document;
        fn(event);
        if (event._stoppedImmediate) break;
      }
      if (!event._stopped) {
        for (const node of ancestors) {
          for (const fn of node._handlers(event.type, true)) {
            event.currentTarget = node;
            fn(event);
            if (event._stoppedImmediate) break;
          }
          if (event._stopped) break;
        }
      }
      // Target + bubble phase
      if (!event._stopped) {
        for (let i = 0; i < chain.length; i++) {
          const node = chain[i];
          if (i > 0 && !event.bubbles) break;
          for (const fn of node._handlers(event.type, false)) {
            event.currentTarget = node;
            fn(event);
            if (event._stoppedImmediate) break;
          }
          if (event._stopped) break;
        }
      }
      if (!event._stopped && event.bubbles) {
        for (const fn of [...(docListeners.get(`${event.type}:b`) ?? [])]) {
          event.currentTarget = document;
          fn(event);
          if (event._stoppedImmediate) break;
        }
      }
      return !event.defaultPrevented;
    },
    listenerCount(type, capture = true) {
      return (docListeners.get(`${type}:${capture ? 'c' : 'b'}`) ?? []).length;
    },
  };

  document.documentElement = document.createElement('html');
  document.body = document.createElement('body');
  document.documentElement.append(document.body);

  return { window, document, body: document.body, mutationObservers, resizeObservers };
}

export function createControllerPort() {
  const subscribers = new Set();
  return {
    subscribe(fn) {
      subscribers.add(fn);
      return () => subscribers.delete(fn);
    },
    press(button) {
      for (const fn of [...subscribers]) fn({ fact: { kind: 'controller-button', button, edge: 'pressed' } });
    },
    release(button) {
      for (const fn of [...subscribers]) fn({ fact: { kind: 'controller-button', button, edge: 'released' } });
    },
    get count() {
      return subscribers.size;
    },
  };
}
