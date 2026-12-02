# Privacy Notice

PSE Signal Desk runs on your own machine, stores its data in a local SQLite file, and has no accounts,
no analytics, no cookies for tracking and no telemetry. This notice describes what is stored where,
and which requests leave your machine.

Last reviewed: 2026-12-02. The reader-facing summary is the first-run gate in
`frontend/src/lib/legalConsent.ts`.

## 1. What the desk stores locally

| Where | What | Why |
| --- | --- | --- |
| `backend/**/pse_signals.db` (SQLite, plus its `-wal`/`-shm` sidecars) | Market snapshots, per-session metrics, disclosures, published signals, the **screening-funnel audit** (which names a screen refused, why, and the reference plan it would have issued for them), the forward-outcome ledger, the paper blotter and its settings, knowledge chunks and their embeddings, and model run metadata | The pipeline, the scorecard and the paper blotter read from it. Nothing is uploaded. The file is `0600` (owner-only) on macOS/Linux, set at startup. |
| `backend/knowledge-base/*.md` | Hand-written PSE rules and playbooks shipped with the repo | Retrieval corpus for the model |
| Browser `localStorage` | `psedesk.legalAcceptedVersion`, `psedesk.viewMode`, `psedesk.welcomeDismissed`, `psedesk.howToReadDismissed` | Remember the consent version, the Simple/Pro choice and two dismissed first-run hints. The colour palette is **not** stored — it follows the local clock (light 06:00–18:00, dark otherwise). |
| Process environment / user-secrets | `OllamaCloud:ApiKey` (or the `OLLAMA_API_KEY` alias), `PSEDESK_OPERATOR_API_KEY` | Credentials. Never persisted by the app, never logged and never returned by an endpoint. The other `OLLAMA_*` variables only override model, base URL and embedding settings. |
| Logs | Run warnings, provider failures, endpoint timings | Debugging. Tickers and prices only, never credentials. |

There is no per-user profile, no email address, no phone number and no payment data anywhere in the
schema. The paper blotter records positions you type in yourself; it is a simulation, not a
connection to your brokerage account.

## 2. What leaves your machine

Four outbound flows, all of them necessary for the pipeline to produce a signal:

1. **Yahoo Finance chart endpoint** (`query1.finance.yahoo.com/v8/finance/chart/...`) — ticker symbols
   only, for daily OHLCV, dividends and the cross-asset series. No credentials, no identifiers.
2. **PSE Edge announcement pages** (`edge.pse.com.ph`) — ticker symbols and company ids, to read
   public disclosures. No credentials, no identifiers.
3. **PSE Daily Quotation Report** — only if an operator configures a URL or uploads a file. Otherwise
   no request is made.
4. **Ollama Cloud** (`OLLAMA_API_KEY`) — the reasoning model, the optional fast-extraction model and
   the embedding model. This is the flow that carries your own content:

   - the deterministic candidate table (tickers, prices, indicators, plan levels) and the market
     context block;
   - the retrieved knowledge-base passages, including passages from documents you uploaded;
   - disclosure headlines and categories for the shortlisted names;
   - your **prompt override**, if you set one in the research drawer.

   The paper blotter, the scorecard and the settings endpoints never call the model.

If you want zero outbound model traffic, do not configure `OllamaCloud:ApiKey`; retrieval then falls
back to BM25 + tag scoring, and the ranking step (which needs the model) fails loudly with `502`
rather than inventing a book.

## 3. Personal data and the Data Privacy Act

The desk is not designed to hold personal data and should not be fed any: not client names, account
numbers, TINs, ID scans or anything resembling an order book of real people. Every upload attestation
includes that undertaking, and the recommended deployment keeps the API on loopback only.

If you nevertheless process personal data through it, you become a personal information controller
under Republic Act No. 10173 (Data Privacy Act of 2012) and its IRR, with the obligations that follow
(lawful basis, purpose limitation, retention, security, breach notification and appointment of a Data
Protection Officer where required). Nothing in this project implements any of that for you.

## 4. Retention and deletion

Nothing expires on its own. To remove data:

- delete the SQLite file(s) under `backend/` to drop every stored session, signal, blotter row and
  knowledge chunk, then run the pipeline again; the schema is recreated on boot;
- delete the individual Markdown file plus `DELETE /api/knowledge/{id}` to drop an uploaded document
  from the corpus and its embeddings;
- clear the `psedesk.legalAcceptedVersion` key in the browser to see the gate again.

Clearing local data does not reach into Ollama Cloud's side. Their retention is governed by your
agreement with them, not by this project.

## 5. Cookies, analytics and third-party scripts

None. The frontend ships no analytics, no ad tech, no session cookies and no third-party script tags.
The only storage used is `localStorage` for the consent version, the Simple/Pro view mode and two
dismissed first-run hints, and every access is wrapped so a browser that refuses storage still runs
the desk (the gate simply shows once per session).

The typeface is no exception: **Outfit is bundled with the app** (`frontend/public/fonts/`,
OFL 1.1) instead of being linked from a font CDN, so opening the terminal makes no request to
`fonts.googleapis.com` or `fonts.gstatic.com` and no font provider learns your address. The only
requests a page load makes are to the desk's own API.

## 6. Security posture

- The API binds to loopback by default and refuses non-loopback requests in `PersonalLocal` mode
  (`ComplianceGuardMiddleware`).
- In `LicensedCommercial` mode every mutating request (POST/PUT/PATCH/DELETE) requires the operator
  key from `PSEDESK_OPERATOR_API_KEY`, compared in constant time. Reads require it too by default in
  that mode (`Compliance:RequireOperatorKeyOnReads`, unset = required when licensed, not required in
  `PersonalLocal`); `OPTIONS` is never keyed and `GET /health` stays open. With no key configured, a
  licensed deployment fails closed with `503` on both reads and writes instead of running
  unauthenticated.
- Credentials live in environment variables, not in the repo, and are redacted from logs.
- Responses carry `nosniff`, `no-referrer`, `X-Frame-Options: DENY`, a `default-src 'none'` CSP and a
  `Permissions-Policy` that grants nothing; HSTS is added for HTTPS requests outside Development, and
  the Kestrel `Server` banner is off.
- The SQLite book is created — and an existing one is re-chmodded — owner-only (`0600`) at startup on
  macOS/Linux, together with its `-wal`/`-shm` sidecars, so another account on a shared machine cannot
  read the blotter, the research vault or the knowledge base. Windows inherits the per-user profile
  ACL. Disk encryption is still your responsibility: file permissions do not protect a stolen disk or
  a backup.
- The endpoints that fan out to the exchange and the model are bounded: one expensive job at a time (`409` for a second concurrent caller) and an hourly ceiling per endpoint group (`429` with `Retry-After`). Reads of stored data are uncapped.
- There is no multi-user authentication. Do not expose the port to the internet, and do not put the
  API behind a public reverse proxy without adding authentication and TLS yourself. A shared operator
  key (`PSEDESK_OPERATOR_API_KEY` / `VITE_OPERATOR_API_KEY`) is a single-operator convenience, not
  per-user identity, and a key shipped in a browser bundle is readable by anyone who loads the page.
- **Never front a `PersonalLocal` API with a reverse proxy.** The loopback refusal reads the socket
  address and forwarded headers are deliberately not processed, so a same-machine proxy would make
  every external caller look local and silently end the "no redistribution off this machine" rule.
  Proxies belong in `LicensedCommercial` mode, with your own per-user login and TLS in front.

## 7. Changes

This notice is versioned with the consent gate. Material changes bump `CURRENT_LEGAL_VERSION` in
`frontend/src/lib/legalConsent.ts`, which re-prompts every browser before the desk renders again.

## 8. Contact

This is a personal project: there is no data-protection officer, no support desk and no data
processing agreement on offer. For questions about your own deployment, raise an issue in the
repository that hosts your copy.
