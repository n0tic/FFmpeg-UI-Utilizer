const { test, expect, chromium } = require('@playwright/test');
const path = require('node:path');
test('loads the extension and exposes its service worker', async () => {
  const extensionPath = path.resolve(__dirname, '../..');
  const context = await chromium.launchPersistentContext('', { headless: false, args: [`--disable-extensions-except=${extensionPath}`, `--load-extension=${extensionPath}`] });
  let workers = context.serviceWorkers(); if (!workers.length) workers = [await context.waitForEvent('serviceworker')];
  expect(workers[0].url()).toContain('background-v2.js'); await context.close();
});
