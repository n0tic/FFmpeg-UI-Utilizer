const { test, expect, chromium } = require('@playwright/test');
const http = require('node:http');
const path = require('node:path');
test('detected state appears in popup and clears on same-URL reload', async () => {
  const server = http.createServer((request, response) => {
    if (request.url === '/movie') { response.writeHead(200, { 'Content-Type': 'video/mp4', 'Cache-Control': 'no-store' }); return response.end(Buffer.from([0])); }
    response.writeHead(200, { 'Content-Type': 'text/html', 'Cache-Control': 'no-store' });
    response.end('<title>Detector test</title>');
  });
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  const extensionPath = path.resolve(__dirname, '../..');
  const context = await chromium.launchPersistentContext('', { headless: false, args: [`--disable-extensions-except=${extensionPath}`, `--load-extension=${extensionPath}`] });
  try {
    let workers = context.serviceWorkers(); if (!workers.length) workers = [await context.waitForEvent('serviceworker')];
    const extensionId = new URL(workers[0].url()).host;
    const page = await context.newPage(); await page.goto(`http://127.0.0.1:${server.address().port}/`);
    await expect.poll(() => workers[0].evaluate(url => chrome.storage.local.get(null).then(stored =>
      Object.values(stored).some(value => value?.pageUrl === url && value.documentId)), page.url())).toBe(true);
    await page.evaluate(async () => { await (await fetch('/movie')).arrayBuffer(); });
    await expect.poll(() => workers[0].evaluate(async () => Object.values(await globalThis.chrome.storage.local.get(null)).some(value => value?.media?.some(item => item.format === 'mp4')))).toBe(true);
    const popup = await context.newPage(); await popup.goto(`chrome-extension://${extensionId}/popup.html`);
    await page.bringToFront(); await popup.reload();
    await expect(popup.locator('#countAll')).toHaveText('1'); await expect(popup.locator('.video-item')).toHaveCount(1);
    await page.reload();
    await expect(popup.locator('#countAll')).toHaveText('0');
    await page.evaluate(async () => { await (await fetch('/movie')).arrayBuffer(); });
    await expect(popup.locator('#countAll')).toHaveText('1');
    await popup.locator('#clearBtn').click(); await expect(popup.locator('#countAll')).toHaveText('0');
  } finally { await context.close(); await new Promise(resolve => server.close(resolve)); }
});
