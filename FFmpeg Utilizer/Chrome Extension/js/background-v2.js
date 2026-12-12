importScripts('shared.js', 'background/diagnostics.js', 'background/classifier.js', 'popup/server-client.js', 'background/bulk-sender.js');

class MediaBackground {
  constructor() {
    this.states = new Map();
    this.loading = new Map();
    this.queues = new Map();
    this.navigations = new Map();
    this.requestContext = new Map();
    this.diagnostics = new Diagnostics('media-background');
    this.classifier = new MediaClassifier();
    this.bulkSender = new BulkSender();
    this.mediaLimit = MediaState.MAX_MEDIA_PER_TAB;
    this.videoPattern = /\.(mp4|avi|mov|wmv|flv|mkv|webm|ogv|3gp|m4v)([?#].*)?$/i;
    this.audioPattern = /\.(mp3|wav|ogg|aac|m4a|flac|wma)([?#].*)?$/i;
    this.streamPattern = /(\.m3u8|playlist\.m3u8|index\.m3u8|stream\.mpd|video\.mpd|dash\.mpd)([?#].*)?$/i;
    this.listen();
    this.bulkSender.resume();
    this.start().catch(error => console.error('[media-detector] Startup failed', error));
  }

  listen() {
    const filter = { urls: ['http://*/*', 'https://*/*'] };
    chrome.webRequest.onBeforeSendHeaders.addListener(details => {
      if (!MediaState.isValidTabId(details.tabId)) return;
      const read = name => details.requestHeaders?.find(header => header.name.toLowerCase() === name)?.value;
      const context = {
        referer: read('referer'), userAgent: read('user-agent'),
        cookie: read('cookie'), authorization: read('authorization'), origin: read('origin')
      };
      this.requestContext.delete(details.requestId);
      this.requestContext.set(details.requestId, context);
      if (this.requestContext.size > 1024) this.requestContext.delete(this.requestContext.keys().next().value);
      this.detect(details, null, context);
    }, filter, ['requestHeaders', 'extraHeaders']);
    chrome.webRequest.onHeadersReceived.addListener(
      details => {
        const context = this.requestContext.get(details.requestId);
        this.requestContext.delete(details.requestId);
        this.detect(details, this.classifier.fromResponse(details.url, details.responseHeaders || []), context);
      },
      filter, ['responseHeaders']
    );
    chrome.webRequest.onErrorOccurred.addListener(details => this.requestContext.delete(details.requestId), filter);
    chrome.webNavigation.onCommitted.addListener(details => {
      if (details.frameId !== 0 || !MediaState.isValidTabId(details.tabId)) return;
      this.trackNavigation(details.tabId, details.url, details.documentId);
    });
    chrome.tabs.onRemoved.addListener(tabId => this.remove(tabId));
    chrome.tabs.onActivated.addListener(({ tabId }) => this.getState(tabId).then(state => this.badge(tabId, state.media.length)).catch(() => {}));
    chrome.runtime.onMessage.addListener((request, _sender, respond) => {
      this.message(request).then(respond).catch(error => respond({ success: false, error: error.message || 'Background error' }));
      return true;
    });
  }

  async start() {
    const settings = await chrome.storage.local.get(['debugEnabled', 'mediaLimit']);
    this.diagnostics.setEnabled(Boolean(settings.debugEnabled));
    this.mediaLimit = MediaState.normalizeMediaLimit(settings.mediaLimit);
    if (settings.mediaLimit == null) await chrome.storage.local.set({ mediaLimit: this.mediaLimit });
    await chrome.action.setBadgeBackgroundColor({ color: '#ef4444' });
    await this.cleanup();
    const tabs = await chrome.tabs.query({});
    await Promise.all(tabs.filter(tab => MediaState.isValidTabId(tab.id)).map(async tab => {
      const state = await this.getState(tab.id, tab.url || '', tab.title || '');
      await this.badge(tab.id, state.media.length);
    }));
  }

  async detect(details, suppliedClassification = null, context = null) {
    if (!MediaState.isValidTabId(details.tabId)) return;
    const classification = suppliedClassification || this.classifier.fromRequest(details.url);
    if (!classification) return;
    try {
      const tab = await chrome.tabs.get(details.tabId);
      let navigation = this.navigations.get(details.tabId);
      if (details.frameId === 0 && details.documentId && navigation?.documentId !== details.documentId) {
        const frame = await chrome.webNavigation.getFrame({ tabId: details.tabId, frameId: 0 });
        if (frame?.documentId !== details.documentId) return;
        navigation = this.trackNavigation(details.tabId, frame.url, frame.documentId);
      }
      await navigation?.ready;
      const pageUrl = navigation?.url || tab.url || '';
      const state = await this.getState(details.tabId, pageUrl, tab.title || '');
      if (this.navigations.get(details.tabId) !== navigation || (state.pageUrl && pageUrl && state.pageUrl !== pageUrl)) return;

      if (context) {
        const key = MediaState.credentialsKey(details.tabId, details.url);
        const credentials = {};
        for (const [name, value] of Object.entries({ cookie: context.cookie, authorization: context.authorization, origin: context.origin })) {
          if (typeof value === 'string' && value && !/[\x00-\x1f\x7f]/.test(value)) credentials[name] = value;
        }
        try {
          if (Object.keys(credentials).length) await chrome.storage.session.set({ [key]: credentials });
          else await chrome.storage.session.remove(key);
        } catch (_) { /* Session storage can be full; detection still works. */ }
      }
      if (this.navigations.get(details.tabId) !== navigation || (state.pageUrl && pageUrl && state.pageUrl !== pageUrl)) return;
      const added = MediaState.addMedia(state, {
        name: this.mediaTitle(details.url, tab.title || state.pageTitle),
        url: details.url, format: classification.format, mediaType: classification.mediaType, timestamp: Date.now(),
        referer: context?.referer, userAgent: context?.userAgent
      }, this.mediaLimit);
      if (!added.added && !added.updatedContext) return;
      if (added.added)
        this.diagnostics.record('info', 'media-detected', { tabId: details.tabId, evidence: classification.evidence, mediaType: classification.mediaType, url: details.url });
      await this.commit({
        ...added.state,
        pageUrl: pageUrl || state.pageUrl,
        pageTitle: this.cleanTitle(tab.title || state.pageTitle),
        media: [added.updatedContext || added.state.media.at(-1)]
      }, true, navigation);
    } catch (error) {
      console.warn('[media-detector] Detection failed', { tabId: details.tabId, error });
    }
  }

  classify(url) {
    if (typeof url !== 'string' || this.isWebManifest(url)) return null;
    const clean = url.split('?')[0];
    const lower = url.toLowerCase();
    if (this.audioPattern.test(clean)) return { mediaType: 'audio', format: this.format(url) };
    if (this.streamPattern.test(clean) || lower.includes('m3u8') ||
        ((lower.includes('live-edge') || lower.includes('amlst')) && lower.includes('playlist'))) {
      return { mediaType: 'stream', format: this.format(url) };
    }
    if (this.videoPattern.test(clean)) return { mediaType: 'video', format: this.format(url) };
    return null;
  }

  async message(request) {
    if (!request || typeof request.action !== 'string') throw new Error('Invalid request');
    if (!MediaState.isValidTabId(request.tabId)) throw new Error('Invalid tab ID');
    await chrome.tabs.get(request.tabId);
    if (request.action === 'startBulkSend') {
      await this.bulkSender.start(request);
      return { success: true };
    }
    if (request.action === 'getMediaForTab') {
      const state = await this.getState(request.tabId);
      await this.badge(request.tabId, state.media.length);
      return { success: true, state };
    }
    if (request.action === 'clearMediaForTab') {
      const old = await this.getState(request.tabId);
      return { success: true, state: await this.commit(MediaState.createState(request.tabId, old.pageUrl, old.pageTitle, old.documentId)) };
    }
    if (request.action === 'setDebug') {
      this.diagnostics.setEnabled(Boolean(request.enabled));
      await chrome.storage.local.set({ debugEnabled: Boolean(request.enabled) });
      return { success: true };
    }
    if (request.action === 'getDiagnostics') return { success: true, events: this.diagnostics.export() };
    if (request.action === 'getExtensionSettings') return { success: true, mediaLimit: this.mediaLimit };
    if (request.action === 'setMediaLimit') {
      const limit = Number(request.mediaLimit);
      if (!Number.isInteger(limit) || limit < MediaState.MIN_MEDIA_PER_TAB || limit > MediaState.MAX_CONFIGURABLE_MEDIA) {
        throw new Error(`Media limit must be between ${MediaState.MIN_MEDIA_PER_TAB} and ${MediaState.MAX_CONFIGURABLE_MEDIA}.`);
      }
      this.mediaLimit = limit;
      await chrome.storage.local.set({ mediaLimit: limit });
      for (const [tabId, state] of this.states) {
        if (state.media.length <= limit) continue;
        const trimmed = await this.commit({ ...state, media: state.media.slice(-limit), truncated: true });
        await this.badge(tabId, trimmed.media.length);
      }
      return { success: true, mediaLimit: limit };
    }
    throw new Error('Unknown action');
  }

  async getState(tabId, pageUrl = '', pageTitle = '') {
    if (!MediaState.isValidTabId(tabId)) throw new Error('Invalid tab ID');
    if (this.states.has(tabId)) return this.states.get(tabId);
    if (this.loading.has(tabId)) return this.loading.get(tabId);
    const promise = this.load(tabId, pageUrl, pageTitle).finally(() => this.loading.delete(tabId));
    this.loading.set(tabId, promise);
    return promise;
  }

  async load(tabId, pageUrl, pageTitle) {
    const key = MediaState.storageKey(tabId);
    const legacy = MediaState.legacyStorageKey(tabId);
    const stored = await chrome.storage.local.get([key, legacy]);
    let state = MediaState.normalizeState(stored[key], tabId, this.mediaLimit) || MediaState.normalizeState(stored[legacy], tabId, this.mediaLimit);
    if (!state || Date.now() - state.updatedAt > MediaState.STATE_TTL_MS) state = MediaState.createState(tabId, pageUrl, pageTitle);
    if (!state.pageUrl) state.pageUrl = pageUrl;
    if (!state.pageTitle) state.pageTitle = pageTitle;
    this.states.set(tabId, state);
    if (stored[legacy]) {
      await chrome.storage.local.set({ [key]: state });
      await chrome.storage.local.remove(legacy);
    }
    return state;
  }

  commit(state, mergeMedia = false, navigation) {
    const tabId = state.tabId;
    const queued = (this.queues.get(tabId) || Promise.resolve()).catch(() => {}).then(async () => {
      const valid = MediaState.normalizeState(state, tabId, this.mediaLimit);
      if (!valid) throw new Error('Invalid media state');
      if (mergeMedia) {
        if (this.navigations.get(tabId) !== navigation) return this.states.get(tabId);
        const current = this.states.get(tabId);
        if (current) {
          if (current.pageUrl && valid.pageUrl && current.pageUrl !== valid.pageUrl) return current;
          const byUrl = new Map(current.media.map(item => [item.url, item]));
          const names = new Set(current.media.map(item => item.name.toLowerCase()));
          for (const item of valid.media) {
            const existing = byUrl.get(item.url);
            if (!existing)
              byUrl.set(item.url, { ...item, name: MediaState.reserveMediaName(item.name, names) });
            else if (item.referer || item.userAgent)
              byUrl.set(item.url, { ...existing, referer: item.referer || existing.referer, userAgent: item.userAgent || existing.userAgent });
          }
          valid.media = [...byUrl.values()].sort((a, b) => a.timestamp - b.timestamp).slice(-this.mediaLimit);
          valid.totalDetected = current.totalDetected + byUrl.size - current.media.length;
          valid.truncated = valid.truncated || current.truncated || byUrl.size > this.mediaLimit;
        }
      }
      valid.updatedAt = Date.now();
      await chrome.storage.local.set({ [MediaState.storageKey(tabId)]: valid });
      this.states.set(tabId, valid);
      await this.badge(tabId, valid.media.length);
      return valid;
    });
    this.queues.set(tabId, queued);
    return queued.finally(() => { if (this.queues.get(tabId) === queued) this.queues.delete(tabId); });
  }

  async navigate(tabId, url, documentId) {
    const old = await this.getState(tabId);
    if (old.pageUrl === url && (!documentId || old.documentId === documentId)) return;
    await this.commit(MediaState.createState(tabId, url, '', documentId));
    await this.clearCredentials(tabId);
  }

  trackNavigation(tabId, url, documentId) {
    const previous = this.navigations.get(tabId);
    if (previous && previous.url === url && previous.documentId === documentId) return previous;
    const ready = (previous?.ready || Promise.resolve())
      .then(() => this.navigate(tabId, url, documentId))
      .catch(console.error);
    const navigation = { url, documentId, ready };
    this.navigations.set(tabId, navigation);
    return navigation;
  }

  async remove(tabId) {
    this.states.delete(tabId); this.loading.delete(tabId); this.queues.delete(tabId);
    this.navigations.delete(tabId);
    await chrome.storage.local.remove([MediaState.storageKey(tabId), MediaState.legacyStorageKey(tabId)]);
    await this.clearCredentials(tabId);
  }

  async clearCredentials(tabId) {
    const keys = Object.keys(await chrome.storage.session.get(null));
    await chrome.storage.session.remove(keys.filter(key => key.startsWith(MediaState.credentialsPrefix(tabId))));
  }

  async cleanup() {
    const stored = await chrome.storage.local.get(null);
    const tabs = await chrome.tabs.query({});
    const open = new Set(tabs.map(tab => tab.id));
    const remove = [];
    for (const [key, value] of Object.entries(stored)) {
      const prefix = key.startsWith(MediaState.STORAGE_PREFIX) ? MediaState.STORAGE_PREFIX :
        key.startsWith(MediaState.LEGACY_STORAGE_PREFIX) ? MediaState.LEGACY_STORAGE_PREFIX : null;
      if (!prefix) continue;
      const id = Number(key.slice(prefix.length));
      if (!open.has(id) || Date.now() - (value?.updatedAt || value?.timestamp || 0) > MediaState.STATE_TTL_MS) remove.push(key);
    }
    if (remove.length) await chrome.storage.local.remove(remove);
  }

  async badge(tabId, count) {
    try { await chrome.action.setBadgeText({ text: count ? String(count) : '', tabId }); }
    catch (error) { console.warn('[media-detector] Badge failed', { tabId, error }); }
  }

  isWebManifest(url) {
    const s = url.toLowerCase();
    return s.includes('manifest.json') || s.includes('site.webmanifest') || s.includes('app-manifest.json') ||
      s.includes('webapp-manifest.json') || /\/manifest\.(json|webmanifest)([?#].*)?$/.test(s) || /\/sw\.js([?#].*)?$/.test(s) ||
      s.includes('_next/static/chunks/') || s.includes('webpack') || s.includes('service-worker') || s.includes('pwa-manifest');
  }

  format(url) {
    const s = url.toLowerCase();
    if (s.includes('.m3u8') || s.includes('playlist') || s.includes('live-edge') || s.includes('amlst')) return 'm3u8';
    if (s.includes('.mpd') || s.includes('manifest')) return 'mpd';
    try { return new URL(url).pathname.match(/\.([a-z0-9]+)$/i)?.[1]?.toLowerCase() || 'unknown'; } catch (_) { return 'unknown'; }
  }

  mediaTitle(url, title) {
    const source = new URL(url);
    const segment = source.pathname.split('/').pop() || '';
    let filename = segment;
    try { filename = decodeURIComponent(filename); } catch (_) { /* Keep malformed escapes as text. */ }
    const basename = this.cleanTitle(filename.replace(/\.[a-z0-9]+$/i, '')).slice(0, 40).trimEnd();
    const pageTitle = this.cleanTitle(title).slice(0, 52).trimEnd();
    if (pageTitle && basename && pageTitle.toLowerCase() !== basename.toLowerCase())
      return `${pageTitle} - ${basename}`;
    return pageTitle || basename || source.hostname.replace(/^www\./i, '') || 'Media';
  }

  cleanTitle(title) {
    return typeof title === 'string' ? title.replace(/https?:\/\/[^\s]+/g, '').replace(/[<>:"/\\|?*\x00-\x1f]/g, '').replace(/\s+/g, ' ').trim().slice(0, 100) : '';
  }
}

new MediaBackground();
