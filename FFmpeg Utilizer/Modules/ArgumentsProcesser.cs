using System;
using System.Drawing;
using System.IO;
using System.Media;
using System.Threading;

namespace FFmpeg_Utilizer.Modules
{
    public class ArgumentsProcesser
    {
        private readonly Main main;
        private CancellationTokenSource cancellation;

        public ArgumentsProcesser(Main main) => this.main = main;

        internal async void ProcessArgs(string arguments)
        {
            if (cancellation != null)
            {
                cancellation.Cancel();
                return;
            }

            string executable = main.settings.ffmpegPath;
            if (!File.Exists(executable))
            {
                main.notice.SetNotice("You need to specify a location of \"ffmpeg.exe\" to use this function.",
                    NoticeModule.TypeNotice.Error);
                return;
            }

            var button = main.Argument_RunArgumentButton;
            button.Text = "Stop Argument";
            button.FlatAppearance.BorderColor = Color.FromArgb(255, 128, 128);

            using (var source = new CancellationTokenSource())
            {
                cancellation = source;
                try
                {
                    await FFmpegJob.RunAsync(executable, arguments, outputPath: null, hideConsole: false,
                        token: source.Token);
                    SystemSounds.Exclamation.Play();
                    main.notice.SetNotice("FFmpeg command finished.", NoticeModule.TypeNotice.Success);
                }
                catch (OperationCanceledException)
                {
                    main.notice.SetNotice("FFmpeg command cancelled.", NoticeModule.TypeNotice.Info);
                }
                catch (Exception ex)
                {
                    main.notice.SetNotice("FFmpeg command failed. " + ex.Message, NoticeModule.TypeNotice.Error);
                }
                finally
                {
                    cancellation = null;
                    button.Text = "Run Argument ▶";
                    button.FlatAppearance.BorderColor = Color.FromArgb(99, 172, 229);
                }
            }
        }
    }
}
