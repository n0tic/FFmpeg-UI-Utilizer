# Changelog

## Unreleased

### Added

- Chromium extension 0.1.8 adds a browser regression test for HLS quality and credential handoff to download and preview.

- Chromium extension 0.1.7 forwards Cookie, Authorization, and Origin for downloads and ffplay previews, with a default-on per-site setting.

- Chromium extension 0.1.6 reuses the media request's Referer and User-Agent for desktop downloads and ffplay previews when available.

- Chromium extension 0.1.5 adds an HLS quality selector for downloads and ffplay previews.

- Chromium extension 0.1.2 adds ffplay previews and shows the installed version in popup Settings.

- Added NVIDIA NVENC choices for H.264, HEVC, and AV1, and labeled the CPU and GPU encoder choices.
- Added an editable loudness target with a default of −24 LUFS, optional two-pass processing, and FLAC export to Normalize Audio.
- Added a Copy Command button to the Arguments tab.
- Added View Command in Encoder to show the selected file's FFmpeg arguments.

### Changed

- The Encoder, Normalize Audio, M3U8, Cut, and Merge lists support Ctrl and Shift selection. Delete removes all selected rows when the list is idle.

- Chromium extension 0.1.4 combines the page title and a shortened source filename, adding a number only for duplicate names.

- Relicensed the desktop application under MIT and credited N0tiC in the license and app footer.

- Normalize Audio chooses a codec that fits the output format, normalizes each audio track, preserves compatible video, subtitles, and chapters, and protects existing output files.
- Removed the company website and contact entries from the About window.
- Encoding leaves the clipboard available for explicit copy actions.

### Fixed

- Fixed a Chromium extension race that could drop media detected just after a page opened.

- Chromium extension 0.1.3 uses readable titles and separates the detected format from the title. Desktop M3U8 downloads use a single .mp4 suffix.

- The Chromium extension verifies the desktop listener's identity and protocol version before sending media.

- Cut uses the interval between start and end timestamps and correctly formats milliseconds.
- The Encoder chooses the container from the output extension and uses fast-start only for MP4 and MOV.
- The 23.976 FPS option uses the exact `24000/1001` rate.
- Merge accepts filenames containing hash signs and apostrophes.
- M3U8 downloads report FFmpeg failures and cancellations in red, update the correct queue row, and handle invalid or duplicate output names.
- GPU codecs use FFmpeg's hardware encoder defaults in place of the software preset and tuner options.
