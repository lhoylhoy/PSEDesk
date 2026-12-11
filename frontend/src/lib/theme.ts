import { useEffect, useState } from 'react';

/**
 * Colour theme for the terminal — automatic, from the reader's own clock.
 *
 * Light from 06:00 until 18:00 local time, dark from 18:00 until 06:00: the trading day reads
 * on the pale palette and a desk opened before the open or after the close reads as a night
 * terminal. There is no switch and no stored choice; both palettes are CSS custom properties on
 * `:root[data-theme=…]`, so one attribute repaints the whole app and the server payload never
 * changes.
 *
 * The two boundaries are duplicated in the dependency-free pre-paint script `public/boot-theme.js`
 * (it has to run before this module loads) — change both together.
 */
export type ThemeMode = 'light' | 'dark';

export const THEME_ATTRIBUTE = 'data-theme';

/** Local hours (0–23): light on `[LIGHT_START_HOUR, LIGHT_END_HOUR)`, dark otherwise. */
export const LIGHT_START_HOUR = 6;
export const LIGHT_END_HOUR = 18;

/** Browser chrome colours, matched to `ink-950` in both palettes. */
const THEME_COLORS: Record<ThemeMode, string> = {
  light: '#f3f6fb',
  dark: '#05080d',
};

/** The palette for a moment in the reader's local day. */
export function themeForTime(now: Date): ThemeMode {
  const hour = now.getHours();
  return hour >= LIGHT_START_HOUR && hour < LIGHT_END_HOUR ? 'light' : 'dark';
}

/**
 * Milliseconds until the next 06:00 / 18:00 boundary, so the palette flips on the wall clock
 * instead of polling. Always positive: a boundary that has just passed belongs to tomorrow.
 */
export function millisecondsUntilThemeChange(now: Date): number {
  const boundaryHour = themeForTime(now) === 'light' ? LIGHT_END_HOUR : LIGHT_START_HOUR;
  let next = new Date(now.getFullYear(), now.getMonth(), now.getDate(), boundaryHour, 0, 0, 0);

  if (next.getTime() <= now.getTime()) {
    next = new Date(now.getFullYear(), now.getMonth(), now.getDate() + 1, boundaryHour, 0, 0, 0);
  }

  return next.getTime() - now.getTime();
}

/** Paints the palette by flipping one attribute on `<html>`. */
export function applyTheme(theme: ThemeMode): void {
  if (typeof document === 'undefined') {
    return;
  }

  document.documentElement.setAttribute(THEME_ATTRIBUTE, theme);

  // Mobile browsers tint their chrome from this meta tag; keep it in step with the palette
  // so the status bar and address bar do not flash the other theme's colour.
  const themeColor = document.querySelector('meta[name="theme-color"]');
  if (themeColor) {
    themeColor.setAttribute('content', THEME_COLORS[theme]);
  }
}

/**
 * Automatic palette. Recomputes on the next boundary (with a second of slack, so a timer that
 * fires a hair early cannot spin) and catches up when a throttled background tab returns.
 */
export function useAutomaticTheme(): ThemeMode {
  const [theme, setTheme] = useState<ThemeMode>(() => themeForTime(new Date()));

  useEffect(() => {
    applyTheme(theme);
  }, [theme]);

  useEffect(() => {
    let timer: number | undefined;

    const sync = () => {
      if (timer !== undefined) {
        window.clearTimeout(timer);
      }
      const now = new Date();
      setTheme(themeForTime(now));
      timer = window.setTimeout(sync, millisecondsUntilThemeChange(now) + 1_000);
    };

    sync();

    // Background tabs throttle timers, so the palette could be stale on return.
    const onVisibilityChange = () => {
      if (document.visibilityState === 'visible') {
        sync();
      }
    };
    document.addEventListener('visibilitychange', onVisibilityChange);

    return () => {
      if (timer !== undefined) {
        window.clearTimeout(timer);
      }
      document.removeEventListener('visibilitychange', onVisibilityChange);
    };
  }, []);

  return theme;
}
