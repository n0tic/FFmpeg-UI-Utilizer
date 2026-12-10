(function (root) {
  const MIME = new Map([
    ['application/vnd.apple.mpegurl', ['stream', 'm3u8']], ['application/x-mpegurl', ['stream', 'm3u8']],
    ['application/dash+xml', ['stream', 'mpd']], ['video/mp4', ['video', 'mp4']], ['video/webm', ['video', 'webm']],
    ['audio/mpeg', ['audio', 'mp3']], ['audio/mp4', ['audio', 'm4a']], ['audio/webm', ['audio', 'webm']],
    ['audio/ogg', ['audio', 'ogg']], ['audio/wav', ['audio', 'wav']], ['audio/flac', ['audio', 'flac']]
  ]);
  class MediaClassifier {
    constructor() {
      this.video = /\.(mp4|avi|mov|wmv|flv|mkv|webm|ogv|3gp|m4v)([?#].*)?$/i;
      this.audio = /\.(mp3|wav|ogg|aac|m4a|flac|wma)([?#].*)?$/i;
      this.stream = /(\.m3u8|playlist\.m3u8|index\.m3u8|stream\.mpd|video\.mpd|dash\.mpd)([?#].*)?$/i;
    }
    fromRequest(url) {
      if (!this.allowed(url)) return null; const clean = url.split('?')[0], lower = url.toLowerCase();
      if (this.audio.test(clean)) return this.result('audio', this.format(url), 'url');
      if (this.stream.test(clean) || lower.includes('m3u8')) return this.result('stream', this.format(url), 'url');
      if (this.video.test(clean)) return this.result('video', this.format(url), 'url'); return null;
    }
    fromResponse(url, headers = []) {
      if (!this.allowed(url)) return null;
      const mime = headers.find(h => h.name?.toLowerCase() === 'content-type')?.value?.split(';')[0].trim().toLowerCase();
      const found = MIME.get(mime); if (found) return this.result(found[0], found[1], 'content-type', mime);
      if (mime?.startsWith('video/')) return this.result('video', mime.slice(6), 'content-type', mime);
      if (mime?.startsWith('audio/')) return this.result('audio', mime.slice(6), 'content-type', mime);
      return this.fromRequest(url);
    }
    result(mediaType, format, evidence, mime = '') { return { mediaType, format, evidence, mime }; }
    allowed(url) { try { const u = new URL(url); return ['http:', 'https:'].includes(u.protocol) && !/\.(ts|m4s|cmfv|cmfa)$/i.test(u.pathname) && !/manifest\.(json|webmanifest)$/i.test(u.pathname); } catch (_) { return false; } }
    format(url) { const s = url.toLowerCase(); if (s.includes('m3u8')) return 'm3u8'; if (s.includes('.mpd')) return 'mpd'; try { return new URL(url).pathname.match(/\.([a-z0-9]+)$/i)?.[1]?.toLowerCase() || 'unknown'; } catch (_) { return 'unknown'; } }
  }
  root.MediaClassifier = MediaClassifier;
})(globalThis);
