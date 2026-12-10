# FFmpeg Utilizer Media Detector

Manifest V3 Chromium extension that detects media requests and forwards a selected name and URL to the existing FFmpeg Utilizer localhost service.

## Architecture

- `js/background-v2.js`: service-worker orchestration and committed badge state.
- `js/background/classifier.js`: URL and response `Content-Type` classification.
- `js/background/diagnostics.js`: bounded, redacted diagnostics.
- `js/shared.js`: versioned state schema, validation, migration, and retention.
- `js/popup-v2.js`: popup controller and rendering.
- `js/popup/server-client.js`: cancellable localhost discovery and submission.

The popup verifies the desktop listener with `GET http://127.0.0.1:<port>/health`. It expects the app identifier `ffmpeg-utilizer` and protocol version `1`. Submissions use `GET http://127.0.0.1:<port>/?addName=...&addURL=...`. The desktop build must support the health endpoint.

## Permissions

- `webRequest` and `<all_urls>`: observe media requests and response content types on arbitrary sites.
- `webNavigation`: reset tab state only on committed top-level navigation.
- `storage`: persist versioned state across MV3 worker suspension.
- `activeTab`: identify and operate on the tab whose popup the user opened.

No `tabs` permission is requested. Broad host access is intrinsic to the extension's general-purpose detection feature and should be disclosed to users.

## Retention setting

The popup's Settings tab controls the maximum retained media entries per tab. The default is 800, the accepted range is 25–5,000, and the value is persisted in `chrome.storage.local`. When reduced, existing open-tab lists retain their newest entries.

## Bulk sending

The button below the filter tabs sends every item visible in the selected All, Video, or Audio list to the companion service. Requests are sent sequentially at a configurable rate of 1-10 items per second (default 5), persisted in `chrome.storage.local`.

## Development

Install Node.js, run `npm install`, then use `npm test`, `npm run lint`, and `npm run test:integration`. Integration tests require a visible Chromium session because extension loading is not reliably supported in ordinary headless mode.
