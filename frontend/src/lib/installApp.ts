/**
 * "Install the desk" — the browser pieces that turn the terminal into an app.
 *
 * Two mechanisms cooperate and neither needs a dependency:
 *
 * 1. **The manifest + service worker** (`public/manifest.webmanifest`, `public/sw.js`) make the
 *    page installable. Chrome/Edge/Android offer *Install*; iOS Safari offers *Add to Home
 *    Screen*. A service worker with a `fetch` handler is a hard requirement for installability,
 *    so `main.tsx` registers it — from the production bundle only, because a dev-server cache
 *    would outlive every edit.
 * 2. **`beforeinstallprompt`** is the one shot a page gets at the browser's own install dialog.
 *    The event is parked by `useInstallPrompt` (in `TerminalHeader`) and replayed when the reader
 *    presses *Install app*; `appinstalled` then retires the control.
 *
 * What the service worker deliberately does **not** cache: anything under `/api`, `/health` or
 * `/openapi`. The desk's contract is that a price comes from the exchange or the run fails
 * loudly — an offline cache that served yesterday's quote would be a fabricated price. Offline,
 * the shell still opens and every fetch fails visibly, which is the honest failure.
 */

/** What the reader can do about installing, given what the browser has told us. */
export type InstallOffer = 'installed' | 'prompt' | 'ios-instructions' | 'unavailable';

export interface StandaloneSignals {
  /** `matchMedia('(display-mode: standalone)').matches` — Chrome, Edge and Android. */
  displayModeStandalone: boolean;
  /** `navigator.standalone` — iOS Safari's own flag, which `matchMedia` does not cover. */
  navigatorStandalone: boolean;
}

/** True when the page is already running as the installed app rather than in a tab. */
export function isStandaloneDisplay(signals: StandaloneSignals): boolean {
  return signals.displayModeStandalone || signals.navigatorStandalone;
}

export interface DeviceFingerprint {
  /** `navigator.platform`. iPadOS 13+ reports `MacIntel` with a touch screen. */
  platform: string;
  userAgent: string;
  maxTouchPoints: number;
}

/**
 * iOS/iPadOS, where `beforeinstallprompt` does not exist and the only route is Safari's Share
 * sheet. iPadOS is the interesting case: its user agent claims a Mac, so a touch-capable
 * `MacIntel` platform is the signal that survives.
 */
export function isIosDevice(fingerprint: DeviceFingerprint): boolean {
  const userAgent = (fingerprint.userAgent ?? '').toLowerCase();
  const platform = (fingerprint.platform ?? '').trim().toLowerCase();

  if (/iphone|ipad|ipod/.test(userAgent)) {
    return true;
  }

  return platform === 'macintel' && (fingerprint.maxTouchPoints ?? 0) > 1;
}

export interface InstallSignals {
  /** Already running as the installed app — see `isStandaloneDisplay`. */
  standalone: boolean;
  /** A `beforeinstallprompt` event is parked and ready to open the browser's install dialog. */
  canPrompt: boolean;
  ios: boolean;
}

/**
 * The one decision the header renders, in precedence order: already installed beats everything,
 * a parked prompt is the real action, iOS gets instructions, and any other browser (desktop
 * Firefox, a Safari without a manifest) is left alone rather than shown a dead button.
 */
export function describeInstallOffer(signals: InstallSignals): InstallOffer {
  if (signals.standalone) {
    return 'installed';
  }

  if (signals.canPrompt) {
    return 'prompt';
  }

  return signals.ios ? 'ios-instructions' : 'unavailable';
}

export interface ServiceWorkerEnvironment {
  /** `import.meta.env.PROD` — only a built bundle registers; a dev server must never be cached. */
  production: boolean;
  /** `window.isSecureContext` — `localhost` counts; a LAN address does not. */
  secureContext: boolean;
  /** `'serviceWorker' in navigator`. */
  supported: boolean;
}

/** True only for a built, secure, supporting browser — the three installability prerequisites. */
export function shouldRegisterServiceWorker(environment: ServiceWorkerEnvironment): boolean {
  return environment.production && environment.secureContext && environment.supported;
}

/**
 * Registers the app-shell worker. A failure is logged and swallowed: the desk works without it,
 * it just cannot be installed, and a boot that threw here would be a blank page.
 */
export function registerDeskServiceWorker(
  environment: ServiceWorkerEnvironment,
): Promise<ServiceWorkerRegistration | null> {
  if (!shouldRegisterServiceWorker(environment)) {
    return Promise.resolve(null);
  }

  return navigator.serviceWorker.register('/sw.js', { scope: '/' }).catch((error: unknown) => {
    console.warn('[desk] the app-shell service worker did not register', error);
    return null;
  });
}
