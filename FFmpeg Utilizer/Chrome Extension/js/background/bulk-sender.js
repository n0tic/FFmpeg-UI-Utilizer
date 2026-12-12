/* Owns Send All independently of the popup. All batch data is session-only. */
(function (root) {
  const STATE_KEY = 'bulkSendState';
  const ITEMS_KEY = 'bulkSendItems';
  const RESUME_ALARM = 'resumeBulkSend';
  const RETRY_WINDOW_MS = 9 * 60 * 1000;

  class BulkSender {
    constructor() {
      this.client = new ServerClient();
      this.starting = false;
      this.running = null;
      chrome.alarms.onAlarm.addListener(alarm => {
        if (alarm.name === RESUME_ALARM) this.resume();
      });
    }

    async start(request) {
      if (this.starting) throw new Error('A Send All batch is already starting.');
      this.starting = true;
      try {
        const { [STATE_KEY]: previous } = await chrome.storage.session.get(STATE_KEY);
        if (previous?.status === 'running') throw new Error('A Send All batch is already running.');
        await this.running;
        const items = (Array.isArray(request.media) ? request.media : [])
          .slice(0, MediaState.MAX_CONFIGURABLE_MEDIA)
          .flatMap(value => {
            const media = MediaState.sanitizeMedia(value);
            if (!media) return [];
            if (Number.isInteger(value.program) && value.program >= 0) media.program = value.program;
            return [{ media, requestId: crypto.randomUUID() }];
          });
        if (!items.length) throw new Error('No media to send.');

        if (request.useCredentials === true) {
          const keys = items.map(({ media }) => MediaState.credentialsKey(request.tabId, media.url));
          const credentials = await chrome.storage.session.get(keys);
          items.forEach(({ media }, index) => {
            if (credentials[keys[index]]) media.credentials = credentials[keys[index]];
          });
        }

        const state = {
          status: 'running', total: items.length, processed: 0, sent: 0,
          preferredPort: this.client.validPort(request.port) || 288,
          port: null,
          rate: Number.isInteger(request.rate) && request.rate >= 1 && request.rate <= 10 ? request.rate : 5,
          startedItemAt: null
        };
        // Arm recovery before committing the work, so a suspended worker can pick it up.
        await this.ensureAlarm();
        await chrome.storage.session.set({ [STATE_KEY]: state, [ITEMS_KEY]: items });
      } finally {
        this.starting = false;
      }
      this.resume();
    }

    resume() {
      if (this.running || this.starting) return;
      this.running = this.run().catch(error => console.error('[media-detector] Bulk send recovery failed', error))
        .finally(() => { this.running = null; });
    }

    async ensureAlarm() {
      if (!await chrome.alarms.get(RESUME_ALARM))
        await chrome.alarms.create(RESUME_ALARM, { periodInMinutes: 1 });
    }

    async save(state) {
      await chrome.storage.session.set({ [STATE_KEY]: state });
    }

    async finish(state, error) {
      state.status = 'complete';
      state.error = error || '';
      await this.save(state);
      await chrome.storage.session.remove(ITEMS_KEY);
      await chrome.alarms.clear(RESUME_ALARM);
    }

    async run() {
      const { [STATE_KEY]: state, [ITEMS_KEY]: items } = await chrome.storage.session.get([STATE_KEY, ITEMS_KEY]);
      if (state?.status !== 'running') {
        await chrome.storage.session.remove(ITEMS_KEY);
        await chrome.alarms.clear(RESUME_ALARM);
        return;
      }
      await this.ensureAlarm();
      if (!Array.isArray(items) || items.length !== state.total) {
        await this.finish(state, 'The saved batch could not be recovered.');
        return;
      }

      if (state.port) {
        if (!(await this.client.probe(state.port)).ok) {
          await this.finish(state, 'The desktop listener disconnected. Check its queue before sending again.');
          return;
        }
      } else {
        state.port = await this.client.scan(state.preferredPort);
        if (!state.port) {
          await this.finish(state, 'No FFmpeg Utilizer server was found on ports 275–300.');
          return;
        }
        await this.save(state);
      }

      const retrySupported = this.client.supportsSendRetry(state.port);
      while (state.processed < state.total) {
        const { media, requestId } = items[state.processed];
        const safeToSend = state.startedItemAt === null ||
          (retrySupported && Date.now() - state.startedItemAt < RETRY_WINDOW_MS);
        if (safeToSend) {
          state.startedItemAt ??= Date.now();
          await this.save(state);
          try {
            let result = await this.client.submit(state.port, media, requestId);
            if (!result.ok && retrySupported && ['timeout', 'network-error'].includes(result.reason))
              result = await this.client.submit(state.port, media, requestId);
            if (result.ok) state.sent++;
          } catch (error) {
            state.lastError = error.message;
          }
        }
        state.processed++;
        state.startedItemAt = null;
        await this.save(state);
        if (state.processed < state.total)
          await new Promise(resolve => setTimeout(resolve, Math.ceil(1000 / state.rate)));
      }

      await this.finish(state, state.lastError);
    }
  }

  root.BulkSender = BulkSender;
})(globalThis);
