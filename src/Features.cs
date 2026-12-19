using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace BingVMode
{
    // ---------------- Clipboard history ----------------

    public static class ClipboardStore
    {
        public static List<ClipItem> Items = new List<ClipItem>();
        private static JavaScriptSerializer _js = new JavaScriptSerializer();
        private static bool _loaded = false;

        public static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                if (File.Exists(AppPaths.HistoryPath))
                {
                    string json = File.ReadAllText(AppPaths.HistoryPath, Encoding.UTF8);
                    List<ClipItem> list = _js.Deserialize<List<ClipItem>>(json);
                    if (list != null)
                    {
                        foreach (ClipItem it in list)
                        {
                            if (it != null && !string.IsNullOrEmpty(it.Text)) Items.Add(it);
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("ClipboardStore.Load: " + ex.Message); }
        }

        public static void Save()
        {
            try
            {
                File.WriteAllText(AppPaths.HistoryPath, _js.Serialize(Items), Encoding.UTF8);
            }
            catch (Exception ex) { Log.Write("ClipboardStore.Save: " + ex.Message); }
        }

        public static void Add(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (text.Length > 20000) text = text.Substring(0, 20000);
            Load();
            // Dedupe: remove existing identical entry, then insert at top.
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                if (Items[i].Text == text) Items.RemoveAt(i);
            }
            ClipItem it = new ClipItem();
            it.Text = text;
            it.Time = DateTime.Now.Ticks;
            Items.Insert(0, it);
            while (Items.Count > 50) Items.RemoveAt(Items.Count - 1);
            Save();
        }

        public static void RemoveAt(int index)
        {
            Load();
            if (index >= 0 && index < Items.Count)
            {
                Items.RemoveAt(index);
                Save();
            }
        }

        // Merge items from another source (e.g. Windows clipboard history) into the list.
        // Existing entries are kept, duplicates are skipped, and the result is sorted newest first.
        public static int Import(IEnumerable<ClipItem> incoming)
        {
            Load();
            int added = 0;
            if (incoming != null)
            {
                foreach (ClipItem it in incoming)
                {
                    if (it == null || string.IsNullOrEmpty(it.Text)) continue;
                    string text = it.Text.Length > 20000 ? it.Text.Substring(0, 20000) : it.Text;
                    bool exists = false;
                    for (int i = 0; i < Items.Count; i++)
                    {
                        if (Items[i].Text == text) { exists = true; break; }
                    }
                    if (exists) continue;
                    ClipItem ni = new ClipItem();
                    ni.Text = text;
                    ni.Time = it.Time > 0 ? it.Time : DateTime.Now.Ticks;
                    Items.Add(ni);
                    added++;
                }
            }
            if (added > 0)
            {
                Items.Sort(delegate(ClipItem a, ClipItem b) { return b.Time.CompareTo(a.Time); });
                while (Items.Count > 50) Items.RemoveAt(Items.Count - 1);
                Save();
            }
            return added;
        }

        public static string GetTextSafe()
        {
            for (int i = 0; i < 5; i++)
            {
                try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
                catch { Thread.Sleep(30); }
            }
            return "";
        }

        public static bool SetTextSafe(string text)
        {
            for (int i = 0; i < 6; i++)
            {
                try { Clipboard.SetText(text); return true; }
                catch { Thread.Sleep(40); }
            }
            return false;
        }
    }

    // ---------------- Windows clipboard history (Win+V) import ----------------
    // Windows stores clipboard history under %LOCALAPPDATA%\Microsoft\Windows\Clipboard as
    //   HistoryData\{container}\{item}\<format files>   (unpinned history)
    //   Pinned\{container}\metadata.json + \{item}\...   (pinned items)
    // Format files are named base64(format name); text lives in "VGV4dA==" (base64("Text")) as UTF-16LE.
    // The payload is protected with DPAPI-NG using the descriptor "LOCAL=user", which the same
    // logged-in user can unprotect with NCryptUnprotectSecret.
    public static class WindowsClipboardImporter
    {
        [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)]
        private static extern int NCryptCreateProtectionDescriptor(string pwszDescriptorString, uint dwFlags, out IntPtr phDescriptor);
        [DllImport("ncrypt.dll")]
        private static extern int NCryptCloseProtectionDescriptor(IntPtr hDescriptor);
        [DllImport("ncrypt.dll")]
        private static extern int NCryptUnprotectSecret(ref IntPtr phDescriptor, uint dwFlags, byte[] pbData, int cbData, IntPtr hWnd, IntPtr pszLabel, out IntPtr ppbSecret, out int pcbSecret);
        [DllImport("ncrypt.dll")]
        private static extern int NCryptFreeBuffer(IntPtr pvInput);

        private const string TextFormatFile = "VGV4dA=="; // base64("Text")
        private static readonly Regex ReTsEntry = new Regex("\"(\\{[0-9A-Fa-f-]+\\})\"\\s*:\\s*\\{[^{}]*?\"timestamp\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);

        public static string HistoryRoot
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Clipboard"); }
        }

        /// <summary>Read all text items saved in the Windows clipboard history (pinned + unpinned).</summary>
        public static List<ClipItem> ReadAll()
        {
            List<ClipItem> res = new List<ClipItem>();
            try
            {
                string root = HistoryRoot;
                if (!Directory.Exists(root)) return res;
                foreach (string sub in new string[] { "HistoryData", "Pinned" })
                {
                    string baseDir = Path.Combine(root, sub);
                    if (!Directory.Exists(baseDir)) continue;
                    foreach (string container in Directory.GetDirectories(baseDir))
                    {
                        Dictionary<string, DateTime> times = ReadTimestampMap(Path.Combine(container, "metadata.json"));
                        foreach (string itemDir in Directory.GetDirectories(container))
                        {
                            string textFile = Path.Combine(itemDir, TextFormatFile);
                            if (!File.Exists(textFile)) continue;
                            string text = TryReadText(textFile, Path.Combine(itemDir, "metadata.json"));
                            if (string.IsNullOrEmpty(text)) continue;
                            DateTime ts;
                            if (!times.TryGetValue(Path.GetFileName(itemDir), out ts))
                                ts = File.GetLastWriteTimeUtc(textFile);
                            ClipItem it = new ClipItem();
                            it.Text = text;
                            it.Time = ts.ToLocalTime().Ticks;
                            res.Add(it);
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("WindowsClipboardImporter.ReadAll: " + ex.Message); }
            return res;
        }

        /// <summary>Import Windows clipboard history into ClipboardStore and return the number of newly added entries.</summary>
        public static int ImportAll()
        {
            try
            {
                List<ClipItem> items = ReadAll();
                Log.Write("WindowsClipboardImporter: found " + items.Count + " item(s) in system clipboard history");
                return ClipboardStore.Import(items);
            }
            catch (Exception ex)
            {
                Log.Write("WindowsClipboardImporter.ImportAll: " + ex.Message);
                return 0;
            }
        }

        private static Dictionary<string, DateTime> ReadTimestampMap(string metadataPath)
        {
            Dictionary<string, DateTime> map = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(metadataPath)) return map;
                string json = DecodeTextFile(metadataPath);
                foreach (Match m in ReTsEntry.Matches(json))
                {
                    DateTime dt;
                    if (DateTime.TryParse(m.Groups[2].Value, CultureInfo.InvariantCulture,
                            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt))
                    {
                        map[m.Groups[1].Value] = dt;
                    }
                }
            }
            catch { }
            return map;
        }

        // metadata.json files are JSON in UTF-8 or UTF-16; decode according to BOM.
        private static string DecodeTextFile(string path)
        {
            byte[] b = File.ReadAllBytes(path);
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
            if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return Encoding.UTF8.GetString(b, 3, b.Length - 3);
            return Encoding.UTF8.GetString(b);
        }

        private static string TryReadText(string textFile, string metaFile)
        {
            try
            {
                byte[] data = File.ReadAllBytes(textFile);
                if (data.Length == 0) return null;
                bool plain = false;
                try
                {
                    if (File.Exists(metaFile))
                    {
                        string meta = DecodeTextFile(metaFile);
                        // Only trust the "not encrypted" flag when the metadata explicitly says so.
                        if (Regex.IsMatch(meta, "\"isEncrypted\"\\s*:\\s*false", RegexOptions.IgnoreCase)) plain = true;
                    }
                }
                catch { }

                IntPtr secret = IntPtr.Zero;
                int slen = 0;
                int hr = -1;
                if (!plain)
                {
                    IntPtr desc;
                    if (NCryptCreateProtectionDescriptor("LOCAL=user", 0, out desc) == 0)
                    {
                        try
                        {
                            hr = NCryptUnprotectSecret(ref desc, 0, data, data.Length, IntPtr.Zero, IntPtr.Zero, out secret, out slen);
                        }
                        finally { NCryptCloseProtectionDescriptor(desc); }
                    }
                    if (hr != 0)
                    {
                        // Fall back to letting the API pick the descriptor embedded in the blob.
                        IntPtr none = IntPtr.Zero;
                        hr = NCryptUnprotectSecret(ref none, 0, data, data.Length, IntPtr.Zero, IntPtr.Zero, out secret, out slen);
                    }
                }
                if (hr == 0 && secret != IntPtr.Zero && slen > 0)
                {
                    byte[] buf = new byte[slen];
                    Marshal.Copy(secret, buf, 0, slen);
                    NCryptFreeBuffer(secret);
                    string s = DecodePayload(buf);
                    Log.Write("WindowsClipboardImporter: decrypted " + Path.GetFileName(Path.GetDirectoryName(textFile)) + " len=" + (s == null ? 0 : s.Length));
                    return s;
                }
                if (plain)
                {
                    string s = DecodePayload(data);
                    Log.Write("WindowsClipboardImporter: plain " + Path.GetFileName(Path.GetDirectoryName(textFile)) + " len=" + (s == null ? 0 : s.Length));
                    return s;
                }
                Log.Write("WindowsClipboardImporter: unprotect failed hr=0x" + hr.ToString("X8") + " for " + textFile);
            }
            catch (Exception ex)
            {
                Log.Write("WindowsClipboardImporter.TryReadText: " + ex.Message);
            }
            return null;
        }

        // Clipboard history strings are stored as UTF-16LE; fall back to UTF-8 for odd-length buffers.
        private static string DecodePayload(byte[] buf)
        {
            int len = buf.Length;
            if (len >= 2 && buf[0] == 0xFF && buf[1] == 0xFE) return TrimNul(Encoding.Unicode.GetString(buf, 2, len - 2));
            if (len >= 3 && buf[0] == 0xEF && buf[1] == 0xBB && buf[2] == 0xBF) return TrimNul(Encoding.UTF8.GetString(buf, 3, len - 3));
            if ((len & 1) == 0)
            {
                bool looksUtf16 = false;
                for (int i = 1; i < len; i += 2) { if (buf[i] == 0) { looksUtf16 = true; break; } }
                if (looksUtf16 || len <= 2) return TrimNul(Encoding.Unicode.GetString(buf));
                // Valid UTF-8 with multi-byte sequences but no zero high bytes is still likely UTF-8.
                string u16 = Encoding.Unicode.GetString(buf);
                string u8 = Encoding.UTF8.GetString(buf);
                if (u8.IndexOf('\uFFFD') < 0 && u16.IndexOf('\uFFFD') >= 0) return TrimNul(u8);
                return TrimNul(u16);
            }
            return TrimNul(Encoding.UTF8.GetString(buf));
        }

        private static string TrimNul(string s)
        {
            if (s == null) return null;
            int end = s.Length;
            while (end > 0 && s[end - 1] == '\0') end--;
            if (end != s.Length) s = s.Substring(0, end);
            if (s.Length == 0) return null;
            return s;
        }
    }

    // ---------------- Symbols ----------------

    public class SymCategory
    {
        public string Name;
        public string[] Items;
        public SymCategory(string name, params string[] items) { Name = name; Items = items; }
    }

    public static class Symbols
    {
        public static List<SymCategory> Categories = Build();

        private static List<SymCategory> Build()
        {
            List<SymCategory> l = new List<SymCategory>();
            l.Add(new SymCategory("常用标点",
                "。", "，", "、", "；", "：", "？", "！", "…", "—", "·", "～", "“", "”", "‘", "’", "（", "）", "《", "》", "【", "】", "「", "」", "『", "』", "〈", "〉", "〔", "〕", "《", "》", "￥", "％", "＃", "＆", "＊", "＠", "／", "＼", "｜", "＋", "－", "＝", "＜", "＞"));
            l.Add(new SymCategory("数学符号",
                "+", "−", "×", "÷", "=", "≠", "≈", "≤", "≥", "±", "∓", "∞", "√", "∛", "∑", "∏", "∫", "∂", "π", "°", "′", "″", "∴", "∵", "∈", "∉", "⊂", "⊃", "∪", "∩", "∠", "⊥", "∥", "≌", "∽", "∝", "⊕", "⊗", "∀", "∃", "∅", "ℝ", "ℕ", "ℤ", "ℚ", "ℂ", "½", "⅓", "¼", "¾", "²", "³", "ⁿ", "√"));
            l.Add(new SymCategory("货币",
                "¥", "$", "€", "£", "₩", "₹", "₽", "₿", "¢", "₪", "₫", "₱", "₴", "₦", "฿", "₺", "₼", "₾", "₿", "¤", "¥", "$", "€", "£"));
            l.Add(new SymCategory("箭头",
                "←", "→", "↑", "↓", "↔", "↕", "↖", "↗", "↘", "↙", "⇐", "⇒", "⇑", "⇓", "⇔", "⇕", "⇧", "⇩", "⇦", "⇨", "➜", "➤", "➔", "➔", "▶", "◀", "▲", "▼", "◁", "▷", "△", "▽", "⟵", "⟶", "⟹", "⟸", "↩", "↪", "⤴", "⤵"));
            l.Add(new SymCategory("序号",
                "①", "②", "③", "④", "⑤", "⑥", "⑦", "⑧", "⑨", "⑩", "⑪", "⑫", "⑬", "⑭", "⑮", "⑯", "⑰", "⑱", "⑲", "⑳", "⑴", "⑵", "⑶", "⑷", "⑸", "⑹", "⑺", "⑻", "⑼", "⑽", "⒈", "⒉", "⒊", "⒋", "⒌", "⒍", "⒎", "⒏", "⒐", "⒑", "㈠", "㈡", "㈢", "㈣", "㈤", "㈥", "㈦", "㈧", "㈨", "㈩"));
            l.Add(new SymCategory("单位符号",
                "℃", "℉", "°", "㎡", "㎥", "㎏", "㎎", "㎝", "㎜", "㎞", "㎞", "㏄", "㎖", "㎗", "㎘", "㎟", "㎠", "㎢", "㎣", "㎤", "㎥", "㎦", "㎧", "㎨", "㎩", "㎪", "㎫", "㎬", "㎭", "㎮", "㎯", "㎰", "㎱", "㎲", "㎳", "㎴", "㎵", "㎶", "㎷", "㎸", "㎹", "㎺", "㎻", "㎼", "㎽", "㎾", "㎿", "㏃", "㏄", "㏅", "㏆", "㏇", "㏈", "㏉", "㏊", "㏋", "㏌", "㏍", "㏎", "㏏", "㏐", "㏑", "㏒", "㏓", "㏔", "㏕", "㏖", "㏗", "㏘", "㏙", "㏚", "㏛", "㏜", "㏝"));
            l.Add(new SymCategory("表情符号",
                "😀", "😁", "😂", "🤣", "😃", "😄", "😅", "😊", "😇", "🙂", "😉", "😍", "🥰", "😘", "😋", "😎", "🤔", "🤗", "😐", "😴", "😭", "😡", "🥺", "😳", "👍", "👎", "👌", "👏", "🙏", "💪", "🤝", "🎉", "🎊", "❤️", "💔", "🔥", "⭐", "✨", "💯", "✅", "❌", "⚠️", "❓", "❗", "💡", "📌", "📎", "🎯", "🚀"));
            l.Add(new SymCategory("特殊符号",
                "©", "®", "™", "§", "¶", "†", "‡", "•", "‰", "№", "♀", "♂", "♠", "♥", "♣", "♦", "♪", "♫", "♬", "☆", "★", "○", "●", "◎", "◇", "◆", "□", "■", "△", "▲", "▽", "▼", "※", "〓", "⌒", "々", "〆", "〇", "〡", "〢", "〣", "〤", "〥", "〦", "〧", "〨", "〩", "☀", "☁", "☂", "☃", "☎", "☑", "☒", "✓", "✔", "✗", "✘", "✚", "❖", "➤"));
            return l;
        }
    }

    // ---------------- LAN "air transfer" ----------------

    public static class TransferServer
    {
        public const int Port = 19527;
        private static TcpListener _listener;
        private static volatile bool _running = false;
        public static volatile string CurrentText = "";

        public static string Start()
        {
            try
            {
                if (!_running)
                {
                    _listener = new TcpListener(IPAddress.Any, Port);
                    _listener.Start();
                    _running = true;
                    Thread t = new Thread(AcceptLoop);
                    t.IsBackground = true;
                    t.Name = "VModeTransfer";
                    t.Start();
                }
            }
            catch (Exception ex)
            {
                Log.Write("TransferServer.Start: " + ex.Message);
            }
            return Url;
        }

        public static string Url
        {
            get { return "http://" + BestLocalIp() + ":" + Port + "/"; }
        }

        private static string BestLocalIp()
        {
            string fallback = "127.0.0.1";
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                string preferred = null;
                foreach (NetworkInterface ni in nics)
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    IPInterfaceProperties props = ni.GetIPProperties();
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("127.") || ip.StartsWith("169.254.")) continue;
                        fallback = ip;
                        if (ip.StartsWith("192.168.") || ip.StartsWith("10.") || ip.StartsWith("172."))
                        {
                            preferred = ip;
                            break;
                        }
                    }
                    if (preferred != null) break;
                }
                if (preferred != null) return preferred;
            }
            catch { }
            return fallback;
        }

        private static void AcceptLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(HandleClient, client);
                }
                catch (Exception ex)
                {
                    if (_running) { Log.Write("TransferServer accept: " + ex.Message); Thread.Sleep(200); }
                }
            }
        }

        private static void HandleClient(object state)
        {
            TcpClient client = (TcpClient)state;
            try
            {
                client.ReceiveTimeout = 3000;
                client.SendTimeout = 3000;
                NetworkStream ns = client.GetStream();
                byte[] buf = new byte[4096];
                int n = ns.Read(buf, 0, buf.Length);
                string req = Encoding.ASCII.GetString(buf, 0, Math.Max(0, n));
                string first = req.Split('\n')[0].Trim();
                bool raw = first.StartsWith("GET /text");
                string body;
                string contentType;
                if (raw)
                {
                    body = CurrentText ?? "";
                    contentType = "text/plain; charset=utf-8";
                }
                else
                {
                    body = BuildPage(CurrentText ?? "");
                    contentType = "text/html; charset=utf-8";
                }
                byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
                string header = "HTTP/1.1 200 OK\r\nContent-Type: " + contentType + "\r\nContent-Length: " + bodyBytes.Length +
                    "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
                byte[] head = Encoding.ASCII.GetBytes(header);
                ns.Write(head, 0, head.Length);
                ns.Write(bodyBytes, 0, bodyBytes.Length);
                ns.Flush();
            }
            catch (Exception ex) { Log.Write("TransferServer client: " + ex.Message); }
            finally { try { client.Close(); } catch { } }
        }

        private static string HtmlEscape(string s)
        {
            return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        private static string BuildPage(string text)
        {
            string html =
                "<!DOCTYPE html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\">" +
                "<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" +
                "<title>Bing V 模式 · 隔空传送</title><style>" +
                "body{margin:0;padding:24px;background:#111827;color:#e5e7eb;font-family:-apple-system,'Segoe UI','Microsoft YaHei',sans-serif}" +
                "h1{font-size:20px;margin:0 0 6px;color:#60a5fa}p{color:#9ca3af;font-size:13px;margin:0 0 16px}" +
                "textarea{width:100%;box-sizing:border-box;height:60vh;background:#1f2937;color:#f9fafb;border:1px solid #374151;" +
                "border-radius:12px;padding:14px;font-size:16px;line-height:1.6;resize:vertical}" +
                "button{margin-top:12px;background:#2563eb;color:#fff;border:0;border-radius:10px;padding:10px 18px;font-size:15px}" +
                ".meta{margin-top:10px;font-size:12px;color:#6b7280}</style></head><body>" +
                "<h1>Bing V 模式 · 隔空传送</h1><p>以下是从电脑剪贴板传送过来的文本（手机与电脑需在同一局域网）。</p>" +
                "<textarea id=\"t\" readonly>" + HtmlEscape(text) + "</textarea>" +
                "<button onclick=\"var t=document.getElementById('t');t.focus();t.select();document.execCommand('copy');this.textContent='已复制'\">复制文本</button>" +
                "<div class=\"meta\">由 Bing Keyboard V 模式扩展提供 · 内容仅在本机局域网内可见</div></body></html>";
            return html;
        }
    }
}
