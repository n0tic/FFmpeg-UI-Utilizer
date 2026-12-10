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
        private readonly Main main;
        private CancellationTokenSource cancellation;

        internal bool inProcess => cancellation != null;

        public M3U8Processor(Main main) => this.main = main;

        internal async Task ProcessFileQueue(M3U8ProcesserData data, bool multiDownload, int simultaneousDownloads = 1)
        {
            if (inProcess)
            {
                cancellation.Cancel();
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
            main.M3U8_StartButton.Text = "Stop M3U8";
            main.M3U8_StartButton.FlatAppearance.BorderColor = Color.FromArgb(255, 128, 128);

            using (var source = new CancellationTokenSource())
            using (var slots = new SemaphoreSlim(multiDownload ? Math.Max(1, simultaneousDownloads) : 1))
            {
                cancellation = source;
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
                    cancellation = null;
                    main.M3U8_StartButton.Text = "Start M3U8";
                    main.M3U8_StartButton.FlatAppearance.BorderColor = Color.FromArgb(99, 172, 229);
                    if (!source.IsCancellationRequested)
                        SystemSounds.Exclamation.Play();
                }
            }
        }

        private async Task DownloadAsync(M3U8Argument job, ListViewItem row, string outputName, M3U8ProcesserData data,
            string ffmpegPath, SemaphoreSlim slots, CancellationToken token)
        {
            try
            {
                await slots.WaitAsync(token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            string details;
            bool success = false;
            try
            {
                token.ThrowIfCancellationRequested();
                row.SubItems[2].Text = "Working...";
                string path = Path.Combine(data.outputFolder, outputName);
                int exitCode = await Task.Run(() => Download(ffmpegPath, job, path, data.hideConsole, token), token);
                var file = new FileInfo(path);
                success = exitCode == 0 && file.Exists && file.Length > 0;
                details = success ? file.FullName : exitCode == 0
                    ? $"FFmpeg did not produce a nonempty file at {file.FullName}."
                    : $"FFmpeg exited with code {exitCode}. Output path: {file.FullName}";
            }
            catch (OperationCanceledException)
            {
                details = "Download cancelled. FFmpeg may have left a partial file.";
            }
            catch (Exception ex)
            {
                details = ex.Message;
            }
            finally
            {
                slots.Release();
            }

            row.SubItems[2].Text = success ? "✓ Finished" : "✗ Failed";
            row.BackColor = success ? Color.FromArgb(192, 255, 192) : Color.FromArgb(255, 192, 192);
            row.ToolTipText = details;
            main.M3U8_ProgressBar.Value++;
        }

        internal static string BuildDownloadArguments(M3U8Argument job, string path)
        {
            string selection = job.program.HasValue ? $" -map 0:p:{job.program.Value}:v:0 -map 0:p:{job.program.Value}:a:0?" : "";
            return $"-y{M3U8Argument.HttpInputOptions(job.referer, job.userAgent, job.requestHeaders)} -i \"{job.url}\"{selection} -c copy \"{path}\"";
        }

        private static int Download(string ffmpegPath, M3U8Argument job, string path, bool hideConsole, CancellationToken token)
        {
            using (var process = new Process
            {
                StartInfo = new ProcessStartInfo(ffmpegPath, BuildDownloadArguments(job, path))
                {
                    UseShellExecute = false,
                    CreateNoWindow = hideConsole
                }
            })
            {
                if (!string.IsNullOrEmpty(job.requestHeaders))
                    process.StartInfo.EnvironmentVariables.Remove("FFREPORT");
                token.ThrowIfCancellationRequested();
                process.Start();
                using (token.Register(() =>
                {
                    try { process.Kill(); }
                    catch (InvalidOperationException) { }
                    catch (Win32Exception) { }
                }))
                {
                    process.WaitForExit();
                    token.ThrowIfCancellationRequested();
                    return process.ExitCode;
                }
            }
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
