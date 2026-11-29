#!/usr/bin/env node
// The palette is automatic: light during the reader's local day, dark overnight. These cases pin
// the two boundaries and the timer that lands on them, with no DOM and no ambient clock.
// Run with `npm test`.
import assert from 'node:assert/strict';
import test from 'node:test';
import {
  LIGHT_END_HOUR,
  LIGHT_START_HOUR,
  millisecondsUntilThemeChange,
  themeForTime,
} from '../theme.ts';

const at = (hour: number, minute = 0, second = 0, millisecond = 0) =>
  new Date(2026, 0, 15, hour, minute, second, millisecond);

test('the light palette runs from 06:00 to 18:00 and dark owns the rest of the day', () => {
  assert.equal(LIGHT_START_HOUR, 6);
  assert.equal(LIGHT_END_HOUR, 18);

  assert.equal(themeForTime(at(0)), 'dark');
  assert.equal(themeForTime(at(5, 59, 59, 999)), 'dark');
  assert.equal(themeForTime(at(6)), 'light');
  assert.equal(themeForTime(at(12)), 'light');
  assert.equal(themeForTime(at(17, 59, 59, 999)), 'light');
  assert.equal(themeForTime(at(18)), 'dark');
  assert.equal(themeForTime(at(23, 59)), 'dark');
});

test('the theme timer lands on the next boundary, not a fixed poll', () => {
  const minute = 60 * 1_000;
  const hour = 60 * minute;

  // Within the light window, the next change is tonight's 18:00.
  assert.equal(millisecondsUntilThemeChange(at(6)), 12 * hour);
  assert.equal(millisecondsUntilThemeChange(at(12)), 6 * hour);
  // Within the dark window, it is tomorrow's 06:00.
  assert.equal(millisecondsUntilThemeChange(at(18)), 12 * hour);
  assert.equal(millisecondsUntilThemeChange(at(23, 30)), 6.5 * hour);
  assert.equal(millisecondsUntilThemeChange(at(5, 30)), 30 * minute);
});
