/** As much of a browser's page as the parts of Worlds touch, which goes on to the element around it until somebody stops it. */
export class Part {
  hidden = false; textContent = ''; title = ''; value = ''; focused = false; children = []; parentElement = null; listeners = {}; attributes = {}; style = {}; captured = null; box = { left: 0, top: 0, width: 0, height: 0 }; clientHeight = 0; scrollHeight = 0; scrollTop = 0;
  constructor(document) {
    this.ownerDocument = document;
    const names = new Set();
    this.classList = { add: (...xs) => { for (const x of xs) if (x) names.add(x); }, contains: (name) => names.has(name), remove: (...xs) => { for (const x of xs) names.delete(x); }, toggle: (name, on) => (on === undefined ? (names.has(name) ? (names.delete(name), false) : (names.add(name), true)) : (on ? names.add(name) : names.delete(name), Boolean(on))) };
    Object.defineProperty(this, 'className', { set: (text) => { names.clear(); for (const name of text.split(' ')) if (name) names.add(name); }, get: () => [...names].join(' ') });
  }
  append(...parts) { for (const part of parts) { part.parentElement = this; this.children.push(part); } }
  replaceChildren(...parts) { for (const one of this.children) one.parentElement = null; this.children = []; this.append(...parts); }
  /** Puts one before another, or at the end, and counts how often each has been moved. */
  insertBefore(part, before) {
    if (part.parentElement) part.remove();
    part.moved = (part.moved ?? 0) + 1;
    part.parentElement = this;
    this.children.splice(before ? this.children.indexOf(before) : this.children.length, 0, part);
  }
  contains(other) { for (let one = other; one; one = one.parentElement) if (one === this) return true; return false; }
  closest() { for (let one = this; one; one = one.parentElement) if ('data-rusty-ui-interactive' in one.attributes) return one; return null; }
  remove() { this.parentElement.children = this.parentElement.children.filter((one) => one !== this); this.parentElement = null; }
  setAttribute(name, value) { this.attributes[name] = value; if (name === 'class') this.className = value; }
  getAttribute(name) { return this.attributes[name] ?? null; }
  removeAttribute(name) { delete this.attributes[name]; }
  get lastChild() { return this.children.at(-1) ?? null; }
  focus() { this.focused = true; }
  blur() { this.focused = false; }
  addEventListener(name, act) { (this.listeners[name] ??= []).push(act); }
  removeEventListener(name, act) { this.listeners[name] = (this.listeners[name] ?? []).filter((one) => one !== act); }
  getBoundingClientRect() { return this.box; }
  setPointerCapture(id) { this.captured = id; }
  hasPointerCapture(id) { return this.captured === id; }
  releasePointerCapture() { this.captured = null; }
  send(name, more = {}) {
    let stays = false;
    const event = { target: this, pointerId: 1, button: 0, buttons: 1, clientX: 0, clientY: 0, preventDefault() {}, stopPropagation() { stays = true; }, ...more };
    for (let one = this; one && !stays; one = one.parentElement) for (const act of one.listeners[name] ?? []) act(event);
  }
  find(name) { return [...(this.classList.contains(name) ? [this] : []), ...this.children.flatMap((child) => child.find(name))]; }
}

/** An empty page. What reaches the element around it is what the game's own page would hear, which then takes every held key back. */
export function page() {
  const window = { listeners: {}, addEventListener: (name, act) => { window.listeners[name] = act; }, removeEventListener: (name) => { delete window.listeners[name]; } };
  const document = { defaultView: window, under: null, listeners: {}, addEventListener: (name, act) => { document.listeners[name] = act; }, removeEventListener: (name) => { delete document.listeners[name]; }, createElement: () => new Part(document), createElementNS: () => new Part(document), elementFromPoint: () => document.under };
  const root = new Part(document), heard = [];
  for (const name of ['pointerdown', 'pointermove', 'pointerup']) root.addEventListener(name, (event) => heard.push(`${name} ${event.button}`));
  return { window, document, root, heard: () => heard.splice(0) };
}
