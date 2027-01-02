import test from 'node:test';
import assert from 'node:assert/strict';
import {
  installWorldsTheme,
  setWorldsNavigationMode,
  WORLDS_BASE_CSS,
  WORLDS_PRESET_THEMES,
  WORLDS_THEME_TOKENS,
} from '../../local/ui/worlds-theme.js';
import { createDom } from './controls-dom.mjs';

function makeCssStyle() {
  const map = new Map();
  return {
    setProperty: (k, v) => map.set(k, v),
    getPropertyValue: (k) => map.get(k) ?? '',
    removeProperty: (k) => map.delete(k),
  };
}

test('installWorldsTheme injects --worlds-* tokens, switches presets, contrast, motion, and text scale cleanly', () => {
  const { document, body: root } = createDom();
  document.documentElement.style = makeCssStyle();
  const theme = installWorldsTheme(root, { preset: 'tavern', textScale: 1.25 });

  assert.ok(theme.style.textContent.includes('--worlds-accent'));
  assert.ok(theme.style.textContent.includes('--worlds-z-cursor: 200'));
  assert.ok(WORLDS_BASE_CSS.includes('prefers-reduced-motion'));
  assert.ok(WORLDS_BASE_CSS.includes('.worlds-slider__track'));
  assert.ok(WORLDS_BASE_CSS.includes('--worlds-slider-fill'));
  assert.ok(WORLDS_BASE_CSS.includes('.worlds-hotbar.is-compact'));
  assert.ok(WORLDS_BASE_CSS.includes('.worlds-pack.is-compact-grid'));
  assert.ok(WORLDS_BASE_CSS.includes('.worlds-pack.no-marks'));
  assert.ok(WORLDS_BASE_CSS.includes('.ring-bezel'));
  assert.ok(WORLDS_BASE_CSS.includes('.ring-medallion'));
  assert.ok(WORLDS_BASE_CSS.includes('.ring-pointer'));
  assert.ok(WORLDS_BASE_CSS.includes('.worlds-ornament-divider'));
  assert.ok(WORLDS_BASE_CSS.includes('.worlds-character__portrait'));
  assert.ok(WORLDS_BASE_CSS.includes('.worlds-vitals__gauge'));
  assert.ok(WORLDS_BASE_CSS.includes('--worlds-vital-health'));
  assert.ok(WORLDS_BASE_CSS.includes('.worlds-toggle__track'));
  assert.ok(WORLDS_BASE_CSS.includes('.worlds-presets__btn'));
  assert.ok(WORLDS_BASE_CSS.includes('.worlds-keybind__slot'));
  assert.ok(WORLDS_BASE_CSS.includes('.worlds-setting-meta__badge'));
  assert.ok(WORLDS_BASE_CSS.includes('.worlds-game-menu__group-heading'));
  assert.equal(document.documentElement.style.getPropertyValue('--worlds-accent'), WORLDS_PRESET_THEMES.tavern['--worlds-accent']);
  assert.equal(document.documentElement.style.getPropertyValue('--worlds-text-scale'), '1.25');

  theme.setPreset('stone');
  assert.equal(document.documentElement.style.getPropertyValue('--worlds-accent'), WORLDS_PRESET_THEMES.stone['--worlds-accent']);

  theme.setPreset('frontier');
  assert.equal(document.documentElement.style.getPropertyValue('--worlds-accent'), WORLDS_PRESET_THEMES.frontier['--worlds-accent']);

  theme.setContrast('high');
  theme.setMotion('reduced');
  assert.equal(document.documentElement.getAttribute('data-worlds-contrast'), 'high');
  assert.equal(document.documentElement.getAttribute('data-worlds-motion'), 'reduced');

  theme.setTextScale(5);
  assert.equal(document.documentElement.style.getPropertyValue('--worlds-text-scale'), '1.6');
  theme.setTextScale(0.2);
  assert.equal(document.documentElement.style.getPropertyValue('--worlds-text-scale'), '0.8');

  theme.setTokens({ '--worlds-accent': '#123456' });
  assert.equal(document.documentElement.style.getPropertyValue('--worlds-accent'), '#123456');
  assert.notEqual(WORLDS_THEME_TOKENS['--worlds-accent'], '#123456');

  setWorldsNavigationMode(root, 'controller');
  assert.equal(root.classList.contains('keyed-navigation'), true);
  assert.equal(root.classList.contains('controller-navigation'), true);
  setWorldsNavigationMode(root, 'keyboard');
  assert.equal(root.classList.contains('keyed-navigation'), true);
  assert.equal(root.classList.contains('controller-navigation'), false);
  setWorldsNavigationMode(root, 'pointer');
  assert.equal(root.classList.contains('keyed-navigation'), false);

  theme.dispose();
  assert.equal(document.documentElement.getAttribute('data-worlds-contrast'), null);
  assert.equal(document.documentElement.getAttribute('data-worlds-motion'), null);
  assert.equal(root.classList.contains('keyed-navigation'), false);
});
