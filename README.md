<p align="center">
    <img src="https://github.com/n0tic/FFmpeg-UI-Utilizer/raw/master/FFmpeg%20Utilizer/Resources/ffmpegUtilizerLogo.jpg" alt="FFmpeg Utilizer Logo">
    <br />
    <br />
    <img src="http://ForTheBadge.com/images/badges/built-with-love.svg" alt="Built with LOVE">
    <br />
    <img src="https://img.shields.io/github/repo-size/n0tic/FFmpeg-UI-Utilizer?label=Repo%20Size" alt="Repo Size Badge">
    <img src="https://img.shields.io/github/license/n0tic/FFmpeg-UI-Utilizer" alt="License Badge">
    <img alt="GitHub all releases" src="https://img.shields.io/github/downloads/n0tic/FFmpeg-UI-Utilizer/total?color=orange&label=downloads">
  <a href="https://visitorbadge.io/status?path=https%3A%2F%2Fgithub.com%2Fn0tic%2FFFmpeg-UI-Utilizer"><img src="https://api.visitorbadge.io/api/combined?path=https%3A%2F%2Fgithub.com%2Fn0tic%2FFFmpeg-UI-Utilizer&countColor=%23263759&style=flat-square" /></a>
</p>

# FFmpeg Utilizer

FFmpeg Utilizer is a portable Windows app for encoding, cutting, merging, and normalizing media with [FFmpeg](https://ffmpeg.org/). Its optional Chromium extension detects media and sends links to the desktop app for download or preview.

## Table of Contents

- [Preview](#preview)
- [Features](#features)
- [Requirements](#requirements)
- [Install](#install)
- [Chromium extension](#chromium-extension)
- [Build and test](#build-and-test)
- [Issues](#issues)
- [To do](#to-do)
- [Disclaimer](#disclaimer)
- [License](#license)
- [Screenshots](#screenshots)

## Preview 

![Encoder](FFmpeg%20Utilizer/Screenshots/Encoder.png)

UI & Styling may change.

## Features

| Desktop tab | What it does |
| --- | --- |
| **Encoder** | Convert video and audio, copy streams, or change resolution and frame rate. Supports CPU encoders and AMD AMF or NVIDIA NVENC for H.264, HEVC, and AV1 where the GPU, driver, and FFmpeg build support them. |
| **Normalize Audio** | Normalize each audio track to an editable target of −24 LUFS by default. Optional two-pass processing measures tracks first. Copies video and preserves compatible subtitles and chapters. Can export one FLAC file per track and adds a suffix when the output filename is taken. |
| **Cut / Merge** | Cut clips between start and end timestamps with millisecond precision, or join compatible files in the order you choose. |
| **M3U8** | Add HLS URLs, preview with ffplay, and download to MP4. Failed or cancelled downloads appear in red. Hover over a row for the output path or failure details. |
| **Arguments** | Inspect, edit, copy, or run FFmpeg arguments. In Encoder, select a file and click **View Command** to open its arguments with the actual input and output paths. |
| **Updates** | Check for and download Gyan's FFmpeg and ffplay binaries. Desktop app releases are published separately. |

In Encoder, Normalize Audio, Cut, Merge, and M3U8, use **Ctrl+click** to select individual rows or **Shift+click** to select a range. Press **Delete** to remove the selected entries from an idle list. Source files stay on disk.

See the [changelog](CHANGELOG.md) for recent changes.

## Requirements

- Windows with [.NET Framework 4.8](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48).
- `ffmpeg.exe` for processing and `ffplay.exe` for previews. Set their paths in **Settings**, or have the app download the [Gyan Essentials build](https://www.gyan.dev/ffmpeg/builds/).
- A Chromium browser for the optional Media Detector extension. Internet access is needed for remote streams and tool downloads.

## Install

1. Download and unpack a Windows build from [GitHub Releases](https://github.com/n0tic/FFmpeg-UI-Utilizer/releases).
2. Run `FFmpeg Utilizer.exe`.
3. Configure the FFmpeg and ffplay paths in **Settings**, or use the app's built-in tool downloader.

## Chromium extension

The Manifest V3 Media Detector finds video, audio, and HLS URLs in the current tab and sends selected items to the running desktop app.

1. In desktop **Settings**, switch the URI listener to **Active**. The default port is `288`. Enable **Auto Start** if you want the listener to start with the app, then save the settings.
2. Open `chrome://extensions` in Chromium, enable **Developer mode**, and use **Load unpacked** to select the [Chrome Extension folder](FFmpeg%20Utilizer/Chrome%20Extension). Use the extension and desktop build from the same checkout when testing the latest features.
3. Play the media on the page, then open the extension popup. Use **Scan** if the listener is not found. The popup verifies the app's identity and protocol version before sending a request.
4. For an HLS master playlist, click **Choose quality** and select **Auto** or a listed variant. The choice applies to **Send** and **Preview in ffplay**.
5. Click **Send** to add the item to the desktop M3U8 queue, then start the download in the app. **Preview in ffplay** opens the stream immediately through the desktop app. The download result appears in the desktop queue.

When available, the extension reuses the media request's Referer and User-Agent. Cookie and Authorization forwarding is on by default and can be turned off for the current site in the popup's **Settings**. Captured credentials are held in browser session storage, and the desktop app passes them to FFmpeg or ffplay as process arguments. Some sites may still fail if a URL expires or playback depends on a browser-only session.

## Build and test

- Open `FFmpeg Utilizer.sln` in Visual Studio with the **.NET desktop development** workload and the .NET Framework 4.8 targeting pack. Build the solution.
- For extension tests, run `npm install` in the Chrome Extension folder, then run `npm test` for unit tests and `npm run lint` for lint checks. Run `npx playwright install chromium` before `npm run test:integration`. The integration tests open a Chromium window and use local test fixtures.
- See the [extension README](FFmpeg%20Utilizer/Chrome%20Extension/README.md) for its architecture and development commands.

## Issues

Templates to use
- [Create Bug report](https://github.com/n0tic/FFMPEG-UI-Utilizer/issues/new?assignees=&labels=&template=bug_report.md&title=)
- [Create Feature request](https://github.com/n0tic/FFMPEG-UI-Utilizer/issues/new?assignees=&labels=&template=feature_request.md&title=)
- [Ask a question](https://github.com/n0tic/FFMPEG-UI-Utilizer/issues/new?assignees=&labels=&template=ask-a-question.md&title=)

## To do

- [ ] Add a **Check for app updates** button that compares the running desktop version with the latest published GitHub release and opens the release page when a newer build is available.

## Disclaimer

Gyan FFmpeg:
All content is for educational purposes only.
All files are provided as-is with no express or implied warranty.
No liability for content in external links.

Neither I, personally, nor ByteVault Studio are affiliated, associated, endorsed by, or in any way officially connected with FFmpeg or any of its subsidiaries or its affiliates.
FFMPEG Utilizer and all its content is provided "as is" and "with all faults." I makes no representations or warranties of any kind concerning the safety, suitability, inaccuracies, typographical errors, or other components mishaps. I guarantee no accuracy or completeness of any information or usage on or in this project or found by following any link in this readme. There are inherent dangers in the use of any software, and you are solely responsible for determining whether this software is compatible with your equipment and other softwares installed on your equipment. You are also solely responsible for the protection of your equipment and backup of your data, and I nor ByteVault Studio will be liable for any damages you may suffer in connection with using, modifying, or distributing FFMPEG Utilizer.

## License

FFmpeg Utilizer was created by **N0tiC**. Copyright © 2020 N0tiC.

The desktop application is released under the [MIT License](LICENSE). Copies and substantial portions must retain the copyright and permission notices. External FFmpeg and ffplay binaries are covered by their own [license terms](https://ffmpeg.org/legal.html).

## Screenshots

Screenshots are from earlier builds. The Stream Recorder screenshot shows a work-in-progress screen.

![Encoder](FFmpeg%20Utilizer/Screenshots/Encoder.png)
![Cut](FFmpeg%20Utilizer/Screenshots/Cut.png)
![Merge](FFmpeg%20Utilizer/Screenshots/Merge.png)
![M3U8](FFmpeg%20Utilizer/Screenshots/M3U8.png)
![Stream Recorder](FFmpeg%20Utilizer/Screenshots/StreamRecorder.png)
![Arguments](FFmpeg%20Utilizer/Screenshots/Arguments.png)
![Settings](FFmpeg%20Utilizer/Screenshots/Settings.png)
![Updates](FFmpeg%20Utilizer/Screenshots/Updates.png)
