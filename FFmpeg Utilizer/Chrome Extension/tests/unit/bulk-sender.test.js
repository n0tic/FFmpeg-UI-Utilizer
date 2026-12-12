const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { test } = require('node:test');

const source = fs.readFileSync(path.join(__dirname, '../../js/background/bulk-sender.js'), 'utf8');

function interruptedBatch(supportsRetry) {
  const calls = [];
  const saved = {
    bulkSendState: {
      status: 'running', total: 1, processed: 0, sent: 0,
      port: 288, rate: 10, startedItemAt: Date.now()
    },
    bulkSendItems: [{ media: { url: 'https://example.test/movie.mp4' }, requestId: 'original-id' }]
  };
  class Client {
    async probe() { return { ok: true }; }
    supportsSendRetry() { return supportsRetry; }
    async submit(port, media, id) { calls.push(id); return { ok: true }; }
  }
  const sandbox = {
    ServerClient: Client, console,
    chrome: {
      alarms: {
        onAlarm: { addListener() {} }, get: async () => ({}), clear: async () => true
      },
      storage: {
        session: {
          get: async keys => Object.fromEntries(keys.map(key => [key, structuredClone(saved[key])])),
          set: async values => Object.assign(saved, structuredClone(values)),
          remove: async key => { delete saved[key]; }
        }
      }
    }
  };
  vm.runInNewContext(source, sandbox);
  return { sender: new sandbox.BulkSender(), saved, calls };
}

test('resuming a partially sent batch reuses the saved request ID', async () => {
  const { sender, saved, calls } = interruptedBatch(true);
  await sender.run();
  assert.deepEqual(calls, ['original-id']);
  assert.equal(saved.bulkSendState.status, 'complete');
  assert.equal(saved.bulkSendState.sent, 1);
  assert.equal(saved.bulkSendItems, undefined);
});

test('resuming never replays an unconfirmed item to an older listener', async () => {
  const { sender, saved, calls } = interruptedBatch(false);
  await sender.run();
  assert.deepEqual(calls, []);
  assert.equal(saved.bulkSendState.processed, 1);
  assert.equal(saved.bulkSendState.sent, 0);
});
