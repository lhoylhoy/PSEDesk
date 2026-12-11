/*
 * Pre-paint boot: the palette and the detail level are attributes on <html> before the first
 * frame, so a reader never sees the other palette flash.
 *
 * It lives in its own file rather than inline in `index.html` because the API serves the built
 * terminal under a Content-Security-Policy that allows `script-src 'self'` and nothing else —
 * which is a better trade than carrying a hash of the inline block in the server.
 *
 * A classic (non-`defer`, non-module) script in `<head>` blocks parsing, so it still runs before
 * any markup paints and before the bundle. Kept dependency-free and ES5-shaped for that reason.
 * The two hour boundaries are duplicated from `src/lib/theme.ts` (LIGHT_START_HOUR /
 * LIGHT_END_HOUR) and the storage keys from `src/lib/viewMode.ts` — change both together.
 */
(function () {
  var hour = new Date().getHours();
  var theme = hour >= 6 && hour < 18 ? 'light' : 'dark';
  document.documentElement.setAttribute('data-theme', theme);

  // Keep the browser chrome (iOS status bar, Android address bar) on the same colour as the
  // terminal. Updated again by `applyTheme` when the clock crosses a boundary.
  var themeColor = document.querySelector('meta[name="theme-color"]');
  if (themeColor) {
    themeColor.setAttribute('content', theme === 'dark' ? '#05080d' : '#f3f6fb');
  }

  try {
    // The old persisted light/dark switch is retired; drop its key so nothing stale lingers.
    window.localStorage.removeItem('psedesk.theme');
    var mode = window.localStorage.getItem('psedesk.viewMode');
    document.documentElement.setAttribute('data-view-mode', mode === 'pro' ? 'pro' : 'simple');
  } catch (error) {
    document.documentElement.setAttribute('data-view-mode', 'simple');
  }
})();
