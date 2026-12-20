using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace BingVMode
{
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx, dy;
            public uint mouseData, dwFlags, time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL, wParamH;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public INPUTUNION U;
        }

        public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")]
        public static extern bool GetKeyboardState(byte[] lpKeyState);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int ToUnicodeEx(uint wVirtKey, uint wScanCode, byte[] lpKeyState, StringBuilder pwszBuff, int cchBuff, uint wFlags, IntPtr dwhkl);
        [DllImport("user32.dll")]
        public static extern IntPtr GetKeyboardLayout(uint idThread);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessage(string lpString);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern IntPtr SetFocus(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("imm32.dll")]
        public static extern IntPtr ImmGetDefaultIMEWnd(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        public static bool IsKeyDown(int vk)
        {
            return (GetAsyncKeyState(vk) & 0x8000) != 0;
        }
    }

    public class LowLevelHook : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private Native.HookProc _proc;
        private IntPtr _hook = IntPtr.Zero;
        private readonly HostContext _host;
        private readonly HashSet<int> _swallowed = new HashSet<int>();

        public bool Installed { get { return _hook != IntPtr.Zero; } }

        public LowLevelHook(HostContext host)
        {
            _host = host;
        }

        public void Install()
        {
            _proc = HookCallback;
            IntPtr hMod = Native.GetModuleHandle(null);
            _hook = Native.SetWindowsHookEx(WH_KEYBOARD_LL, _proc, hMod, 0);
            Log.Write("Hook install: " + (_hook != IntPtr.Zero ? "OK" : "FAILED err=" + Marshal.GetLastWin32Error()));
        }

        public void Dispose()
        {
            if (_hook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            }
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    int msg = wParam.ToInt32();
                    bool down = msg == 0x0100 || msg == 0x0104; // WM_KEYDOWN / WM_SYSKEYDOWN
                    bool up = msg == 0x0101 || msg == 0x0105;
                    if (down || up)
                    {
                        Native.KBDLLHOOKSTRUCT k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                        bool injected = (k.flags & 0x10) != 0;
                        bool own = (long)k.dwExtraInfo == HostContext.InjectMagic;
                        // Normally ignore all injected input. In test mode (--accept-injected) accept
                        // synthetic keys from automation tools, but never our own SendInput events.
                        if (!injected || (HostContext.AcceptInjected && !own))
                        {
                            int vk = (int)k.vkCode;
                            if (down)
                            {
                                bool swallow = _host.HandleKeyDown(vk, k.scanCode, msg == 0x0104);
                                if (swallow)
                                {
                                    _swallowed.Add(vk);
                                    return (IntPtr)1;
                                }
                            }
                            else
                            {
                                _host.HandleKeyUp(vk);
                                if (_swallowed.Remove(vk)) return (IntPtr)1;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("Hook ex: " + ex.Message);
                }
            }
            return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
        }
    }

    public class ClipboardListenerForm : Form
    {
        private readonly HostContext _host;
        public ClipboardListenerForm(HostContext host)
        {
            _host = host;
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            Size = new Size(1, 1);
            Opacity = 0;
            Text = "BingVModeListener";
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.AddClipboardFormatListener(Handle);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            Native.RemoveClipboardFormatListener(Handle);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_CLIPBOARDUPDATE = 0x031D;
            if (m.Msg == WM_CLIPBOARDUPDATE)
            {
                _host.OnClipboardUpdated();
            }
            else if (m.Msg == HostContext.OpenSettingsMessage && HostContext.OpenSettingsMessage != 0)
            {
                _host.OpenSettings();
            }
            base.WndProc(ref m);
        }
    }

    public class HostContext : ApplicationContext
    {
        public static uint OpenSettingsMessage = 0;
        public const long InjectMagic = 0x564D4F44; // "VMOD"
        public static bool AcceptInjected = false;

        private UiBridge _ui;
        private LowLevelHook _hook;
        private ClipboardListenerForm _clipForm;
        private System.Windows.Forms.Timer _timer;
        private bool _panelOpen = false;
        private Rectangle _panelBounds = Rectangle.Empty;
        private string _lastClipboardText = null;
        private bool _wasMouseDown = false;
        private IntPtr _target = IntPtr.Zero;
        private bool _settingsOnly;

        private EventWaitHandle _openSettingsEvent;
        private bool _suppressClipboard = false;
        private bool _restoreActive = false;
        private string _pendingRestore = "";
        private string _pendingCommitText = "";
        private int _restoreAt = 0;
        private bool _shiftOnlyDown = false;
        // Approximate length of the pinyin composition currently held by the Bing IME in the
        // foreground window. While it is > 0, 'v' belongs to the pinyin (ü, e.g. "lvse" -> 绿色)
        // and must be passed through to the IME instead of opening the V panel.
        private int _compLen = 0;
        private IntPtr _compFg = IntPtr.Zero;

        public HostContext(bool settingsOnly)
        {
            _settingsOnly = settingsOnly;
            AppConfig.Load();
            ClipboardStore.Load();
            // Pull everything saved in the Windows clipboard history (Win+V) into the V-mode list.
            try
            {
                int imported = WindowsClipboardImporter.ImportAll();
                Log.Write("Startup clipboard import: " + imported + " new item(s), total=" + ClipboardStore.Items.Count);
            }
            catch (Exception ex) { Log.Write("Startup clipboard import failed: " + ex.Message); }
            try { _lastClipboardText = ClipboardStore.GetTextSafe(); } catch { }
            TransferServer.CurrentText = _lastClipboardText ?? "";

            // Flutter UI process (VModeUi.exe) renders every window; the host stays headless.
            OpenSettingsMessage = Native.RegisterWindowMessage("BingVModeOpenSettingsMessage");
            _clipForm = new ClipboardListenerForm(this);
            _clipForm.Show();

            try
            {
                _openSettingsEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\BingKeyboardVModeShowSettings");
                ThreadPool.RegisterWaitForSingleObject(_openSettingsEvent, delegate
                {
                    try
                    {
                        Log.Write("Settings event signaled");
                        if (_clipForm != null && _clipForm.IsHandleCreated)
                            _clipForm.BeginInvoke((Action)delegate { OpenSettings(); });
                    }
                    catch (Exception ex) { Log.Write("Settings event handler: " + ex.Message); }
                }, null, Timeout.Infinite, false);
            }
            catch (Exception ex) { Log.Write("OpenSettingsEvent: " + ex.Message); }

            _hook = new LowLevelHook(this);
            _hook.Install();
            ImeWatcher.Start();

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 45;
            _timer.Tick += OnTick;
            _timer.Start();

            Log.Write("Host started. pid=" + Process.GetCurrentProcess().Id + " exe=" + AppPaths.ExePath);
            _ui = new UiBridge(this);
            _ui.Start();
            if (_settingsOnly)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    // Wait for the Flutter UI to connect, then ask it to show settings.
                    for (int i = 0; i < 200; i++)
                    {
                        if (_ui.Connected) break;
                        Thread.Sleep(100);
                    }
                    OpenSettings();
                });
            }
            // No startup balloon (no function hints).
        }

        // ----- bridge helpers -----

        private void SendEv(string ev, Dictionary<string, object> extra)
        {
            if (_ui == null) return;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["ev"] = ev;
            if (extra != null) { foreach (KeyValuePair<string, object> kv in extra) d[kv.Key] = kv.Value; }
            _ui.Send(d);
        }

        public void OnUiDisconnected()
        {
            _panelOpen = false;
            _panelBounds = Rectangle.Empty;
        }

        public void OnPanelClosedFromUi()
        {
            _panelOpen = false;
            _panelBounds = Rectangle.Empty;
        }

        public void OnPanelBounds(int x, int y, int w, int h, bool visible)
        {
            _panelOpen = visible;
            if (visible) _panelBounds = new Rectangle(x, y, w, h);
            else _panelBounds = Rectangle.Empty;
        }

        public void CommitFromUi(string text)
        {
            CommitText(text);
        }

        public List<Candidate> Eval(string expr)
        {
            return Engine.Evaluate(expr ?? "", AppConfig.Current);
        }

        public Dictionary<string, object> RunCommandForUi(int mode, string cmdline)
        {
            string err = null;
            int exitCode = -1;
            List<Dictionary<string, object>> lines = new List<Dictionary<string, object>>();
            try
            {
                string cmd = (cmdline ?? "").Trim();
                bool ps = mode == 1;
                ProcessStartInfo psi = new ProcessStartInfo();
                if (ps)
                {
                    psi.FileName = "powershell.exe";
                    psi.Arguments = "-NoLogo -NoProfile -ExecutionPolicy Bypass -Command \"" + cmd.Replace("\"", "\\\"") + "\"";
                }
                else
                {
                    psi.FileName = "cmd.exe";
                    psi.Arguments = "/c " + cmd;
                }
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;
                Encoding enc = Encoding.Default;
                try { enc = Encoding.GetEncoding(936); } catch { }
                psi.StandardOutputEncoding = enc;
                psi.StandardErrorEncoding = enc;
                psi.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    exitCode = p.ExitCode;
                    AddCmdLinesForUi(lines, stdout, "cmdout");
                    AddCmdLinesForUi(lines, stderr, "cmderr");
                }
            }
            catch (Exception ex) { err = ex.Message; }
            Dictionary<string, object> data = new Dictionary<string, object>();
            data["lines"] = lines;
            data["exit"] = exitCode;
            data["error"] = err;
            return data;
        }

        private static void AddCmdLinesForUi(List<Dictionary<string, object>> list, string text, string kind)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] lines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            int max = 2000;
            int added = 0;
            for (int i = 0; i < lines.Length && added < max; i++)
            {
                string line = lines[i];
                if (line.Length == 0 && i == lines.Length - 1) continue;
                if (line.Length > 500) line = line.Substring(0, 500) + "…";
                Dictionary<string, object> it = new Dictionary<string, object>();
                it["t"] = line;
                it["k"] = kind;
                list.Add(it);
                added++;
            }
        }

        public List<ClipItem> ClipboardForUi()
        {
            try
            {
                ClipboardStore.Load();
                try { WindowsClipboardImporter.ImportAll(); } catch { }
                string cur = ClipboardStore.GetTextSafe();
                if (!string.IsNullOrEmpty(cur)) ClipboardStore.Add(cur);
            }
            catch { }
            return new List<ClipItem>(ClipboardStore.Items);
        }

        public List<ClipItem> ClipboardRemoveForUi(int index)
        {
            ClipboardStore.RemoveAt(index);
            return new List<ClipItem>(ClipboardStore.Items);
        }

        public string TransferUrlForUi()
        {
            TransferServer.CurrentText = ClipboardStore.GetTextSafe();
            return TransferServer.Start();
        }

        public string TransferTextForUi()
        {
            try { return ClipboardStore.GetTextSafe() ?? ""; } catch { return ""; }
        }

        public bool CopyTextForUi(string text)
        {
            return CopyToClipboard(text ?? "");
        }

        public Dictionary<string, object> GetSettingsForUi()
        {
            Config c = AppConfig.Current;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["enabled"] = c.Enabled;
            d["autoStart"] = AutoStartManager.IsEnabled();
            d["showRmb"] = c.ShowRmb;
            d["showExpr"] = c.ShowExpr;
            Dictionary<string, object> rates = new Dictionary<string, object>();
            foreach (KeyValuePair<string, double> kv in c.Rates) rates[kv.Key] = kv.Value;
            d["rates"] = rates;
            d["phrases"] = new List<string>(c.Phrases);
            d["dataDir"] = AppPaths.DataDir;
            return d;
        }

        public void SaveSettingsForUi(Dictionary<string, object> d)
        {
            Config c = AppConfig.Current;
            c.Enabled = GetBool(d, "enabled");
            c.AutoStart = GetBool(d, "autoStart");
            c.ShowRmb = GetBool(d, "showRmb");
            c.ShowExpr = GetBool(d, "showExpr");
            Dictionary<string, double> rates = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            rates["CNY"] = 1.0;
            object rv;
            if (d.TryGetValue("rates", out rv) && rv is Dictionary<string, object>)
            {
                foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)rv)
                {
                    string code = (kv.Key ?? "").Trim().ToUpperInvariant();
                    double v;
                    if (code.Length == 0) continue;
                    try { v = Convert.ToDouble(kv.Value); } catch { continue; }
                    if (v <= 0) continue;
                    rates[code] = v;
                }
            }
            c.Rates = rates;
            List<string> phrases = new List<string>();
            object pv;
            if (d.TryGetValue("phrases", out pv) && pv is object[])
            {
                foreach (object o in (object[])pv)
                {
                    string p = (o == null ? "" : o.ToString()).Trim();
                    if (p.Length > 0) phrases.Add(p);
                }
            }
            c.Phrases = phrases;
            AppConfig.Save();
            AutoStartManager.SetEnabled(c.AutoStart);
            Log.Write("Settings saved (UI): Enabled=" + c.Enabled + " AutoStart=" + c.AutoStart + " rates=" + c.Rates.Count + " phrases=" + c.Phrases.Count);
        }

        private static bool GetBool(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToBoolean(v); } catch { }
            }
            return false;
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null) return v.ToString();
            return "";
        }

        public Dictionary<string, object> GetAiConfigForUi()
        {
            AiSettings a = AppConfig.Current.Ai ?? new AiSettings();
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["provider"] = a.Provider ?? "openrouter";
            d["openRouterKey"] = a.OpenRouterKey ?? "";
            d["openRouterModel"] = a.OpenRouterModel ?? "openai/gpt-4o-mini";
            d["customUrl"] = a.CustomUrl ?? "";
            d["customKey"] = a.CustomKey ?? "";
            d["customModel"] = a.CustomModel ?? "gpt-4o-mini";
            return d;
        }

        public void SaveAiConfigForUi(Dictionary<string, object> d)
        {
            Config c = AppConfig.Current;
            AiSettings a = c.Ai ?? (c.Ai = new AiSettings());
            a.Provider = GetStr(d, "provider");
            a.OpenRouterKey = GetStr(d, "openRouterKey");
            a.OpenRouterModel = GetStr(d, "openRouterModel");
            a.CustomUrl = GetStr(d, "customUrl");
            a.CustomKey = GetStr(d, "customKey");
            a.CustomModel = GetStr(d, "customModel");
            AppConfig.Save();
        }

        private const string AiSystemPrompt = "你是 Bing 输入法 V 模式里的 AI 助手。回答简洁准确，默认使用简体中文，代码用纯文本格式。";

        public string AiAskForUi(string provider, string messagesJson)
        {
            AiSettings a = AppConfig.Current.Ai ?? new AiSettings();
            string endpoint, key, model;
            if (provider == "custom")
            {
                endpoint = AiClient.ResolveEndpoint(a.CustomUrl);
                key = a.CustomKey ?? "";
                model = a.CustomModel ?? "";
            }
            else
            {
                endpoint = AiClient.ResolveEndpoint(AiClient.OpenRouterBaseUrl);
                key = a.OpenRouterKey ?? "";
                model = a.OpenRouterModel ?? "";
            }
            List<AiMessage> messages = new List<AiMessage>();
            messages.Add(new AiMessage("system", AiSystemPrompt));
            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                object[] arr = js.DeserializeObject(messagesJson) as object[];
                if (arr != null)
                {
                    foreach (object o in arr)
                    {
                        Dictionary<string, object> m = o as Dictionary<string, object>;
                        if (m == null) continue;
                        string role = GetStr(m, "role");
                        string content = GetStr(m, "content");
                        if (role.Length > 0) messages.Add(new AiMessage(role, content));
                    }
                }
            }
            catch { }
            return AiClient.Ask(endpoint, key, model, messages, 90000);
        }

        public void ActionFromUi(string name, string arg)
        {
            switch (name)
            {
                case "voice": OpenVoiceTyping(); break;
                case "symbols": OpenSystemSymbols(); break;
                case "openDataDir": try { Process.Start("explorer.exe", AppPaths.DataDir); } catch { } break;
                case "openUrl": try { ProcessStartInfo psi = new ProcessStartInfo(arg ?? ""); psi.UseShellExecute = true; Process.Start(psi); } catch { } break;
                case "exitApp": PostToUi(delegate { ExitApp(); }); break;
                default: Log.Write("ActionFromUi: unknown " + name); break;
            }
        }

        public void PostToUi(Action action)
        {
            try
            {
                if (_clipForm != null && _clipForm.IsHandleCreated)
                {
                    _clipForm.BeginInvoke(action);
                    return;
                }
            }
            catch { }
            try { action(); } catch { }
        }

        private void SendKeyToUi(int vk, char ch, bool shift)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["vk"] = vk;
            d["ch"] = ch == '\0' ? "" : ch.ToString();
            d["shift"] = shift;
            SendEv("key", d);
        }

        private void OpenPanelFromHost(IntPtr fg)
        {
            _target = fg;
            _wasMouseDown = Native.IsKeyDown(0x01) || Native.IsKeyDown(0x02);
            _panelOpen = true;
            _panelBounds = Rectangle.Empty;
            try { if (_ui != null) _ui.EnsureUi(); } catch { }
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            // Anchor at the text caret of the target window.
            Point anchor = GetCaretAnchorForHost();
            wa = Screen.FromPoint(anchor).WorkingArea;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["ax"] = anchor.X;
            d["ay"] = anchor.Y;
            d["wl"] = wa.Left;
            d["wt"] = wa.Top;
            d["wr"] = wa.Right;
            d["wb"] = wa.Bottom;
            SendEv("panel.open", d);
        }

        private void ClosePanelFromHost(bool notifyUi)
        {
            if (!_panelOpen) return;
            _panelOpen = false;
            _panelBounds = Rectangle.Empty;
            if (notifyUi) SendEv("panel.close", null);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct GUITHREADINFO
        {
            public int cbSize;
            public uint flags;
            public IntPtr hwndActive;
            public IntPtr hwndFocus;
            public IntPtr hwndCapture;
            public IntPtr hwndMenuOwner;
            public IntPtr hwndMoveSize;
            public IntPtr hwndCaret;
            public RECT rcCaret;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }

        [DllImport("user32.dll")]
        private static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);
        [DllImport("user32.dll")]
        private static extern bool GetCaretPos(out POINT lpPoint);
        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

        // Caret anchor of the foreground window (same Win32 approach as the original panel).
        private Point GetCaretAnchorForHost()
        {
            try
            {
                IntPtr fg = Native.GetForegroundWindow();
                if (fg != IntPtr.Zero)
                {
                    uint pid;
                    uint fgThread = Native.GetWindowThreadProcessId(fg, out pid);
                    uint myThread = Native.GetCurrentThreadId();
                    if (fgThread != 0)
                    {
                        bool attached = false;
                        if (fgThread != myThread) attached = Native.AttachThreadInput(myThread, fgThread, true);
                        try
                        {
                            GUITHREADINFO gti = new GUITHREADINFO();
                            gti.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
                            if (GetGUIThreadInfo(fgThread, ref gti) && gti.hwndCaret != IntPtr.Zero)
                            {
                                POINT pt;
                                if (GetCaretPos(out pt))
                                {
                                    IntPtr hwnd = gti.hwndFocus != IntPtr.Zero ? gti.hwndFocus : gti.hwndCaret;
                                    POINT sp = pt;
                                    if (ClientToScreen(hwnd, ref sp))
                                    {
                                        if (sp.X > -10000 && sp.Y > -10000 && sp.X < 20000 && sp.Y < 20000)
                                            return new Point(sp.X, sp.Y + 20);
                                    }
                                }
                            }
                        }
                        finally
                        {
                            if (attached) Native.AttachThreadInput(myThread, fgThread, false);
                        }
                    }
                }
            }
            catch { }
            return Cursor.Position;
        }

        private static Icon CreateTrayIcon(out Bitmap bmp)
        {
            bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (GraphicsPath p = new GraphicsPath())
                {
                    Rectangle r = new Rectangle(1, 1, 30, 30);
                    int d = 14;
                    p.AddArc(r.X, r.Y, d, d, 180, 90);
                    p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                    p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                    p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                    p.CloseFigure();
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(48, 126, 235))) g.FillPath(b, p);
                }
                using (Font f = new Font("Segoe UI", 18f, FontStyle.Bold))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("V", f, Brushes.White, new RectangleF(0, 1, 32, 32), sf);
                }
            }
            IntPtr h = bmp.GetHicon();
            return Icon.FromHandle(h);
        }

        public void ShowBalloon(string text)
        {
            // "No function hints" mode: keep message in log only (no tray balloon popups).
            try { Log.Write("Hint: " + text); } catch { }
        }

        private void ToggleEnabled()
        {
            AppConfig.Current.Enabled = !AppConfig.Current.Enabled;
            AppConfig.Save();
            if (!AppConfig.Current.Enabled) ClosePanelFromHost(true);
            ShowBalloon(AppConfig.Current.Enabled ? "V 模式已启用。" : "V 模式已暂停（输入 v 交还 Bing 原生处理）。");
        }

        private void ToggleAutoStart()
        {
            bool en = !AutoStartManager.IsEnabled();
            AppConfig.Current.AutoStart = en;
            AppConfig.Save();
            AutoStartManager.SetEnabled(en);
            ShowBalloon(en ? "已设置开机自动启动。" : "已取消开机自动启动。");
        }

        public void OpenSettings()
        {
            try
            {
                // The Flutter UI hosts the panel and the windows in one process; switching to the
                // settings window replaces the panel directly, so just drop the host-side panel state.
                ClosePanelFromHost(false);
                if (_ui != null)
                {
                    _ui.EnsureUi();
                    SendEv("settings.open", null);
                }
            }
            catch (Exception ex) { Log.Write("OpenSettings: " + ex.Message); }
        }

        private void ShowHelp()
        {
            string msg =
                "Bing V 模式扩展（Bing Keyboard 增强模块）\n\n" +
                "在 Bing 输入法“中文模式”下按 v 打开 V 面板：\n" +
                "  1 计算 / 单位换算 / 汇率 / 日期   2 剪贴板   3 常用语   4 语音输入(Win+H)\n" +
                "  5 表情符号   6 AI 问答（OpenRouter / 自定义网址 / 豆包网页版）   7 隔空传送   8 设置\n\n" +
                "计算示例：12+3*4、sqrt(16)+2^3、sin(30)、100+20%、2^10\n" +
                "换算示例：100usd to cny、1m to cm、100c to f、1kg to 斤、1gb to mb\n" +
                "日期示例：2026-12-31 - 2026-12-18、2026-12-18 + 100、today\n\n" +
                "操作：↑↓←→ 选择，Enter 确认，Backspace 删除/返回，Esc 返回/关闭，1-9 快速选择。\n" +
                "Bing 输入法自带的界面与输入功能保持不变；扩展只在检测到 Bing 中文模式时接管 v 键。\n" +
                "若在“以管理员身份运行”的窗口中输入，需以管理员身份运行本扩展才能生效。";
            MessageBox.Show(msg, "Bing V 模式 · 帮助", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ExitApp()
        {
            try { if (_ui != null) _ui.Stop(); } catch { }
            try { _timer.Stop(); } catch { }
            try { if (_hook != null) _hook.Dispose(); } catch { }
            try { if (_clipForm != null) _clipForm.Close(); } catch { }
            ExitThread();
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (_restoreActive && unchecked(Environment.TickCount - _restoreAt) >= 0)
            {
                _restoreActive = false;
                string cur = ClipboardStore.GetTextSafe();
                Log.Write("Restore clipboard: current=[" + Short(cur) + "]->[" + Short(_pendingRestore) + "]");
                try
                {
                    // Only restore if the clipboard still holds what we pasted (user may have copied something else).
                    if (!string.IsNullOrEmpty(_pendingRestore) && cur == _pendingCommitText)
                    {
                        _lastClipboardText = _pendingRestore;
                        ClipboardStore.SetTextSafe(_pendingRestore);
                    }
                    else
                    {
                        _lastClipboardText = null;
                    }
                }
                catch { }
                _suppressClipboard = false;
            }
            bool down = Native.IsKeyDown(0x01) || Native.IsKeyDown(0x02);
            if (!_panelOpen)
            {
                // A mouse click (e.g. picking a candidate or moving the caret) ends any composition.
                if (down && !_wasMouseDown) { _compLen = 0; _compFg = IntPtr.Zero; }
                _wasMouseDown = down;
                return;
            }
            if (Native.GetForegroundWindow() != _target)
            {
                IntPtr nf = Native.GetForegroundWindow();
                Log.Write("Panel closed: foreground changed 0x" + _target.ToInt64().ToString("X") + " " + ClassOf(_target) + " -> 0x" + nf.ToInt64().ToString("X") + " " + ClassOf(nf));
                ClosePanelFromHost(true);
                return;
            }
            if (down && !_wasMouseDown && !_panelBounds.IsEmpty && !_panelBounds.Contains(Cursor.Position))
            {
                Log.Write("Panel closed: mouse click outside");
                ClosePanelFromHost(true);
            }
            _wasMouseDown = down;
        }

        // Track whether the Bing IME is in the middle of a pinyin composition in the foreground
        // window. Called for every key-down while the V panel is closed. This lets 'v' act as the
        // pinyin ü inside a syllable ("lvse" -> 绿色) while a leading 'v' still opens the V panel.
        private void TrackComposition(int vk, bool ctrl, bool alt, bool shift, bool win, IntPtr fg)
        {
            if (fg != _compFg) { _compFg = fg; _compLen = 0; }
            if (vk == 0x10 || vk == 0xA0 || vk == 0xA1) return; // Shift: handled on key-up (language toggle)
            if (ctrl || alt || win) { _compLen = 0; return; }
            bool letter = vk >= 0x41 && vk <= 0x5A;
            if (letter)
            {
                if (shift) { _compLen = 0; return; } // Shift+letter commits/inputs English directly
                bool bingChinese;
                try { bingChinese = ImeWatcher.IsBing && (ImeWatcher.IsChineseMode || IsChineseModeNow(fg)); }
                catch { bingChinese = false; }
                if (bingChinese) { if (_compLen < 64) _compLen++; }
                else _compLen = 0;
                return;
            }
            if (vk == 0x08) { if (_compLen > 0) _compLen--; return; } // Backspace removes a pinyin letter
            if (vk >= 0x25 && vk <= 0x28) return; // arrow keys move inside the candidate list
            if (vk == 0x14 || vk == 0x90 || vk == 0x91) return; // CapsLock / NumLock / ScrollLock
            // Space, Enter, Esc, Tab, digits, punctuation, Delete, Home/End/PgUp/PgDn, F-keys ... end composition.
            _compLen = 0;
        }

        public void OnClipboardUpdated()
        {
            if (_suppressClipboard) return;
            try
            {
                string t = ClipboardStore.GetTextSafe();
                Log.Write("ClipboardUpdated: [" + Short(t) + "] last=[" + Short(_lastClipboardText) + "]");
                if (string.IsNullOrEmpty(t)) return;
                if (t == _lastClipboardText) return;
                _lastClipboardText = t;
                TransferServer.CurrentText = t;
                ClipboardStore.Add(t);
                SendEv("clipboard.changed", null);
                Log.Write("Clipboard updated len=" + t.Length);
            }
            catch (Exception ex) { Log.Write("OnClipboardUpdated: " + ex.Message); }
        }

        // ----- hook key handling -----

        public void HandleKeyUp(int vk)
        {
            try
            {
                // A lone Shift press/release is used to switch IME language mode; close the V panel
                // so it doesn't linger after the language switch (WeType-like behavior).
                if ((vk == 0x10 || vk == 0xA0 || vk == 0xA1) && _shiftOnlyDown && _panelOpen)
                {
                    Log.Write("Lone Shift released -> close panel (IME language toggle)");
                    ClosePanelFromHost(true);
                }
                if (vk == 0x10 || vk == 0xA0 || vk == 0xA1)
                {
                    _shiftOnlyDown = false;
                    _compLen = 0; // a lone Shift toggles the IME language and ends any composition
                }
            }
            catch (Exception ex) { Log.Write("HandleKeyUp: " + ex.Message); }
        }

        public bool HandleKeyDown(int vk, uint scan, bool sysKey)
        {
            bool ctrl = Native.IsKeyDown(0x11);
            bool alt = Native.IsKeyDown(0x12);
            bool shift = Native.IsKeyDown(0x10);
            bool win = Native.IsKeyDown(0x5B) || Native.IsKeyDown(0x5C);
            IntPtr fg = Native.GetForegroundWindow();

            // Track lone-Shift for "switch language -> auto close panel".
            if (vk == 0x10 || vk == 0xA0 || vk == 0xA1)
            {
                if (!ctrl && !alt && !win && !_shiftOnlyDown) _shiftOnlyDown = true;
            }
            else
            {
                _shiftOnlyDown = false;
            }

            if (!_panelOpen)
            {
                if (vk == 0x56 && !ctrl && !alt && !win && !shift && _compLen == 0) // leading 'v' only
                {
                    bool cn = false;
                    int rawMode = -1;
                    bool direct = false;
                    try { cn = IsChineseModeNowEx(fg, out rawMode, out direct); } catch { }
                    if (AppConfig.Current.Enabled && fg != IntPtr.Zero && !IsExcludedWindow(fg) && cn)
                    {
                        if (!ImeWatcher.IsBing)
                        {
                            try { ImeWatcher.Poll(); } catch { }
                        }
                        if (ImeWatcher.IsBing)
                        {
                            _target = fg;
                            _wasMouseDown = Native.IsKeyDown(0x01) || Native.IsKeyDown(0x02);
                            Log.Write("Trigger V: hwnd=0x" + fg.ToInt64().ToString("X") + " " + ImeWatcher.RawInfo);
                            OpenPanelFromHost(fg);
                            return true;
                        }
                        Log.Write("V not triggered: IME is not Bing. fg=0x" + fg.ToInt64().ToString("X") + " " + ClassOf(fg) + " " + ImeWatcher.RawInfo);
                    }
                    else
                    {
                        Log.Write("V not triggered: enabled=" + AppConfig.Current.Enabled + " fg=0x" + fg.ToInt64().ToString("X") + " " + ClassOf(fg)
                            + " cn=" + cn + " direct=" + direct + " raw=0x" + rawMode.ToString("X") + " watcher=[" + ImeWatcher.RawInfo + "]");
                    }
                }
                else if (vk == 0x56 && !ctrl && !alt && !win && !shift && _compLen > 0)
                {
                    Log.Write("V passed to IME: inside pinyin composition len=" + _compLen + " fg=0x" + fg.ToInt64().ToString("X") + " " + ClassOf(fg));
                }
                // Not a V-mode trigger: keep tracking the IME composition for this key.
                TrackComposition(vk, ctrl, alt, shift, win, fg);
                return false;
            }

            // Panel is open.
            _compLen = 0;
            if (fg != _target)
            {
                Log.Write("Panel closed by key: foreground changed 0x" + _target.ToInt64().ToString("X") + " " + ClassOf(_target) + " -> 0x" + fg.ToInt64().ToString("X") + " " + ClassOf(fg));
                ClosePanelFromHost(true);
                return false;
            }
            if (vk == 0x5B || vk == 0x5C || vk == 0x5D) // Win / Apps
            {
                ClosePanelFromHost(true);
                return false;
            }
            if (vk == 0x12 || vk == 0xA4 || vk == 0xA5) // Alt
            {
                ClosePanelFromHost(true);
                return false;
            }
            if (ctrl || win || alt)
            {
                ClosePanelFromHost(true);
                return false;
            }
            // Let modifier and lock keys reach the system so their state (and ToUnicodeEx) stays correct.
            switch (vk)
            {
                case 0x10: case 0xA0: case 0xA1: // Shift
                case 0x11: case 0xA2: case 0xA3: // Ctrl
                case 0x14: case 0x90: case 0x91: // CapsLock / NumLock / ScrollLock
                    return false;
            }

            switch (vk)
            {
                case 0x1B: case 0x08: case 0x0D: // Esc / Backspace / Enter
                case 0x26: case 0x28: case 0x25: case 0x27: // arrows
                case 0x09: case 0x2E: case 0x20: // Tab / Delete / Space
                    SendKeyToUi(vk, '\0', shift);
                    return true;
                case 0x2D: // Insert
                case 0x24: case 0x23: case 0x21: case 0x22: // Home/End/PgUp/PgDn
                    ClosePanelFromHost(true);
                    return false;
            }
            if (vk >= 0x70 && vk <= 0x87) // F1-F24
            {
                ClosePanelFromHost(true);
                return false;
            }

            char ch = VkToChar(vk, scan, shift);
            if (ch == '\0') return true; // swallow unknown while panel open (e.g. CapsLock)
            if (ch == '\r' || ch == '\n' || ch == '\t') return true;
            SendKeyToUi(vk, ch, shift);
            return true;
        }

        // Query the IME conversion mode of the foreground window directly: immediate and unaffected by
        // the taskbar indicator's update lag. IME_CMODE_NATIVE (0x1) means Chinese mode for Bing.
        private static bool IsChineseModeNow(IntPtr fg)
        {
            int raw; bool direct;
            return IsChineseModeNowEx(fg, out raw, out direct);
        }

        private static string ClassOf(IntPtr h)
        {
            try
            {
                if (h == IntPtr.Zero) return "(null)";
                StringBuilder sb = new StringBuilder(256);
                Native.GetClassName(h, sb, sb.Capacity);
                return "class=" + sb.ToString();
            }
            catch { return "class=?"; }
        }

        // Extended variant used for diagnostics: reports the raw conversion mode and whether the
        // direct WM_IME_CONTROL query succeeded (otherwise the taskbar watcher state is used).
        private static bool IsChineseModeNowEx(IntPtr fg, out int rawMode, out bool direct)
        {
            rawMode = -1; direct = false;
            try
            {
                IntPtr ime = Native.ImmGetDefaultIMEWnd(fg);
                if (ime != IntPtr.Zero)
                {
                    IntPtr res;
                    IntPtr ok = Native.SendMessageTimeout(ime, 0x0283 /* WM_IME_CONTROL */, (IntPtr)0x0001 /* IMC_GETCONVERSIONMODE */,
                        IntPtr.Zero, 0x0002 /* SMTO_ABORTIFHUNG */, 50, out res);
                    if (ok != IntPtr.Zero)
                    {
                        long mode = res.ToInt64();
                        rawMode = (int)mode;
                        direct = true;
                        return (mode & 0x1) != 0;
                    }
                }
            }
            catch { }
            return ImeWatcher.IsChineseMode;
        }

        private static char VkToChar(int vk, uint scan, bool shift)
        {
            try
            {
                byte[] ks = new byte[256];
                Native.GetKeyboardState(ks);
                // Force modifier state to match the state at the time of this key.
                byte sh = (byte)(shift ? 0x80 : 0x00);
                ks[0x10] = sh; ks[0xA0] = sh; ks[0xA1] = sh;
                ks[0x11] = 0; ks[0xA2] = 0; ks[0xA3] = 0; // no ctrl
                ks[0x12] = 0; ks[0xA4] = 0; ks[0xA5] = 0; // no alt
                StringBuilder sb = new StringBuilder(8);
                int r = Native.ToUnicodeEx((uint)vk, scan, ks, sb, sb.Capacity, 0, Native.GetKeyboardLayout(0));
                if (r > 0 && sb.Length > 0) return sb[0];
            }
            catch { }
            return '\0';
        }

        private static bool IsExcludedWindow(IntPtr fg)
        {
            try
            {
                StringBuilder sb = new StringBuilder(256);
                Native.GetClassName(fg, sb, sb.Capacity);
                string cls = sb.ToString();
                switch (cls)
                {
                    case "Shell_TrayWnd":
                    case "Shell_SecondaryTrayWnd":
                    case "Progman":
                    case "WorkerW":
                    case "Windows.UI.Core.CoreWindow":
                    case "XamlExplorerHostIslandWindow":
                    case "MultitaskingViewFrame":
                    case "ForegroundStaging":
                    case "ApplicationManager_DesktopShellWindow":
                    case "SysListView32":
                        return true;
                }
                uint pid;
                Native.GetWindowThreadProcessId(fg, out pid);
                if (pid != 0)
                {
                    try
                    {
                        Process p = Process.GetProcessById((int)pid);
                        string pn = p.ProcessName.ToLowerInvariant();
                        if (pn == "vmodehost" || pn == "bingkeyboardsettings" || pn == "searchhost" ||
                            pn == "startmenuexperiencehost" || pn == "lockapp" || pn == "shellexperiencehost" ||
                            pn == "taskmgr")
                            return true;
                    }
                    catch { }
                }
            }
            catch { }
            return false;
        }

        // ----- actions -----

        private void CommitText(string text)
        {
            try
            {
                Log.Write("Commit len=" + (text == null ? 0 : text.Length));
                if (string.IsNullOrEmpty(text)) return;
                // Using the clipboard + Ctrl+V avoids the active Chinese IME treating injected
                // ASCII letters as pinyin composition. The previous clipboard text is restored shortly after.
                string old = ClipboardStore.GetTextSafe();
                _suppressClipboard = true;
                _lastClipboardText = text;
                bool ok = ClipboardStore.SetTextSafe(text);
                if (!ok)
                {
                    _suppressClipboard = false;
                    Log.Write("Commit: clipboard set failed, falling back to SendInput unicode");
                    SendUnicode(text);
                    return;
                }
                string afterSet = ClipboardStore.GetTextSafe();
                Log.Write("Commit: old=[" + Short(old) + "] afterSet=[" + Short(afterSet) + "]");
                SendCtrlV();
                _pendingRestore = string.IsNullOrEmpty(old) ? "" : old;
                _pendingCommitText = text;
                _restoreAt = Environment.TickCount + 2000;
                _restoreActive = true;
            }
            catch (Exception ex)
            {
                Log.Write("CommitText: " + ex.Message);
                _suppressClipboard = false;
            }
        }

        private static string Short(string s)
        {
            if (s == null) return "<null>";
            s = s.Replace("\r", "\\r").Replace("\n", "\\n");
            return s.Length > 40 ? s.Substring(0, 40) + "…(" + s.Length + ")" : s;
        }

        private static void SendCtrlV()
        {
            Native.INPUT[] inputs = new Native.INPUT[4];
            inputs[0] = MakeVk(0x11, false); // Ctrl
            inputs[1] = MakeVk(0x56, false); // V
            inputs[2] = MakeVk(0x56, true);
            inputs[3] = MakeVk(0x11, true);
            Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        public static void SendUnicode(string text)
        {
            const int CHUNK = 512;
            for (int off = 0; off < text.Length; off += CHUNK)
            {
                int len = Math.Min(CHUNK, text.Length - off);
                Native.INPUT[] inputs = new Native.INPUT[len * 2];
                for (int i = 0; i < len; i++)
                {
                    char c = text[off + i];
                    Native.INPUT down = new Native.INPUT();
                    down.type = 1;
                    down.U.ki.wVk = 0;
                    down.U.ki.wScan = (ushort)c;
                    down.U.ki.dwFlags = 0x0004; // KEYEVENTF_UNICODE
                    down.U.ki.dwExtraInfo = (IntPtr)InjectMagic;
                    inputs[i * 2] = down;
                    Native.INPUT up = new Native.INPUT();
                    up.type = 1;
                    up.U.ki.wVk = 0;
                    up.U.ki.wScan = (ushort)c;
                    up.U.ki.dwFlags = 0x0004 | 0x0002; // UNICODE | KEYUP
                    up.U.ki.dwExtraInfo = (IntPtr)InjectMagic;
                    inputs[i * 2 + 1] = up;
                }
                uint sent = Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Native.INPUT)));
                if (sent == 0) Log.Write("SendInput failed err=" + Marshal.GetLastWin32Error());
            }
        }

        private bool CopyToClipboard(string text)
        {
            _lastClipboardText = text;
            bool ok = ClipboardStore.SetTextSafe(text);
            if (ok) TransferServer.CurrentText = text;
            return ok;
        }

        private void OpenVoiceTyping()
        {
            try
            {
                Native.INPUT[] inputs = new Native.INPUT[4];
                inputs[0] = MakeVk(0x5B, false); // LWIN
                inputs[1] = MakeVk(0x48, false); // H
                inputs[2] = MakeVk(0x48, true);
                inputs[3] = MakeVk(0x5B, true);
                Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Native.INPUT)));
                Log.Write("Voice: sent Win+H");
            }
            catch (Exception ex) { Log.Write("OpenVoiceTyping: " + ex.Message); }
        }

        private void OpenSystemSymbols()
        {
            try
            {
                // Win+. opens the Windows emoji/symbol picker (native symbol list).
                Native.INPUT[] inputs = new Native.INPUT[4];
                inputs[0] = MakeVk(0x5B, false); // LWIN
                inputs[1] = MakeVk(0xBE, false); // OEM_PERIOD '.'
                inputs[2] = MakeVk(0xBE, true);
                inputs[3] = MakeVk(0x5B, true);
                Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Native.INPUT)));
                Log.Write("Symbols: sent Win+.");
            }
            catch (Exception ex) { Log.Write("OpenSystemSymbols: " + ex.Message); }
        }

        private static Native.INPUT MakeVk(int vk, bool up)
        {
            Native.INPUT i = new Native.INPUT();
            i.type = 1;
            i.U.ki.wVk = (ushort)vk;
            i.U.ki.wScan = 0;
            i.U.ki.dwFlags = up ? 0x0002u : 0u;
            i.U.ki.dwExtraInfo = (IntPtr)InjectMagic;
            return i;
        }

        // Bring a window we own to the foreground even when the keystroke that opened it
        // was delivered to another process (the usual foreground-lock restriction).
        private static void ForceForeground(IntPtr hwnd)
        {
            try
            {
                IntPtr fg = Native.GetForegroundWindow();
                uint pid;
                uint fgThread = fg != IntPtr.Zero ? Native.GetWindowThreadProcessId(fg, out pid) : 0;
                uint curThread = Native.GetCurrentThreadId();
                bool attached = false;
                if (fgThread != 0 && fgThread != curThread)
                    attached = Native.AttachThreadInput(curThread, fgThread, true);
                try
                {
                    Native.ShowWindow(hwnd, 5 /* SW_SHOW */);
                    Native.BringWindowToTop(hwnd);
                    Native.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040); // TOPMOST, NOSIZE|NOMOVE|SHOWWINDOW
                    Native.SetForegroundWindow(hwnd);
                    Native.SetFocus(hwnd);
                    Native.SetWindowPos(hwnd, new IntPtr(-2), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040); // NOTOPMOST
                }
                finally
                {
                    if (attached) Native.AttachThreadInput(curThread, fgThread, false);
                }
            }
            catch (Exception ex) { Log.Write("ForceForeground: " + ex.Message); }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool debug = false, settingsOnly = false, acceptInjected = false;
            foreach (string a in args)
            {
                if (string.Equals(a, "--debug", StringComparison.OrdinalIgnoreCase)) debug = true;
                if (string.Equals(a, "--settings", StringComparison.OrdinalIgnoreCase)) settingsOnly = true;
                if (string.Equals(a, "--accept-injected", StringComparison.OrdinalIgnoreCase)) acceptInjected = true;
            }
            HostContext.AcceptInjected = acceptInjected;
            Log.Init(debug);
            try
            {
                bool created;
                using (Mutex mutex = new Mutex(true, "Local\\BingKeyboardVModeHostMutex", out created))
                {
                    if (!created)
                    {
                        Log.Write("Second instance: created=" + created + " settingsOnly=" + settingsOnly);
                        if (settingsOnly)
                        {
                            try
                            {
                                using (EventWaitHandle ev = EventWaitHandle.OpenExisting("Local\\BingKeyboardVModeShowSettings"))
                                {
                                    bool ok = ev.Set();
                                    Log.Write("Second instance: event set=" + ok);
                                }
                            }
                            catch (Exception ex) { Log.Write("Second instance: event open failed: " + ex.Message); }
                            uint msg = Native.RegisterWindowMessage("BingVModeOpenSettingsMessage");
                            if (msg != 0) Native.PostMessage((IntPtr)0xFFFF, msg, IntPtr.Zero, IntPtr.Zero);
                        }
                        return;
                    }
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                    {
                        Log.Write("ThreadException: " + e.Exception);
                    };
                    HostContext ctx = new HostContext(settingsOnly);
                    Application.Run(ctx);
                }
            }
            catch (Exception ex)
            {
                Log.Write("Fatal: " + ex);
            }
        }
    }
}
