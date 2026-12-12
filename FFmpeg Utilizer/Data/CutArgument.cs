using System.Collections.Generic;
using System.IO;
using System;
using System.Globalization;

namespace FFmpeg_Utilizer.Data
{
    public class CutArgument
    {
        public string outputFolder;
        public FileInfo inputMedia;
        public Queue<TimeStamps> timestamps;
        public Libs.VCodec vCodec;
        public Libs.ACodec aCodec;
        public string crf;
        public Libs.Preset preset;

        public CutArgument(FileInfo inputMedia, string outputFolder, Queue<TimeStamps> timestamps, Libs.VCodec vCodec, Libs.ACodec aCodec, string crf, Libs.Preset preset)
        {
            this.inputMedia = inputMedia;
            this.outputFolder = outputFolder;
            this.timestamps = timestamps;
            this.vCodec = vCodec;
            this.aCodec = aCodec;
            this.crf = crf;
            this.preset = preset;
        }

        public string ExecuteArgs()
        {
            string args;

            args = "-y -i ";

            if (inputMedia != null)
                args += "\"" + inputMedia.FullName + "\"";
            else args += "\"C:\\inputfile.mp4\"";

            if (vCodec != Libs.VCodec.Default) args += " -c:v " + vCodec.ToString();
            if (aCodec != Libs.ACodec.Default) args += " -c:a " + aCodec.ToString();
            if (!Libs.IsHardwareEncoder(vCodec))
            {
                args += " -crf " + crf;
                if (preset != Libs.Preset.Default) args += " -preset " + preset.ToString();
            }
            TimeStamps range = timestamps.Peek();
            args += " -ss " + TimeStamps.Format(range.Start);
            args += " -t " + TimeStamps.Format(range.End - range.Start);
            args += " -map 0";

            if (inputMedia != null)
                args += " \"" + GetOutputPath(range) + "\"";
            else args += " \"C:\\outputfolder\\outputfile_num.ext\"";

            return args;
        }

        internal string GetOutputPath(TimeStamps range) => Path.Combine(outputFolder,
            Path.GetFileNameWithoutExtension(inputMedia.Name) + "_" + range.id + inputMedia.Extension);
    }

    public class TimeStamps
    {
        public readonly int id;
        public TimeSpan Start { get; }
        public TimeSpan End { get; }

        public TimeStamps(TimeSpan startTime, TimeSpan endTime, int id)
        {
            if (startTime < TimeSpan.Zero || endTime <= startTime)
                throw new ArgumentOutOfRangeException(nameof(endTime), "Enter an end timestamp after the start.");

            this.id = id;
            Start = startTime;
            End = endTime;
        }

        public static string Format(TimeSpan time) => string.Format(CultureInfo.InvariantCulture,
            "{0:00}:{1:00}:{2:00}.{3:000}", (int)time.TotalHours, time.Minutes, time.Seconds, time.Milliseconds);
    }
}
