/*
 * PSE Signal Desk — the app-shell service worker.
 *
 * It exists so the terminal can be installed as an app (a service worker with a `fetch` handler
 * is a hard Chrome requirement) and so a launch paints instantly from the cached shell.
 *
 * What it will never cache: `/api`, `/health` and `/openapi`. The desk's whole posture is that a
 * price comes from the exchange or the run fails loudly — a cache that answered with yesterday's
 * quote would be a fabricated price, which is exactly what this project refuses to do. Offline,
 * the shell opens and every fetch fails visibly.
 *
 * Bump SHELL_CACHE when the shell list below changes; `activate` deletes every older cache. The
 * bundle's own filenames are content-hashed by Vite, so a new build cannot be served a stale
 * asset — it simply asks for a name the cache has never seen.
 */
const SHELL_CACHE = 'psedesk-shell-v1';

/*
 * The files a launch needs before any network call. Hashed bundles are not listed (their names
 * change every build); they are cached on first use by the fetch handler below.
 */
const APP_SHELL = [
  '/',
  '/index.html',
  '/boot-theme.js',
  '/manifest.webmanifest',
  '/favicon.svg',
  '/favicon.ico',
  '/apple-touch-icon.png',
  '/icons/icon-192.png',
  '/icons/icon-512.png',
  '/icons/icon-512-maskable.png',
  '/fonts/outfit-latin.woff2',
];

/** Live data and liveness: always the network, never a cache entry. */
function isLiveData(pathname) {
  return (
    pathname === '/health' ||
    pathname.startsWith('/api/') ||
    pathname === '/api' ||
    pathname.startsWith('/openapi')
  );
}

/** Only a same-origin, successful, non-JSON response is worth keeping. */
function isCacheable(response) {
  if (!response || !response.ok || response.type !== 'basic') {
    return false;
  }

  const contentType = response.headers.get('content-type') ?? '';

  return !contentType.includes('json');
}

self.addEventListener('install', (event) => {
  event.waitUntil(
    (async () => {
      const cache = await caches.open(SHELL_CACHE);

      // Individually, so one missing optional file cannot fail the whole install.
      await Promise.all(
        APP_SHELL.map((path) =>
          cache.add(new Request(path, { cache: 'reload' })).catch(() => undefined),
        ),
      );

      await self.skipWaiting();
    })(),
  );
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    (async () => {
      const names = await caches.keys();

      await Promise.all(
        names.filter((name) => name !== SHELL_CACHE).map((name) => caches.delete(name)),
      );

      await self.clients.claim();
    })(),
  );
});

/**
 * A navigation is network-first: a new build is picked up on the next launch even if the reader
 * never clears site data. Offline, the last cached shell answers instead of the browser's error
 * page — and every API call it makes then fails loudly, which is the intended behaviour.
 */
async function handleNavigation(request) {
  const cache = await caches.open(SHELL_CACHE);

  try {
    const response = await fetch(request);

    if (isCacheable(response)) {
      await cache.put('/index.html', response.clone());
    }

    return response;
  } catch (error) {
    const cached =
      (await cache.match(request)) ??
      (await cache.match('/index.html')) ??
      (await cache.match('/'));

    if (cached) {
      return cached;
    }

    throw error;
  }
}

/** Static assets: serve the copy we have and refresh it in the background. */
async function handleAsset(request) {
  const cache = await caches.open(SHELL_CACHE);
  const cached = await cache.match(request);

  const network = fetch(request)
    .then(async (response) => {
      if (isCacheable(response)) {
        await cache.put(request, response.clone());
      }

      return response;
    })
    .catch(() => cached);

  return cached ?? network;
}

self.addEventListener('fetch', (event) => {
  const request = event.request;

  // A write is never cacheable, and an opaque cross-origin response is none of our business.
  if (request.method !== 'GET') {
    return;
  }

  let url;

  try {
    url = new URL(request.url);
  } catch (error) {
    return;
  }

  if (url.origin !== self.location.origin || isLiveData(url.pathname)) {
    return;
  }

  if (request.mode === 'navigate' || request.destination === 'document') {
    event.respondWith(handleNavigation(request));
    return;
  }

  event.respondWith(handleAsset(request));
});
