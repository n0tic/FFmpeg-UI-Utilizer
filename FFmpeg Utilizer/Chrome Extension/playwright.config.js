const { defineConfig } = require('@playwright/test');
module.exports = defineConfig({ testDir: './tests/integration', timeout: 30000, use: { headless: false } });
