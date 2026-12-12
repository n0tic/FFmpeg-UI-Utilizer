using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FFmpeg_Utilizer.Modules
{
    public class UtilityUpdaterModule
    {
        private const string ReleaseUrl = "https://api.github.com/repos/GyanD/codexffmpeg/releases/latest";
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);
        private static readonly HttpClient Client = new HttpClient();
        private static readonly string[] ToolNames = { "ffmpeg.exe", "ffplay.exe" };

        private readonly Main main;
        private bool checkingVersion;
        private CancellationTokenSource updateCancellation;

        public enum UtilityType
        {
            Download,
            Update,
            Stop
        }

        public UtilityUpdaterModule(Main main) => this.main = main;

        public void SetUtilityDownloader(UtilityType type = UtilityType.Download)
        {
            string label;
            Color color;
            switch (type)
            {
                case UtilityType.Update:
                    label = "Update Available";
                    color = Color.FromArgb(32, 191, 107);
                    break;
                case UtilityType.Stop:
                    label = "Stop Process";
                    color = Color.FromArgb(255, 128, 128);
                    break;
                default:
                    label = "Download Utilities";
                    color = Color.FromArgb(230, 165, 109);
                    break;
            }

            main.Update_DownloadButton.Text = label;
            main.Update_DownloadButton.FlatAppearance.BorderColor = color;
            main.Settings_DownloadButton.Text = label;
            main.Settings_DownloadButton.FlatAppearance.BorderColor = color;
        }

        private void ResetUI()
        {
            main.Update_StatusLabel.Text = "Status";
            main.Update_ProgressBar.Value = 0;
            main.SpeedLabel.Text = "";
        }

        public async void StartUpdateCheckAsync(bool button = false, bool notify = true)
        {
            if (updateCancellation != null || checkingVersion)
            {
                main.notice.SetNotice("An FFmpeg operation is already in progress.", NoticeModule.TypeNotice.Warning);
                return;
            }

            checkingVersion = true;
            ResetUI();
            main.Update_StatusLabel.Text = "Status: Checking GitHub...";
            try
            {
                var release = await GetReleaseAsync(CancellationToken.None);
                ShowOnlineVersion(release.Version);
                bool needsUpdate = await NeedsUpdateAsync(release.Version, CancellationToken.None);
                SetUtilityDownloader(needsUpdate && ManagedToolsExist() ? UtilityType.Update : UtilityType.Download);
                if (notify || button || needsUpdate && ManagedToolsExist())
                {
                    if (!ManagedToolsExist())
                        main.notice.SetNotice("Download utilities to install or repair FFmpeg and ffplay.", NoticeModule.TypeNotice.Warning);
                    else if (needsUpdate)
                        main.notice.SetNotice("An FFmpeg update is available on GitHub.", NoticeModule.TypeNotice.Warning);
                    else
                        main.notice.SetNotice("The managed FFmpeg utilities are up to date.", NoticeModule.TypeNotice.Success);
                }
            }
            catch (Exception ex)
            {
                main.notice.SetNotice("GitHub update check failed. " + ex.Message, NoticeModule.TypeNotice.Error);
            }
            finally
            {
                checkingVersion = false;
                ResetUI();
            }
        }

        public async void StartUpdate()
        {
            if (updateCancellation != null)
            {
                updateCancellation.Cancel();
                return;
            }
            if (checkingVersion)
            {
                main.notice.SetNotice("Wait for the GitHub update check to finish.", NoticeModule.TypeNotice.Warning);
                return;
            }

            updateCancellation = new CancellationTokenSource();
            var token = updateCancellation.Token;
            string staging = null;
            bool keepBackups = false;
            UtilityType nextButton = UtilityType.Download;
            try
            {
                ResetUI();
                SetUtilityDownloader(UtilityType.Stop);
                main.Update_StatusLabel.Text = "Status: Checking GitHub...";
                var release = await GetReleaseAsync(token);
                ShowOnlineVersion(release.Version);
                if (!await NeedsUpdateAsync(release.Version, token))
                {
                    main.notice.SetNotice("The managed FFmpeg utilities are up to date.", NoticeModule.TypeNotice.Success);
                    return;
                }

                if (ManagedToolsExist())
                    nextButton = UtilityType.Update;

                string tools = Core.GetSubfolder(Core.SubFolders.Tools);
                staging = Path.Combine(tools, ".update-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(staging);
                string zip = Path.Combine(staging, "ffmpeg.zip");
                main.Update_StatusLabel.Text = "Status: Downloading from GitHub...";
                main.notice.Log("Updates", "Downloading FFmpeg " + release.Version + " from GitHub.");
                await DownloadAsync(release, zip, token);

                main.Update_StatusLabel.Text = "Status: Verifying and extracting...";
                main.SpeedLabel.Text = "";
                await Task.Run(() => VerifyAndExtract(release, zip, staging, token), token);
                token.ThrowIfCancellationRequested();

                // Commit both files together from the UI thread, after the last cancellation check.
                InstallTools(staging, tools, out keepBackups);
                main.settings.ffmpegPath = Path.Combine(tools, ToolNames[0]);
                main.settings.ffplayPath = Path.Combine(tools, ToolNames[1]);
                main.settings.ffVersion = release.Version;
                main.settings.lastUpdate = DateTime.Now;
                bool saved = main.settings.TrySaveSettings();

                main.Settings_FFmpegPathBox.Text = main.settings.ffmpegPath;
                main.Settings_FFplayPathBox.Text = main.settings.ffplayPath;
                ShowInstalledVersion(release.Version);
                main.Update_LatestUpdateLabel.Text = main.settings.lastUpdate.ToString();
                main.Settings_LatestUpdateLabel.Text = main.settings.lastUpdate.ToString();
                nextButton = UtilityType.Download;
                if (saved)
                    main.notice.SetNotice("FFmpeg and ffplay are ready.", NoticeModule.TypeNotice.Success);
                else
                    main.notice.SetNotice("FFmpeg and ffplay installed, but their settings could not be saved.",
                        NoticeModule.TypeNotice.Warning);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                main.notice.SetNotice("FFmpeg update cancelled.", NoticeModule.TypeNotice.Warning);
            }
            catch (Exception ex)
            {
                main.notice.SetNotice("FFmpeg update failed. " + ex.Message, NoticeModule.TypeNotice.Error);
            }
            finally
            {
                try
                {
                    if (staging != null && !keepBackups && Directory.Exists(staging))
                        Directory.Delete(staging, true);
                }
                catch (IOException ex) { Debug.WriteLine(ex); }
                catch (UnauthorizedAccessException ex) { Debug.WriteLine(ex); }

                updateCancellation.Dispose();
                updateCancellation = null;
                ResetUI();
                SetUtilityDownloader(nextButton);
            }
        }

        private void ShowOnlineVersion(string version)
        {
            main.Settings_OnlineVerLabel.Text = version;
            main.Update_OnlineVerLabel.Text = version;
        }

        private static bool ManagedToolsExist()
        {
            string tools = Core.GetSubfolder(Core.SubFolders.Tools);
            return ToolNames.All(name => File.Exists(Path.Combine(tools, name)));
        }

        private async Task<bool> NeedsUpdateAsync(string onlineVersion, CancellationToken token)
        {
            if (!ManagedToolsExist()) return true;

            var remote = Version.Parse(onlineVersion);
            if (Version.TryParse((main.settings.ffVersion ?? "").Trim().TrimStart('v'), out var saved) && saved >= remote)
                return false;

            var installed = await Task.Run(() => ReadInstalledVersion(Core.GetSubfolder(Core.SubFolders.Tools), token), token);
            if (installed == null || installed < remote) return true;

            main.settings.ffVersion = installed.ToString();
            ShowInstalledVersion(main.settings.ffVersion);
            return false;
        }

        private void ShowInstalledVersion(string version)
        {
            main.Update_InstalledVersionLabel.Text = version;
            main.Settings_InstalledVersionLabel.Text = version;
        }

        private static Version ReadInstalledVersion(string tools, CancellationToken token)
        {
            var ffmpeg = ReadToolVersion(Path.Combine(tools, ToolNames[0]), token);
            if (ffmpeg == null) return null;

            var ffplay = ReadToolVersion(Path.Combine(tools, ToolNames[1]), token);
            return ffmpeg.Equals(ffplay) ? ffmpeg : null;
        }

        private static Version ReadToolVersion(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string tool = Path.GetFileNameWithoutExtension(path);
            try
            {
                using (var process = Process.Start(new ProcessStartInfo(path, "-version")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Path.GetDirectoryName(path)
                }))
                {
                    try
                    {
                        var output = process.StandardOutput.ReadToEndAsync();
                        var error = process.StandardError.ReadToEndAsync();
                        var timer = Stopwatch.StartNew();
                        while (!process.WaitForExit(100))
                        {
                            token.ThrowIfCancellationRequested();
                            if (timer.ElapsedMilliseconds >= 3000) return null;
                        }
                        if (process.ExitCode != 0 || !Task.WaitAll(new Task[] { output, error }, 1000, token))
                            return null;

                        var match = Regex.Match(output.Result + "\n" + error.Result,
                            @"^" + Regex.Escape(tool) + @" version n?(\d+(?:\.\d+){1,3})(?=[-\s]|$)",
                            RegexOptions.Multiline | RegexOptions.IgnoreCase);
                        return Version.TryParse(match.Groups[1].Value, out var version) ? version : null;
                    }
                    finally
                    {
                        if (!process.HasExited)
                        {
                            try { process.Kill(); }
                            catch (InvalidOperationException) { }
                            catch (Win32Exception) { }
                        }
                    }
                }
            }
            catch (Win32Exception) { return null; }
            catch (IOException) { return null; }
            catch (AggregateException ex) when (ex.InnerExceptions.All(error => error is IOException)) { return null; }
        }

        private static async Task<HttpResponseMessage> GetAsync(string url, HttpCompletionOption option, CancellationToken token)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, url))
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                request.Headers.UserAgent.ParseAdd("FFmpeg-Utilizer");
                timeout.CancelAfter(RequestTimeout);
                try
                {
                    var response = await Client.SendAsync(request, option, timeout.Token);
                    if (response.IsSuccessStatusCode) return response;

                    int status = (int)response.StatusCode;
                    response.Dispose();
                    if (status == 403 || status == 429)
                        throw new IOException("GitHub denied or rate-limited the request. Try again later.");
                    throw new IOException("GitHub returned HTTP " + status + ". Try again later.");
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                {
                    throw new IOException("GitHub did not respond in time. Try again.");
                }
            }
        }

        private static async Task<ReleaseInfo> GetReleaseAsync(CancellationToken token)
        {
            using (var response = await GetAsync(ReleaseUrl, HttpCompletionOption.ResponseContentRead, token))
            {
                var json = await response.Content.ReadAsStringAsync();
                var release = new JavaScriptSerializer().Deserialize<GitHubRelease>(json);
                string version = release?.tag_name?.TrimStart('v');
                Version parsedVersion;
                if (release == null || release.draft || release.prerelease || !Version.TryParse(version, out parsedVersion))
                    throw new IOException("GitHub did not return a stable FFmpeg release.");

                string filename = "ffmpeg-" + version + "-essentials_build.zip";
                var asset = release.assets?.FirstOrDefault(item => item.name == filename);
                Uri url;
                if (asset == null || asset.size <= 0 ||
                    !Uri.TryCreate(asset.browser_download_url, UriKind.Absolute, out url) ||
                    url.Scheme != Uri.UriSchemeHttps || url.Host != "github.com" ||
                    !url.AbsolutePath.StartsWith("/GyanD/codexffmpeg/releases/download/", StringComparison.Ordinal))
                    throw new IOException("The stable release has no Windows Essentials ZIP.");

                const string digestPrefix = "sha256:";
                string digest = asset.digest;
                if (digest == null || digest.Length != digestPrefix.Length + 64 ||
                    !digest.StartsWith(digestPrefix, StringComparison.OrdinalIgnoreCase) ||
                    !digest.Substring(digestPrefix.Length).All(Uri.IsHexDigit))
                    throw new IOException("The GitHub archive has no valid SHA-256 digest.");

                return new ReleaseInfo(version, url.AbsoluteUri, asset.size, digest.Substring(digestPrefix.Length));
            }
        }

        private async Task DownloadAsync(ReleaseInfo release, string path, CancellationToken token)
        {
            using (var response = await GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead, token))
            using (var input = await response.Content.ReadAsStreamAsync())
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            using (var stall = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (stall.Token.Register(response.Dispose))
            {
                var buffer = new byte[81920];
                var elapsed = Stopwatch.StartNew();
                long total = 0;
                long lastTotal = 0;
                while (true)
                {
                    int count;
                    try
                    {
                        stall.CancelAfter(RequestTimeout);
                        count = await input.ReadAsync(buffer, 0, buffer.Length, stall.Token);
                        stall.CancelAfter(Timeout.Infinite);
                    }
                    catch (Exception ex) when (stall.IsCancellationRequested &&
                        (ex is IOException || ex is ObjectDisposedException || ex is OperationCanceledException))
                    {
                        token.ThrowIfCancellationRequested();
                        throw new IOException("The GitHub download stalled. Try again.");
                    }
                    if (count == 0) break;

                    total += count;
                    if (total > release.Size)
                        throw new IOException("The download exceeded the size GitHub reported.");
                    await output.WriteAsync(buffer, 0, count, token);
                    main.Update_ProgressBar.Value = (int)(100.0 * total / release.Size);
                    if (elapsed.Elapsed.TotalSeconds >= 1)
                    {
                        main.SpeedLabel.Text = Core.WordNotation((long)((total - lastTotal) / elapsed.Elapsed.TotalSeconds));
                        lastTotal = total;
                        elapsed.Restart();
                    }
                }
                token.ThrowIfCancellationRequested();
                if (total != release.Size)
                    throw new IOException("The GitHub download was incomplete.");
            }
        }

        private static void VerifyAndExtract(ReleaseInfo release, string zip, string staging, CancellationToken token)
        {
            using (var hash = SHA256.Create())
            using (var stream = File.OpenRead(zip))
            {
                string actual = BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "");
                if (!string.Equals(actual, release.Hash, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The downloaded archive failed SHA-256 verification.");
            }

            using (var archive = ZipFile.OpenRead(zip))
            {
                var buffer = new byte[81920];
                foreach (string name in ToolNames)
                {
                    token.ThrowIfCancellationRequested();
                    var entry = archive.Entries.SingleOrDefault(item =>
                        item.FullName.EndsWith("/bin/" + name, StringComparison.OrdinalIgnoreCase));
                    if (entry == null || entry.Length == 0)
                        throw new IOException("The archive is missing " + name + ".");

                    using (var input = entry.Open())
                    using (var output = File.Create(Path.Combine(staging, name)))
                    {
                        int count;
                        while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                        {
                            token.ThrowIfCancellationRequested();
                            output.Write(buffer, 0, count);
                        }
                    }
                }
            }
        }

        private static void InstallTools(string staging, string tools, out bool keepBackups)
        {
            keepBackups = false;
            int installed = 0;
            try
            {
                foreach (string name in ToolNames)
                {
                    string target = Path.Combine(tools, name);
                    string source = Path.Combine(staging, name);
                    if (File.Exists(target))
                        File.Replace(source, target, Path.Combine(staging, name + ".backup"));
                    else
                        File.Move(source, target);
                    installed++;
                }
            }
            catch
            {
                for (int i = installed - 1; i >= 0; i--)
                {
                    string target = Path.Combine(tools, ToolNames[i]);
                    string backup = Path.Combine(staging, ToolNames[i] + ".backup");
                    try
                    {
                        if (File.Exists(backup))
                            File.Replace(backup, target, null);
                        else
                            File.Delete(target);
                    }
                    catch (IOException) { keepBackups = true; }
                    catch (UnauthorizedAccessException) { keepBackups = true; }
                }

                if (keepBackups)
                    throw new IOException("Could not restore all previous tools. Backups are in " + staging);
                throw;
            }
        }

        private sealed class ReleaseInfo
        {
            public ReleaseInfo(string version, string url, long size, string hash)
            {
                Version = version;
                Url = url;
                Size = size;
                Hash = hash;
            }

            public string Version { get; }
            public string Url { get; }
            public long Size { get; }
            public string Hash { get; }
        }

        private sealed class GitHubRelease
        {
            public string tag_name { get; set; }
            public bool draft { get; set; }
            public bool prerelease { get; set; }
            public GitHubAsset[] assets { get; set; }
        }

        private sealed class GitHubAsset
        {
            public string name { get; set; }
            public string browser_download_url { get; set; }
            public long size { get; set; }
            public string digest { get; set; }
        }
    }
}
