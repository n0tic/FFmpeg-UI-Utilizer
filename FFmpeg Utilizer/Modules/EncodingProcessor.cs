using FFmpeg_Utilizer.Data;
using FFMPEG_Utilizer.Data;
using System;
using System.Drawing;
using System.IO;
using System.Media;
using System.Threading;
using System.Windows.Forms;

namespace FFmpeg_Utilizer.Modules
{
    public class EncodingProcessor
    {
        private readonly Main main;
        private CancellationTokenSource cancellation;
        internal bool encodingInProcess => cancellation != null;

        public EncodingProcessor(Main main) => this.main = main;

        internal async void ProcessFileQueue(EncodeProcesserData data)
        {
            if (encodingInProcess)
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

            var button = main.Encoder_StartEncodingProcessButton;
            main.Encoder_ProgressBar.Value = 0;
            main.Encoder_ProgressBar.Maximum = data.queue.Count;
            button.Text = "Stop Encoding";
            button.FlatAppearance.BorderColor = Color.FromArgb(255, 128, 128);
            main.Encoder_FilesList.ShowItemToolTips = true;
            using (var source = new CancellationTokenSource())
            {
                cancellation = source;
                int failed = 0;
                int skipped = 0;
                try
                {
                    foreach (var job in data.queue)
                    {
                        source.Token.ThrowIfCancellationRequested();
                        var row = main.Encoder_FilesList.FindItemWithText(job.inputFile.FullName, false, 0, false);
                        try
                        {
                            string arguments = job.BuildProcessArguments();
                            if (row != null) row.Tag = arguments;
                            string output = Path.Combine(job.outputFolder, job.outputName + "." + job.outputExtension);
                            if (job.overwrite == Libs.Overwrite.No && File.Exists(output))
                            {
                                skipped++;
                                SetRow(row, "Skipped", Color.FromArgb(255, 239, 191), "Output already exists and overwrite is disabled.");
                            }
                            else
                            {
                                SetRow(row, "Working...", main.Encoder_FilesList.BackColor, "");
                                await FFmpegJob.RunAsync(executable, arguments, output, data.hideConsole, source.Token);
                                SetRow(row, "✓ Finished", Color.FromArgb(192, 255, 192), "");
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            SetRow(row, "Cancelled", main.Encoder_FilesList.BackColor, "Encoding cancelled.");
                            throw;
                        }
                        catch (Exception ex)
                        {
                            failed++;
                            SetRow(row, "✗ Failed", Color.FromArgb(255, 192, 192), ex.Message);
                            main.notice.Log("Encoder", ex.Message, NoticeModule.TypeNotice.Error);
                        }

                        main.Encoder_ProgressBar.Value++;
                    }

                    int finished = data.queue.Count - failed - skipped;
                    if (failed == 0 && finished > 0) SystemSounds.Exclamation.Play();
                    main.notice.SetNotice($"Encoding complete: {finished} finished, {skipped} skipped, {failed} failed.",
                        failed > 0 ? NoticeModule.TypeNotice.Warning : NoticeModule.TypeNotice.Info);
                }
                catch (OperationCanceledException)
                {
                    main.notice.SetNotice("Encoding cancelled.", NoticeModule.TypeNotice.Info);
                }
                finally
                {
                    cancellation = null;
                    button.Text = "Start Encoding";
                    button.FlatAppearance.BorderColor = Color.FromArgb(99, 172, 229);
                }
            }
        }

        private static void SetRow(ListViewItem row, string status, Color color, string details)
        {
            if (row == null) return;
            row.UseItemStyleForSubItems = false;
            row.SubItems[1].Text = status;
            row.SubItems[1].BackColor = color;
            row.ToolTipText = details;
        }
    }
}
