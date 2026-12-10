using FFmpeg_Utilizer.Data;
using System.Collections.Generic;

namespace FFMPEG_Utilizer.Data
{
    public class EncodeProcesserData
    {
        public string outputFolder;
        public bool hideConsole;
        public Queue<EncoderArgument> queue = new Queue<EncoderArgument>();

        public EncodeProcesserData(string outputFolder, bool hideConsole)
        {
            this.outputFolder = outputFolder;
            this.hideConsole = hideConsole;
        }

    }
}
