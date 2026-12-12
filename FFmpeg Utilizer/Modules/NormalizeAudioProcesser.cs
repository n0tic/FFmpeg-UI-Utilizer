using FFMPEG_Utilizer.Data;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace FFmpeg_Utilizer.Modules
{
    public class NormalizeAudioProcesser
    {
        private static readonly Dictionary<string, string> outputCodecs =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { ".mp4", "aac" }, { ".mov", "aac" }, { ".mkv", "aac" },
                { ".flv", "aac" }, { ".ts", "aac" }, { ".avi", "libmp3lame" },
                { ".mpeg", "mp2" }, { ".mpg", "mp2" },
                { ".m4a", "aac" }, { ".mp3", "libmp3lame" }, { ".wav", "pcm_s24le" },
                { ".aif", "pcm_s24be" }, { ".aiff", "pcm_s24be" }, { ".flac", "flac" }
            };

        private static readonly HashSet<string> audioContainers = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase) { ".m4a", ".mp3", ".wav", ".aif", ".aiff", ".flac" };

        private readonly Main main;
        private readonly object processLock = new object();
        private CancellationTokenSource cancellation;
        private Process normalizeAudioProcess;

        internal bool normalizeAudioInProcess => cancellation != null;

        public NormalizeAudioProcesser(Main main) => this.main = main;

        internal static bool SupportsExtension(string extension) => outputCodecs.ContainsKey(extension);

        internal void ProcessFileQueue(NormalizeAudioData data)
        {
            try
            {
                data.outputFolder = Directory.CreateDirectory(data.outputFolder).FullName;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                       ex is ArgumentException || ex is NotSupportedException)
            {
                main.notice.SetNotice($"Failed to open output directory: {ex.Message}", NoticeModule.TypeNotice.Error);
                return;
            }

            var source = new CancellationTokenSource();
            cancellation = source;
            string ffmpegPath = main.settings.ffmpegPath;
            main.NormalizeAudio_Progressbar.Value = 0;
            main.NormalizeAudio_Progressbar.Maximum = data.queue.Count;
            main.NormalizeAudio_StartNormalizingAudioButton.Text = "Stop Process";
            main.NormalizeAudio_StartNormalizingAudioButton.FlatAppearance.BorderColor = Color.FromArgb(255, 128, 128);

            foreach (ListViewItem item in main.NormalizeAudio_ListView.Items)
                SetItemStatus(item.Text, "Waiting", Color.Empty, "");

            new Thread(() => ProcessQueue(data, ffmpegPath, source)).Start();
        }

        private void ProcessQueue(NormalizeAudioData data, string ffmpegPath, CancellationTokenSource source)
        {
            int finished = 0;
            int failed = 0;
            try
            {
                foreach (FileInfo input in data.queue)
                {
                    if (source.IsCancellationRequested)
                        break;

                    UpdateUi(() => SetItemStatus(input.FullName, "Working...", Color.Empty, ""));
                    try
                    {
                        string[] outputs = NormalizeFile(input, data, ffmpegPath, source.Token);
                        finished++;
                        UpdateUi(() => SetItemStatus(input.FullName, "Finished", Color.Honeydew, string.Join("\n", outputs)));
                    }
                    catch (OperationCanceledException)
                    {
                        UpdateUi(() => SetItemStatus(input.FullName, "Aborted", Color.Empty, ""));
                        break;
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        UpdateUi(() => SetItemStatus(input.FullName, "Failed", Color.MistyRose, ex.Message));
                    }

                    UpdateUi(() => main.NormalizeAudio_Progressbar.Value++);
                }
            }
            finally
            {
                UpdateUi(() =>
                {
                    cancellation = null;
                    bool stopped = source.IsCancellationRequested;
                    source.Dispose();
                    main.NormalizeAudio_StartNormalizingAudioButton.Text = "Start Process";
                    main.NormalizeAudio_StartNormalizingAudioButton.FlatAppearance.BorderColor = Color.FromArgb(99, 172, 229);
                    if (!stopped && failed == 0 && finished > 0)
                        SystemSounds.Exclamation.Play();
                    string outcome = stopped ? "cancelled" : "complete";
                    var level = stopped ? NoticeModule.TypeNotice.Info
                        : failed == 0 ? NoticeModule.TypeNotice.Success
                        : finished == 0 ? NoticeModule.TypeNotice.Error : NoticeModule.TypeNotice.Warning;
                    main.notice.SetNotice($"Normalize Audio {outcome}: {finished} finished, {failed} failed.", level);
                });
            }
        }

        private string[] NormalizeFile(FileInfo input, NormalizeAudioData data, string ffmpegPath, CancellationToken token)
        {
            string extension = data.exportFlac ? ".flac" : input.Extension;
            string codec = outputCodecs[extension];
            string inputArgument = $"-i \"{input.FullName}\"";
            string probe = RunFfmpeg(ffmpegPath, $"{inputArgument} -map 0:a? -c copy -t 0 -f null NUL",
                data.hideConsole, token);
            int mappingStart = probe.IndexOf("Stream mapping:", StringComparison.Ordinal);
            string inputSummary = mappingStart >= 0 ? probe.Substring(0, mappingStart) : probe;
            Match[] tracks = Regex.Matches(inputSummary,
                @"(?m)^[ \t]*Stream #0:\d+[^:\r\n]*: Audio:[^\r\n]*?\b(?<rate>\d+) Hz")
                .Cast<Match>().ToArray();
            if (tracks.Length == 0)
                throw new InvalidOperationException("FFmpeg found no audio tracks.");

            bool separateTracks = audioContainers.Contains(extension);
            int outputCount = separateTracks ? tracks.Length : 1;
            string target = "I=" + data.loudnessTarget.ToString(CultureInfo.InvariantCulture);
            var filters = new string[tracks.Length];
            for (int i = 0; i < tracks.Length; i++)
            {
                filters[i] = "loudnorm=" + target;
                if (data.twoPass)
                {
                    string stats = RunFfmpeg(ffmpegPath,
                        $"{inputArgument} -map 0:a:{i} -af {filters[i]}:print_format=json -f null NUL",
                        data.hideConsole, token);
                    filters[i] += MeasuredOptions(stats);
                }
                filters[i] += ",aresample=" + tracks[i].Groups["rate"].Value;
                if (codec == "flac")
                    filters[i] += ",asetnsamples=n=4096:p=0";
            }

            var stagedPaths = new List<string>();
            var outputNames = new List<string>();
            var outputs = new List<string>();
            try
            {
                string arguments = inputArgument;
                for (int i = 0; i < outputCount; i++)
                {
                    token.ThrowIfCancellationRequested();
                    string stagedPath = Path.Combine(data.outputFolder, $".normalize-{Guid.NewGuid():N}{extension}");
                    stagedPaths.Add(stagedPath);
                    string name = Path.GetFileNameWithoutExtension(input.Name);
                    if (outputCount > 1)
                        name += $" - Track {i + 1}";
                    outputNames.Add(name);

                    if (separateTracks)
                        arguments += $" -map 0:a:{i} -c:a {codec} -filter:a \"{filters[i]}\"";
                    else
                    {
                        arguments += $" -map 0:v? -map 0:a -map 0:s? -map_chapters 0 -c copy -c:a {codec}";
                        if (extension.Equals(".mkv", StringComparison.OrdinalIgnoreCase))
                            arguments += " -map 0:t?";
                        for (int track = 0; track < tracks.Length; track++)
                            arguments += $" -filter:a:{track} \"{filters[track]}\"";
                    }

                    arguments += $" \"{stagedPath}\"";
                }

                RunFfmpeg(ffmpegPath, arguments, data.hideConsole, token);
                foreach (string stagedPath in stagedPaths)
                {
                    if (!File.Exists(stagedPath) || new FileInfo(stagedPath).Length == 0)
                        throw new IOException("FFmpeg did not produce the expected output.");
                }

                token.ThrowIfCancellationRequested();
                for (int i = 0; i < outputCount; i++)
                    outputs.Add(PublishOutput(stagedPaths[i], data.outputFolder, outputNames[i], extension));

                return outputs.ToArray();
            }
            finally
            {
                foreach (string path in stagedPaths)
                {
                    try { File.Delete(path); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        private static string MeasuredOptions(string stats)
        {
            string[] keys = { "input_i", "input_lra", "input_tp", "input_thresh", "target_offset" };
            string[] options = { "measured_I", "measured_LRA", "measured_TP", "measured_thresh", "offset" };
            var values = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                Match match = Regex.Match(stats, $"\"{keys[i]}\"\\s*:\\s*\"([^\"]+)\"");
                if (!match.Success)
                    throw new InvalidOperationException("FFmpeg did not return loudness measurements.");

                string value = match.Groups[1].Value;
                // Silent tracks have non-finite measurements and use the single-pass filter.
                if (!decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                    return "";
                values[i] = $":{options[i]}={value}";
            }

            return string.Concat(values) + ":linear=true";
        }

        private string RunFfmpeg(string ffmpegPath, string arguments, bool hideConsole, CancellationToken token)
        {
            using (var process = new Process
            {
                StartInfo = new ProcessStartInfo(ffmpegPath, "-hide_banner -nostdin -nostats -n " + arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = hideConsole,
                    RedirectStandardError = true
                }
            })
            {
                lock (processLock)
                {
                    token.ThrowIfCancellationRequested();
                    process.Start();
                    normalizeAudioProcess = process;
                }

                try
                {
                    string log = process.StandardError.ReadToEnd();
                    process.WaitForExit();
                    token.ThrowIfCancellationRequested();
                    if (process.ExitCode != 0)
                    {
                        string[] lines = log.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        throw new InvalidOperationException($"FFmpeg exited with code {process.ExitCode}.\n" +
                            string.Join("\n", lines.Skip(Math.Max(0, lines.Length - 10))));
                    }

                    return log;
                }
                finally
                {
                    lock (processLock)
                        normalizeAudioProcess = null;
                }
            }
        }

        private static string PublishOutput(string stagedPath, string folder, string name, string extension)
        {
            for (int index = 0; ; index++)
            {
                string suffix = index == 0 ? "" : index == 1 ? " (normalized)" : $" (normalized {index})";
                string path = Path.Combine(folder, name + suffix + extension);
                try
                {
                    // File.Move fails if the destination already exists, including concurrent writes.
                    File.Move(stagedPath, path);
                    return path;
                }
                catch (IOException) when (File.Exists(path)) { }
            }
        }

        private void SetItemStatus(string inputPath, string status, Color color, string details)
        {
            var item = main.NormalizeAudio_ListView.FindItemWithText(inputPath, false, 0, false);
            if (item == null)
                return;

            item.SubItems[1].Text = status;
            item.UseItemStyleForSubItems = false;
            item.SubItems[1].BackColor = color;
            item.ToolTipText = details;
        }

        private void UpdateUi(Action update)
        {
            try { main.BeginInvoke(update); }
            catch (InvalidOperationException) { }
        }

        internal void KillThreads()
        {
            lock (processLock)
            {
                cancellation?.Cancel();
                try { normalizeAudioProcess?.Kill(); }
                catch (Win32Exception) { }
                catch (InvalidOperationException) { }
            }
        }
    }
}
