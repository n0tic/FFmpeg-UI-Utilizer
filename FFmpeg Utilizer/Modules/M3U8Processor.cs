using FFmpeg_Utilizer.Data;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FFmpeg_Utilizer.Modules
{
    public class M3U8Processor
    {
        private const int FinalizationTimeoutMs = 8000;
        private readonly Main main;
        private CancellationTokenSource stopRequest;

        internal bool inProcess => stopRequest != null;

        public M3U8Processor(Main main) => this.main = main;

        internal void StopAndSave()
        {
            if (stopRequest == null || stopRequest.IsCancellationRequested) return;
            main.M3U8_StartButton.Text = "Saving...";
            main.M3U8_StartButton.Enabled = false;
            stopRequest.Cancel();
        }

        internal async Task ProcessFileQueue(M3U8ProcesserData data, bool multiDownload, int simultaneousDownloads = 1)
        {
            if (inProcess)
            {
                StopAndSave();
                return;
            }

            string ffmpegPath = main.settings.ffmpegPath;
            if (!File.Exists(ffmpegPath))
            {
                main.notice.SetNotice("You need to specify a location of \"ffmpeg.exe\" to use this function.", NoticeModule.TypeNotice.Error);
                return;
            }

            var rows = main.M3U8_listView.Items.Cast<ListViewItem>().ToArray();
            var jobs = data.queue.ToArray();
            var outputNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            main.M3U8_listView.ShowItemToolTips = true;
            main.M3U8_ProgressBar.Value = 0;
            main.M3U8_ProgressBar.Maximum = jobs.Length;
            main.M3U8_StartButton.Text = "Stop && Save";
            main.M3U8_StartButton.FlatAppearance.BorderColor = Color.FromArgb(255, 128, 128);

            using (var source = new CancellationTokenSource())
            using (var slots = new SemaphoreSlim(multiDownload ? Math.Max(1, simultaneousDownloads) : 1))
            {
                stopRequest = source;
                try
                {
                    var tasks = new Task[jobs.Length];
                    for (int i = 0; i < jobs.Length; i++)
                    {
                        ListViewItem row = rows[i];
                        row.SubItems[2].Text = "• Waiting";
                        row.BackColor = main.M3U8_listView.BackColor;
                        row.ToolTipText = "";

                        string outputName = ReserveOutputName(jobs[i].name, outputNames);
                        tasks[i] = DownloadAsync(jobs[i], row, outputName, data, ffmpegPath, slots, source.Token);
                    }

                    await Task.WhenAll(tasks);
                }
                finally
                {
                    stopRequest = null;
                    main.M3U8_StartButton.Text = "Start M3U8";
                    main.M3U8_StartButton.Enabled = true;
                    main.M3U8_StartButton.FlatAppearance.BorderColor = Color.FromArgb(99, 172, 229);
                    if (!source.IsCancellationRequested)
                        SystemSounds.Exclamation.Play();
                }
            }
        }

        private async Task DownloadAsync(M3U8Argument job, ListViewItem row, string outputName, M3U8ProcesserData data,
            string ffmpegPath, SemaphoreSlim slots, CancellationToken token)
        {
            string details;
            string historyMessage;
            var historyType = NoticeModule.TypeNotice.Error;
            bool slotAcquired = false;
            bool cancelled = false;
            bool success = false;
            bool savedEarly = false;
            try
            {
                await slots.WaitAsync(token);
                slotAcquired = true;
                token.ThrowIfCancellationRequested();
                row.SubItems[2].Text = "Working...";
                string path = Path.Combine(data.outputFolder, outputName);
                var result = await SaveDownloadAsync(ffmpegPath, job, path, data.hideConsole, token);
                success = true;
                savedEarly = result.Stopped;
                details = path + (result.Recovered ? Environment.NewLine + "Saved the complete fragments available on disk." : "");
                historyMessage = result.Recovered ? "Recording stopped. Saved the complete fragments available on disk."
                    : savedEarly ? "Recording stopped and saved." : "FFmpeg finished the download.";
                historyType = NoticeModule.TypeNotice.Success;
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
                details = "Download cancelled before FFmpeg started.";
                historyMessage = details;
                historyType = NoticeModule.TypeNotice.Info;
            }
            catch (Exception ex)
            {
                details = ex.Message;
                historyMessage = "The download failed. Hover over the failed row for details.";
            }
            finally
            {
                if (slotAcquired) slots.Release();
            }

            row.SubItems[2].Text = cancelled ? "Cancelled" : savedEarly ? "✓ Saved" : success ? "✓ Finished" : "✗ Failed";
            row.BackColor = cancelled ? main.M3U8_listView.BackColor
                : success ? Color.FromArgb(192, 255, 192) : Color.FromArgb(255, 192, 192);
            row.ToolTipText = details;
            main.notice.Log("M3U8", historyMessage, historyType);
            main.M3U8_ProgressBar.Value++;
        }

        internal static string BuildDownloadArguments(M3U8Argument job, string path)
        {
            string selection = job.program.HasValue ? $" -map 0:p:{job.program.Value}:v:0 -map 0:p:{job.program.Value}:a:0?" : "";
            // Let the MP4 muxer inspect the first packets so it can auto-convert ADTS AAC from HLS.
            return $"-n{M3U8Argument.HttpInputOptions(job.referer, job.userAgent, job.requestHeaders)} -i \"{job.url}\"{selection}" +
                $" -c copy -movflags +frag_keyframe+default_base_moof -frag_duration 1000000 -flush_packets 1 \"{path}\"";
        }

        private static async Task<(bool Stopped, bool Recovered)> SaveDownloadAsync(string ffmpegPath, M3U8Argument job,
            string path, bool hideConsole, CancellationToken token)
        {
            string directory = Path.GetDirectoryName(path);
            string staging = Path.Combine(directory, $".recording-{Guid.NewGuid():N}.mp4");
            string ready = Path.Combine(directory, $".finalizing-{Guid.NewGuid():N}.mp4");
            bool saved = false;
            try
            {
                var result = await Task.Run(() => Capture(ffmpegPath, job, staging, hideConsole, token), token)
                    .ConfigureAwait(false);
                if (result.ExitCode != 0 && !result.Forced)
                    throw new IOException($"FFmpeg exited with code {result.ExitCode}.");

                // Remux the completed fragments into a conventional MP4 before publishing the output.
                string args = $"-nostdin -n -abort_on empty_output -fflags +discardcorrupt -i \"{staging}\" -map 0 -c copy \"{ready}\"";
                await FFmpegJob.RunAsync(ffmpegPath, args, ready, true, CancellationToken.None).ConfigureAwait(false);
                if (File.Exists(path)) File.Replace(ready, path, null);
                else File.Move(ready, path);
                saved = true;
                return (result.Stopped, result.Forced);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException) && HasRecording(staging))
            {
                throw new IOException(ex.Message + Environment.NewLine + "Partial recording: " + staging, ex);
            }
            finally
            {
                DeleteTemporaryFile(ready);
                if (saved || !HasRecording(staging)) DeleteTemporaryFile(staging);
            }
        }

        private static bool HasRecording(string path)
        {
            var file = new FileInfo(path);
            return file.Exists && file.Length > 0;
        }

        private static (int ExitCode, bool Stopped, bool Forced) Capture(string ffmpegPath, M3U8Argument job, string path,
            bool hideConsole, CancellationToken token)
        {
            using (var process = new Process
            {
                StartInfo = new ProcessStartInfo(ffmpegPath, "-stdin " + BuildDownloadArguments(job, path))
                {
                    UseShellExecute = false,
                    CreateNoWindow = hideConsole,
                    RedirectStandardInput = true
                }
            })
            {
                if (!string.IsNullOrEmpty(job.requestHeaders))
                    process.StartInfo.EnvironmentVariables.Remove("FFREPORT");
                token.ThrowIfCancellationRequested();
                process.Start();
                while (!process.WaitForExit(100))
                {
                    if (token.IsCancellationRequested)
                    {
                        bool forced = StopRecording(process);
                        return (process.ExitCode, true, forced);
                    }
                }
                return (process.ExitCode, false, false);
            }
        }

        private static bool StopRecording(Process process)
        {
            try
            {
                process.StandardInput.WriteLine("q");
                process.StandardInput.Flush();
            }
            catch (IOException) { }

            if (process.WaitForExit(FinalizationTimeoutMs)) return false;

            try { process.Kill(); }
            catch (InvalidOperationException) when (process.HasExited) { }
            catch (Win32Exception) when (process.HasExited) { }
            process.WaitForExit();
            return true;
        }

        private static void DeleteTemporaryFile(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static string ReserveOutputName(string title, HashSet<string> outputNames)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            string name = new string(title.Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray());
            name = Regex.Replace(name,
                @"\.(m3u8|mpd|ts|mp4|avi|mov|wmv|flv|mkv|webm|ogv|3gp|m4v|mp3|wav|ogg|aac|m4a|flac|wma)$",
                "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            name = name.Substring(0, Math.Min(100, name.Length)).Trim().TrimEnd('.', ' ');
            if (string.IsNullOrEmpty(name))
                name = "Stream";
            if (Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])\s*(\.|$)", RegexOptions.IgnoreCase))
                name = "_" + name;

            string filename = name + ".mp4";
            for (int suffix = 2; !outputNames.Add(filename); suffix++)
                filename = $"{name} ({suffix}).mp4";
            return filename;
        }
    }
}
