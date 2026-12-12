# Changelog

The desktop app and Chromium extension have independent version numbers.

## Desktop app

### 0.2.3 Alpha (current source version)

- Added a notification history window and timed banners.
- Switched the FFmpeg and ffplay updater to GitHub Releases.
- Cancelled M3U8 jobs update their queue status and batch progress even if they were still waiting.
- Removed the unfinished Stream Recorder tab. M3U8 records live streams and can stop and save active recordings.
- Changing Windows regional formats no longer prevents settings from loading.
- Cut and Merge handle an immediate stop and report FFmpeg failures. Encoder distinguishes failed jobs from files skipped because overwrite is disabled.

### 0.2.2 Alpha

#### Added

- NVIDIA NVENC choices for H.264, HEVC, and AV1, with labels for CPU and GPU encoders.
- An editable Normalize Audio loudness target of −24 LUFS by default, optional two-pass processing, and FLAC export.
- **View Command** in Encoder and **Copy Command** in Arguments.

#### Changed

- Normalize Audio chooses a codec that fits the output format, normalizes each audio track, preserves compatible video, subtitles, and chapters, and protects existing output files.
- Encoder, Normalize Audio, M3U8, Cut, and Merge support Ctrl and Shift selection. Delete removes all selected rows when the list is idle.
- Relicensed the desktop app under MIT and credited N0tiC in the license and app footer.
- Removed the company website and contact entries from About.
- Encoding leaves the clipboard available for explicit copy actions.

#### Fixed

- Cut uses the interval between start and end timestamps and correctly formats milliseconds.
- Encoder chooses the container from the output extension and uses fast-start only for MP4 and MOV.
- The 23.976 FPS option uses the exact `24000/1001` rate.
- Merge accepts filenames containing hash signs and apostrophes.
- M3U8 downloads report FFmpeg failures and cancellations in red, update the correct queue row, and handle invalid or duplicate output names.
- M3U8 output filenames use a single `.mp4` suffix.
- GPU codecs use FFmpeg's hardware encoder defaults in place of the software preset and tuner options.

## Chromium extension

### 0.1.11

- Send All continues after the popup closes and shows the latest batch progress when reopened.

### 0.1.10

- Reloading a page clears the previous document’s detected media and request credentials, even when the URL is unchanged.

### 0.1.9

- Prevents duplicate queue entries when a Send request is retried against a compatible desktop listener.

### 0.1.8

- Fixed a race that could drop media detected just after a page opened.
- Added a Chromium regression test for HLS quality, credential handoff to download and preview, and per-site opt-out.

### 0.1.7

- Added Cookie, Authorization, and Origin forwarding for downloads and ffplay previews, with a default-on per-site setting.

### 0.1.6

- Reused the media request's Referer and User-Agent for desktop downloads and ffplay previews when available.

### 0.1.5

- Added an HLS quality selector for downloads and ffplay previews.

### 0.1.4

- Combined the page title and a shortened source filename, adding a number only for duplicate names.

### 0.1.3

- Used readable titles and displayed the detected source format separately.

### 0.1.2

- Added ffplay previews and displayed the installed version in popup Settings.
- Verified the desktop listener's identity and protocol version before sending media.
