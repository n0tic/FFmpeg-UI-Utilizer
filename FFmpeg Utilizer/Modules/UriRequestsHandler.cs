using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web;
using System.Windows.Forms;
using FFmpeg_Utilizer.Data;

namespace FFmpeg_Utilizer.Modules
{
    public class UriRequestsHandler
    {
        private Main main;
        private int port;
        private TcpListener tcpListener;
        private Thread tcpListenerThread;
        private volatile bool isServerStarted = false;
        private readonly ConcurrentQueue<M3U8Argument> pendingMediaItems = new ConcurrentQueue<M3U8Argument>();
        private readonly HashSet<Guid> queuedRequestIds = new HashSet<Guid>();
        private readonly Queue<KeyValuePair<Guid, DateTime>> recentRequests = new Queue<KeyValuePair<Guid, DateTime>>();
        private const string RefererHeader = "X-FFmpeg-Referer";
        private const string UserAgentHeader = "X-FFmpeg-User-Agent";
        private static readonly string[] MediaCredentialNames = { "Cookie", "Authorization", "Origin" };
        private const string MediaCredentialPrefix = "X-FFmpeg-Media-";
        private int uiDrainScheduled;

        // Enhanced media type validation
        private readonly HashSet<string> supportedVideoFormats = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "mp4", "webm", "avi", "mov", "wmv", "flv", "mkv", "ogv", "3gp", "m4v"
        };

        private readonly HashSet<string> supportedAudioFormats = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "mp3", "wav", "aac", "m4a", "flac", "ogg", "wma"
        };

        private readonly HashSet<string> supportedStreamFormats = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "m3u8", "mpd", "ts"
        };

        private readonly HashSet<string> supportedMethods = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "GET", "HEAD", "OPTIONS", "POST"
        };

        public UriRequestsHandler(Main _main, int _port)
        {
            main = _main;
            port = _port;
        }

        public bool StartServer()
        {
            try
            {
                tcpListener = new TcpListener(IPAddress.Parse("127.0.0.1"), port);
                tcpListener.Start();
                isServerStarted = true;
                tcpListenerThread = new Thread(new ThreadStart(ListenForClientRequests))
                {
                    IsBackground = true
                };
                tcpListenerThread.Start();

                //main.notice.SetNotice($"URI Server started on port {port}", NoticeModule.TypeNotice.Success);
                main.SetURIServerStatus(true);
                return true;
            }
            catch (SocketException ex)
            {
                isServerStarted = false;
                tcpListener?.Stop();
                main.notice.SetNotice($"Failed to start server on port {port}: {ex.Message}", NoticeModule.TypeNotice.Error);
                return false;
            }
            catch (Exception ex)
            {
                isServerStarted = false;
                tcpListener?.Stop();
                main.notice.SetNotice($"Unexpected error starting server: {ex.Message}", NoticeModule.TypeNotice.Error);
                return false;
            }
        }

        private void ListenForClientRequests()
        {
            try
            {
                while (isServerStarted)
                {
                    using (TcpClient client = tcpListener.AcceptTcpClient())
                    {
                        ProcessClientRequest(client);
                    }
                }
            }
            catch (ObjectDisposedException)
            {
                // Server has been stopped, this is expected
            }
            catch (SocketException ex)
            {
                if (isServerStarted)
                {
                    main.notice.SetNotice($"Socket error in listener: {ex.Message}", NoticeModule.TypeNotice.Error);
                }
            }
            catch (Exception ex)
            {
                main.notice.SetNotice($"Error in client listener: {ex.Message}", NoticeModule.TypeNotice.Error);
            }
        }

        private void ProcessClientRequest(TcpClient client)
        {
            try
            {
                client.ReceiveTimeout = 5000;
                client.SendTimeout = 5000;

                using (NetworkStream stream = client.GetStream())
                {
                    string request = ReadHttpRequest(stream);

                    if (string.IsNullOrWhiteSpace(request))
                    {
                        return;
                    }

                    var httpRequest = ParseHttpRequest(request);

                    if (httpRequest == null)
                    {
                        SendErrorResponse(stream, "400 Bad Request", "Invalid HTTP request");
                        Console.WriteLine("400 Bad Request - Invalid HTTP request");
                        return;
                    }

                    if (!supportedMethods.Contains(httpRequest.Method))
                    {
                        SendErrorResponse(stream, "405 Method Not Allowed", $"Method '{httpRequest.Method}' not supported.", httpRequest);
                        Console.WriteLine($"405 Method Not Allowed - Method {httpRequest.Method} not supported.");
                        return;
                    }

                    switch (httpRequest.Method.ToUpperInvariant())
                    {
                        case "OPTIONS":
                            HandleOptionsRequest(stream, httpRequest);
                            break;
                        case "HEAD":
                            HandleHeadRequest(stream, httpRequest);
                            break;
                        case "GET":
                            HandleGetRequest(stream, httpRequest);
                            break;
                        case "POST":
                            HandlePreviewRequest(stream, httpRequest);
                            break;
                        default:
                            SendErrorResponse(stream, "405 Method Not Allowed", "Method not supported", httpRequest);
                            Console.WriteLine($"405 Method Not Allowed - Method {httpRequest.Method} not supported.");
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                main.notice.SetNotice($"Error processing client request: {ex.Message}", NoticeModule.TypeNotice.Error);
            }
        }

        private string ReadHttpRequest(NetworkStream stream)
        {
            try
            {
                byte[] buffer = new byte[4096];
                StringBuilder requestBuilder = new StringBuilder();

                int totalBytesRead = 0;
                int maxBytesToRead = 64 * 1024;

                while (totalBytesRead < maxBytesToRead)
                {
                    int bytesRead = stream.Read(buffer, 0, buffer.Length);
                    if (bytesRead <= 0)
                    {
                        break;
                    }

                    totalBytesRead += bytesRead;
                    requestBuilder.Append(Encoding.UTF8.GetString(buffer, 0, bytesRead));

                    if (requestBuilder.ToString().Contains("\r\n\r\n"))
                    {
                        break;
                    }
                }

                return requestBuilder.ToString();
            }
            catch
            {
                return null;
            }
        }

        private HttpRequestInfo ParseHttpRequest(string request)
        {
            try
            {
                string[] headerLines = request.Split(new[] { "\r\n" }, StringSplitOptions.None);
                if (headerLines.Length == 0) return null;

                string requestLine = headerLines[0];
                if (string.IsNullOrWhiteSpace(requestLine)) return null;

                string[] firstLine = requestLine.Split(' ');
                if (firstLine.Length < 3) return null;

                var httpRequest = new HttpRequestInfo
                {
                    Method = firstLine[0].Trim(),
                    RawUrl = firstLine[1].Trim(),
                    HttpVersion = firstLine[2].Trim(),
                    Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                    QueryParameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                };

                if (httpRequest.RawUrl.Contains("?"))
                {
                    int queryIndex = httpRequest.RawUrl.IndexOf('?');
                    httpRequest.Path = httpRequest.RawUrl.Substring(0, queryIndex);
                    httpRequest.QueryString = queryIndex < httpRequest.RawUrl.Length - 1
                        ? httpRequest.RawUrl.Substring(queryIndex + 1)
                        : string.Empty;
                    httpRequest.QueryParameters = ParseQueryParameters(httpRequest.QueryString);
                }
                else
                {
                    httpRequest.Path = httpRequest.RawUrl;
                    httpRequest.QueryString = string.Empty;
                }

                for (int i = 1; i < headerLines.Length; i++)
                {
                    string line = headerLines[i];
                    if (string.IsNullOrWhiteSpace(line)) break;

                    int colonIndex = line.IndexOf(':');
                    if (colonIndex > 0)
                    {
                        string headerName = line.Substring(0, colonIndex).Trim();
                        string headerValue = line.Substring(colonIndex + 1).Trim();
                        httpRequest.Headers[headerName] = headerValue;
                    }
                }

                return httpRequest;
            }
            catch
            {
                return null;
            }
        }

        private Dictionary<string, string> ParseQueryParameters(string queryString)
        {
            var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (string.IsNullOrEmpty(queryString)) return parameters;

            try
            {
                string[] pairs = queryString.Split('&');
                foreach (string pair in pairs)
                {
                    if (string.IsNullOrWhiteSpace(pair)) continue;

                    int equalsIndex = pair.IndexOf('=');
                    if (equalsIndex < 0)
                    {
                        string keyOnly = Uri.UnescapeDataString(pair);
                        parameters[keyOnly] = string.Empty;
                        continue;
                    }

                    string rawKey = pair.Substring(0, equalsIndex);
                    string rawValue = equalsIndex < pair.Length - 1 ? pair.Substring(equalsIndex + 1) : string.Empty;

                    string key = Uri.UnescapeDataString(rawKey ?? string.Empty);
                    string value = Uri.UnescapeDataString(rawValue ?? string.Empty);

                    parameters[key] = value;
                }
            }
            catch (Exception ex)
            {
                main.notice.SetNotice($"Error parsing query parameters: {ex.Message}", NoticeModule.TypeNotice.Warning);
            }

            return parameters;
        }

        private void HandleOptionsRequest(NetworkStream stream, HttpRequestInfo request)
        {
            var headers = GetCorsHeaders(request);
            if (request.Path == "/preview")
            {
                if (!request.Headers.TryGetValue("Origin", out string origin) || !IsExtensionOrigin(origin))
                {
                    SendErrorResponse(stream, "403 Forbidden", "Preview is available to Chromium extensions.", request);
                    return;
                }

                headers["Access-Control-Allow-Methods"] = "POST";
                headers["Access-Control-Allow-Headers"] = "X-FFmpeg-Utilizer";
            }
            if (request.Headers.TryGetValue("Origin", out string extensionOrigin) && IsExtensionOrigin(extensionOrigin))
                headers["Access-Control-Allow-Headers"] += $", {RefererHeader}, {UserAgentHeader}, " +
                    string.Join(", ", MediaCredentialNames.Select(name => MediaCredentialPrefix + name));

            string response = BuildHttpResponse("204 No Content", "", headers);
            byte[] responseBytes = Encoding.UTF8.GetBytes(response);
            stream.Write(responseBytes, 0, responseBytes.Length);
        }

        private static bool IsExtensionOrigin(string origin) =>
            System.Text.RegularExpressions.Regex.IsMatch(origin, @"\Achrome-extension://[a-p]{32}\z");

        private void HandlePreviewRequest(NetworkStream stream, HttpRequestInfo request)
        {
            if (request.Path != "/preview")
            {
                SendErrorResponse(stream, "405 Method Not Allowed", "POST is only supported for preview.", request);
                return;
            }

            if ((request.Headers.TryGetValue("Origin", out string origin) && !IsExtensionOrigin(origin)) ||
                !request.Headers.TryGetValue("X-FFmpeg-Utilizer", out string action) || action != "preview")
            {
                SendErrorResponse(stream, "403 Forbidden", "Preview requires an extension request.", request);
                return;
            }

            if (!request.QueryParameters.TryGetValue("url", out string url) ||
                !Uri.TryCreate(url, UriKind.Absolute, out Uri mediaUri) ||
                (mediaUri.Scheme != Uri.UriSchemeHttp && mediaUri.Scheme != Uri.UriSchemeHttps))
            {
                SendErrorResponse(stream, "400 Bad Request", "An HTTP or HTTPS media URL is required.", request);
                return;
            }

            if (!TryReadProgram(request, out int? program))
            {
                SendErrorResponse(stream, "400 Bad Request", "Invalid HLS quality selection.", request);
                return;
            }

            if (!TryReadMediaContext(request, out string referer, out string userAgent) ||
                !TryReadMediaCredentials(request, out string requestHeaders))
            {
                SendErrorResponse(stream, "400 Bad Request", "Invalid media request headers.", request);
                return;
            }

            try
            {
                bool started = (bool)main.Invoke(new Func<bool>(() =>
                    main.StartMediaPreview(mediaUri.AbsoluteUri, program, referer, userAgent, requestHeaders)));
                if (!started)
                {
                    SendErrorResponse(stream, "503 Service Unavailable", "Set the ffplay path in Settings.", request);
                    return;
                }

                byte[] response = Encoding.UTF8.GetBytes(BuildHttpResponse("202 Accepted", "", GetCorsHeaders(request)));
                stream.Write(response, 0, response.Length);
            }
            catch (Exception)
            {
                SendErrorResponse(stream, "500 Internal Server Error", "Could not launch ffplay.", request);
            }
        }

        private static bool TryReadMediaContext(HttpRequestInfo request, out string referer, out string userAgent)
        {
            referer = null;
            userAgent = null;
            bool hasReferer = request.Headers.TryGetValue(RefererHeader, out string rawReferer);
            bool hasAgent = request.Headers.TryGetValue(UserAgentHeader, out string rawAgent);
            if (!hasReferer && !hasAgent) return true;
            if (request.Headers.TryGetValue("Origin", out string origin) && !IsExtensionOrigin(origin))
                return false;

            if (hasReferer)
            {
                string decoded = Uri.UnescapeDataString(rawReferer);
                if (!IsSafeHttpOption(decoded, 2048) || !Uri.TryCreate(decoded, UriKind.Absolute, out Uri uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) || uri.UserInfo.Length != 0)
                    return false;
                referer = new UriBuilder(uri) { Fragment = "" }.Uri.AbsoluteUri;
            }

            if (hasAgent)
            {
                userAgent = Uri.UnescapeDataString(rawAgent);
                if (!IsSafeHttpOption(userAgent, 512)) return false;
            }
            return true;
        }

        private static bool IsSafeHttpOption(string value, int limit) =>
            value.Length > 0 && value.Length <= limit && !value.Contains("\"") &&
            !value.EndsWith("\\", StringComparison.Ordinal) && !value.Any(char.IsControl);

        private static bool TryReadMediaCredentials(HttpRequestInfo request, out string requestHeaders)
        {
            requestHeaders = null;
            var headers = new StringBuilder();
            foreach (string name in MediaCredentialNames)
            {
                if (!request.Headers.TryGetValue(MediaCredentialPrefix + name, out string raw))
                    continue;
                if (request.Headers.TryGetValue("Origin", out string origin) && !IsExtensionOrigin(origin))
                    return false;

                string value = Uri.UnescapeDataString(raw);
                if (value.Length == 0 || value.Length > 8192 || value.Any(char.IsControl))
                    return false;
                headers.Append(name).Append(": ").Append(value).Append("\r\n");
            }

            if (headers.Length != 0) requestHeaders = headers.ToString();
            return true;
        }

        private static bool TryReadProgram(HttpRequestInfo request, out int? program)
        {
            program = null;
            if (!request.QueryParameters.TryGetValue("program", out string value))
                return true;
            if (!int.TryParse(value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int index))
                return false;
            program = index;
            return true;
        }

        private void HandleHeadRequest(NetworkStream stream, HttpRequestInfo request)
        {
            if (IsValidDownloadRequest(request))
            {
                string response = BuildHttpResponse("202 Accepted", "", GetCorsHeaders(request));
                byte[] responseBytes = Encoding.UTF8.GetBytes(response);
                stream.Write(responseBytes, 0, responseBytes.Length);
            }
            else
            {
                SendErrorResponse(stream, "400 Bad Request", "", request);
            }
        }

        private void HandleGetRequest(NetworkStream stream, HttpRequestInfo request)
        {
            if (string.Equals(request.Path, "/health", StringComparison.Ordinal))
            {
                var headers = GetCorsHeaders(request);
                headers["Cache-Control"] = "no-store";
                string response = BuildHttpResponse("200 OK",
                    "{\"app\":\"ffmpeg-utilizer\",\"protocolVersion\":1,\"hlsQuality\":true,\"requestContext\":true,\"mediaCredentials\":true,\"sendRequestIds\":true}", headers, "application/json");
                byte[] bytes = Encoding.UTF8.GetBytes(response);
                stream.Write(bytes, 0, bytes.Length);
                return;
            }

            if (!IsValidDownloadRequest(request))
            {
                SendErrorResponse(stream, "400 Bad Request", "Invalid request parameters", request);
                Console.WriteLine("400 Bad Request - Invalid request parameters");
                return;
            }

            try
            {
                string filename = request.QueryParameters["addName"];
                string url = request.QueryParameters["addURL"];

                if (!IsValidUrl(url))
                {
                    SendErrorResponse(stream, "400 Bad Request", "Invalid URL format", request);
                    Console.WriteLine("400 Bad Request - Invalid URL format");
                    return;
                }

                if (!IsValidFilename(filename))
                {
                    SendErrorResponse(stream, "400 Bad Request", "Invalid filename", request);
                    Console.WriteLine("400 Bad Request - Invalid filename");
                    return;
                }

                if (!IsValidMediaFile(url, filename))
                {
                    SendErrorResponse(stream, "400 Bad Request", "Unsupported media format", request);
                    Console.WriteLine("400 Bad Request - Unsupported media format");
                    return;
                }

                Console.WriteLine($"Filename: {filename} - URL: {url}");

                if (!TryReadProgram(request, out int? program))
                {
                    SendErrorResponse(stream, "400 Bad Request", "Invalid HLS quality selection.", request);
                    return;
                }

                if (!TryReadMediaContext(request, out string referer, out string userAgent) ||
                    !TryReadMediaCredentials(request, out string requestHeaders))
                {
                    SendErrorResponse(stream, "400 Bad Request", "Invalid media request headers.", request);
                    return;
                }

                Guid requestId = Guid.Empty;
                bool hasRequestId = request.QueryParameters.TryGetValue("requestId", out string requestIdText);
                if (hasRequestId && (!Guid.TryParseExact(requestIdText, "D", out requestId) || requestId == Guid.Empty))
                {
                    SendErrorResponse(stream, "400 Bad Request", "Invalid request ID.", request);
                    return;
                }

                if (!hasRequestId || RememberRequest(requestId))
                    pendingMediaItems.Enqueue(new M3U8Argument(filename, url, program, referer, userAgent, requestHeaders));
                SchedulePendingMediaItems();

                string response = BuildHttpResponse("202 Accepted", "Request processed successfully", GetCorsHeaders(request));
                byte[] responseBytes = Encoding.UTF8.GetBytes(response);
                stream.Write(responseBytes, 0, responseBytes.Length);

                Console.WriteLine($"Response: {response} - ResponseBytes: {responseBytes.Length}");
            }
            catch (Exception ex)
            {
                main.notice.SetNotice($"Error handling GET request: {ex.Message}", NoticeModule.TypeNotice.Error);
                SendErrorResponse(stream, "500 Internal Server Error", "Server error occurred", request);
            }
        }

        private bool IsValidDownloadRequest(HttpRequestInfo request)
        {
            return request != null &&
                   request.QueryParameters != null &&
                   request.QueryParameters.ContainsKey("addName") &&
                   request.QueryParameters.ContainsKey("addURL") &&
                   !string.IsNullOrWhiteSpace(request.QueryParameters["addName"]) &&
                   !string.IsNullOrWhiteSpace(request.QueryParameters["addURL"]);
        }

        private bool IsValidUrl(string url)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(url)) return false;

                Uri uri = new Uri(url);

                return uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
            }
            catch
            {
                return false;
            }
        }

        private bool IsValidFilename(string filename)
        {
            if (string.IsNullOrWhiteSpace(filename)) return false;

            try
            {
                char[] invalidChars = System.IO.Path.GetInvalidFileNameChars();
                return !filename.Any(c => invalidChars.Contains(c));
            }
            catch
            {
                return false;
            }
        }

        private bool IsValidMediaFile(string url, string filename)
        {
            try
            {
                string extension = System.IO.Path.GetExtension(filename)?.TrimStart('.') ?? "";

                if (string.IsNullOrEmpty(extension))
                {
                    Uri uri = new Uri(url);
                    extension = System.IO.Path.GetExtension(uri.AbsolutePath)?.TrimStart('.') ?? "";
                }

                string lowerUrl = url.ToLowerInvariant();
                if (lowerUrl.Contains("m3u8") || lowerUrl.Contains(".mpd") || lowerUrl.Contains(".ts"))
                {
                    return true;
                }

                return !string.IsNullOrEmpty(extension) &&
                       (supportedVideoFormats.Contains(extension) ||
                        supportedAudioFormats.Contains(extension) ||
                        supportedStreamFormats.Contains(extension));
            }
            catch
            {
                return false;
            }
        }

        private bool RememberRequest(Guid id)
        {
            DateTime now = DateTime.UtcNow;
            DateTime cutoff = now.AddMinutes(-10);
            while (recentRequests.Count > 0 && recentRequests.Peek().Value <= cutoff)
                queuedRequestIds.Remove(recentRequests.Dequeue().Key);

            if (!queuedRequestIds.Add(id)) return false;
            recentRequests.Enqueue(new KeyValuePair<Guid, DateTime>(id, now));
            if (recentRequests.Count > 4096)
                queuedRequestIds.Remove(recentRequests.Dequeue().Key);
            return true;
        }

        private void SchedulePendingMediaItems()
        {
            if (Interlocked.CompareExchange(ref uiDrainScheduled, 1, 0) != 0)
            {
                return;
            }

            try
            {
                main.BeginInvoke((Action)DrainPendingMediaItems);
            }
            catch
            {
                Interlocked.Exchange(ref uiDrainScheduled, 0);
                throw;
            }
        }

        private void DrainPendingMediaItems()
        {
            bool itemAdded = false;

            try
            {
                while (pendingMediaItems.TryDequeue(out M3U8Argument pendingItem))
                {
                    var item = new ListViewItem(pendingItem.name)
                    {
                        SubItems = { pendingItem.url, "• Waiting" },
                        Tag = pendingItem
                    };
                    main.M3U8_listView.Items.Add(item);
                    itemAdded = true;
                }

                if (itemAdded)
                {
                    Core.ChangeTab(Core.Tabs.M3U8);
                    main.BringToFront();
                    Core.BringWindowToFront(main);
                }
            }
            catch (Exception ex)
            {
                main.notice.SetNotice($"Error adding to M3U8 list: {ex.Message}", NoticeModule.TypeNotice.Error);
            }
            finally
            {
                Interlocked.Exchange(ref uiDrainScheduled, 0);

                if (!pendingMediaItems.IsEmpty)
                {
                    SchedulePendingMediaItems();
                }
            }
        }

        private Dictionary<string, string> GetCorsHeaders(HttpRequestInfo request = null)
        {
            string allowOrigin = "*";

            if (request != null &&
                request.Headers != null &&
                request.Headers.ContainsKey("Origin") &&
                !string.IsNullOrWhiteSpace(request.Headers["Origin"]))
            {
                string origin = request.Headers["Origin"].Trim();

                if (origin.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase) ||
                    origin.StartsWith("http://127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
                    origin.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase))
                {
                    allowOrigin = origin;
                }
            }

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Access-Control-Allow-Origin"] = allowOrigin,
                ["Access-Control-Allow-Methods"] = "GET, HEAD, OPTIONS",
                ["Access-Control-Allow-Headers"] = "Content-Type, Authorization",
                ["Access-Control-Max-Age"] = "86400",
                ["Connection"] = "close"
            };

            if (allowOrigin != "*")
            {
                headers["Vary"] = "Origin";
            }

            if (request != null &&
                request.Headers != null &&
                request.Headers.ContainsKey("Access-Control-Request-Private-Network") &&
                string.Equals(request.Headers["Access-Control-Request-Private-Network"], "true", StringComparison.OrdinalIgnoreCase))
            {
                headers["Access-Control-Allow-Private-Network"] = "true";
            }

            return headers;
        }

        private string BuildHttpResponse(string statusCode, string body, Dictionary<string, string> additionalHeaders = null,
            string contentType = "text/plain")
        {
            var headers = new StringBuilder();
            headers.AppendLine($"HTTP/1.1 {statusCode}");
            headers.AppendLine($"Server: {Core.softwareName} {Core.GetVersion()}");
            headers.AppendLine($"Content-Type: {contentType}; charset=utf-8");
            headers.AppendLine($"Content-Length: {Encoding.UTF8.GetByteCount(body)}");
            headers.AppendLine("Accept-Ranges: bytes");
            headers.AppendLine("Connection: close");

            var corsHeaders = additionalHeaders ?? new Dictionary<string, string>();
            foreach (var header in corsHeaders)
            {
                headers.AppendLine($"{header.Key}: {header.Value}");
            }

            headers.AppendLine();
            headers.Append(body);

            return headers.ToString();
        }

        private void SendErrorResponse(NetworkStream stream, string statusCode, string message, HttpRequestInfo request = null)
        {
            try
            {
                string response = BuildHttpResponse(statusCode, message, GetCorsHeaders(request));
                byte[] responseBytes = Encoding.UTF8.GetBytes(response);
                stream.Write(responseBytes, 0, responseBytes.Length);
            }
            catch (Exception ex)
            {
                main.notice.SetNotice($"Error sending error response: {ex.Message}", NoticeModule.TypeNotice.Error);
            }
        }

        public void StopServer()
        {
            try
            {
                isServerStarted = false;
                tcpListener?.Stop();
                tcpListenerThread?.Join(1000);
                //main.notice.SetNotice("URI Server stopped", NoticeModule.TypeNotice.Info);
            }
            catch (Exception ex)
            {
                main.notice.SetNotice($"Error stopping server: {ex.Message}", NoticeModule.TypeNotice.Error);
            }
            finally
            {
                main.SetURIServerStatus(false);
            }
        }

        public void KillServer()
        {
            try
            {
                isServerStarted = false;
                tcpListener?.Stop();

                if (tcpListenerThread != null)
                {
                    if (!tcpListenerThread.Join(500))
                    {
                        tcpListenerThread.Abort();
                    }
                }

                //main.notice.SetNotice("URI Server killed", NoticeModule.TypeNotice.Info);
            }
            catch (Exception ex)
            {
                main.notice.SetNotice($"Error killing server: {ex.Message}", NoticeModule.TypeNotice.Error);
            }
            finally
            {
                main.SetURIServerStatus(false);
            }
        }

        private class HttpRequestInfo
        {
            public string Method { get; set; }
            public string RawUrl { get; set; }
            public string Path { get; set; }
            public string QueryString { get; set; }
            public string HttpVersion { get; set; }
            public Dictionary<string, string> QueryParameters { get; set; }
            public Dictionary<string, string> Headers { get; set; }
        }
    }
}
