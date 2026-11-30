/**
 * The operator key a `LicensedCommercial` deployment requires.
 *
 * The API's compliance guard (`ComplianceGuardMiddleware`) asks for `X-PseDesk-Key` on every
 * `POST`/`PUT`/`PATCH`/`DELETE` once `Compliance:OperatorApiKey` is set, and fails closed (`503`)
 * when a licensed deployment has no key at all. Until this module existed the header was only
 * ever written by `curl`, so the documented licensed mode could not be driven from the terminal:
 * every write answered `401`.
 *
 * The key is read once from `VITE_OPERATOR_API_KEY` at build time. It is **not** a user login and
 * it is not a secret the browser can keep — anything shipped in a bundle is readable — so it is
 * only useful for a single-operator deployment behind its own network boundary. A real multi-user
 * deployment needs per-user identity (OIDC), which this project does not have.
 *
 * Reads carry nothing by default: a blank key (the personal default) adds no header anywhere, and
 * the server ignores the header on `GET` unless the deployment asked for keyed reads
 * (`Compliance:RequireOperatorKeyOnReads`, the default in licensed mode). The caller passes
 * `includeOnSafeMethods` there, so the same build works against either posture.
 */

export const OPERATOR_KEY_HEADER = 'X-PseDesk-Key';

const SAFE_METHODS = new Set(['GET', 'HEAD', 'OPTIONS', 'TRACE']);

/**
 * Header fragment for one request. Returns `{}` for a blank key, and for a safe method unless
 * `includeOnSafeMethods` asks for the key on reads too, so callers can spread it into their header
 * object unconditionally.
 */
export function operatorKeyHeaders(
  method: string,
  key: string | undefined,
  includeOnSafeMethods = false,
): Record<string, string> {
  const trimmed = (key ?? '').trim();

  if (trimmed.length === 0) {
    return {};
  }

  const normalizedMethod = (method ?? '').trim().toUpperCase();

  if (!includeOnSafeMethods && SAFE_METHODS.has(normalizedMethod)) {
    return {};
  }

  // A CORS preflight cannot carry a custom header, and a TRACE echo would leak the key back.
  if (normalizedMethod === 'OPTIONS' || normalizedMethod === 'TRACE') {
    return {};
  }

  return { [OPERATOR_KEY_HEADER]: trimmed };
}
