using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace FFmpeg_Utilizer.Modules
{
    internal static class FFmpegJob
    {
        internal static Task RunAsync(string executable, string arguments, string outputPath, bool hideConsole,
            CancellationToken token) => Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            using (var process = new Process
            {
                StartInfo = new ProcessStartInfo(executable, arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = hideConsole,
                    RedirectStandardError = hideConsole
                }
            })
            {
                string diagnostic = null;
                if (hideConsole)
                    process.ErrorDataReceived += (sender, args) =>
                    {
                        if (!string.IsNullOrWhiteSpace(args.Data))
                            diagnostic = args.Data.Length > 240 ? args.Data.Substring(0, 237) + "..." : args.Data;
                    };

                var launchGate = new object();
                using (token.Register(() =>
                {
                    lock (launchGate)
                    {
                        try { process.Kill(); }
                        catch (InvalidOperationException) { }
                        catch (Win32Exception) { }
                    }
                }))
                {
                    lock (launchGate)
                    {
                        token.ThrowIfCancellationRequested();
                        process.Start();
                    }
                    if (hideConsole) process.BeginErrorReadLine();
                    process.WaitForExit();
                    token.ThrowIfCancellationRequested();

                    if (process.ExitCode != 0)
                    {
                        string reason = $"FFmpeg exited with code {process.ExitCode}.";
                        throw new IOException(diagnostic == null ? reason : reason + " " + diagnostic);
                    }
                }
            }

            if (outputPath != null)
            {
                var output = new FileInfo(outputPath);
                if (!output.Exists || output.Length == 0)
                    throw new IOException("FFmpeg did not produce a nonempty output file.");
            }
        }, token);
    }
}
