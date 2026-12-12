const js = require('@eslint/js');
const globals = require('globals');
module.exports = [
  { ignores: ['js/bootstrap.min.js', 'js/*_OBSOLETE.js'] },
  js.configs.recommended,
  { files: ['js/**/*.js'], languageOptions: { ecmaVersion: 2022, sourceType: 'script', globals: { ...globals.browser, chrome: 'readonly', importScripts: 'readonly', MediaState: 'readonly', Diagnostics: 'readonly', MediaClassifier: 'readonly', ServerClient: 'readonly', BulkSender: 'readonly', MediaRenderer: 'readonly', HlsQuality: 'readonly' } },
    rules: { 'no-unused-vars': ['error', { caughtErrorsIgnorePattern: '^_$' }] } },
  { files: ['js/background-v2.js', 'js/shared.js'], rules: { 'no-control-regex': 'off' } }, // Detect invalid characters in headers and filenames.
  { files: ['tests/**/*.js'], languageOptions: { ecmaVersion: 2022, globals: globals.node } }
];
