using System;
using System.ComponentModel;
using System.IO;

namespace FFmpeg_Utilizer.Data
{
    [Serializable]
    public class EncoderArgument
    {
        public Libs.Overwrite overwrite = Libs.Overwrite.Ask;
        public FileInfo inputFile;
        public Libs.VCodec vCodec = Libs.VCodec.Default;
        public Libs.ACodec aCodec = Libs.ACodec.Default;
        public Libs.Tune tuner = Libs.Tune.Default;
        public Libs.Preset preset = Libs.Preset.Default;
        public Libs.Frames fps = Libs.Frames.Default;
        public Libs.Size res = Libs.Size.Default;
        public string outputFolder;
        public string outputName;
        public string outputExtension;

        public string latestArgOutput = "";

        public EncoderArgument(Libs.Overwrite _overwrite, FileInfo inputFile, Libs.VCodec vC, Libs.ACodec aC, Libs.Tune _tuner, Libs.Preset _preset, Libs.Frames frames, Libs.Size res, string outputDir, string fileName, string fileExt)
        {
            overwrite = _overwrite;
            this.inputFile = inputFile;
            vCodec = vC;
            aCodec = aC;
            tuner = _tuner;
            preset = _preset;
            fps = frames;
            this.res = res;
            outputFolder = outputDir;
            outputName = fileName;
            outputExtension = fileExt;
        }

        public string ExecuteArgs()
        {
            string args = "";

            switch (overwrite)
            {
                case Libs.Overwrite.Yes:
                    args += "-y";
                    break;

                case Libs.Overwrite.No:
                    args += "-n";
                    break;

                default:
                    break;
            }

            if (inputFile != null)
                args += " -i \"" + inputFile.FullName + "\"";
            else
                args += " -i \"C:\\inputfile.avi\"";
            // TODO: Add check for when deleting file during encoding
            // TODO: Add check for when file with the same name exist in encoding to stop overwriting
            if (vCodec != Libs.VCodec.Default) args += " -c:v " + vCodec.ToString(); else args += " -c:v copy";
            if (aCodec != Libs.ACodec.Default)
            {
                if (aCodec == Libs.ACodec.AacMixdown)
                    args += " -c:a aac -ac 2";
                else
                    args += " -c:a " + aCodec.ToString();
            }
            else
            {
                args += " -c:a copy";
            }
            if (!Libs.IsHardwareEncoder(vCodec))
            {
                if (tuner != Libs.Tune.Default) args += " -tune " + tuner.ToString();
                if (preset != Libs.Preset.Default) args += " -preset " + preset.ToString();
            }
            if (fps != Libs.Frames.Default) args += " -filter:v fps=fps=" + Libs.GetFramesCount(fps);
            if (res != Libs.Size.Default) args += " -s " + Libs.GetSize(res);
            if (string.Equals(outputExtension, "mp4", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(outputExtension, "mov", StringComparison.OrdinalIgnoreCase))
                args += " -movflags +faststart";

            args += " \"" + outputFolder + @"\" + outputName + "." + outputExtension + "\"";

            latestArgOutput = args;

            return args;
        }

        internal string BuildProcessArguments()
        {
            string extension = outputExtension.ToLowerInvariant();
            if (!Enum.TryParse(extension, out Libs.AudioFileExtensions audioFormat) ||
                !Enum.IsDefined(typeof(Libs.AudioFileExtensions), audioFormat))
                return ExecuteArgs() + " -report";

            string audioEncoder;
            switch (audioFormat)
            {
                case Libs.AudioFileExtensions.mp3:
                    audioEncoder = "libmp3lame";
                    break;
                case Libs.AudioFileExtensions.wav:
                    audioEncoder = "pcm_s16le";
                    break;
                default:
                    audioEncoder = "copy";
                    break;
            }

            string inputPath = inputFile?.FullName ?? @"C:\inputfile.avi";
            return $"-y -i \"{inputPath}\" -vn -acodec {audioEncoder} \"{outputFolder}\\{outputName}.{outputExtension}\" -report";
        }
    }
}
