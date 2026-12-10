(function (root) {
  class Diagnostics {
    constructor(scope, enabled = false) { this.scope = scope; this.enabled = enabled; this.events = []; }
    setEnabled(value) { this.enabled = Boolean(value); }
    record(level, event, details = {}) {
      const entry = { time: new Date().toISOString(), scope: this.scope, level, event, ...details };
      this.events.push(entry); if (this.events.length > 250) this.events.shift();
      if (level === 'error') console.error(`[${this.scope}] ${event}`, details);
      else if (level === 'warn') console.warn(`[${this.scope}] ${event}`, details);
      else if (this.enabled) console.info(`[${this.scope}] ${event}`, details);
    }
    export() { return this.events.map(({ url, pageUrl, ...entry }) => ({ ...entry, ...(url || pageUrl ? { location: '[redacted]' } : {}) })); }
  }
  root.Diagnostics = Diagnostics;
})(globalThis);
