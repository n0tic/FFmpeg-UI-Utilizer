(function (root) {
  function parseVariants(text, source) {
    const lines = text.trim().split(/\r?\n/).map(line => line.trim());
    if (lines[0] !== '#EXTM3U') return [];

    const variants = [];
    let attributes = null;
    let program = 0;
    for (const line of lines) {
      if (line.startsWith('#EXT-X-STREAM-INF:')) {
        attributes = line.slice('#EXT-X-STREAM-INF:'.length);
      } else if (attributes !== null && line && !line.startsWith('#')) {
        let url;
        try { url = new URL(line, source); } catch (_) { /* Ignore malformed variant URLs. */ }
        if (url && ['http:', 'https:'].includes(url.protocol)) {
          const fields = new Map(Array.from(attributes.matchAll(/([A-Z0-9-]+)=("[^"]*"|[^,]*)/g),
            match => [match[1], match[2].replace(/^"|"$/g, '')]));
          const resolution = fields.get('RESOLUTION');
          const height = Number(resolution?.match(/^\d+x(\d+)$/i)?.[1]) || 0;
          const bandwidth = Number(fields.get('BANDWIDTH')) || 0;
          const frameRate = Number(fields.get('FRAME-RATE')) || 0;
          const details = [height && `${height}p`, frameRate && `${Math.round(frameRate)} fps`,
            bandwidth && `${Number((bandwidth / 1e6).toFixed(2))} Mbps`].filter(Boolean);
          variants.push({ program, height, bandwidth, label: details.join(' · ') || `Variant ${program + 1}` });
        }
        program++;
        attributes = null;
      }
    }

    const labels = new Map();
    for (const variant of variants) labels.set(variant.label, (labels.get(variant.label) || 0) + 1);
    for (const variant of variants) {
      if (labels.get(variant.label) > 1) variant.label += ` · Variant ${variant.program + 1}`;
    }
    return variants.sort((a, b) => b.height - a.height || b.bandwidth - a.bandwidth);
  }

  async function loadVariants(url, credentials) {
    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 5000);
    try {
      const headers = credentials?.authorization ? { Authorization: credentials.authorization } : undefined;
      const response = await fetch(url, {
        signal: controller.signal, credentials: credentials ? 'include' : 'omit', headers
      });
      if (!response.ok || !response.body) throw new Error('Could not read the HLS playlist.');
      const reader = response.body.getReader();
      const decoder = new TextDecoder();
      let text = '', size = 0;
      try {
        for (;;) {
          const { value, done } = await reader.read();
          if (done) break;
          size += value.byteLength;
          if (size > 1024 * 1024) throw new Error('The HLS playlist is too large to inspect.');
          text += decoder.decode(value, { stream: true });
        }
        return parseVariants(text + decoder.decode(), response.url || url);
      } finally {
        await reader.cancel().catch(() => {});
        reader.releaseLock();
      }
    } finally { clearTimeout(timeout); }
  }

  root.HlsQuality = { parseVariants, loadVariants };
})(globalThis);
