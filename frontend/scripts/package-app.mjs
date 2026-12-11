#!/usr/bin/env node
/**
 * Packages the desk as one installable app: a folder holding the .NET API **and** the built
 * terminal it serves from `wwwroot`.
 *
 *   npm run package                          # -> ../artifacts/psedesk (needs the .NET 10 runtime)
 *   npm run package -- --self-contained      # also bundles the runtime; runnable on a bare machine
 *   npm run package -- --output ../out/desk  # choose the folder
 *
 * Why one process instead of a separate static host: a browser only offers *Install* when the page
 * and its manifest, service worker and API share an origin and a secure context (localhost
 * counts). Serving the Vite bundle from the API gives exactly that, and it removes the second
 * process a reader would otherwise have to remember to start.
 *
 * `npm run build` runs first (see package.json), so `frontend/dist` is always the bundle that gets
 * shipped. The publish output is a normal folder: the SQLite book (`pse_signals.db`) and the
 * knowledge library are created beside the binary on first run, so the app is self-contained and
 * deletable.
 */
import { cpSync, existsSync, rmSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const frontendDir = resolve(here, '..');
const repoDir = resolve(frontendDir, '..');
const backendDir = join(repoDir, 'backend');
const projectDir = join(backendDir, 'src', 'PseSignalDesk.WebApi');
const bundleDir = join(frontendDir, 'dist');

const runtimeIdentifiers = {
  darwin: { arm64: 'osx-arm64', x64: 'osx-x64' },
  linux: { arm64: 'linux-arm64', x64: 'linux-x64' },
  win32: { arm64: 'win-arm64', x64: 'win-x64' },
};

const argv = process.argv.slice(2);
const outputDir = resolve(option('--output') ?? join(repoDir, 'artifacts', 'psedesk'));
const selfContained = argv.includes('--self-contained');

function option(name) {
  const index = argv.indexOf(name);

  return index >= 0 ? argv[index + 1] : undefined;
}

function fail(message) {
  console.error(`\n✖ ${message}\n`);
  process.exit(1);
}

if (!existsSync(join(bundleDir, 'index.html'))) {
  fail(`No terminal bundle at ${relative(repoDir, bundleDir)}. Run "npm run build" first.`);
}

const runtimeIdentifier = runtimeIdentifiers[process.platform]?.[process.arch];

if (selfContained && !runtimeIdentifier) {
  fail(`--self-contained is not mapped for ${process.platform}/${process.arch}.`);
}

const publishArgs = [
  'publish',
  projectDir,
  '-c',
  'Release',
  '-o',
  outputDir,
  '--nologo',
];

if (selfContained) {
  publishArgs.push('--self-contained', 'true', '-r', runtimeIdentifier);
}

console.log(`\n▸ dotnet ${publishArgs.join(' ')}\n`);

const publish = spawnSync('dotnet', publishArgs, { cwd: backendDir, stdio: 'inherit' });

if (publish.error) {
  fail(`dotnet publish could not run: ${publish.error.message}`);
}

if (publish.status !== 0) {
  fail(`dotnet publish exited with ${publish.status}.`);
}

// The terminal lands beside the binary, which is exactly where the API looks for it: ASP.NET's web
// root in a published app, and the `AppContext.BaseDirectory/wwwroot` fallback behind it.
const stagedWebRoot = join(outputDir, 'wwwroot');

rmSync(stagedWebRoot, { recursive: true, force: true });
cpSync(bundleDir, stagedWebRoot, { recursive: true });

const executable = join(outputDir, process.platform === 'win32' ? 'PseSignalDesk.WebApi.exe' : 'PseSignalDesk.WebApi');

console.log(`
✔ The desk is packaged at ${outputDir}

  Run it:      ${executable}
  Open it:     http://localhost:5236
  Install it:  the browser's own "Install" button (Chrome/Edge), or Safari's Share → Add to Home Screen

  The terminal is served by the API on the same origin, so the installed app needs this one process.
  A live run still needs network access and OLLAMA_API_KEY; without either the desk answers 503/400
  rather than inventing data. The SQLite book, the knowledge library and the logs live in that
  same folder — delete the folder to remove every trace of the desk.
`);
