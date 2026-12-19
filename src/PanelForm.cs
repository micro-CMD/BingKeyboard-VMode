using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace BingVMode
{
    public enum PanelPage
    {
        Hidden, Menu, Calc, Clipboard, Phrases, Symbols, Transfer
    }

    public class PanelForm : Form
    {
        // ----- colors / fonts (default dark) -----
        private static readonly Color CBg = Color.FromArgb(32, 32, 32);
        private static readonly Color CBg2 = Color.FromArgb(40, 40, 40);
        private static readonly Color CCard = Color.FromArgb(45, 45, 45);
        private static readonly Color CCardSel = Color.FromArgb(55, 55, 55);
        private static readonly Color CBorder = Color.FromArgb(70, 70, 70);
        private static readonly Color CText = Color.FromArgb(240, 240, 240);
        private static readonly Color CMuted = Color.FromArgb(160, 160, 160);
        private static readonly Color CAccent = SystemColors.Highlight;
        private static readonly Color CAccentLight = SystemColors.HotTrack;
        // Fixed light-blue solid selection fill (#87C6F6) with dark text on top.
        private static readonly Color CSelectFill = Color.FromArgb(0x87, 0xC6, 0xF6);
        private static readonly Color CSelectText = Color.FromArgb(24, 24, 24);

        private static Color BlendColor(Color a, Color b, double t)
        {
            int r = (int)Math.Round(a.R * t + b.R * (1 - t));
            int g = (int)Math.Round(a.G * t + b.G * (1 - t));
            int bl = (int)Math.Round(a.B * t + b.B * (1 - t));
            return Color.FromArgb(r, g, bl);
        }

        private Font fTitle = new Font("Microsoft YaHei UI", 12.5f, FontStyle.Bold);
        private Font fBig = new Font("Microsoft YaHei UI", 14f, FontStyle.Regular);
        private Font fBody = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Regular);
        private Font fCard = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
        private Font fSub = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
        private Font fBadge = new Font("Segoe UI", 9f, FontStyle.Bold);
        private Font fIcon = new Font("Segoe UI", 11f, FontStyle.Bold);
        private static readonly Dictionary<string, Font> SymFonts = new Dictionary<string, Font>();
        private static readonly Dictionary<string, string[]> SymFontChains = new Dictionary<string, string[]>
        {
            { "常用标点", new[] { "Microsoft YaHei UI", "MS Gothic" } },
            { "数学符号", new[] { "Cambria Math", "Segoe UI Symbol", "MS Gothic", "Microsoft YaHei UI" } },
            { "货币", new[] { "Segoe UI", "Cambria Math", "Segoe UI Symbol", "Microsoft YaHei UI" } },
            { "箭头", new[] { "Segoe UI Symbol", "Microsoft YaHei UI" } },
            { "序号", new[] { "MS Gothic", "Segoe UI Symbol", "Microsoft YaHei UI" } },
            { "单位符号", new[] { "MS Gothic", "Microsoft YaHei UI" } },
            { "表情符号", new[] { "Segoe UI Emoji", "Segoe UI Symbol" } },
            { "特殊符号", new[] { "Segoe UI Symbol", "Microsoft YaHei UI", "Segoe UI Emoji" } },
        };

        private const int Pad = 16;
        private const int HeaderH = 32;
        private const int RowH = 42;
        private const int SymCols = 9;
        private const int SymCellW = 62;
        private const int SymCellH = 44;

        private static readonly string[] MenuTitles = {
            "计算", "剪贴板", "常用语", "语音输入", "表情符号", "AI助手", "隔空传送", "设置"
        };
        private static readonly string[] MenuDescs = {
            "四则、函数、汇率、单位、日期", "最近复制的文本", "一键发送预设短语", "调用 Windows 语音输入 (Win+H)",
            "打开系统原生符号/表情面板 (Win+.)", "OpenRouter、自定义网址或豆包网页版", "在手机浏览器查看剪贴板文本", "扩展设置与常用语管理"
        };

        // ----- state -----
        public PanelPage Page = PanelPage.Hidden;
        public string Expr = "";
        public int Sel = -1;
        public int MenuIndex = 0;
        public int SymCatIndex = 0;
        public int SymIndex = 0;

        private List<Candidate> _calc = new List<Candidate>();
        private List<ClipItem> _clips = new List<ClipItem>();
        private List<string> _phrases = new List<string>();
        private int _calcCmdMode = 0; // 0=calc, 1=PowerShell, 2=CMD
        private bool _cmdRunning = false;
        private int _scroll = 0;
        private List<Rectangle> _hits = new List<Rectangle>();
        private Point _caret;
        private int _w = 600, _h = 400;

        // ----- callbacks -----
        public Action<string> OnCommit;
        public Action<string> OnToast;
        public Func<string, bool> OnCopy;
        public Action OnOpenSettings;
        public Action OnVoice;
        public Action OnSymbols;
        public Action OnAi;
        public Action OnCommand;

        public bool IsOpen { get { return Visible && Page != PanelPage.Hidden; } }

        public PanelForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = CBg;
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Text = "Bing V Mode";
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | 0x00000080 /* WS_EX_TOOLWINDOW */;
                cp.ClassStyle |= 0x00020000 /* CS_DROPSHADOW */;
                return cp;
            }
        }

        // ----- caret helpers -----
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
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("user32.dll")]
        private static extern bool GetCaretPos(out POINT lpPoint);
        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

        private Point GetCaretAnchor()
        {
            Point cur = Cursor.Position;
            Point anchor;
            if (TryGetCaretByWin32(out anchor)) return anchor;
            if (TryGetCaretByUia(out anchor)) return anchor;
            return cur;
        }

        private bool TryGetCaretByWin32(out Point anchor)
        {
            anchor = Point.Empty;
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                uint pid;
                uint fgThread = GetWindowThreadProcessId(fg, out pid);
                uint myThread = GetCurrentThreadId();
                if (fgThread == 0) return false;
                bool attached = false;
                if (fgThread != myThread) attached = AttachThreadInput(myThread, fgThread, true);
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
                                {
                                    anchor = new Point(sp.X, sp.Y + 20);
                                    return true;
                                }
                            }
                        }
                    }
                }
                finally
                {
                    if (attached) AttachThreadInput(myThread, fgThread, false);
                }
            }
            catch { }
            return false;
        }

        private bool TryGetCaretByUia(out Point anchor)
        {
            anchor = Point.Empty;
            try
            {
                AutomationElement el = AutomationElement.FocusedElement;
                if (el == null) return false;
                object pat;
                if (!el.TryGetCurrentPattern(TextPattern.Pattern, out pat)) return false;
                TextPattern tp = pat as TextPattern;
                if (tp == null) return false;
                System.Windows.Automation.Text.TextPatternRange[] ranges = tp.GetSelection();
                if (ranges == null || ranges.Length == 0) return false;
                System.Windows.Rect[] rects = ranges[ranges.Length - 1].GetBoundingRectangles();
                if (rects == null || rects.Length < 1) return false;
                System.Windows.Rect rr = rects[rects.Length - 1];
                // Caret-only selection may yield an empty rect (0 width) or a line-height rect at the caret.
                double x = rr.Left + rr.Width;
                double y = rr.Top + Math.Max(rr.Height, 16) + 4;
                if (double.IsNaN(x) || double.IsNaN(y) || x < -10000 || y < -10000 || x > 20000 || y > 20000) return false;
                anchor = new Point((int)x, (int)y);
                return true;
            }
            catch { }
            return false;
        }

        // ----- public control -----

        public void OpenMenu(IntPtr target, string initial)
        {
            _caret = GetCaretAnchor();
            Page = PanelPage.Menu;
            Expr = "";
            MenuIndex = 0;
            Sel = 0;
            _calc.Clear();
            LayoutAndPosition();
            if (!Visible) Show();
            TopMost = true;
            Invalidate();
        }

        public void OpenCalcWith(string initial)
        {
            Page = PanelPage.Calc;
            Expr = initial ?? "";
            Sel = 0;
            UpdateCalc();
            LayoutAndPosition();
            Invalidate();
        }

        public void SetPage(PanelPage p)
        {
            Page = p;
            if (p == PanelPage.Menu)
            {
                Sel = MenuIndex;
            }
            else if (p == PanelPage.Calc)
            {
                Expr = "";
                _calcCmdMode = 0;
                _cmdRunning = false;
                _scroll = 0;
                UpdateCalc();
                Sel = _calc.Count > 0 ? 0 : -1;
            }
            else if (p == PanelPage.Clipboard)
            {
                ClipboardStore.Load();
                // Merge any new entries from the Windows clipboard history each time the page opens.
                try { WindowsClipboardImporter.ImportAll(); } catch { }
                string cur = ClipboardStore.GetTextSafe();
                if (!string.IsNullOrEmpty(cur)) ClipboardStore.Add(cur);
                _clips = new List<ClipItem>(ClipboardStore.Items);
                Sel = _clips.Count > 0 ? 0 : -1;
            }
            else if (p == PanelPage.Phrases)
            {
                _phrases = new List<string>(AppConfig.Current.Phrases);
                Sel = _phrases.Count > 0 ? 0 : -1;
            }
            else if (p == PanelPage.Symbols)
            {
                SymCatIndex = 0;
                SymIndex = 0;
            }
            else if (p == PanelPage.Transfer)
            {
                TransferServer.CurrentText = ClipboardStore.GetTextSafe();
                TransferServer.Start();
            }
            LayoutAndPosition();
            Invalidate();
        }

        public void ClosePanel()
        {
            Page = PanelPage.Hidden;
            if (Visible) Hide();
        }

        public void OnClipboardChanged(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            ClipboardStore.Add(text);
            if (Page == PanelPage.Clipboard && Visible)
            {
                _clips = new List<ClipItem>(ClipboardStore.Items);
                if (Sel < 0) Sel = _clips.Count > 0 ? 0 : -1;
                if (Sel >= _clips.Count) Sel = _clips.Count - 1;
                LayoutAndPosition();
                Invalidate();
            }
        }

        private void UpdateCalc()
        {
            _calc = Engine.Evaluate(Expr, AppConfig.Current);
            if (Sel < 0 || Sel >= _calc.Count) Sel = _calc.Count > 0 ? 0 : -1;
        }

        private void CommitAndClose(string text)
        {
            ClosePanel();
            if (OnCommit != null && text != null) OnCommit(text);
        }

        // ----- input handlers (called from the keyboard hook) -----

        public void HandleChar(char ch)
        {
            switch (Page)
            {
                case PanelPage.Menu:
                    if (ch >= '1' && ch <= (char)('0' + MenuTitles.Length))
                    {
                        MenuIndex = ch - '1';
                        ActivateMenuIndex(MenuIndex);
                    }
                    else if (ch == '0' || ch == '9' || ch == '+' || ch == '-' || ch == '*' || ch == '/' || ch == '(' || ch == ')' || ch == '^' || ch == '.' || ch == '%' || ch == '!' || ch == '=' || char.IsLetter(ch))
                    {
                        if (ch == '=') break;
                        OpenCalcWith(char.ToLowerInvariant(ch).ToString());
                    }
                    break;
                case PanelPage.Calc:
                    if (ch == '\r' || ch == '\n' || ch == '\t') break;
                    Expr += ch;
                    Sel = 0;
                    if (_calcCmdMode == 0) UpdateCalc();
                    else { _calc.Clear(); }
                    LayoutAndPosition();
                    Invalidate();
                    break;
                case PanelPage.Clipboard:
                    if (ch >= '1' && ch <= '9')
                    {
                        int idx = ch - '1';
                        if (idx < _clips.Count) CommitAndClose(_clips[idx].Text);
                    }
                    break;
                case PanelPage.Phrases:
                    if (ch >= '1' && ch <= '9')
                    {
                        int idx = ch - '1';
                        if (idx < _phrases.Count) CommitAndClose(_phrases[idx]);
                    }
                    break;
                case PanelPage.Symbols:
                    if (ch >= '1' && ch <= '9')
                    {
                        int idx = ch - '1';
                        if (idx < Symbols.Categories[SymCatIndex].Items.Length)
                        {
                            SymIndex = idx;
                            CommitAndClose(Symbols.Categories[SymCatIndex].Items[idx]);
                        }
                    }
                    break;
            }
        }

        public void EnterCommit()
        {
            switch (Page)
            {
                case PanelPage.Menu:
                    ActivateMenuIndex(MenuIndex);
                    break;
                case PanelPage.Calc:
                    if (_calcCmdMode != 0 && !string.IsNullOrWhiteSpace(Expr))
                    {
                        RunCalcCommand();
                    }
                    else if (Sel >= 0 && Sel < _calc.Count)
                    {
                        CommitAndClose(_calc[Sel].Text);
                    }
                    break;
                case PanelPage.Clipboard:
                    if (Sel >= 0 && Sel < _clips.Count) CommitAndClose(_clips[Sel].Text);
                    break;
                case PanelPage.Phrases:
                    if (Sel >= 0 && Sel < _phrases.Count) CommitAndClose(_phrases[Sel]);
                    break;
                case PanelPage.Symbols:
                    CommitAndClose(Symbols.Categories[SymCatIndex].Items[SymIndex]);
                    break;
                case PanelPage.Transfer:
                    CopyTransferUrl();
                    break;
            }
        }

        public void Escape()
        {
            if (Page == PanelPage.Menu) ClosePanel();
            else SetPage(PanelPage.Menu);
        }

        public void Backspace()
        {
            if (Page == PanelPage.Calc)
            {
                if (Expr.Length > 1)
                {
                    Expr = Expr.Substring(0, Expr.Length - 1);
                    Sel = 0;
                    if (_calcCmdMode == 0) UpdateCalc();
                    else { _calc.Clear(); }
                    LayoutAndPosition();
                    Invalidate();
                }
                else
                {
                    SetPage(PanelPage.Menu);
                }
            }
            else
            {
                SetPage(PanelPage.Menu);
            }
        }

        public void MoveSelection(int dx, int dy)
        {
            switch (Page)
            {
                case PanelPage.Menu:
                    {
                        int count = MenuTitles.Length;
                        int rows = (count + 1) / 2;
                        int row = MenuIndex / 2, col = MenuIndex % 2;
                        if (dx != 0) col = (col + dx + 2) % 2;
                        if (dy != 0) row = (row + dy + rows) % rows;
                        int next = row * 2 + col;
                        if (next >= count) next = count - 1;
                        MenuIndex = next;
                        Sel = MenuIndex;
                        Invalidate();
                    }
                    break;
                case PanelPage.Calc:
                    if (_calc.Count > 0)
                    {
                        Sel = Math.Max(0, Math.Min(_calc.Count - 1, Sel + dy));
                        EnsureCalcScroll();
                        Invalidate();
                    }
                    break;
                case PanelPage.Clipboard:
                    if (_clips.Count > 0)
                    {
                        Sel = (Sel + dy + _clips.Count) % _clips.Count;
                        Invalidate();
                    }
                    break;
                case PanelPage.Phrases:
                    if (_phrases.Count > 0)
                    {
                        Sel = (Sel + dy + _phrases.Count) % _phrases.Count;
                        Invalidate();
                    }
                    break;
                case PanelPage.Symbols:
                    {
                        int n = Symbols.Categories[SymCatIndex].Items.Length;
                        if (n == 0) break;
                        int next = SymIndex;
                        if (dx != 0) next = SymIndex + dx;
                        else if (dy != 0) next = SymIndex + dy * SymCols;
                        if (next < 0) next = 0;
                        if (next >= n) next = n - 1;
                        SymIndex = next;
                        Invalidate();
                    }
                    break;
            }
        }

        public void TabSymbols(int dir)
        {
            if (Page != PanelPage.Symbols) return;
            int n = Symbols.Categories.Count;
            SymCatIndex = (SymCatIndex + dir + n) % n;
            SymIndex = 0;
            LayoutAndPosition();
            Invalidate();
        }

        public void DeleteSelected()
        {
            if (Page == PanelPage.Clipboard && Sel >= 0 && Sel < _clips.Count)
            {
                ClipboardStore.RemoveAt(Sel);
                _clips = new List<ClipItem>(ClipboardStore.Items);
                if (Sel >= _clips.Count) Sel = _clips.Count - 1;
                LayoutAndPosition();
                Invalidate();
            }
        }

        private void ActivateMenuIndex(int i)
        {
            switch (i)
            {
                case 0: SetPage(PanelPage.Calc); break;
                case 1: SetPage(PanelPage.Clipboard); break;
                case 2: SetPage(PanelPage.Phrases); break;
                case 3: ClosePanel(); if (OnVoice != null) OnVoice(); break;
                case 4: ClosePanel(); if (OnSymbols != null) OnSymbols(); break;
                case 5: ClosePanel(); if (OnAi != null) OnAi(); break;
                case 6: SetPage(PanelPage.Transfer); break;
                case 7: ClosePanel(); if (OnOpenSettings != null) OnOpenSettings(); break;
            }
        }

        private void CopyTransferUrl()
        {
            string url = TransferServer.Url;
            bool ok = OnCopy != null && OnCopy(url);
            ClosePanel();
            if (OnToast != null)
                OnToast(ok ? "已复制隔空传送地址：" + url + "（手机与电脑需在同一局域网）" : "隔空传送地址：" + url);
        }

        // ----- mouse -----

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (Page == PanelPage.Transfer)
            {
                // Click anywhere on the URL region copies it.
                if (e.Y < 16 + 32 + 12 + 24 + 48 + 14) CopyTransferUrl();
                return;
            }
            int idx = -1;
            for (int i = 0; i < _hits.Count; i++)
            {
                if (_hits[i].Contains(e.Location)) { idx = i; break; }
            }
            if (idx < 0) return;
            switch (Page)
            {
                case PanelPage.Menu:
                    MenuIndex = idx;
                    ActivateMenuIndex(idx);
                    break;
                case PanelPage.Calc:
                    if (idx == 0)
                    {
                        _calcCmdMode = (_calcCmdMode == 1) ? 0 : 1;
                        _scroll = 0;
                        if (_calcCmdMode == 0) UpdateCalc(); else { _calc.Clear(); Sel = -1; }
                        LayoutAndPosition(); Invalidate();
                    }
                    else if (idx == 1)
                    {
                        _calcCmdMode = (_calcCmdMode == 2) ? 0 : 2;
                        _scroll = 0;
                        if (_calcCmdMode == 0) UpdateCalc(); else { _calc.Clear(); Sel = -1; }
                        LayoutAndPosition(); Invalidate();
                    }
                    else { int ci = _scroll + (idx - 2); if (ci >= 0 && ci < _calc.Count) { Sel = ci; CommitAndClose(_calc[ci].Text); } }
                    break;
                case PanelPage.Clipboard:
                    if (idx < _clips.Count) { Sel = idx; CommitAndClose(_clips[idx].Text); }
                    break;
                case PanelPage.Phrases:
                    if (idx < _phrases.Count) { Sel = idx; CommitAndClose(_phrases[idx]); }
                    break;
                case PanelPage.Symbols:
                    if (idx < Symbols.Categories[SymCatIndex].Items.Length)
                    {
                        SymIndex = idx;
                        CommitAndClose(Symbols.Categories[SymCatIndex].Items[idx]);
                    }
                    break;
            }
        }

        // ----- layout -----

        private void ComputeLayout(out int w, out int h)
        {
            _hits.Clear();
            switch (Page)
            {
                case PanelPage.Menu:
                    {
                        int cardW = 160;
                        int cardH = 46;
                        int gapX = 8;
                        int gapY = 8;
                        w = Pad * 2 + cardW * 2 + gapX;
                        int top = Pad;
                        int count = MenuTitles.Length;
                        for (int i = 0; i < count; i++)
                        {
                            int row = i / 2, col = i % 2;
                            _hits.Add(new Rectangle(Pad + col * (cardW + gapX), top + row * (cardH + gapY), cardW, cardH));
                        }
                        int rows = (count + 1) / 2;
                        h = top + rows * cardH + (rows - 1) * gapY + Pad;
                    }
                    break;
                case PanelPage.Calc:
                    {
                        w = 590;
                        int optTop = Pad + HeaderH + 10 + 46 + 8;
                        // two option hit rects: PowerShell / CMD
                        _hits.Add(new Rectangle(Pad, optTop, 110, 24));      // hit 0 = PowerShell
                        _hits.Add(new Rectangle(Pad + 118, optTop, 70, 24)); // hit 1 = CMD
                        int listTop = optTop + 24 + 8;
                        if (_calc.Count == 0)
                        {
                            h = listTop + 26 + 6 * 27 + 10 + 22 + Pad;
                        }
                        else
                        {
                            int rowH = (_calcCmdMode != 0) ? 22 : RowH;
                            int maxH = Screen.FromPoint(_caret).WorkingArea.Height - 120;
                            int maxRows = Math.Max(4, (maxH - listTop - 6 - 22 - Pad) / rowH);
                            int visible = Math.Min(_calc.Count, maxRows);
                            if (_scroll > _calc.Count - visible) _scroll = Math.Max(0, _calc.Count - visible);
                            if (_scroll < 0) _scroll = 0;
                            for (int i = 0; i < visible; i++)
                            {
                                int idx = _scroll + i;
                                if (idx >= _calc.Count) break;
                                _hits.Add(new Rectangle(Pad, listTop + i * rowH, w - Pad * 2, rowH - 2));
                            }
                            h = listTop + visible * rowH + 6 + 22 + Pad;
                        }
                    }
                    break;
                case PanelPage.Clipboard:
                    {
                        w = 590;
                        int listTop = Pad + HeaderH + 10;
                        if (_clips.Count == 0) h = listTop + 80 + 8 + 22 + Pad;
                        else
                        {
                            for (int i = 0; i < _clips.Count; i++)
                                _hits.Add(new Rectangle(Pad, listTop + i * RowH, w - Pad * 2, RowH - 2));
                            h = listTop + _clips.Count * RowH + 6 + 22 + Pad;
                        }
                    }
                    break;
                case PanelPage.Phrases:
                    {
                        w = 590;
                        int listTop = Pad + HeaderH + 10;
                        if (_phrases.Count == 0) h = listTop + 80 + 8 + 22 + Pad;
                        else
                        {
                            for (int i = 0; i < _phrases.Count; i++)
                                _hits.Add(new Rectangle(Pad, listTop + i * RowH, w - Pad * 2, RowH - 2));
                            h = listTop + _phrases.Count * RowH + 6 + 22 + Pad;
                        }
                    }
                    break;
                case PanelPage.Symbols:
                    {
                        w = 590;
                        int gridTop = Pad + HeaderH + 8 + 30;
                        int n = Symbols.Categories[SymCatIndex].Items.Length;
                        int rows = (n + SymCols - 1) / SymCols;
                        for (int i = 0; i < n; i++)
                        {
                            int r = i / SymCols, c = i % SymCols;
                            _hits.Add(new Rectangle(Pad + c * SymCellW, gridTop + r * SymCellH, SymCellW - 4, SymCellH - 4));
                        }
                        h = gridTop + rows * SymCellH + 8 + 22 + Pad;
                    }
                    break;
                case PanelPage.Transfer:
                    w = 590;
                    h = Pad + HeaderH + 12 + 24 + 48 + 14 + 22 + 76 + 10 + 20 + 10 + 22 + Pad;
                    break;
                default:
                    w = 590; h = 400;
                    break;
            }
        }

        private void LayoutAndPosition()
        {
            int w, h;
            ComputeLayout(out w, out h);
            _w = w; _h = h;
            Rectangle work = Screen.FromPoint(_caret).WorkingArea;
            int x = _caret.X;
            int y = _caret.Y + 10;
            if (x + w > work.Right - 8) x = work.Right - w - 8;
            if (x < work.Left + 8) x = work.Left + 8;
            if (y + h > work.Bottom - 8) y = _caret.Y - 24 - h;
            if (y < work.Top + 8) y = work.Top + 8;
            if (y + h > work.Bottom - 8)
            {
                h = work.Bottom - y - 8;
                _h = h;
            }
            Bounds = new Rectangle(x, y, w, h);
            Region old = Region;
            Region = new Region(RoundRect(new Rectangle(0, 0, w, h), 12));
            if (old != null) old.Dispose();
            Invalidate();
        }

        // ----- drawing helpers -----

        private static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = radius * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private static void FillRound(Graphics g, Rectangle r, Color c, int radius)
        {
            using (GraphicsPath p = RoundRect(r, radius))
            using (SolidBrush b = new SolidBrush(c))
                g.FillPath(b, p);
        }

        private static void StrokeRound(Graphics g, Rectangle r, Color c, int radius, float width)
        {
            using (GraphicsPath p = RoundRect(r, radius))
            using (Pen pen = new Pen(c, width))
                g.DrawPath(pen, p);
        }

        private const TextFormatFlags FLeft = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        private const TextFormatFlags FRight = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        private const TextFormatFlags FCenter = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        private const TextFormatFlags FSymbol = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        private static void Txt(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, s ?? "", f, r, c, flags);
        }

        private static int Measure(string s, Font f)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            return TextRenderer.MeasureText(s, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
        }

        private void DrawHeader(Graphics g, string title, string right)
        {
            if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(right))
                return; // minimal headerless mode
            Rectangle icon = new Rectangle(Pad, Pad + 2, 26, 26);
            FillRound(g, icon, CAccent, 7);
            Txt(g, "V", fIcon, SystemColors.HighlightText, icon, FCenter);
            Rectangle tr = new Rectangle(Pad + 36, Pad, 420, HeaderH);
            Txt(g, title, fTitle, CText, tr, FLeft);
            // No right-side function hint (clean WeType-like header).
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            int w = _w, h = _h;
            using (SolidBrush b = new SolidBrush(CBg)) g.FillRectangle(b, 0, 0, w, h);
            switch (Page)
            {
                case PanelPage.Menu: PaintMenu(g, w, h); break;
                case PanelPage.Calc: PaintCalc(g, w, h); break;
                case PanelPage.Clipboard: PaintClipboard(g, w, h); break;
                case PanelPage.Phrases: PaintPhrases(g, w, h); break;
                case PanelPage.Symbols: PaintSymbols(g, w, h); break;
                case PanelPage.Transfer: PaintTransfer(g, w, h); break;
            }
            StrokeRound(g, new Rectangle(0, 0, w - 1, h - 1), CBorder, 12, 1f);
        }

        private void PaintMenu(Graphics g, int w, int h)
        {
            DrawHeader(g, "", "");
            for (int i = 0; i < _hits.Count && i < MenuTitles.Length; i++)
            {
                Rectangle r = _hits[i];
                bool selected = i == MenuIndex;
                // Solid fill: selected card is filled with the highlight color, unselected with the card color.
                FillRound(g, r, selected ? CSelectFill : CCard, 10);
                StrokeRound(g, r, selected ? CSelectFill : CBorder, 10, 1f);
                Rectangle badge = new Rectangle(r.X + 8, r.Y + (r.Height - 22) / 2, 22, 22);
                FillRound(g, badge, selected ? Color.FromArgb(80, 255, 255, 255) : Color.FromArgb(64, 64, 64), 5);
                Txt(g, (i + 1).ToString(), fBadge, selected ? CSelectText : SystemColors.GrayText, badge, FCenter);
                // Center title vertically (no function description hints).
                Rectangle rt = new Rectangle(r.X + 34, r.Y + 1, r.Width - 38, r.Height);
                Txt(g, MenuTitles[i], fCard, selected ? CSelectText : CText, rt, FLeft);
            }
            // No function hint footer.
        }

        private void PaintCalc(Graphics g, int w, int h)
        {
            DrawHeader(g, "计算 / 换算", "");
            Rectangle box = new Rectangle(Pad, Pad + HeaderH + 10, w - Pad * 2, 46);
            FillRound(g, box, CBg2, 10);
            StrokeRound(g, box, CBorder, 10, 1f);
            int avail = box.Width - 28;
            if (Expr.Length == 0)
            {
                Rectangle pr = new Rectangle(box.X + 14, box.Y, avail, box.Height);
                Txt(g, "输入算式 / 换算 / 日期", fBody, CMuted, pr, FLeft);
            }
            else
            {
                string vis = Expr;
                while (vis.Length > 1 && Measure(vis, fBig) > avail - 14) vis = vis.Substring(1);
                if (vis.Length < Expr.Length) vis = "…" + vis;
                int vw = Measure(vis, fBig);
                Rectangle tr = new Rectangle(box.X + 14, box.Y, avail, box.Height);
                Txt(g, vis, fBig, CText, tr, FLeft);
                using (SolidBrush b = new SolidBrush(CAccentLight))
                    g.FillRectangle(b, Math.Min(box.Right - 18, box.X + 14 + vw + 2), box.Y + 12, 2, box.Height - 24);
            }

            // command mode options below input
            int optTop = box.Bottom + 8;
            DrawCalcOption(g, new Rectangle(Pad, optTop, 110, 24), "PowerShell", _calcCmdMode == 1);
            DrawCalcOption(g, new Rectangle(Pad + 118, optTop, 70, 24), "CMD", _calcCmdMode == 2);

            int listTop = optTop + 24 + 8;
            if (_calc.Count == 0)
            {
                string[,] ex = {
                    {"12+3*4", "24"}, {"100usd to cny", "720.00 CNY"}, {"1m to cm", "100 cm"},
                    {"sqrt(16) + 2^3", "12"}, {"2026-12-31 - 2026-12-18", "13 天"}, {"sin(30) + log(100)", "2.5"}
                };
                int y = listTop + 4;
                for (int i = 0; i < ex.GetLength(0); i++)
                {
                    Rectangle a = new Rectangle(Pad + 2, y, w - Pad * 2, 26);
                    Txt(g, ex[i, 0], fBody, CText, a, FLeft);
                    int aw = Measure(ex[i, 0], fBody);
                    Rectangle b = new Rectangle(Pad + 2 + aw + 10, y, w - Pad * 2 - aw - 12, 26);
                    Txt(g, "→  " + ex[i, 1], fBody, CAccentLight, b, FLeft);
                    y += 27;
                }
            }
            else
            {
                int visible = Math.Max(0, _hits.Count - 2);
                bool compact = _calcCmdMode != 0;
                for (int vi = 0; vi < visible; vi++)
                {
                    int i = _scroll + vi;
                    if (i >= _calc.Count) break;
                    Candidate c = _calc[i];
                    Rectangle r = _hits[vi + 2]; // +2 for option hits
                    bool selected = i == Sel;
                    if (selected) FillRound(g, r, CSelectFill, compact ? 4 : 8);

                    if (compact)
                    {
                        Rectangle mr = new Rectangle(r.X + 6, r.Y, r.Width - 12, r.Height);
                        Color mc = selected ? CSelectText : CText;
                        if (!selected && c.Kind == "cmderr") mc = Color.FromArgb(255, 190, 120);
                        if (!selected && c.Kind == "cmdsub") mc = CMuted;
                        Txt(g, c.Text, fSub, mc, mr, FLeft);
                    }
                    else
                    {
                        Rectangle badge = new Rectangle(r.X + 8, r.Y + (r.Height - 22) / 2, 22, 22);
                        FillRound(g, badge, selected ? Color.FromArgb(80, 255, 255, 255) : CCard, 6);
                        Txt(g, (i + 1).ToString(), fBadge, selected ? CSelectText : CMuted, badge, FCenter);
                        int x = r.X + 40;
                        int rightReserve = 0;
                        int subW = 0;
                        if (!string.IsNullOrEmpty(c.Sub))
                        {
                            subW = Math.Min(Measure(c.Sub, fSub), r.Width / 2 - 10);
                            rightReserve = subW + 14;
                        }
                        Font mf = (c.Kind == "result" || c.Kind == "rmb" || c.Kind == "rmb2") ? fCard : fBody;
                        Rectangle mr = new Rectangle(x, r.Y, r.Width - 48 - rightReserve, r.Height);
                        Color mc = selected ? CSelectText : CText;
                        if (!selected && c.Kind == "result") mc = SystemColors.HotTrack;
                        Txt(g, c.Text, mf, mc, mr, FLeft);
                        if (subW > 0)
                        {
                            Rectangle sr = new Rectangle(r.Right - 12 - subW, r.Y, subW, r.Height);
                            Txt(g, c.Sub, fSub, selected ? CSelectText : CMuted, sr, FRight);
                        }
                    }
                }
            }
            string hint;
            if (_calcCmdMode != 0)
                hint = _cmdRunning ? "命令执行中..." : "输入命令   Enter 执行   点击选项切换 PowerShell/CMD   Esc 返回";
            else
                hint = (_calc.Count > 0)
                    ? "↑↓ 选择   Enter 输入   选 PowerShell/CMD 可执行命令   Esc 返回"
                    : "输入算式/命令   选 PowerShell/CMD 执行命令   Esc 返回菜单";
            Rectangle foot = new Rectangle(Pad, h - Pad - 22, w - Pad * 2, 22);
            Txt(g, hint, fSub, CMuted, foot, FLeft);
        }

        private void DrawCalcOption(Graphics g, Rectangle r, string text, bool selected)
        {
            Color fill = selected ? CSelectFill : Color.FromArgb(52, 52, 56);
            Color border = selected ? CSelectFill : CBorder;
            FillRound(g, r, fill, 6);
            StrokeRound(g, r, border, 6, 1f);
            Rectangle dot = new Rectangle(r.X + 8, r.Y + (r.Height - 10) / 2, 10, 10);
            g.DrawEllipse(new Pen(selected ? CSelectText : CMuted, 1.2f), dot);
            if (selected)
            {
                using (SolidBrush b = new SolidBrush(CSelectText))
                    g.FillEllipse(b, dot.X + 2, dot.Y + 2, dot.Width - 4, dot.Height - 4);
            }
            Rectangle tr = new Rectangle(r.X + 24, r.Y, r.Width - 28, r.Height);
            Txt(g, text, fSub, selected ? CSelectText : CText, tr, FLeft);
        }

        private void EnsureCalcScroll()
        {
            if (Page != PanelPage.Calc) return;
            int rowH = (_calcCmdMode != 0) ? 22 : RowH;
            int optTop = Pad + HeaderH + 10 + 46 + 8;
            int listTop = optTop + 24 + 8;
            int maxH = Screen.FromPoint(_caret).WorkingArea.Height - 120;
            int maxRows = Math.Max(4, (maxH - listTop - 6 - 22 - Pad) / rowH);
            int visible = Math.Min(_calc.Count, maxRows);
            if (visible <= 0) { _scroll = 0; return; }
            if (Sel < 0) Sel = 0;
            if (Sel < _scroll) _scroll = Sel;
            if (Sel >= _scroll + visible) _scroll = Sel - visible + 1;
            int maxScroll = Math.Max(0, _calc.Count - visible);
            if (_scroll > maxScroll) _scroll = maxScroll;
            if (_scroll < 0) _scroll = 0;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (Page != PanelPage.Calc || _calc.Count == 0) return;
            int delta = e.Delta > 0 ? -3 : 3;
            _scroll = Math.Max(0, Math.Min(Math.Max(0, _calc.Count - 1), _scroll + delta));
            LayoutAndPosition();
            Invalidate();
        }

        private void RunCalcCommand()
        {
            if (_cmdRunning) return;
            string cmd = (Expr ?? "").Trim();
            if (cmd.Length == 0) return;
            bool ps = _calcCmdMode == 1;
            _cmdRunning = true;
            _calc.Clear();
            _calc.Add(new Candidate((ps ? "PS> " : "CMD> ") + OneLine(cmd, 120), "", "cmdout"));
            Sel = -1;
            _scroll = 0;
            LayoutAndPosition();
            Invalidate();

            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null;
                int exitCode = -1;
                List<Candidate> lines = new List<Candidate>();
                try
                {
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
                        AddCmdLines(lines, stdout, "cmdout");
                        AddCmdLines(lines, stderr, "cmderr");
                    }
                }
                catch (Exception ex) { err = ex.Message; }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        _cmdRunning = false;
                        if (IsDisposed) return;
                        if (err != null) _calc.Add(new Candidate("[错误] " + err, "", "cmderr"));
                        else
                        {
                            foreach (Candidate c in lines) _calc.Add(c);
                            _calc.Add(new Candidate("[退出码 " + exitCode + "]", "", "cmdsub"));
                        }
                        Sel = _calc.Count > 0 ? 0 : -1;
                        _scroll = 0;
                        LayoutAndPosition();
                        Invalidate();
                    });
                }
                catch { }
            });
        }

        private static void AddCmdLines(List<Candidate> list, string text, string kind)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] lines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            int max = 30;
            int added = 0;
            for (int i = 0; i < lines.Length && added < max; i++)
            {
                string line = lines[i];
                if (line.Length == 0 && i == lines.Length - 1) continue;
                if (line.Length > 200) line = line.Substring(0, 200) + "…";
                list.Add(new Candidate(line, "", kind));
                added++;
            }
            if (lines.Length > max) list.Add(new Candidate("… 输出已截断", "", "cmdsub"));
        }

        private static string OneLine(string s, int maxLen)
        {
            if (s == null) return "";
            string t = s.Replace("\r\n", " ⏎ ").Replace("\n", " ⏎ ").Replace("\r", " ⏎ ").Replace("\t", " ");
            while (t.IndexOf("  ", StringComparison.Ordinal) >= 0) t = t.Replace("  ", " ");
            t = t.Trim();
            if (t.Length > maxLen) t = t.Substring(0, maxLen) + "…";
            return t;
        }

        private void PaintClipboard(Graphics g, int w, int h)
        {
            DrawHeader(g, "剪贴板", "");
            int listTop = Pad + HeaderH + 10;
            if (_clips.Count == 0)
            {
                Rectangle r = new Rectangle(Pad + 2, listTop + 16, w - Pad * 2 - 4, 50);
                Txt(g, "还没有剪贴板记录。复制任意文本后再打开这里。", fBody, CMuted, r, FLeft);
            }
            else
            {
                for (int i = 0; i < _clips.Count && i < _hits.Count; i++)
                {
                    Rectangle r = _hits[i];
                    bool selected = i == Sel;
                    if (selected) FillRound(g, r, CSelectFill, 8);
                    Rectangle badge = new Rectangle(r.X + 8, r.Y + (r.Height - 22) / 2, 22, 22);
                    FillRound(g, badge, selected ? Color.FromArgb(80, 255, 255, 255) : CCard, 6);
                    Txt(g, (i + 1).ToString(), fBadge, selected ? CSelectText : CMuted, badge, FCenter);
                    Rectangle mr = new Rectangle(r.X + 40, r.Y, r.Width - 40 - 86, r.Height);
                    Txt(g, OneLine(_clips[i].Text, 160), fBody, selected ? CSelectText : CText, mr, FLeft);
                    Rectangle sr = new Rectangle(r.Right - 12 - 78, r.Y, 78, r.Height);
                    Txt(g, _clips[i].Text.Length + " 字", fSub, selected ? CSelectText : CMuted, sr, FRight);
                }
            }
            Rectangle foot = new Rectangle(Pad, h - Pad - 22, w - Pad * 2, 22);
            // No function hint footer.
        }

        private void PaintPhrases(Graphics g, int w, int h)
        {
            DrawHeader(g, "常用语", "");
            int listTop = Pad + HeaderH + 10;
            if (_phrases.Count == 0)
            {
                Rectangle r = new Rectangle(Pad + 2, listTop + 16, w - Pad * 2 - 4, 50);
                Txt(g, "还没有常用语。请到“设置”里添加（打开 V 菜单 → 8 设置）。", fBody, CMuted, r, FLeft);
            }
            else
            {
                for (int i = 0; i < _phrases.Count && i < _hits.Count; i++)
                {
                    Rectangle r = _hits[i];
                    bool selected = i == Sel;
                    if (selected) FillRound(g, r, CSelectFill, 8);
                    Rectangle badge = new Rectangle(r.X + 8, r.Y + (r.Height - 22) / 2, 22, 22);
                    FillRound(g, badge, selected ? Color.FromArgb(80, 255, 255, 255) : CCard, 6);
                    Txt(g, (i + 1).ToString(), fBadge, selected ? CSelectText : CMuted, badge, FCenter);
                    Rectangle mr = new Rectangle(r.X + 40, r.Y, r.Width - 52, r.Height);
                    Txt(g, OneLine(_phrases[i], 160), fBody, selected ? CSelectText : CText, mr, FLeft);
                }
            }
            Rectangle foot = new Rectangle(Pad, h - Pad - 22, w - Pad * 2, 22);
            // No function hint footer.
        }

        // ----- per-glyph font fallback for the symbol grid (GDI font linking picks wrong glyphs for
        // characters missing from the first font, so choose a font that really contains the glyph) -----
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hDC, IntPtr h);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetGlyphIndicesW(IntPtr hdc, string lpstr, int c, ushort[] pgi, uint fl);

        private static bool FontHasGlyph(Font f, string textElement)
        {
            IntPtr hdc = GetDC(IntPtr.Zero);
            if (hdc == IntPtr.Zero) return true;
            IntPtr hf = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hf = f.ToHfont();
                old = SelectObject(hdc, hf);
                ushort[] idx = new ushort[1];
                uint r = GetGlyphIndicesW(hdc, textElement, 1, idx, 1 /* GGI_MARK_NONEXISTING_GLYPHS */);
                return r != 0xFFFFFFFF && idx[0] != 0xFFFF;
            }
            catch { return true; }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(hdc, old);
                if (hf != IntPtr.Zero) DeleteObject(hf);
                ReleaseDC(IntPtr.Zero, hdc);
            }
        }

        private static Font GetSymFont(string family)
        {
            Font f;
            if (!SymFonts.TryGetValue(family, out f))
            {
                float size = family == "Cambria Math" ? 14.5f : (family == "Segoe UI Emoji" ? 14.5f : 15f);
                try { f = new Font(family, size, FontStyle.Regular); }
                catch { f = new Font("Segoe UI Symbol", 15f); }
                SymFonts[family] = f;
            }
            return f;
        }

        private Font PickSymFont(SymCategory cat, string item)
        {
            string[] chain;
            if (!SymFontChains.TryGetValue(cat.Name, out chain)) chain = new[] { "Segoe UI Symbol", "Microsoft YaHei UI", "Segoe UI Emoji" };
            if (string.IsNullOrEmpty(item)) return GetSymFont(chain[chain.Length - 1]);
            // Use the first text element's base character to test coverage.
            string te = item;
            try
            {
                System.Globalization.TextElementEnumerator en = System.Globalization.StringInfo.GetTextElementEnumerator(item);
                if (en.MoveNext()) te = en.GetTextElement();
            }
            catch { }
            for (int i = 0; i < chain.Length; i++)
            {
                Font f = GetSymFont(chain[i]);
                if (FontHasGlyph(f, te)) return f;
            }
            return GetSymFont(chain[chain.Length - 1]);
        }

        private void PaintSymbols(Graphics g, int w, int h)
        {
            SymCategory cat = Symbols.Categories[SymCatIndex];
            DrawHeader(g, "符号", "");
            Rectangle cr = new Rectangle(Pad + 2, Pad + HeaderH + 8, w - Pad * 2 - 4, 24);
            Txt(g, "‹  " + cat.Name + "  ›", fCard, CAccentLight, cr, FLeft);
            Rectangle nr = new Rectangle(w - Pad - 120, Pad + HeaderH + 8, 118, 24);
            Txt(g, (SymCatIndex + 1) + " / " + Symbols.Categories.Count, fSub, CMuted, nr, FRight);
            for (int i = 0; i < cat.Items.Length && i < _hits.Count; i++)
            {
                Rectangle r = _hits[i];
                bool selected = i == SymIndex;
                if (selected)
                {
                    FillRound(g, r, CSelectFill, 8);
                }
                else
                {
                    FillRound(g, r, CCard, 8);
                }
                Font sf = PickSymFont(cat, cat.Items[i]);
                Txt(g, cat.Items[i], sf, selected ? CSelectText : CText, r, FSymbol);
            }
            Rectangle foot = new Rectangle(Pad, h - Pad - 22, w - Pad * 2, 22);
            // No function hint footer.
        }

        private void PaintTransfer(Graphics g, int w, int h)
        {
            DrawHeader(g, "隔空传送", "");
            int y = Pad + HeaderH + 12;
            Rectangle l1 = new Rectangle(Pad + 2, y, w - Pad * 2, 24);
            Txt(g, "手机浏览器打开此地址", fSub, CMuted, l1, FLeft);
            y += 24;
            Rectangle urlBox = new Rectangle(Pad, y, w - Pad * 2, 48);
            FillRound(g, urlBox, CBg2, 10);
            StrokeRound(g, urlBox, CAccent, 10, 1f);
            Rectangle ur = new Rectangle(urlBox.X + 16, urlBox.Y, urlBox.Width - 32, urlBox.Height);
            Txt(g, TransferServer.Url, fBig, CAccentLight, ur, FLeft);
            y += 48 + 14;
            Rectangle l2 = new Rectangle(Pad + 2, y, w - Pad * 2, 22);
            Txt(g, "当前剪贴板内容（手机打开后可见）：", fSub, CMuted, l2, FLeft);
            y += 22;
            Rectangle prev = new Rectangle(Pad, y, w - Pad * 2, 76);
            FillRound(g, prev, CCard, 10);
            StrokeRound(g, prev, CBorder, 10, 1f);
            string text = TransferServer.CurrentText;
            if (string.IsNullOrEmpty(text)) text = "（剪贴板为空）";
            Rectangle pr = new Rectangle(prev.X + 12, prev.Y + 8, prev.Width - 24, prev.Height - 16);
            TextRenderer.DrawText(g, text, fBody, pr, string.IsNullOrEmpty(TransferServer.CurrentText) ? CMuted : CText,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            y += 76 + 10;
            Rectangle nr = new Rectangle(Pad + 2, y, w - Pad * 2, 20);
            // No function hint footer.
        }
    }
}
