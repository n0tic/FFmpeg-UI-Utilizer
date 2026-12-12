using FFmpeg_Utilizer.Data;
using System;
using System.Drawing;
using System.IO;
using System.Media;
using System.Threading;

namespace FFmpeg_Utilizer.Modules
{
    public class CutProcessor
    {
        private readonly Main main;
        private CancellationTokenSource cancellation;
        internal bool inProcess => cancellation != null;

        public CutProcessor(Main main) => this.main = main;

        internal async void ProcessFileQueue(CutArgument data)
        {
            if (inProcess)
            {
                cancellation.Cancel();
                return;
            }

            string executable = main.settings.ffmpegPath;
            if (!File.Exists(executable))
            {
                main.notice.SetNotice("You need to specify a location of \"ffmpeg.exe\" to use this function.", NoticeModule.TypeNotice.Error);
                return;
            }

            bool hideConsole = main.Cut_HideConsoleToggle.Checked;
            var button = main.Cut_StartCuttingButton;
            main.Cut_ProgressBar.Value = 0;
            main.Cut_ProgressBar.Maximum = data.timestamps.Count;
            button.Text = "Stop Cutting";
            button.FlatAppearance.BorderColor = Color.FromArgb(255, 128, 128);
            using (var source = new CancellationTokenSource())
            {
                cancellation = source;
                int finished = 0;
                int failed = 0;
                try
                {
                    while (data.timestamps.Count != 0)
                    {
                        source.Token.ThrowIfCancellationRequested();
                        var range = data.timestamps.Peek();
                        try
                        {
                            await FFmpegJob.RunAsync(executable, data.ExecuteArgs(), data.GetOutputPath(range),
                                hideConsole, source.Token);
                            finished++;
                        }
                        catch (Exception ex) when (!(ex is OperationCanceledException))
                        {
                            failed++;
                            main.notice.Log("Cut", $"Clip {range.id} failed. {ex.Message}", NoticeModule.TypeNotice.Error);
                        }

                        data.timestamps.Dequeue();
                        main.Cut_ProgressBar.Value++;
                    }

                    if (failed == 0) SystemSounds.Exclamation.Play();
                    main.notice.SetNotice($"Cut complete: {finished} finished, {failed} failed.",
                        failed == 0 ? NoticeModule.TypeNotice.Success : NoticeModule.TypeNotice.Warning);
                }
                catch (OperationCanceledException)
                {
                    main.notice.SetNotice($"Cut cancelled: {finished} finished, {failed} failed.", NoticeModule.TypeNotice.Info);
                }
                finally
                {
                    cancellation = null;
                    button.Text = "Start Cutting";
                    button.FlatAppearance.BorderColor = Color.FromArgb(99, 172, 229);
                }
            }
        }
    }
}
