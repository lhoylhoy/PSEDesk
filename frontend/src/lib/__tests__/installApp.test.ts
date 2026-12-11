#!/usr/bin/env node
// Installing the desk: one of four offers per browser, and a service worker that registers only
// from a built, secure bundle. No DOM, no navigator, no network — the browser is passed in.
// Run with `npm test`.
import assert from 'node:assert/strict';
import test from 'node:test';
import {
  describeInstallOffer,
  isIosDevice,
  isStandaloneDisplay,
  shouldRegisterServiceWorker,
} from '../installApp.ts';

const signals = (overrides: Partial<Parameters<typeof describeInstallOffer>[0]> = {}) => ({
  standalone: false,
  canPrompt: false,
  ios: false,
  ...overrides,
});

test('an installed app is recognised by either standalone signal', () => {
  assert.equal(isStandaloneDisplay({ displayModeStandalone: false, navigatorStandalone: false }), false);
  assert.equal(isStandaloneDisplay({ displayModeStandalone: true, navigatorStandalone: false }), true);
  // iOS Safari reports only its own flag, so display-mode alone would miss it.
  assert.equal(isStandaloneDisplay({ displayModeStandalone: false, navigatorStandalone: true }), true);
});

test('the install offer resolves installed, then prompt, then iOS instructions, then nothing', () => {
  assert.equal(describeInstallOffer(signals({ standalone: true, canPrompt: true })), 'installed');
  assert.equal(describeInstallOffer(signals({ canPrompt: true, ios: true })), 'prompt');
  assert.equal(describeInstallOffer(signals({ ios: true })), 'ios-instructions');
  assert.equal(describeInstallOffer(signals()), 'unavailable');
});

test('iOS is detected from the user agent and from the touch-capable iPadOS desktop agent', () => {
  assert.equal(
    isIosDevice({
      platform: 'iPhone',
      userAgent: 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15',
      maxTouchPoints: 5,
    }),
    true,
  );
  // iPadOS 13+ claims a Mac; five touch points is the tell.
  assert.equal(
    isIosDevice({
      platform: 'MacIntel',
      userAgent: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15',
      maxTouchPoints: 5,
    }),
    true,
  );
  // A real Mac has no touch screen, and Android is not iOS.
  assert.equal(
    isIosDevice({
      platform: 'MacIntel',
      userAgent: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)',
      maxTouchPoints: 0,
    }),
    false,
  );
  assert.equal(
    isIosDevice({
      platform: 'Linux armv8l',
      userAgent: 'Mozilla/5.0 (Linux; Android 15; Pixel 9) AppleWebKit/537.36',
      maxTouchPoints: 5,
    }),
    false,
  );
});

test('the service worker registers only from a built bundle on a secure, supporting browser', () => {
  const ready = { production: true, secureContext: true, supported: true };

  assert.equal(shouldRegisterServiceWorker(ready), true);
  // A dev server must never hand its cache to the next edit.
  assert.equal(shouldRegisterServiceWorker({ ...ready, production: false }), false);
  // Installability needs a secure context; a LAN address is not one.
  assert.equal(shouldRegisterServiceWorker({ ...ready, secureContext: false }), false);
  assert.equal(shouldRegisterServiceWorker({ ...ready, supported: false }), false);
});
