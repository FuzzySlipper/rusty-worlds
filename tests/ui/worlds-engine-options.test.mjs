import test from 'node:test';
import assert from 'node:assert/strict';
import {
  buildEngineSettingsTabs,
  codeToEngineControl,
  formatEngineRangeValue,
  mouseButtonToEngineControl,
} from '../../local/ui/worlds-engine-options.js';
import { mountGameMenu } from '../../local/ui/worlds-game-menu.js';
import { createDom, makeEvent } from './controls-dom.mjs';

function makeSampleCatalogue(overrides = {}) {
  return {
    stored: true,
    presets: [
      { id: 'low', label: 'Low' },
      { id: 'medium', label: 'Medium' },
      { id: 'high', label: 'High' },
      { id: 'ultra', label: 'Ultra' },
    ],
    options: [
      {
        id: 'fov',
        label: 'Field of View',
        description: 'Horizontal camera angle.',
        tab: 'video',
        group: 'Camera',
        kind: 'range',
        min: 55,
        max: 110,
        step: 5,
        unit: '°',
        value: 75,
        gameDefault: 75,
        chosen: false,
      },
      {
        id: 'shadows',
        label: 'Shadow Quality',
        description: 'Sun and local light shadow detail.',
        tab: 'video',
        group: 'Lighting',
        kind: 'choice',
        choices: [
          { value: 'off', label: 'Off' },
          { value: 'low', label: 'Low' },
          { value: 'high', label: 'High' },
        ],
        value: 'high',
        gameDefault: 'medium',
        chosen: true,
        cost: 'High GPU',
        pending: 'Restart required',
      },
      {
        id: 'resolution',
        label: 'Resolution',
        description: 'Output window resolution.',
        tab: 'video',
        group: 'Display',
        kind: 'choice',
        choices: [
          { value: '720p', label: '1280×720' },
          { value: '900p', label: '1600×900' },
          { value: '1080p', label: '1920×1080' },
          { value: '1440p', label: '2560×1440' },
          { value: '2160p', label: '3840×2160' },
        ],
        value: '1080p',
        gameDefault: '1080p',
        chosen: false,
      },
      {
        id: 'vsync',
        label: 'Vertical Sync',
        description: 'Synchronize frames to display refresh.',
        tab: 'video',
        group: 'Display',
        kind: 'toggle',
        value: true,
        gameDefault: true,
        chosen: false,
      },
      {
        id: 'masterVolume',
        label: 'Master Volume',
        description: 'Overall sound level.',
        tab: 'sound',
        group: 'Volume',
        kind: 'range',
        min: 0,
        max: 100,
        step: 1,
        unit: '%',
        value: 80,
        gameDefault: 100,
        chosen: true,
      },
      {
        id: 'strongerContrast',
        label: 'Stronger Contrast',
        description: 'Higher contrast UI borders and text.',
        tab: 'game',
        group: 'Accessibility',
        kind: 'toggle',
        value: false,
        gameDefault: false,
        chosen: false,
      },
      {
        id: 'waveHeight',
        label: 'Wave Height',
        description: 'Island sea swell amplitude.',
        tab: 'island',
        group: 'Sea',
        kind: 'range',
        min: 0,
        max: 2,
        step: 0.25,
        unit: 'm',
        value: 1,
        gameDefault: 1,
        chosen: false,
      },
    ],
    actions: [
      {
        id: 'sprint',
        label: 'Sprint',
        group: 'Movement',
        now: {
          keys: [{ control: 'shift-left', label: 'Left Shift' }, null],
          button: { control: 'button-10', label: 'L3' },
        },
        gameDefault: {
          keys: [{ control: 'shift-left', label: 'Left Shift' }, null],
          button: { control: 'button-10', label: 'L3' },
        },
        chosen: false,
        missing: false,
        fixed: null,
        switched: false,
      },
      {
        id: 'jump',
        label: 'Jump',
        group: 'Movement',
        now: {
          keys: [{ control: 'space', label: 'Space' }, null],
          button: { control: 'button-0', label: 'A' },
        },
        gameDefault: {
          keys: [{ control: 'space', label: 'Space' }, null],
          button: { control: 'button-0', label: 'A' },
        },
        chosen: true,
        missing: false,
        fixed: null,
        switched: null,
      },
    ],
    ...overrides,
  };
}

test('codeToEngineControl, mouseButtonToEngineControl, and formatEngineRangeValue match Engine naming', () => {
  assert.equal(codeToEngineControl('KeyW'), 'key-w');
  assert.equal(codeToEngineControl('ShiftLeft'), 'shift-left');
  assert.equal(codeToEngineControl('Digit1'), 'digit-1');
  assert.equal(codeToEngineControl('ArrowUp'), 'arrow-up');
  assert.equal(codeToEngineControl('Space'), 'space');
  assert.equal(codeToEngineControl('F1'), 'f1');
  assert.equal(codeToEngineControl('F12'), 'f12');
  assert.equal(codeToEngineControl('BracketRight'), 'bracket-right');

  assert.equal(mouseButtonToEngineControl(0), 'mouse-primary');
  assert.equal(mouseButtonToEngineControl(1), 'mouse-middle');
  assert.equal(mouseButtonToEngineControl(2), 'mouse-secondary');
  assert.equal(mouseButtonToEngineControl(3), 'mouse-back');
  assert.equal(mouseButtonToEngineControl(4), 'mouse-forward');
  assert.equal(mouseButtonToEngineControl(9), null);

  assert.equal(formatEngineRangeValue(75, 5, '°'), '75°');
  assert.equal(formatEngineRangeValue(80, 1, '%'), '80%');
  assert.equal(formatEngineRangeValue(1.25, 0.25, 'm'), '1.25 m');
  assert.equal(formatEngineRangeValue(1.5, 0.5, 'x'), '1.5x');
});

test('buildEngineSettingsTabs converts presets, options, actions, natural RPG order, extra game tabs, and sends changes', async () => {
  const sent = [];
  let catalogue = makeSampleCatalogue();
  const pageOptions = {
    catalogue: () => catalogue,
    change: async (req) => {
      sent.push(req);
      return catalogue;
    },
    refresh: async () => {},
  };

  const tabs = buildEngineSettingsTabs(pageOptions, {
    appendToTab: {
      gameplay: [
        { kind: 'info', id: 'build', label: 'Build', value: 'Crossroads Dev' },
      ],
    },
    extraTabs: [
      {
        id: 'accessibility',
        label: 'Accessibility',
        items: [
          { kind: 'toggle', id: 'reduceMotion', label: 'Reduce Motion', value: false, onChange: () => {} },
        ],
      },
    ],
  });

  // Natural RPG order: Graphics -> Audio -> Controls -> Gameplay -> Accessibility -> extra Engine tab ('Island')
  assert.deepEqual(tabs.map((t) => t.id), ['graphics', 'audio', 'controls', 'gameplay', 'accessibility', 'island']);
  assert.deepEqual(tabs.map((t) => t.label), ['Graphics', 'Audio', 'Controls', 'Gameplay', 'Accessibility', 'Island']);

  const graphics = tabs[0];
  assert.equal(graphics.items[0].kind, 'presets');
  assert.equal(graphics.items[0].presets.length, 4);
  graphics.items[0].onSelect('high');
  assert.deepEqual(sent.pop(), { preset: 'high' });

  const fov = graphics.items.find((i) => i.id === 'fov');
  assert.equal(fov.kind, 'range');
  assert.equal(fov.format(85), '85°');
  fov.onChange(85, false);
  assert.deepEqual(sent.pop(), { choose: { id: 'fov', value: 85 } });

  // <= 4 choices -> cycler; > 4 choices -> select
  const shadows = graphics.items.find((i) => i.id === 'shadows');
  assert.equal(shadows.kind, 'cycler');
  assert.equal(shadows.cost, 'High GPU');
  assert.equal(shadows.pending, 'Restart required');
  assert.equal(shadows.modified, true);
  shadows.onChange('low');
  assert.deepEqual(sent.pop(), { choose: { id: 'shadows', value: 'low' } });
  shadows.onReset();
  assert.deepEqual(sent.pop(), { forget: 'shadows' });

  const resolution = graphics.items.find((i) => i.id === 'resolution');
  assert.equal(resolution.kind, 'select');
  assert.equal(resolution.options.length, 5);

  const vsync = graphics.items.find((i) => i.id === 'vsync');
  assert.equal(vsync.kind, 'toggle');
  vsync.onChange(false);
  assert.deepEqual(sent.pop(), { choose: { id: 'vsync', value: false } });

  // Controls tab keybinds
  const controls = tabs.find((t) => t.id === 'controls');
  assert.equal(controls.items.length, 2);
  const sprint = controls.items[0];
  assert.equal(sprint.kind, 'keybind');
  assert.equal(sprint.slots.length, 3);
  assert.equal(sprint.switched, false);
  sprint.onBind(0, 'key-e', false);
  assert.deepEqual(sent.pop(), { bind: { action: 'sprint', slot: 0, control: 'key-e' } });
  sprint.onUnbind('shift-left');
  assert.deepEqual(sent.pop(), { unbind: { action: 'sprint', control: 'shift-left' } });
  sprint.onSwitch(true);
  assert.deepEqual(sent.pop(), { switch: { action: 'sprint', switched: true } });

  // Reset All Controls on controls tab
  controls.onReset();
  assert.deepEqual(sent.pop(), { forgetKeys: ['sprint', 'jump'] });

  // Gameplay tab has merged appendToTab item
  const gameplay = tabs.find((t) => t.id === 'gameplay');
  assert.ok(gameplay.items.some((i) => i.id === 'build'));
});

test('buildEngineSettingsTabs surfaces Swap / Take / Cancel clash actions and wires them inside mountGameMenu', () => {
  const sent = [];
  let dismissed = 0;
  const catalogue = makeSampleCatalogue({
    clash: {
      action: 'sprint',
      slot: 0,
      control: 'space',
      label: 'Space',
      holders: [{ id: 'jump', label: 'Jump' }],
      swap: 'Left Shift',
    },
  });
  const pageOptions = {
    catalogue: () => catalogue,
    change: async (req) => {
      sent.push(req);
      return catalogue;
    },
    refresh: async () => {},
  };

  const tabs = buildEngineSettingsTabs(pageOptions, {
    onDismissClash: () => { dismissed++; },
  });
  const controls = tabs.find((t) => t.id === 'controls');
  assert.ok(controls.clash);
  assert.ok(controls.clash.message.includes('Space'));
  assert.ok(controls.clash.message.includes('Jump'));
  assert.equal(controls.clash.actions.length, 3);

  const { document, body: root } = createDom();
  const menu = mountGameMenu(root, {
    initialState: { settingsTabs: tabs },
  });
  menu.open('settings', 'controls');

  const banner = menu.element.querySelector('.worlds-keybind-clash');
  assert.ok(banner);
  const buttons = banner.querySelectorAll('button');
  assert.equal(buttons.length, 3);

  // Swap button
  document._dispatch(buttons[0], makeEvent('click', { bubbles: true }));
  assert.deepEqual(sent.pop(), {
    bind: { action: 'sprint', slot: 0, control: 'space', clash: 'swap' },
  });

  // Take button
  document._dispatch(buttons[1], makeEvent('click', { bubbles: true }));
  assert.deepEqual(sent.pop(), {
    bind: { action: 'sprint', slot: 0, control: 'space', clash: 'take' },
  });

  // Cancel button
  document._dispatch(buttons[2], makeEvent('click', { bubbles: true }));
  assert.equal(dismissed, 1);

  menu.dispose();
});
