const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { test } = require('node:test');
const { randomUUID } = require('node:crypto');

const source = fs.readFileSync(path.join(__dirname, '../../js/popup-v2.js'), 'utf8');
const sandbox = {
  crypto: { randomUUID },
  document: { addEventListener() {} },
  window: { addEventListener() {} }
};
vm.runInNewContext(source + '\nglobalThis.sendMedia = MediaPopup.prototype.sendMedia;', sandbox);

async function sendWithResponses(responses, supportsSendRetry) {
  const calls = [];
  const popup = {
    cachedServerPort: 288,
    serverClient: { supportsSendRetry: () => supportsSendRetry },
    loadingButton() {},
    saveSettings() {},
    toast() {},
    probe: async () => true,
    findServer: async () => assert.fail('A retry must stay on the original listener'),
    submit: async (port, media, id) => {
      calls.push({ port, id });
      return responses[calls.length - 1];
    }
  };

  await sandbox.sendMedia.call(popup, {}, {});
  return calls;
}

test('retries an unconfirmed Send with the same request ID and port', async () => {
  const calls = await sendWithResponses([{ ok: false, reason: 'timeout' }, { ok: true }], true);
  assert.equal(calls.length, 2);
  assert.ok(calls[0].id);
  assert.deepEqual(calls[1], calls[0]);
});

test('does not retry an unconfirmed Send on an older listener', async () => {
  const calls = await sendWithResponses([{ ok: false, reason: 'network-error' }], false);
  assert.equal(calls.length, 1);
});

test('does not retry a rejected Send', async () => {
  const calls = await sendWithResponses([{ ok: false, status: 400, reason: 'http-error' }], true);
  assert.equal(calls.length, 1);
});

test('a deliberate new Send uses a new request ID', async () => {
  const first = await sendWithResponses([{ ok: true }], true);
  const second = await sendWithResponses([{ ok: true }], true);
  assert.notEqual(first[0].id, second[0].id);
});
