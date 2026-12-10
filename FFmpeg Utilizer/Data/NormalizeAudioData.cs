using System.Collections.Generic;
using System.IO;

namespace FFMPEG_Utilizer.Data
{
    public class NormalizeAudioData
    {
        public string outputFolder;
        public bool hideConsole;
        public decimal loudnessTarget;
        public bool twoPass;
        public bool exportFlac;
        public Queue<FileInfo> queue = new Queue<FileInfo>();

        public NormalizeAudioData(string outputFolder, bool hideConsole, decimal loudnessTarget, bool twoPass, bool exportFlac)
        {
            this.outputFolder = outputFolder;
            this.hideConsole = hideConsole;
            this.loudnessTarget = loudnessTarget;
            this.twoPass = twoPass;
            this.exportFlac = exportFlac;
        }

        public void Add(string text) => queue.Enqueue(new FileInfo(text));
    }
}
