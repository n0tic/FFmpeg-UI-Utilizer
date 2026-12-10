namespace FFmpeg_Utilizer.Data
{
    public class M3U8Argument
    {
        public string name;
        public string url;
        public int? program;
        public string referer;
        public string userAgent;
        public string requestHeaders;

        public M3U8Argument(string name, string url, int? program = null, string referer = null, string userAgent = null,
            string requestHeaders = null)
        {
            this.name = name;
            this.url = url;
            this.program = program;
            this.referer = referer;
            this.userAgent = userAgent;
            this.requestHeaders = requestHeaders;
        }

        internal static string HttpInputOptions(string referer, string userAgent, string requestHeaders = null)
        {
            string options = "";
            if (!string.IsNullOrEmpty(referer))
                options += $" -referer \"{referer}\"";
            if (!string.IsNullOrEmpty(userAgent))
                options += $" -user_agent \"{userAgent}\"";
            if (!string.IsNullOrEmpty(requestHeaders))
            {
                // Escape runs of backslashes before quotes for Windows argument parsing.
                string escaped = System.Text.RegularExpressions.Regex.Replace(requestHeaders, @"(\\*)""",
                    match => new string('\\', match.Groups[1].Length * 2 + 1) + "\"");
                options += $" -headers \"{escaped}\"";
            }
            return options;
        }
    }
}
