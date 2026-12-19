using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace BingVMode
{
    public class AiMessage
    {
        public string Role;
        public string Content;

        public AiMessage(string role, string content)
        {
            Role = role;
            Content = content;
        }
    }

    public class AiException : Exception
    {
        public AiException(string message) : base(message) { }
    }

    // Minimal OpenAI-compatible chat client (works with OpenRouter and any custom endpoint).
    public static class AiClient
    {
        public const string OpenRouterBaseUrl = "https://openrouter.ai/api/v1";
        public const string OpenRouterKeysUrl = "https://openrouter.ai/settings/keys";
        private static readonly JavaScriptSerializer _js = new JavaScriptSerializer();

        static AiClient()
        {
            try
            {
                // TLS 1.2 (value 3072) is not named in .NET 4.0's enum.
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            }
            catch { }
        }

        public static string ResolveEndpoint(string baseUrl)
        {
            string u = (baseUrl ?? "").Trim();
            if (u.Length == 0) return "";
            if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                u = "https://" + u;
            u = u.TrimEnd('/');
            if (u.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)) return u;
            return u + "/chat/completions";
        }

        public static string Ask(string endpoint, string apiKey, string model, List<AiMessage> history, int timeoutMs)
        {
            if (string.IsNullOrEmpty(endpoint)) throw new AiException("接口地址为空。");
            if (string.IsNullOrEmpty(model)) throw new AiException("模型名称为空。");

            List<Dictionary<string, object>> msgs = new List<Dictionary<string, object>>();
            foreach (AiMessage m in history)
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["role"] = m.Role;
                d["content"] = m.Content;
                msgs.Add(d);
            }

            Dictionary<string, object> body = new Dictionary<string, object>();
            body["model"] = model;
            body["messages"] = msgs;
            body["stream"] = false;

            byte[] data = Encoding.UTF8.GetBytes(_js.Serialize(body));
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(endpoint);
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Accept = "application/json";
            req.UserAgent = "BingVMode/1.0";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            if (!string.IsNullOrEmpty(apiKey))
            {
                try { req.Headers["Authorization"] = "Bearer " + apiKey; }
                catch { req.Headers.Add("Authorization", "Bearer " + apiKey); }
            }
            // OpenRouter recommends these headers; harmless for other OpenAI-compatible endpoints.
            try
            {
                if (endpoint.IndexOf("openrouter.ai", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    try { req.Headers["HTTP-Referer"] = "https://github.com/bing-vmode"; } catch { req.Headers.Add("HTTP-Referer", "https://github.com/bing-vmode"); }
                    try { req.Headers["X-Title"] = "Bing V Mode"; } catch { req.Headers.Add("X-Title", "Bing V Mode"); }
                }
            }
            catch { }
            req.ContentLength = data.Length;

            string responseText;
            try
            {
                using (Stream s = req.GetRequestStream()) s.Write(data, 0, data.Length);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    responseText = sr.ReadToEnd();
                }
            }
            catch (WebException wex)
            {
                string detail = ReadErrorBody(wex);
                HttpWebResponse hr = wex.Response as HttpWebResponse;
                int code = hr != null ? (int)hr.StatusCode : 0;
                throw new AiException(FriendlyError(code, detail, wex.Status));
            }

            return ExtractAnswer(responseText);
        }

        private static string ReadErrorBody(WebException wex)
        {
            try
            {
                if (wex.Response == null) return "";
                using (StreamReader sr = new StreamReader(wex.Response.GetResponseStream(), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch { return ""; }
        }

        private static string FriendlyError(int code, string body, WebExceptionStatus status)
        {
            string snippet = (body ?? "").Trim();
            if (snippet.Length > 500) snippet = snippet.Substring(0, 500);
            // Try to surface the provider's "error.message".
            try
            {
                if (snippet.Length > 0)
                {
                    object o = _js.DeserializeObject(snippet);
                    Dictionary<string, object> d = o as Dictionary<string, object>;
                    if (d != null && d.ContainsKey("error"))
                    {
                        Dictionary<string, object> e = d["error"] as Dictionary<string, object>;
                        if (e != null && e.ContainsKey("message") && e["message"] != null)
                            snippet = Convert.ToString(e["message"]);
                        else if (d["error"] != null && !(d["error"] is Dictionary<string, object>))
                            snippet = Convert.ToString(d["error"]);
                    }
                }
            }
            catch { }
            string prefix;
            if (code == 401 || code == 403) prefix = "API Key 无效或没有权限（HTTP " + code + "）";
            else if (code == 404) prefix = "接口地址不存在（HTTP 404），请检查网址与模型名";
            else if (code == 429) prefix = "请求太频繁或额度不足（HTTP 429）";
            else if (code >= 500) prefix = "服务端错误（HTTP " + code + "）";
            else if (code > 0) prefix = "请求失败（HTTP " + code + "）";
            else if (status == WebExceptionStatus.Timeout) prefix = "请求超时";
            else if (status == WebExceptionStatus.NameResolutionFailure || status == WebExceptionStatus.ConnectFailure) prefix = "无法连接服务器，请检查网络或网址";
            else prefix = "网络请求失败";
            return snippet.Length > 0 ? prefix + "：" + snippet : prefix + "。";
        }

        private static string ExtractAnswer(string json)
        {
            try
            {
                object o = _js.DeserializeObject(json);
                Dictionary<string, object> root = o as Dictionary<string, object>;
                if (root == null) return (json ?? "").Trim();

                if (root.ContainsKey("choices") && root["choices"] is object[])
                {
                    object[] choices = (object[])root["choices"];
                    if (choices.Length > 0)
                    {
                        Dictionary<string, object> c0 = choices[0] as Dictionary<string, object>;
                        if (c0 != null)
                        {
                            Dictionary<string, object> msg = c0.ContainsKey("message") ? c0["message"] as Dictionary<string, object> : null;
                            if (msg != null && msg.ContainsKey("content"))
                                return ContentToString(msg["content"]);
                            if (c0.ContainsKey("text")) return Convert.ToString(c0["text"]);
                        }
                    }
                }
                if (root.ContainsKey("output_text")) return Convert.ToString(root["output_text"]);
                if (root.ContainsKey("reply")) return Convert.ToString(root["reply"]);
                // Unknown shape: return raw JSON trimmed.
                return (json ?? "").Trim();
            }
            catch
            {
                return (json ?? "").Trim();
            }
        }

        // content is usually a string, but some compatible servers return an array of parts.
        private static string ContentToString(object content)
        {
            if (content == null) return "";
            if (content is string) return (string)content;
            if (content is object[])
            {
                StringBuilder sb = new StringBuilder();
                foreach (object part in (object[])content)
                {
                    Dictionary<string, object> d = part as Dictionary<string, object>;
                    if (d != null && d.ContainsKey("text")) sb.Append(Convert.ToString(d["text"]));
                    else if (part is string) sb.Append((string)part);
                }
                return sb.ToString();
            }
            return Convert.ToString(content);
        }
    }
}
