const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { test } = require('node:test');

const source = name => fs.readFileSync(path.join(__dirname, '../../js', name), 'utf8');
const sandbox = { URL, importScripts() {}, console };
vm.runInNewContext(source('shared.js'), sandbox);
vm.runInNewContext(source('background-v2.js').replace(/new MediaBackground\(\);\s*$/, '') +
  '\nglobalThis.backgroundMethods = MediaBackground.prototype;', sandbox);

function fromSavedDocument() {
  const url = 'https://example.test/player';
  const saved = sandbox.MediaState.createState(1, url, 'Player', 'previous-document');
  saved.media.push({ name: 'Old video', url: url + '/old.mp4', mediaType: 'video', format: 'mp4' });
  let state = sandbox.MediaState.normalizeState(saved, 1);
  let clearedCredentials = 0;
  const background = Object.assign(Object.create(sandbox.backgroundMethods), {
    navigations: new Map(),
    getState: async () => state,
    commit: async next => { state = next; },
    clearCredentials: async () => { clearedCredentials++; }
  });
  return { background, url, state: () => state, credentialsCleared: () => clearedCredentials };
}

test('reloading the same URL clears the previous document\'s media and credentials', async () => {
  const fixture = fromSavedDocument();
  await fixture.background.trackNavigation(1, fixture.url, 'new-document').ready;
  assert.equal(fixture.state().media.length, 0);
  assert.equal(fixture.state().documentId, 'new-document');
  assert.equal(fixture.credentialsCleared(), 1);
});

test('resuming a worker in the same document preserves its media', async () => {
  const fixture = fromSavedDocument();
  await fixture.background.trackNavigation(1, fixture.url, 'previous-document').ready;
  assert.equal(fixture.state().media.length, 1);
  assert.equal(fixture.credentialsCleared(), 0);
});
