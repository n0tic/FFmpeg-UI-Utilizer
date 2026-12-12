using FFmpeg_Utilizer.Data;
using System;
using System.Drawing;
using System.IO;
using System.Media;
using System.Threading;

namespace FFmpeg_Utilizer.Modules
{
    public class MergeProcessor
    {
        private readonly Main main;
        private CancellationTokenSource cancellation;
        internal bool inProcess => cancellation != null;

        public MergeProcessor(Main main) => this.main = main;

        internal async void ProcessMerge(MergeProcesserData data)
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

            var button = main.Merge_StartButton;
            main.Merge_ProgressBar.Value = 0;
            main.Merge_ProgressBar.Maximum = 1;
            button.Text = "Stop Merging";
            button.FlatAppearance.BorderColor = Color.FromArgb(255, 128, 128);
            using (var source = new CancellationTokenSource())
            {
                cancellation = source;
                try
                {
                    string output = Path.Combine(data.outputFolder, data.outputname + data.ext);
                    string args = $"-y -f concat -safe 0 -i \"{data.file}\" -c copy \"{output}\"";
                    await FFmpegJob.RunAsync(executable, args, output, data.hideConsole, source.Token);
                    main.Merge_ProgressBar.Value = 1;
                    SystemSounds.Exclamation.Play();
                    main.notice.SetNotice("Merge finished.", NoticeModule.TypeNotice.Success);
                }
                catch (OperationCanceledException)
                {
                    main.notice.SetNotice("Merge cancelled.", NoticeModule.TypeNotice.Info);
                }
                catch (Exception ex)
                {
                    main.notice.SetNotice("Merge failed. " + ex.Message, NoticeModule.TypeNotice.Error);
                }
                finally
                {
                    cancellation = null;
                    button.Text = "Start Merging";
                    button.FlatAppearance.BorderColor = Color.FromArgb(99, 172, 229);
                }
            }
        }
    }
}
