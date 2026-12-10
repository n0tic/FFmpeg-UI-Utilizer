const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const source = fs.readFileSync('js/shared.js', 'utf8');
const context = vm.createContext({ URL, Date, Set, globalThis: {} }); vm.runInContext(source, context);
const stateApi = context.globalThis.MediaState;
test('rejects unsafe media URL schemes', () => assert.equal(stateApi.sanitizeMedia({ url: 'javascript:alert(1)', mediaType: 'video' }), null));
test('deduplicates exact URLs', () => { let state = stateApi.createState(1); const media = { url: 'https://test/video.mp4', mediaType: 'video' }; state = stateApi.addMedia(state, media).state; assert.equal(stateApi.addMedia(state, media).added, false); });
test('keeps different query strings as distinct sources', () => {
  const media = { url: 'https://test/video.mp4?token=one', mediaType: 'video' };
  const state = stateApi.addMedia(stateApi.createState(1), media).state;
  assert.equal(stateApi.addMedia(state, { ...media, url: 'https://test/video.mp4?token=two' }).added, true);
});
test('numbers only case-insensitive name collisions', () => {
  const names = new Set();
  assert.equal(stateApi.reserveMediaName('Feed - clip', names), 'Feed - clip');
  assert.equal(stateApi.reserveMediaName('Feed - other', names), 'Feed - other');
  assert.equal(stateApi.reserveMediaName('Feed - Clip', names), 'Feed - Clip (2)');
  assert.equal(stateApi.reserveMediaName('Feed - clip', names), 'Feed - clip (3)');
});
test('enforces retention limit', () => { let state = stateApi.createState(1); for (let i = 0; i <= stateApi.MAX_MEDIA_PER_TAB; i++) state = stateApi.addMedia(state, { url: `https://test/${i}.mp4`, mediaType: 'video' }).state; assert.equal(state.media.length, stateApi.MAX_MEDIA_PER_TAB); assert.equal(state.truncated, true); });
