(function (root) {
  class ServerClient {
    constructor({ minPort = 275, maxPort = 300, timeout = 1500 } = {}) { this.minPort = minPort; this.maxPort = maxPort; this.timeout = timeout; this.controllers = new Set(); this.qualityPorts = new Set(); this.contextPorts = new Set(); this.credentialPorts = new Set(); this.requestIdPorts = new Set(); }
    cancel() { for (const controller of this.controllers) controller.abort(); this.controllers.clear(); }
    validPort(value) { const port = Number(value); return Number.isInteger(port) && port >= this.minPort && port <= this.maxPort ? port : null; }
    async request(port, path, { timeout = this.timeout, verifyHealth = false, method = 'GET', headers } = {}) {
      if (!this.validPort(port)) return { ok: false, reason: 'invalid-port' };
      const controller = new AbortController(), timer = setTimeout(() => controller.abort(), timeout);
      this.controllers.add(controller);
      try {
        const response = await fetch(`http://127.0.0.1:${port}${path}`, {
          method, headers, cache: 'no-store', redirect: 'error', signal: controller.signal
        });
        if (!response.ok) return { ok: false, status: response.status, reason: 'http-error' };
        if (verifyHealth) {
          const health = await response.json().catch(() => null);
          if (health?.app !== 'ffmpeg-utilizer' || health?.protocolVersion !== 1)
            return { ok: false, status: response.status, reason: 'unrecognized-server' };
          if (health.hlsQuality === true) this.qualityPorts.add(Number(port));
          if (health.requestContext === true) this.contextPorts.add(Number(port));
          if (health.mediaCredentials === true) this.credentialPorts.add(Number(port));
          if (health.sendRequestIds === true) this.requestIdPorts.add(Number(port));
        }
        return { ok: true, status: response.status, reason: 'ok' };
      } catch (error) { return { ok: false, reason: error.name === 'AbortError' ? 'timeout' : 'network-error' }; }
      finally { clearTimeout(timer); this.controllers.delete(controller); }
    }
    probe(port) {
      this.qualityPorts.delete(Number(port));
      this.contextPorts.delete(Number(port));
      this.credentialPorts.delete(Number(port));
      this.requestIdPorts.delete(Number(port));
      return this.request(port, '/health', { timeout: 800, verifyHealth: true });
    }
    contextHeaders(port, media) {
      const headers = {};
      if (this.contextPorts.has(Number(port))) {
        if (media.referer) headers['X-FFmpeg-Referer'] = encodeURIComponent(media.referer);
        if (media.userAgent) headers['X-FFmpeg-User-Agent'] = encodeURIComponent(media.userAgent);
      }
      if (media.credentials && this.credentialPorts.has(Number(port))) {
        const names = { cookie: 'Cookie', authorization: 'Authorization', origin: 'Origin' };
        for (const [key, name] of Object.entries(names)) {
          if (media.credentials[key]) headers[`X-FFmpeg-Media-${name}`] = encodeURIComponent(media.credentials[key]);
        }
      }
      return headers;
    }
    qualityParameter(port, media) {
      if (!Number.isInteger(media.program) || media.program < 0) return '';
      if (!this.qualityPorts.has(Number(port))) throw new Error('Update the FFmpeg Utilizer desktop app or choose Auto.');
      return `&program=${media.program}`;
    }
    supportsSendRetry(port) { return this.requestIdPorts.has(Number(port)); }
    submit(port, media, requestId = crypto.randomUUID()) {
      // Older listeners also infer the media type from the submitted name.
      const name = media.name + MediaState.sourceSuffix(media.format);
      return this.request(port, `/?addName=${encodeURIComponent(name)}&addURL=${encodeURIComponent(media.url)}&requestId=${encodeURIComponent(requestId)}${this.qualityParameter(port, media)}`, {
        headers: this.contextHeaders(port, media), timeout: 4000
      });
    }
    preview(port, media) {
      return this.request(port, `/preview?url=${encodeURIComponent(media.url)}${this.qualityParameter(port, media)}`, {
        method: 'POST', headers: { 'X-FFmpeg-Utilizer': 'preview', ...this.contextHeaders(port, media) }, timeout: 4000
      });
    }
    async scan(preferred) {
      this.cancel(); const ports = [this.validPort(preferred), ...Array.from({ length: this.maxPort - this.minPort + 1 }, (_, i) => this.minPort + i)].filter((p, i, a) => p && a.indexOf(p) === i);
      for (let i = 0; i < ports.length; i += 4) {
        const batch = ports.slice(i, i + 4); const results = await Promise.all(batch.map(async port => ({ port, result: await this.probe(port) })));
        const found = results.find(item => item.result.ok); if (found) { this.cancel(); return found.port; }
      }
      return null;
    }
  }
  root.ServerClient = ServerClient;
})(globalThis);
