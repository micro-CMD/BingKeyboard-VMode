using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace BingVMode
{
    // Local bridge between the headless host (hooks / engine / AI client) and the Flutter UI process.
    // The host listens on 127.0.0.1:<ephemeral>, writes the port to ui.port and launches VModeUi.exe.
    // Protocol: one JSON object per line (UTF-8), both directions.
    public class UiBridge
    {
        private readonly HostContext _host;
        private TcpListener _listener;
        private TcpClient _client;
        private StreamWriter _writer;
        private readonly object _sendLock = new object();
        private readonly object _clientLock = new object();
        private int _port;
        private volatile bool _stopping;
        private Process _uiProc;
        private JavaScriptSerializer _js = new JavaScriptSerializer();
        private readonly List<string> _pending = new List<string>();

        public bool Connected { get { return _client != null; } }

        public UiBridge(HostContext host)
        {
            _host = host;
        }

        public void Start()
        {
            try
            {
                _listener = new TcpListener(IPAddress.Loopback, 0);
                _listener.Start();
                _port = ((IPEndPoint)_listener.LocalEndpoint).Port;
                try { File.WriteAllText(Path.Combine(AppPaths.DataDir, "ui.port"), _port.ToString(), Encoding.ASCII); } catch { }
                Thread t = new Thread(AcceptLoop);
                t.IsBackground = true;
                t.Name = "VModeUiBridge";
                t.Start();
            }
            catch (Exception ex) { Log.Write("UiBridge.Start: " + ex.Message); }
            LaunchUi();
        }

        public void Stop()
        {
            _stopping = true;
            try { if (_client != null) _client.Close(); } catch { }
            try { if (_listener != null) _listener.Stop(); } catch { }
            try { if (_uiProc != null && !_uiProc.HasExited) _uiProc.Kill(); } catch { }
        }

        public void LaunchUi()
        {
            try
            {
                if (_uiProc != null && !_uiProc.HasExited) return;
                if (_port == 0) return;
                string exe = Path.Combine(Path.GetDirectoryName(AppPaths.ExePath), "VModeUi.exe");
                if (!File.Exists(exe)) { Log.Write("UiBridge: UI exe not found: " + exe); return; }
                ProcessStartInfo psi = new ProcessStartInfo(exe, "--port " + _port);
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                psi.UseShellExecute = false;
                _uiProc = Process.Start(psi);
                Log.Write("UiBridge: launched UI pid=" + _uiProc.Id);
            }
            catch (Exception ex) { Log.Write("UiBridge.LaunchUi: " + ex.Message); }
        }

        public void EnsureUi()
        {
            if (_client == null) LaunchUi();
        }

        private void AcceptLoop()
        {
            while (!_stopping)
            {
                try
                {
                    TcpClient c = _listener.AcceptTcpClient();
                    c.NoDelay = true;
                    lock (_clientLock)
                    {
                        try { if (_client != null) _client.Close(); } catch { }
                        _client = c;
                        NetworkStream ns = c.GetStream();
                        _writer = new StreamWriter(ns, new UTF8Encoding(false));
                        _writer.AutoFlush = false;
                        _writer.NewLine = "\n";
                    }
                    try { _writer.WriteLine("{\"ev\":\"hello\"}"); _writer.Flush(); } catch { }
                    lock (_sendLock)
                    {
                        if (_pending.Count > 0)
                        {
                            try
                            {
                                foreach (string pm in _pending) _writer.WriteLine(pm);
                                _writer.Flush();
                            }
                            catch { }
                            _pending.Clear();
                        }
                    }
                    Log.Write("UiBridge: UI connected");
                    Thread rt = new Thread(delegate() { ReadLoop(c); });
                    rt.SetApartmentState(ApartmentState.STA); // clipboard access needs an STA thread
                    rt.IsBackground = true;
                    rt.Name = "VModeUiReader";
                    rt.Start();
                }
                catch (Exception ex)
                {
                    if (!_stopping) { Log.Write("UiBridge.AcceptLoop: " + ex.Message); Thread.Sleep(200); }
                }
            }
        }

        private void ReadLoop(TcpClient c)
        {
            try
            {
                using (StreamReader sr = new StreamReader(c.GetStream(), new UTF8Encoding(false)))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.Length == 0) continue;
                        try { HandleLine(line); }
                        catch (Exception ex) { Log.Write("UiBridge.HandleLine: " + ex.Message); }
                    }
                }
            }
            catch (Exception ex) { Log.Write("UiBridge.ReadLoop: " + ex.Message); }
            bool wasCurrent;
            lock (_clientLock) { wasCurrent = object.ReferenceEquals(c, _client); if (wasCurrent) { _client = null; _writer = null; } }
            try { c.Close(); } catch { }
            Log.Write("UiBridge: UI disconnected");
            if (wasCurrent && !_stopping)
            {
                try { _host.OnUiDisconnected(); } catch { }
            }
        }

        public void Send(Dictionary<string, object> msg)
        {
            string line = _js.Serialize(msg);
            lock (_sendLock)
            {
                try
                {
                    if (_writer == null)
                    {
                        if (_pending.Count < 50) _pending.Add(line);
                        return;
                    }
                    _writer.WriteLine(line);
                    _writer.Flush();
                }
                catch (Exception ex) { Log.Write("UiBridge.Send: " + ex.Message); }
            }
        }

        private void Reply(JavaScriptSerializer js, int id, bool ok, object data)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["ev"] = "reply";
            d["id"] = id;
            d["ok"] = ok;
            d["data"] = data;
            Send(d);
        }

        private void ReplyError(int id, string error)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["ev"] = "reply";
            d["id"] = id;
            d["ok"] = false;
            d["error"] = error;
            Send(d);
        }

        private static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null) return v.ToString();
            return "";
        }

        private static int Int(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToInt32(v); } catch { }
            }
            return 0;
        }

        private static bool Bool(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToBoolean(v); } catch { }
            }
            return false;
        }

        private void HandleLine(string line)
        {
            Dictionary<string, object> d = _js.Deserialize<Dictionary<string, object>>(line);
            if (d == null) return;
            string cmd = Str(d, "cmd");
            int id = Int(d, "id");
            switch (cmd)
            {
                case "panelClosed":
                    _host.OnPanelClosedFromUi();
                    break;
                case "panelBounds":
                    _host.OnPanelBounds(Int(d, "x"), Int(d, "y"), Int(d, "w"), Int(d, "h"), Bool(d, "visible"));
                    break;
                case "commit":
                    _host.CommitFromUi(Str(d, "text"));
                    break;
                case "key":
                    // not used (keys are pushed host -> UI)
                    break;
                case "eval":
                    {
                        string expr = Str(d, "expr");
                        List<Candidate> list = _host.Eval(expr);
                        List<Dictionary<string, object>> items = new List<Dictionary<string, object>>();
                        foreach (Candidate c in list)
                        {
                            Dictionary<string, object> it = new Dictionary<string, object>();
                            it["t"] = c.Text ?? "";
                            it["s"] = c.Sub ?? "";
                            it["k"] = c.Kind ?? "";
                            items.Add(it);
                        }
                        Dictionary<string, object> data = new Dictionary<string, object>();
                        data["items"] = items;
                        Reply(_js, id, true, data);
                    }
                    break;
                case "runCommand":
                    {
                        int mode = Int(d, "mode");
                        string command = Str(d, "cmdline");
                        ThreadPool.QueueUserWorkItem(delegate
                        {
                            try
                            {
                                Dictionary<string, object> data = _host.RunCommandForUi(mode, command);
                                Reply(_js, id, true, data);
                            }
                            catch (Exception ex) { ReplyError(id, ex.Message); }
                        });
                    }
                    break;
                case "getClips":
                    {
                        List<ClipItem> clips = _host.ClipboardForUi();
                        Reply(_js, id, true, ClipsData(clips));
                    }
                    break;
                case "removeClip":
                    {
                        List<ClipItem> clips = _host.ClipboardRemoveForUi(Int(d, "index"));
                        Reply(_js, id, true, ClipsData(clips));
                    }
                    break;
                case "getPhrases":
                    {
                        Dictionary<string, object> data = new Dictionary<string, object>();
                        data["items"] = new List<string>(AppConfig.Current.Phrases);
                        Reply(_js, id, true, data);
                    }
                    break;
                case "getTransfer":
                    {
                        Dictionary<string, object> data = new Dictionary<string, object>();
                        data["url"] = _host.TransferUrlForUi();
                        data["text"] = _host.TransferTextForUi();
                        Reply(_js, id, true, data);
                    }
                    break;
                case "copyText":
                    {
                        bool ok = _host.CopyTextForUi(Str(d, "text"));
                        Dictionary<string, object> data = new Dictionary<string, object>();
                        data["ok"] = ok;
                        Reply(_js, id, true, data);
                    }
                    break;
                case "getSettings":
                    Reply(_js, id, true, _host.GetSettingsForUi());
                    break;
                case "saveSettings":
                    {
                        try
                        {
                            _host.SaveSettingsForUi(d);
                            Reply(_js, id, true, _host.GetSettingsForUi());
                        }
                        catch (Exception ex) { ReplyError(id, ex.Message); }
                    }
                    break;
                case "getAiConfig":
                    Reply(_js, id, true, _host.GetAiConfigForUi());
                    break;
                case "saveAiConfig":
                    {
                        try
                        {
                            _host.SaveAiConfigForUi(d);
                            Reply(_js, id, true, _host.GetAiConfigForUi());
                        }
                        catch (Exception ex) { ReplyError(id, ex.Message); }
                    }
                    break;
                case "aiAsk":
                    {
                        string provider = Str(d, "provider");
                        string messagesJson = Str(d, "messages");
                        ThreadPool.QueueUserWorkItem(delegate
                        {
                            try
                            {
                                string answer = _host.AiAskForUi(provider, messagesJson);
                                Dictionary<string, object> data = new Dictionary<string, object>();
                                data["text"] = answer;
                                Reply(_js, id, true, data);
                            }
                            catch (Exception ex) { ReplyError(id, ex.Message); }
                        });
                    }
                    break;
                case "action":
                    _host.ActionFromUi(Str(d, "name"), Str(d, "arg"));
                    break;
                default:
                    Log.Write("UiBridge: unknown cmd " + cmd);
                    break;
            }
        }

        private Dictionary<string, object> ClipsData(List<ClipItem> clips)
        {
            List<Dictionary<string, object>> items = new List<Dictionary<string, object>>();
            foreach (ClipItem c in clips)
            {
                Dictionary<string, object> it = new Dictionary<string, object>();
                it["text"] = c.Text ?? "";
                items.Add(it);
            }
            Dictionary<string, object> data = new Dictionary<string, object>();
            data["items"] = items;
            return data;
        }
    }
}
