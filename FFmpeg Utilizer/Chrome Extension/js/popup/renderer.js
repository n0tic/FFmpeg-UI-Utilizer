(function (root) {
  class MediaRenderer {
    constructor(container) { this.container = container; }
    render(media, qualities) { this.container.replaceChildren(...media.map((item, index) => this.item(item, index, qualities.get(item.url)))); }
    element(tag, className, text = '') { const node = document.createElement(tag); if (className) node.className = className; if (text) node.textContent = text; return node; }
    button(className, action, index, title, text) { const node = this.element('button', className, text); node.type = 'button'; node.dataset.action = action; node.dataset.index = String(index); node.title = title; return node; }
    item(media, index, quality) {
      const item = this.element('div', 'video-item'), header = this.element('div', 'video-header'), name = this.element('div', 'video-name');
      const icon = this.element('span', `media-type-icon media-type-${media.mediaType}`, media.mediaType === 'audio' ? '♫' : media.mediaType === 'stream' ? '◉' : '▶');
      name.append(icon, document.createTextNode(media.name));
      const actions = this.element('div', 'video-actions');
      actions.append(this.button('action-btn copy-btn', 'copy', index, 'Copy URL', '⧉'), this.button('action-btn download-btn', 'send', index, 'Send to FFmpeg Utilizer', '⇩'));
      header.append(name, actions); item.append(header);
      const preview = this.element('div', 'media-preview'), controls = this.element('div', 'preview-controls');
      controls.append(this.button('preview-btn primary', 'ffplay', index, 'Preview in ffplay', 'Preview in ffplay'));
      if (media.mediaType === 'stream' && media.format.toLowerCase() === 'm3u8')
        controls.append(this.qualityControl(index, quality));
      if (media.mediaType === 'video' && ['mp4', 'webm', 'ogg'].includes(media.format.toLowerCase()))
        controls.append(this.button('preview-btn', 'open', index, 'Open in browser', 'Open in browser'));
      preview.append(controls); item.append(preview);
      const details = this.element('div', 'video-details');
      details.append(this.element('div', '', `Source format: ${media.format}`), this.element('div', '', `Type: ${media.mediaType}`));
      item.append(details, this.element('div', 'video-url', media.url)); return item;
    }

    qualityControl(index, quality) {
      if (!quality?.variants?.length) {
        const button = this.button('preview-btn', 'quality', index, 'Read available HLS qualities',
          quality?.loading ? 'Checking quality…' : 'Choose quality');
        button.disabled = Boolean(quality?.loading);
        return button;
      }

      const label = this.element('label', 'hls-quality', 'Quality');
      const select = this.element('select', '');
      select.dataset.qualityIndex = String(index);
      select.add(new Option('Auto', ''));
      for (const option of quality.variants) select.add(new Option(option.label, String(option.program)));
      select.value = String(quality.program ?? '');
      label.append(select);
      return label;
    }
  }
  root.MediaRenderer = MediaRenderer;
})(globalThis);
