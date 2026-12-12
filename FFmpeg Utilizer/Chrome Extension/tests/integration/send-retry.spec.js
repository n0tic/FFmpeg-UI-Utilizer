const { test, expect, chromium } = require('@playwright/test');
const { spawn } = require('node:child_process');
const { existsSync } = require('node:fs');
const http = require('node:http');
const { once } = require('node:events');
const path = require('node:path');
const readline = require('node:readline');

const desktopExe = path.resolve(process.env.FFMPEG_UTILIZER_DESKTOP ||
  path.join(__dirname, '../../../bin/Release/FFmpeg Utilizer.exe'));

async function listenFrom(server, firstPort, lastPort = firstPort) {
  for (let port = firstPort; port <= lastPort; port++) {
    try {
      const ready = once(server, 'listening');
      server.listen(port, '127.0.0.1');
      await ready;
      return;
    } catch (error) {
      if (error.code !== 'EADDRINUSE') throw error;
    }
  }
  throw new Error('No free extension listener port was available');
}

async function closeServer(server) {
  if (!server?.listening) return;
  await new Promise(resolve => {
    server.close(resolve);
    server.closeAllConnections();
  });
}

test('retries a lost desktop acknowledgement without duplicating the WinForms queue row', async () => {
  test.skip(process.platform !== 'win32' || !existsSync(desktopExe),
    'Build the Windows desktop Release first or set FFMPEG_UTILIZER_DESKTOP.');

  const desktop = spawn('powershell.exe', [
    '-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass',
    '-File', path.join(__dirname, 'fixtures', 'desktop-listener.ps1'), desktopExe
  ], { windowsHide: true });
  const closed = once(desktop, 'close');
  closed.catch(() => {});
  const output = readline.createInterface({ input: desktop.stdout });
  let desktopPort;
  let queueCount;
  let desktopError = '';
  desktop.stderr.setEncoding('utf8');
  desktop.stderr.on('data', chunk => { desktopError += chunk; });
  desktop.on('error', error => { desktopError += error.message; });
  output.on('line', line => {
    const port = /^TEST_PORT (\d+)$/.exec(line);
    const count = /^TEST_QUEUE (\d+)$/.exec(line);
    if (port) desktopPort = Number(port[1]);
    if (count) queueCount = Number(count[1]);
  });

  const submittedIds = [];
  let droppedAcknowledgement = false;
  let holdNextAcknowledgement = false;
  let releaseAcknowledgement;
  const proxy = http.createServer((request, response) => {
    const target = new URL(request.url, 'http://127.0.0.1');
    const requestId = target.searchParams.get('requestId');
    const upstream = http.request({
      hostname: '127.0.0.1', port: desktopPort, path: request.url,
      method: request.method, headers: request.headers
    }, result => {
      if (requestId && request.method === 'GET') {
        submittedIds.push(requestId);
        if (!droppedAcknowledgement && result.statusCode === 202) {
          droppedAcknowledgement = true;
          // Chrome can retry a bare socket close itself for GET. Deliver a
          // browser-visible network error after the desktop has accepted it.
          result.resume();
          result.on('end', () => response.writeHead(302, { Location: '/lost-ack' }).end());
          return;
        }
      }
      if (requestId && request.method === 'GET' && holdNextAcknowledgement) {
        holdNextAcknowledgement = false;
        const body = [];
        result.on('data', chunk => body.push(chunk));
        result.on('end', () => {
          releaseAcknowledgement = () => response.writeHead(result.statusCode, result.headers).end(Buffer.concat(body));
        });
        return;
      }
      response.writeHead(result.statusCode, result.headers);
      result.pipe(response);
    });
    upstream.on('error', () => {
      if (!response.headersSent) response.writeHead(502);
      response.end();
    });
    request.pipe(upstream);
  });

  const source = http.createServer((request, response) => {
    if (request.url === '/movie.mp4' || request.url === '/second.mp4')
      return response.writeHead(200, { 'Content-Type': 'video/mp4' }).end(Buffer.from([0]));
    response.writeHead(200, { 'Content-Type': 'text/html' });
    response.end('<title>Retry fixture</title><script>fetch("/movie.mp4")</script>');
  });

  let context;
  try {
    await expect.poll(() => {
      if (!desktopPort && (desktop.exitCode != null || desktopError))
        throw new Error('Desktop listener did not start: ' + desktopError);
      return desktopPort;
    }, { timeout: 10000 }).toBeGreaterThan(0);
    await expect.poll(() => queueCount).toBe(0);
    await listenFrom(proxy, 275, 300);
    await listenFrom(source, 0);

    const extensionPath = path.resolve(__dirname, '../..');
    context = await chromium.launchPersistentContext('', {
      headless: false,
      args: [`--disable-extensions-except=${extensionPath}`, `--load-extension=${extensionPath}`]
    });
    const worker = context.serviceWorkers()[0] || await context.waitForEvent('serviceworker');
    const sourcePage = await context.newPage();
    await sourcePage.goto(`http://127.0.0.1:${source.address().port}/`);
    await expect.poll(() => worker.evaluate(async () =>
      Object.values(await chrome.storage.local.get(null)).some(value =>
        value?.media?.some(item => item.format === 'mp4')))).toBe(true);
    await worker.evaluate(port => chrome.storage.local.set({ serverPort: port, cachedServerPort: port }),
      proxy.address().port);

    const popupUrl = `chrome-extension://${new URL(worker.url()).host}/popup.html`;
    const popup = await context.newPage();
    await popup.goto(popupUrl);
    await sourcePage.bringToFront();
    await popup.reload();
    const send = popup.locator('button[data-action="send"]');
    await expect(send).toHaveCount(1);

    await send.click();
    await expect(popup.locator('.toast')).toContainText('Sent to the local application.');
    expect(droppedAcknowledgement).toBe(true);
    expect(submittedIds).toHaveLength(2);
    expect(submittedIds[1]).toBe(submittedIds[0]);
    await expect.poll(() => queueCount).toBe(1);

    await send.click();
    await expect.poll(() => queueCount).toBe(2);
    expect(submittedIds).toHaveLength(3);
    expect(submittedIds[2]).not.toBe(submittedIds[0]);

    await sourcePage.evaluate(async () => {
      const response = await fetch('/second.mp4');
      await response.arrayBuffer();
    });
    await expect(send).toHaveCount(2);
    holdNextAcknowledgement = true;
    await popup.locator('#sendAllBtn').click();
    await expect.poll(() => Boolean(releaseAcknowledgement)).toBe(true);
    await expect.poll(() => queueCount).toBe(3);
    await popup.close();
    releaseAcknowledgement();
    await expect.poll(() => queueCount).toBe(4);
    expect(new Set(submittedIds).size).toBe(4);
    const reopened = await context.newPage();
    await reopened.goto(popupUrl);
    await sourcePage.bringToFront();
    await reopened.reload();
    await expect(reopened.locator('#bulkSendStatus')).toHaveText('Sent 2 of 2 items.');
  } finally {
    await context?.close();
    await Promise.all([closeServer(source), closeServer(proxy)]);
    desktop.kill();
    await closed;
    output.close();
  }
});
