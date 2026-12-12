/* Shared state schema and validation for background and popup contexts. */
(function (root) {
  'use strict';
  const SCHEMA_VERSION = 1;
  const MAX_MEDIA_PER_TAB = 800;
  const MIN_MEDIA_PER_TAB = 25;
  const MAX_CONFIGURABLE_MEDIA = 5000;
  const STATE_TTL_MS = 24 * 60 * 60 * 1000;
  const STORAGE_PREFIX = 'mediaState_';
  const LEGACY_STORAGE_PREFIX = 'videos_';
  const MEDIA_TYPES = new Set(['video', 'audio', 'stream']);

  const isValidTabId = tabId => Number.isInteger(tabId) && tabId >= 0;
  const storageKey = tabId => `${STORAGE_PREFIX}${tabId}`;
  const legacyStorageKey = tabId => `${LEGACY_STORAGE_PREFIX}${tabId}`;
  const credentialsPrefix = tabId => `mediaCredentials:${tabId}:`;
  const credentialsKey = (tabId, url) => credentialsPrefix(tabId) + url;

  function sourceSuffix(format) {
    return typeof format === 'string' && /^[a-z0-9]{1,20}$/i.test(format) && format.toLowerCase() !== 'unknown'
      ? `.${format.toLowerCase()}` : '';
  }

  function reserveMediaName(title, names) {
    let name = title.slice(0, 100).replace(/[.\s]+$/g, '') || 'Media';
    for (let number = 2; names.has(name.toLowerCase()); number++) {
      const suffix = ` (${number})`;
      name = title.slice(0, 100 - suffix.length).replace(/[.\s]+$/g, '') + suffix;
    }
    names.add(name.toLowerCase());
    return name;
  }

  function createState(tabId, pageUrl = '', pageTitle = '', documentId = '') {
    return { schemaVersion: SCHEMA_VERSION, tabId, pageUrl, pageTitle, documentId, media: [], totalDetected: 0, truncated: false, updatedAt: Date.now() };
  }

  function sanitizeMedia(value) {
    if (!value || typeof value !== 'object' || typeof value.url !== 'string' || !value.url) return null;
    try {
      if (!['http:', 'https:'].includes(new URL(value.url).protocol)) return null;
    } catch (_) { return null; }
    if (!MEDIA_TYPES.has(value.mediaType)) return null;
    let name = typeof value.name === 'string' ? value.name.trim() : '';
    const suffix = sourceSuffix(value.format);
    if (suffix && name.toLowerCase().endsWith(suffix)) name = name.slice(0, -suffix.length).trimEnd();
    let referer;
    try {
      const ref = new URL(value.referer);
      if (['http:', 'https:'].includes(ref.protocol) && !ref.username && !ref.password && ref.href.length <= 2048) {
        ref.hash = '';
        referer = ref.href;
      }
    } catch (_) { /* Missing or invalid Referer. */ }
    const userAgent = typeof value.userAgent === 'string' && value.userAgent.length <= 512 &&
      !/["\x00-\x1f\x7f]|\\$/.test(value.userAgent) ? value.userAgent : undefined;
    return {
      name: name.slice(0, 200) || 'Media',
      url: value.url,
      format: typeof value.format === 'string' && value.format ? value.format.slice(0, 20) : 'unknown',
      mediaType: value.mediaType,
      timestamp: Number.isFinite(value.timestamp) ? value.timestamp : Date.now(),
      ...(referer ? { referer } : {}),
      ...(userAgent ? { userAgent } : {})
    };
  }

  function normalizeMediaLimit(value) {
    const limit = Number(value);
    return Number.isInteger(limit) && limit >= MIN_MEDIA_PER_TAB && limit <= MAX_CONFIGURABLE_MEDIA ? limit : MAX_MEDIA_PER_TAB;
  }

  function normalizeState(value, tabId, mediaLimit = MAX_MEDIA_PER_TAB) {
    if (!isValidTabId(tabId) || !value || typeof value !== 'object') return null;
    let source = value;
    if (value.schemaVersion !== SCHEMA_VERSION && Array.isArray(value.allVideos)) {
      source = { schemaVersion: SCHEMA_VERSION, tabId, pageUrl: '', pageTitle: value.title || '', media: value.allVideos,
        totalDetected: value.allVideos.length, truncated: false, updatedAt: value.timestamp || Date.now() };
    }
    if (source.schemaVersion !== SCHEMA_VERSION) return null;
    const rawMedia = Array.isArray(source.media) ? source.media : [];
    const limit = normalizeMediaLimit(mediaLimit);
    const media = rawMedia.map(sanitizeMedia).filter(Boolean).slice(-limit);
    return {
      schemaVersion: SCHEMA_VERSION,
      tabId,
      pageUrl: typeof source.pageUrl === 'string' ? source.pageUrl : '',
      pageTitle: typeof source.pageTitle === 'string' ? source.pageTitle : '',
      documentId: typeof source.documentId === 'string' ? source.documentId : '',
      media,
      totalDetected: Math.max(media.length, Number.isFinite(source.totalDetected) ? source.totalDetected : media.length),
      truncated: Boolean(source.truncated) || rawMedia.length > limit,
      updatedAt: Number.isFinite(source.updatedAt) ? source.updatedAt : Date.now()
    };
  }

  function addMedia(state, value, mediaLimit = MAX_MEDIA_PER_TAB) {
    const media = sanitizeMedia(value);
    if (!media) return { state, added: false, reason: 'invalid-media' };
    const existing = state.media.find(item => item.url === media.url);
    if (existing) {
      const referer = media.referer || existing.referer;
      const userAgent = media.userAgent || existing.userAgent;
      if (referer === existing.referer && userAgent === existing.userAgent)
        return { state, added: false, reason: 'duplicate' };
      return { state, added: false, updatedContext: { ...existing, referer, userAgent } };
    }
    const next = { ...state, media: [...state.media, media], totalDetected: (state.totalDetected || state.media.length) + 1, updatedAt: Date.now() };
    const limit = normalizeMediaLimit(mediaLimit);
    if (next.media.length > limit) { next.media = next.media.slice(-limit); next.truncated = true; }
    return { state: next, added: true };
  }

  root.MediaState = { SCHEMA_VERSION, MAX_MEDIA_PER_TAB, MIN_MEDIA_PER_TAB, MAX_CONFIGURABLE_MEDIA, STATE_TTL_MS, STORAGE_PREFIX, LEGACY_STORAGE_PREFIX,
    isValidTabId, storageKey, legacyStorageKey, credentialsPrefix, credentialsKey, createState, sanitizeMedia, normalizeMediaLimit, normalizeState, addMedia, sourceSuffix, reserveMediaName };
})(globalThis);
