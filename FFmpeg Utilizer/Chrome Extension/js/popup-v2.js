class MediaPopup {
  constructor() {
    this.tabId = null;
    this.state = null;
    this.filter = 'all';
    this.serverPort = 288;
    this.cachedServerPort = null;
    this.mediaLimit = MediaState.MAX_MEDIA_PER_TAB;
    this.bulkSendRate = 5;
    this.bulkStarting = false;
    this.bulkState = null;
    this.storageListener = null;
    this.serverClient = new ServerClient();
    this.renderer = null;
    this.qualities = new Map();
    this.init();
  }

  async init() {
    this.bindUi();
    await this.loadSettings();
    try {
      const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
      if (!tab || !MediaState.isValidTabId(tab.id)) throw new Error('The current tab could not be inspected.');
      this.tabId = tab.id;
      const location = new URL(tab.url || 'about:blank');
      const siteCredentials = document.getElementById('siteCredentials');
      if (['http:', 'https:'].includes(location.protocol)) {
        this.siteCredentialsKey = `siteCredentials:${location.origin}`;
        const settings = await chrome.storage.local.get(this.siteCredentialsKey);
        siteCredentials.checked = settings[this.siteCredentialsKey] !== false;
      } else {
        siteCredentials.disabled = true;
      }
      const saved = await chrome.storage.session.get(this.qualityStorageKey());
      this.qualities = new Map(saved[this.qualityStorageKey()] || []);
      this.listenForCommits();
      const { bulkSendState } = await chrome.storage.session.get('bulkSendState');
      this.bulkState = bulkSendState;
      await this.refresh();
    } catch (error) {
      this.showMediaStatus(error.message || 'Could not connect to the extension background service.', 'error', true);
      this.renderEmpty('Detected media could not be loaded');
    }
  }

  bindUi() {
    this.renderer = new MediaRenderer(document.getElementById('videoList'));
    document.getElementById('extensionVersion').textContent = chrome.runtime.getManifest().version;
    document.getElementById('siteCredentials').addEventListener('change', event => {
      if (this.siteCredentialsKey) chrome.storage.local.set({ [this.siteCredentialsKey]: event.target.checked });
    });
    document.getElementById('clearBtn').addEventListener('click', () => this.clear());
    document.getElementById('refreshBtn').addEventListener('click', () => this.refresh());
    document.getElementById('scanBtn').addEventListener('click', () => this.scan());
    document.getElementById('testBtn').addEventListener('click', () => this.testServer());
    document.getElementById('debugToggle').addEventListener('change', event => this.setDebug(event.target.checked));
    document.getElementById('copyDiagnosticsBtn').addEventListener('click', () => this.copyDiagnostics());
    document.getElementById('saveMediaLimitBtn').addEventListener('click', () => this.saveMediaLimit());
    document.getElementById('saveBulkSendRateBtn').addEventListener('click', () => this.saveBulkSendRate());
    document.getElementById('sendAllBtn').addEventListener('click', () => this.sendAllVisible());
    document.getElementById('portInput').addEventListener('change', event => {
      this.serverPort = this.validPort(event.target.value, 288);
      event.target.value = this.serverPort;
      this.cachedServerPort = null;
      this.saveSettings();
    });
    document.querySelectorAll('.filter-tab').forEach(button => button.addEventListener('click', () => {
      this.filter = button.dataset.filter;
      document.querySelectorAll('.filter-tab').forEach(item => item.classList.toggle('active', item === button));
      this.render();
    }));
    document.getElementById('videoList').addEventListener('click', event => this.handleListAction(event));
    document.getElementById('videoList').addEventListener('change', event => {
      const index = event.target.dataset.qualityIndex;
      const media = index === undefined ? null : this.filtered()[Number(index)];
      const quality = media && this.qualities.get(media.url);
      if (quality) {
        quality.program = event.target.value === '' ? null : Number(event.target.value);
        this.saveQualities();
      }
    });
  }

  async refresh() {
    if (!MediaState.isValidTabId(this.tabId)) return;
    this.showMediaStatus('Loading detected media...', 'info', false);
    try {
      const response = await chrome.runtime.sendMessage({ action: 'getMediaForTab', tabId: this.tabId });
      if (!response?.success) throw new Error(response?.error || 'The background service did not return media data.');
      this.applyState(response.state);
    } catch (error) {
      const fallback = await this.loadStorageFallback();
      if (fallback) {
        this.applyState(fallback, 'Background unavailable; showing the last saved results.');
      } else {
        this.showMediaStatus(error.message || 'Could not load detected media.', 'error', true);
        this.renderEmpty('Detected media could not be loaded');
      }
    }
  }

  async loadStorageFallback() {
    try {
      const result = await chrome.storage.local.get([MediaState.storageKey(this.tabId), MediaState.legacyStorageKey(this.tabId)]);
      return MediaState.normalizeState(result[MediaState.storageKey(this.tabId)], this.tabId, this.mediaLimit) ||
        MediaState.normalizeState(result[MediaState.legacyStorageKey(this.tabId)], this.tabId, this.mediaLimit);
    } catch (_) { return null; }
  }

  listenForCommits() {
    this.storageListener = (changes, area) => {
      if (area === 'session' && changes.bulkSendState) {
        this.bulkState = changes.bulkSendState.newValue;
        this.renderBulkStatus();
        return;
      }
      if (area !== 'local') return;
      const change = changes[MediaState.storageKey(this.tabId)];
      if (change?.newValue) this.applyState(change.newValue);
    };
    chrome.storage.onChanged.addListener(this.storageListener);
  }

  applyState(value, warning = '') {
    const state = MediaState.normalizeState(value, this.tabId, this.mediaLimit);
    if (!state) {
      this.showMediaStatus('Saved media data was invalid. Refresh the page to start a clean detection session.', 'error', true);
      this.renderEmpty('Saved media data could not be read');
      return;
    }
    this.state = state;
    this.updateCounts();
    if (warning) this.showMediaStatus(warning, 'warning', true);
    else if (state.truncated) this.showMediaStatus(`Showing the newest ${state.media.length} of ${state.totalDetected} detections.`, 'warning', true);
    else if (state.media.length) this.showMediaStatus('', '', false);
    else this.showMediaStatus('Detection is active. Play media on this page, then refresh if needed.', 'info', true);
    this.render();
  }

  updateCounts() {
    const media = this.state?.media || [];
    document.getElementById('countAll').textContent = media.length;
    document.getElementById('countVideo').textContent = media.filter(item => item.mediaType === 'video' || item.mediaType === 'stream').length;
    document.getElementById('countAudio').textContent = media.filter(item => item.mediaType === 'audio').length;
  }

  filtered() {
    const media = this.state?.media || [];
    if (this.filter === 'all') return media;
    if (this.filter === 'video') return media.filter(item => item.mediaType === 'video' || item.mediaType === 'stream');
    return media.filter(item => item.mediaType === this.filter);
  }

  render() {
    const settingsOpen = this.filter === 'settings';
    document.getElementById('settingsPanel').hidden = !settingsOpen;
    this.renderBulkStatus();
    const hasMediaStatus = document.getElementById('mediaStatusMessage').textContent !== '';
    document.getElementById('mediaStatus').style.display = !settingsOpen && hasMediaStatus ? 'flex' : 'none';
    document.getElementById('noVideos').style.display = 'none';
    document.getElementById('videoList').style.display = settingsOpen ? 'none' : 'block';
    if (settingsOpen) return;
    const media = this.filtered();
    if (!media.length) return this.renderEmpty(this.state?.media?.length ? 'No media matches this filter' : 'No media detected on this page');
    document.getElementById('noVideos').style.display = 'none';
    const list = document.getElementById('videoList');
    list.style.display = 'block';
    this.renderer.render(media, this.qualities);
  }

  renderBulkStatus() {
    const settingsOpen = this.filter === 'settings';
    const button = document.getElementById('sendAllBtn');
    const status = document.getElementById('bulkSendStatus');
    const count = this.filtered().length;
    const batch = this.bulkState;
    const running = batch?.status === 'running';
    button.style.display = settingsOpen ? 'none' : 'block';
    button.disabled = this.bulkStarting || running || !count;
    button.textContent = this.bulkStarting ? 'Starting…' : running
      ? `Sending ${batch.processed} of ${batch.total}…`
      : `Send all ${count} visible item${count === 1 ? '' : 's'} to FFmpeg Utilizer`;
    status.hidden = settingsOpen || batch?.status !== 'complete';
    if (!status.hidden) {
      const countText = `Sent ${batch.sent} of ${batch.total} items.`;
      status.textContent = batch.error ? `${countText} ${batch.error}` : countText;
    }
  }

  renderEmpty(message) {
    const empty = document.getElementById('noVideos');
    empty.style.display = 'block';
    empty.querySelector('p').textContent = message;
    const list = document.getElementById('videoList');
    list.style.display = 'none';
    list.replaceChildren();
    this.updateCounts();
  }

  itemHtml(media, index) {
    const icon = media.mediaType === 'audio' ? '&#127925;' : media.mediaType === 'stream' ? '&#128225;' : '&#127909;';
    const preview = media.mediaType === 'video' && ['mp4', 'webm', 'ogg'].includes(media.format.toLowerCase())
      ? `<button class="preview-btn primary" data-action="open" data-index="${index}">Open video</button>`
      : media.mediaType === 'stream' ? `<button class="preview-btn" data-action="copy" data-index="${index}">Copy stream URL</button>` : '';
    return `<div class="video-item">
      <div class="video-header"><div class="video-name"><span class="media-type-icon media-type-${media.mediaType}">${icon}</span>${this.escape(media.name)}</div>
      <div class="video-actions"><button class="action-btn copy-btn" data-action="copy" data-index="${index}" title="Copy URL">&#128203;</button>
      <button class="action-btn download-btn" data-action="send" data-index="${index}" title="Send to FFmpeg Utilizer">&#8681;</button></div></div>
      ${preview ? `<div class="media-preview"><div class="preview-controls">${preview}</div></div>` : ''}
      <div class="video-details"><div><span class="detail-label">Format:</span> ${this.escape(media.format)}</div>
      <div><span class="detail-label">Type:</span> ${this.escape(media.mediaType)}</div></div>
      <div class="video-url">${this.escape(media.url)}</div></div>`;
  }

  async handleListAction(event) {
    const button = event.target.closest('button[data-action]');
    if (!button) return;
    const media = this.filtered()[Number(button.dataset.index)];
    if (!media) return;
    if (button.dataset.action === 'copy') {
      try { await navigator.clipboard.writeText(media.url); this.toast('URL copied to clipboard.'); }
      catch (_) { this.toast('Could not copy the URL.', 'error'); }
    } else if (button.dataset.action === 'open') {
      try { await chrome.tabs.create({ url: media.url }); } catch (_) { this.toast('Could not open the video.', 'error'); }
    } else if (button.dataset.action === 'send') {
      await this.sendMedia(this.withQuality(media), button);
    } else if (button.dataset.action === 'ffplay') {
      await this.previewMedia(this.withQuality(media), button);
    } else if (button.dataset.action === 'quality') {
      await this.loadQuality(media);
    }
  }

  withQuality(media) {
    return { ...media, program: this.qualities.get(media.url)?.program ?? null };
  }

  qualityStorageKey() { return `hlsQuality:${this.tabId}`; }

  saveQualities() {
    const choices = [...this.qualities].filter(([, quality]) => Number.isInteger(quality.program));
    chrome.storage.session.set({ [this.qualityStorageKey()]: choices }).catch(error => {
      console.warn('Could not remember HLS quality selections.', error);
    });
  }

  async loadQuality(media) {
    this.qualities.set(media.url, { loading: true });
    this.render();
    try {
      const selected = await this.withCredentials(media);
      const variants = await HlsQuality.loadVariants(media.url,
        this.siteCredentialsKey && document.getElementById('siteCredentials').checked ? selected.credentials || {} : null);
      this.qualities.set(media.url, { variants, program: null });
      if (!variants.length) this.toast('This playlist offers no selectable qualities. Auto is active.');
    } catch (_) {
      this.qualities.delete(media.url);
      this.toast('Could not load playlist qualities. You can still use Auto.', 'error');
    } finally { this.render(); }
  }

  async clear() {
    if (!MediaState.isValidTabId(this.tabId)) return;
    try {
      const response = await chrome.runtime.sendMessage({ action: 'clearMediaForTab', tabId: this.tabId });
      if (!response?.success) throw new Error(response?.error || 'Clear failed');
      this.applyState(response.state);
    } catch (error) { this.showMediaStatus(error.message || 'Could not clear this tab.', 'error', true); }
  }

  async loadSettings() {
    const settings = await chrome.storage.local.get(['serverPort', 'cachedServerPort', 'debugEnabled', 'mediaLimit', 'bulkSendRate']);
    this.serverPort = this.validPort(settings.serverPort, 288);
    this.cachedServerPort = settings.cachedServerPort == null ? null : this.validPort(settings.cachedServerPort, null);
    document.getElementById('portInput').value = this.serverPort;
    document.getElementById('debugToggle').checked = Boolean(settings.debugEnabled);
    this.mediaLimit = MediaState.normalizeMediaLimit(settings.mediaLimit);
    document.getElementById('mediaLimitInput').value = this.mediaLimit;
    this.bulkSendRate = this.validBulkSendRate(settings.bulkSendRate, 5);
    document.getElementById('bulkSendRateInput').value = this.bulkSendRate;
  }

  saveSettings() { return chrome.storage.local.set({ serverPort: this.serverPort, cachedServerPort: this.cachedServerPort }); }
  validPort(value, fallback) { const port = Number(value); return Number.isInteger(port) && port >= 275 && port <= 300 ? port : fallback; }
  validBulkSendRate(value, fallback) { const rate = Number(value); return Number.isInteger(rate) && rate >= 1 && rate <= 10 ? rate : fallback; }

  async sendAllVisible() {
    if (this.bulkStarting || this.bulkState?.status === 'running') return;
    const media = this.filtered().map(item => this.withQuality(item));
    if (!media.length) return;
    this.bulkStarting = true;
    this.renderBulkStatus();
    try {
      const result = await chrome.runtime.sendMessage({
        action: 'startBulkSend', tabId: this.tabId, media, rate: this.bulkSendRate,
        port: this.cachedServerPort || this.serverPort,
        useCredentials: Boolean(this.siteCredentialsKey && document.getElementById('siteCredentials').checked)
      });
      if (!result?.success) throw new Error(result?.error || 'Could not start Send All.');
    } catch (error) {
      this.toast(error.message, 'error');
    } finally {
      this.bulkStarting = false;
      this.renderBulkStatus();
    }
  }

  async sendMedia(media, button) {
    this.loadingButton(button, true);
    try {
      let port = this.cachedServerPort;
      if (!port || !await this.probe(port)) {
        this.cachedServerPort = null;
        port = await this.findServer();
      }
      if (!port) throw new Error('No FFmpeg Utilizer server was found on ports 275–300.');
      const requestId = crypto.randomUUID();
      let result = await this.submit(port, media, requestId);
      if (!result.ok && ['timeout', 'network-error'].includes(result.reason) && this.serverClient.supportsSendRetry(port)) {
        result = await this.submit(port, media, requestId);
      }
      if (!result.ok) throw new Error(result.status ? `Desktop app returned HTTP ${result.status}.`
        : 'Response not confirmed. Check the desktop queue before sending again.');
      this.serverPort = port; this.cachedServerPort = port; await this.saveSettings();
      this.toast('Sent to the local application.');
    } catch (error) { this.toast(error.message || 'Sending failed.', 'error'); }
    finally { this.loadingButton(button, false); }
  }

  async previewMedia(media, button) {
    this.loadingButton(button, true, 'Opening…');
    try {
      let port = this.cachedServerPort;
      if (!port || !await this.probe(port)) port = await this.findServer();
      if (!port) {
        this.toast('Start the local listener in FFmpeg Utilizer, then try again.', 'error');
        return;
      }

      const result = await this.serverClient.preview(port, await this.withCredentials(media));
      if (!result.ok) {
        const message = result.status === 503 ? 'Set the ffplay path in FFmpeg Utilizer Settings.'
          : result.status === 400 ? 'This URL cannot be previewed in ffplay.'
          : result.status === 405 ? 'Update the FFmpeg Utilizer desktop app to use ffplay preview.'
          : 'Could not open ffplay. Check the desktop app and try again.';
        this.toast(message, 'error');
        return;
      }

      this.serverPort = this.cachedServerPort = port;
      document.getElementById('portInput').value = port;
      await this.saveSettings();
      this.toast('Opened in ffplay.');
    } catch (error) {
      this.toast(error.message || 'Could not open ffplay.', 'error');
    } finally { this.loadingButton(button, false); }
  }

  async submit(port, media, requestId) {
    return this.serverClient.submit(port, await this.withCredentials(media), requestId);
  }

  async withCredentials(media) {
    if (!this.siteCredentialsKey || !document.getElementById('siteCredentials').checked) return media;
    const key = MediaState.credentialsKey(this.tabId, media.url);
    const stored = await chrome.storage.session.get(key);
    return { ...media, credentials: stored[key] };
  }

  async probe(port) {
    return (await this.serverClient.probe(port)).ok;
  }

  async findServer() {
    return this.serverClient.scan(this.validPort(document.getElementById('portInput').value, 288));
  }

  async scan() {
    const button = document.getElementById('scanBtn'); this.loadingButton(button, true, 'Scanning...');
    this.showPortStatus('Scanning ports 275–300...', 'info');
    try {
      const port = await this.findServer();
      if (!port) return this.showPortStatus('No local server was found.', 'error');
      this.serverPort = port; this.cachedServerPort = port; document.getElementById('portInput').value = port; await this.saveSettings();
      this.showPortStatus(`Server found on port ${port}.`, 'success');
    } finally { this.loadingButton(button, false); }
  }

  async testServer() {
    const button = document.getElementById('testBtn'); const port = this.validPort(document.getElementById('portInput').value, 288);
    this.loadingButton(button, true, 'Testing...'); this.showPortStatus(`Testing port ${port}...`, 'info');
    try {
      if (!await this.probe(port)) return this.showPortStatus(`Port ${port} is not accessible.`, 'error');
      this.serverPort = port; this.cachedServerPort = port; await this.saveSettings(); this.showPortStatus(`Server on port ${port} is accessible.`, 'success');
    } finally { this.loadingButton(button, false); }
  }

  loadingButton(button, active, label = '') {
    if (!button.dataset.original) button.dataset.original = button.innerHTML;
    button.classList.toggle('loading', active); button.disabled = active;
    button.innerHTML = active ? (label || '&#8635;') : button.dataset.original;
  }

  showMediaStatus(message, type, showRefresh) {
    const status = document.getElementById('mediaStatus'); status.className = `media-status ${type}`;
    document.getElementById('mediaStatusMessage').textContent = message;
    document.getElementById('refreshBtn').style.display = showRefresh ? 'inline-block' : 'none';
    status.style.display = this.filter !== 'settings' && message ? 'flex' : 'none';
  }

  showPortStatus(message, type) {
    const status = document.getElementById('portStatus'); status.className = `port-status ${type}`; status.style.display = 'block';
    status.querySelector('.status-message').textContent = message;
  }

  async setDebug(enabled) {
    const response = await chrome.runtime.sendMessage({ action: 'setDebug', tabId: this.tabId, enabled });
    if (!response?.success) this.toast('Could not update debug logging.', 'error');
  }

  async copyDiagnostics() {
    try {
      const response = await chrome.runtime.sendMessage({ action: 'getDiagnostics', tabId: this.tabId });
      if (!response?.success) throw new Error(response?.error);
      await navigator.clipboard.writeText(JSON.stringify({ extensionVersion: chrome.runtime.getManifest().version, tabId: this.tabId, events: response.events }, null, 2));
      this.toast('Redacted diagnostics copied.');
    } catch (_) { this.toast('Could not copy diagnostics.', 'error'); }
  }

  async saveMediaLimit() {
    const input = document.getElementById('mediaLimitInput');
    const status = document.getElementById('settingsStatus');
    const limit = Number(input.value);
    if (!Number.isInteger(limit) || limit < MediaState.MIN_MEDIA_PER_TAB || limit > MediaState.MAX_CONFIGURABLE_MEDIA) {
      status.textContent = `Enter a whole number from ${MediaState.MIN_MEDIA_PER_TAB} to ${MediaState.MAX_CONFIGURABLE_MEDIA}.`;
      status.style.color = '#b91c1c'; return;
    }
    try {
      const response = await chrome.runtime.sendMessage({ action: 'setMediaLimit', tabId: this.tabId, mediaLimit: limit });
      if (!response?.success) throw new Error(response?.error || 'Save failed');
      this.mediaLimit = response.mediaLimit; input.value = this.mediaLimit;
      status.textContent = `Saved. Up to ${this.mediaLimit} media items will be retained per tab.`;
      status.style.color = '#047857';
      await this.refresh();
    } catch (error) { status.textContent = error.message || 'Could not save the setting.'; status.style.color = '#b91c1c'; }
  }

  async saveBulkSendRate() {
    const input = document.getElementById('bulkSendRateInput');
    const status = document.getElementById('settingsStatus');
    const rate = this.validBulkSendRate(input.value, null);
    if (!rate) {
      status.textContent = 'Enter a whole number from 1 to 10.';
      status.style.color = '#b91c1c'; return;
    }
    this.bulkSendRate = rate;
    input.value = rate;
    await chrome.storage.local.set({ bulkSendRate: rate });
    status.textContent = `Saved. Bulk sending will process up to ${rate} item${rate === 1 ? '' : 's'} per second.`;
    status.style.color = '#047857';
  }

  toast(message, type = 'success') {
    document.querySelector('.toast')?.remove(); const toast = document.createElement('div');
    toast.className = `toast ${type}`; toast.textContent = message; document.body.appendChild(toast); setTimeout(() => toast.remove(), 3000);
  }

  escape(value) { const node = document.createElement('div'); node.textContent = String(value ?? ''); return node.innerHTML; }
  destroy() { if (this.storageListener) chrome.storage.onChanged.removeListener(this.storageListener); this.serverClient.cancel(); }
}

document.addEventListener('DOMContentLoaded', () => { window.mediaPopup = new MediaPopup(); });
window.addEventListener('beforeunload', () => window.mediaPopup?.destroy());
