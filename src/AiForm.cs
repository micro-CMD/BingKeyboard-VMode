using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace BingVMode
{
    // Built-in AI Q&A window: OpenCode Console API, a custom OpenAI-compatible endpoint,
    // or the Doubao web version embedded with WebView2. API keys are entered by the user
    // and stored locally.
    public class AiForm : Form
    {
        private enum AiScreen { Providers, Setup, Chat, Web }

        private const string DoubaoUrl = "https://www.doubao.com/";
        private const string DoubaoBrowserUrl = "https://www.doubao.com/chat/";

        private static readonly Color Bg = Color.FromArgb(30, 30, 33);
        private static readonly Color Card = Color.FromArgb(42, 42, 47);
        private static readonly Color CardHover = Color.FromArgb(52, 52, 58);
        private static readonly Color Border = Color.FromArgb(72, 72, 80);
        private static readonly Color TextMain = Color.FromArgb(240, 240, 244);
        private static readonly Color TextMuted = Color.FromArgb(158, 158, 168);
        private static readonly Color Accent = Color.FromArgb(135, 198, 246);
        private static readonly Color AccentText = Color.FromArgb(24, 24, 24);

        private AiScreen _screen = AiScreen.Providers;
        private string _provider = "openrouter"; // "openrouter" | "custom"
        private readonly List<AiMessage> _history = new List<AiMessage>();
        private bool _busy;
        private const string SystemPrompt = "你是 Bing 输入法 V 模式里的 AI 助手。回答简洁准确，默认使用简体中文，代码用纯文本格式。";

        private Panel _buildHost;
        private Panel pnlProviders, pnlSetup, pnlChat, pnlWeb;

        // provider screen
        private Button btnOpenCode, btnCustom, btnDoubao;

        // setup screen
        private Label lblSetupTitle, lblSetupUrlCaption, lblSetupKeyCaption, lblSetupModelCaption;
        private TextBox txtSetupUrl, txtSetupKey, txtSetupModel;
        private LinkLabel lnkConsole;
        private Button btnStart, btnSetupBack;

        // chat screen
        private RichTextBox rtbChat;
        private TextBox txtAsk;
        private Button btnSend, btnSwitch, btnNewChat;
        private Label lblChatStatus;

        // Doubao embedded page
        private WebView2 webView;
        private Button btnWebBack, btnWebReload;
        private Label lblWebLoading, lblWebError;
        private LinkLabel lnkWebExternal;
        private bool _webInitStarted;
        private bool _webReady;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public AiForm()
        {
            Text = "Bing V 模式 · AI 问答";
            ClientSize = new Size(560, 640);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Bg;
            ForeColor = TextMain;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            KeyPreview = true;

            BuildProviders();
            BuildSetup();
            BuildChat();
            BuildWeb();

            // Only first open needs provider setup/confirmation; afterwards go straight to chat.
            AiSettings a0 = AppConfig.Current.Ai;
            string last = (a0 != null && !string.IsNullOrEmpty(a0.Provider)) ? a0.Provider : "openrouter";
            if (HasProviderConfig(last))
            {
                _provider = last;
                EnterChatDirect();
            }
            else
            {
                ShowScreen(AiScreen.Providers);
            }
        }

        // A tool window: never show a taskbar button or an Alt+Tab entry.
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000080 /* WS_EX_TOOLWINDOW */;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int v = 1;
                DwmSetWindowAttribute(Handle, 20, ref v, sizeof(int));
            }
            catch { }
        }

        // ---------------------------------------------------------------- screens

        private void ShowScreen(AiScreen s)
        {
            _screen = s;
            pnlProviders.Visible = s == AiScreen.Providers;
            pnlSetup.Visible = s == AiScreen.Setup;
            pnlChat.Visible = s == AiScreen.Chat;
            pnlWeb.Visible = s == AiScreen.Web;
            if (s == AiScreen.Chat)
            {
                AcceptButton = null;
                ActiveControl = txtAsk;
            }
            else if (s == AiScreen.Setup)
            {
                AcceptButton = btnStart;
                ActiveControl = txtSetupKey;
            }
            else if (s == AiScreen.Web)
            {
                AcceptButton = null;
                if (webView.Visible) ActiveControl = webView;
            }
            else
            {
                AcceptButton = btnOpenCode;
                ActiveControl = btnOpenCode;
            }
        }

        private void BuildProviders()
        {
            pnlProviders = new Panel();
            pnlProviders.Dock = DockStyle.Fill;
            pnlProviders.BackColor = Bg;
            Controls.Add(pnlProviders);
            _buildHost = pnlProviders;

            MakeLabel("AI 问答", 24, 18, 16f, true, TextMain);
            MakeLabel("选择一种回答方式。API Key 只保存在本机配置中。", 26, 56, 9f, false, TextMuted);

            btnOpenCode = MakeCard("OpenRouter", "使用 openrouter.ai 的 API Key，可自定义模型", 26, 92);
            btnOpenCode.Click += delegate { _provider = "openrouter"; if (HasProviderConfig("openrouter")) EnterChatDirect(); else ShowSetup(); };

            btnCustom = MakeCard("自定义网址", "任何兼容 OpenAI Chat Completions 的接口，网址与 Key 自己填", 26, 196);
            btnCustom.Click += delegate { _provider = "custom"; if (HasProviderConfig("custom")) EnterChatDirect(); else ShowSetup(); };

            btnDoubao = MakeCard("豆包网页版", "无需 Key，在窗口内直接打开豆包网页版", 26, 300);
            btnDoubao.Click += delegate { ShowDoubao(); };

            Label foot = MakeLabel("OpenRouter 与自定义接口需要自己填写 API Key；豆包网页版不需要 Key。", 26, 420, 8.8f, false, TextMuted);
            foot.MaximumSize = new Size(508, 0);
        }

        private void BuildSetup()
        {
            pnlSetup = new Panel();
            pnlSetup.Dock = DockStyle.Fill;
            pnlSetup.BackColor = Bg;
            Controls.Add(pnlSetup);
            _buildHost = pnlSetup;

            lblSetupTitle = MakeLabel("OpenRouter", 24, 18, 15f, true, TextMain);
            MakeLabel("填写后点击“开始对话”，设置会立即保存到本机。", 26, 54, 9f, false, TextMuted);

            lblSetupUrlCaption = MakeLabel("接口地址", 26, 92, 9f, false, TextMuted);
            txtSetupUrl = MakeInput(false, 114, 506);
            txtSetupUrl.ImeMode = ImeMode.Disable; // URLs are typed literally
            txtSetupUrl.Text = "https://api.openai.com/v1";

            lblSetupKeyCaption = MakeLabel("API Key", 26, 152, 9f, false, TextMuted);
            txtSetupKey = MakeInput(true, 174, 506);

            lblSetupModelCaption = MakeLabel("模型", 26, 212, 9f, false, TextMuted);
            txtSetupModel = MakeInput(false, 234, 506);
            txtSetupModel.ImeMode = ImeMode.Disable; // model IDs are typed literally

            lnkConsole = new LinkLabel();
            lnkConsole.Text = "打开 OpenRouter 获取 API Key";
            lnkConsole.LinkColor = Accent;
            lnkConsole.ActiveLinkColor = Color.White;
            lnkConsole.AutoSize = true;
            lnkConsole.Location = new Point(26, 278);
            lnkConsole.LinkClicked += delegate { OpenUrl(AiClient.OpenRouterKeysUrl); };
            pnlSetup.Controls.Add(lnkConsole);

            btnSetupBack = MakeButton("返回", 300, 560, 96, false);
            btnSetupBack.Click += delegate { ShowScreen(AiScreen.Providers); };
            pnlSetup.Controls.Add(btnSetupBack);

            btnStart = MakeButton("开始对话", 406, 560, 126, true);
            btnStart.Click += delegate { StartChat(); };
            pnlSetup.Controls.Add(btnStart);
        }

        private void BuildChat()
        {
            pnlChat = new Panel();
            pnlChat.Dock = DockStyle.Fill;
            pnlChat.BackColor = Bg;
            Controls.Add(pnlChat);
            _buildHost = pnlChat;

            MakeLabel("AI 问答", 24, 16, 13f, true, TextMain);

            Button btnChatSetup = MakeButton("配置", 256, 14, 86, false);
            btnChatSetup.Click += delegate { ShowSetup(); };
            pnlChat.Controls.Add(btnChatSetup);

            btnSwitch = MakeButton("切换", 352, 14, 86, false);
            btnSwitch.Click += delegate { ShowScreen(AiScreen.Providers); };
            pnlChat.Controls.Add(btnSwitch);

            btnNewChat = MakeButton("新对话", 448, 14, 86, false);
            btnNewChat.Click += delegate { NewChat(); };
            pnlChat.Controls.Add(btnNewChat);

            rtbChat = new RichTextBox();
            rtbChat.Location = new Point(24, 58);
            rtbChat.Size = new Size(510, 430);
            rtbChat.BackColor = Color.FromArgb(38, 38, 42);
            rtbChat.ForeColor = TextMain;
            rtbChat.BorderStyle = BorderStyle.None;
            rtbChat.ReadOnly = true;
            rtbChat.Font = new Font("Microsoft YaHei UI", 10.5f);
            rtbChat.DetectUrls = true;
            rtbChat.ScrollBars = RichTextBoxScrollBars.Vertical;
            rtbChat.WordWrap = true;
            rtbChat.LinkClicked += delegate(object sender, LinkClickedEventArgs e) { OpenUrl(e.LinkText); };
            pnlChat.Controls.Add(rtbChat);

            txtAsk = new TextBox();
            txtAsk.Location = new Point(24, 500);
            txtAsk.Size = new Size(424, 60);
            txtAsk.Multiline = true;
            txtAsk.ScrollBars = ScrollBars.Vertical;
            txtAsk.BackColor = Color.FromArgb(40, 40, 45);
            txtAsk.ForeColor = TextMain;
            txtAsk.BorderStyle = BorderStyle.FixedSingle;
            txtAsk.Font = new Font("Microsoft YaHei UI", 10.5f);
            txtAsk.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter && !e.Shift)
                {
                    e.SuppressKeyPress = true;
                    SendQuestion();
                }
            };
            pnlChat.Controls.Add(txtAsk);

            btnSend = MakeButton("发送", 456, 500, 78, true);
            btnSend.Height = 60;
            btnSend.Click += delegate { SendQuestion(); };
            pnlChat.Controls.Add(btnSend);

            lblChatStatus = MakeLabel("Enter 发送 · Shift+Enter 换行", 24, 570, 8.8f, false, TextMuted);
        }

        private void BuildWeb()
        {
            pnlWeb = new Panel();
            pnlWeb.Dock = DockStyle.Fill;
            pnlWeb.BackColor = Bg;
            Controls.Add(pnlWeb);
            _buildHost = pnlWeb;

            MakeLabel("豆包网页版", 24, 16, 13f, true, TextMain);

            btnWebReload = MakeButton("刷新", 352, 14, 86, false);
            btnWebReload.Click += delegate { ReloadDoubao(); };
            pnlWeb.Controls.Add(btnWebReload);

            btnWebBack = MakeButton("返回", 448, 14, 86, false);
            btnWebBack.Click += delegate { ShowScreen(AiScreen.Providers); };
            pnlWeb.Controls.Add(btnWebBack);

            webView = new WebView2();
            webView.Location = new Point(0, 56);
            webView.Size = new Size(560, 584);
            webView.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            webView.Visible = false;
            webView.NavigationCompleted += delegate(object sender, CoreWebView2NavigationCompletedEventArgs e)
            {
                if (!e.IsSuccess)
                {
                    Log.Write("AI WebView2 navigation failed: " + e.WebErrorStatus);
                    ShowWebError("豆包网页加载失败（" + e.WebErrorStatus + "），请检查网络后重试。");
                }
            };
            pnlWeb.Controls.Add(webView);

            lblWebLoading = new Label();
            lblWebLoading.Location = new Point(0, 56);
            lblWebLoading.Size = new Size(560, 584);
            lblWebLoading.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lblWebLoading.TextAlign = ContentAlignment.MiddleCenter;
            lblWebLoading.ForeColor = TextMuted;
            lblWebLoading.BackColor = Color.FromArgb(38, 38, 42);
            lblWebLoading.Font = new Font("Microsoft YaHei UI", 10.5f);
            lblWebLoading.Text = "正在加载豆包网页版…";
            pnlWeb.Controls.Add(lblWebLoading);
            lblWebLoading.BringToFront();

            lblWebError = new Label();
            lblWebError.Location = new Point(40, 220);
            lblWebError.Size = new Size(480, 150);
            lblWebError.TextAlign = ContentAlignment.MiddleCenter;
            lblWebError.ForeColor = Color.FromArgb(240, 150, 150);
            lblWebError.BackColor = Color.FromArgb(38, 38, 42);
            lblWebError.Font = new Font("Microsoft YaHei UI", 10f);
            lblWebError.Visible = false;
            pnlWeb.Controls.Add(lblWebError);

            lnkWebExternal = new LinkLabel();
            lnkWebExternal.Text = "用默认浏览器打开豆包";
            lnkWebExternal.AutoSize = true;
            lnkWebExternal.LinkColor = Accent;
            lnkWebExternal.ActiveLinkColor = Color.White;
            lnkWebExternal.Font = new Font("Microsoft YaHei UI", 10f);
            lnkWebExternal.Location = new Point(206, 384);
            lnkWebExternal.Visible = false;
            lnkWebExternal.LinkClicked += delegate { OpenUrl(DoubaoBrowserUrl); };
            pnlWeb.Controls.Add(lnkWebExternal);
        }

        // ---------------------------------------------------------------- actions

        private bool HasProviderConfig(string provider)
        {
            AiSettings a = AppConfig.Current.Ai ?? new AiSettings();
            if (provider == "custom") return !string.IsNullOrEmpty((a.CustomUrl ?? "").Trim());
            return !string.IsNullOrEmpty((a.OpenRouterKey ?? "").Trim());
        }

        private void EnterChatDirect()
        {
            AiSettings a = AppConfig.Current.Ai ?? (AppConfig.Current.Ai = new AiSettings());
            a.Provider = _provider;
            AppConfig.Save();
            if (_history.Count == 0) NewChat();
            ShowScreen(AiScreen.Chat);
        }

        private void ShowSetup()
        {
            Config c = AppConfig.Current;
            AiSettings a = c.Ai ?? (c.Ai = new AiSettings());
            if (_provider == "custom")
            {
                lblSetupTitle.Text = "自定义网址";
                lblSetupUrlCaption.Visible = true;
                txtSetupUrl.Visible = true;
                txtSetupUrl.Text = string.IsNullOrEmpty(a.CustomUrl) ? "https://api.openai.com/v1" : a.CustomUrl;
                txtSetupKey.Text = a.CustomKey ?? "";
                txtSetupModel.Text = string.IsNullOrEmpty(a.CustomModel) ? "gpt-4o-mini" : a.CustomModel;
                lnkConsole.Visible = false;
                lblSetupKeyCaption.Top = 152;
                txtSetupKey.Top = 174;
                lblSetupModelCaption.Top = 212;
                txtSetupModel.Top = 234;
            }
            else
            {
                lblSetupTitle.Text = "OpenRouter";
                lblSetupUrlCaption.Visible = false;
                txtSetupUrl.Visible = false;
                txtSetupKey.Text = a.OpenRouterKey ?? "";
                txtSetupModel.Text = string.IsNullOrEmpty(a.OpenRouterModel) ? "openai/gpt-4o-mini" : a.OpenRouterModel;
                lnkConsole.Visible = true;
                lblSetupKeyCaption.Top = 92;
                txtSetupKey.Top = 114;
                lblSetupModelCaption.Top = 152;
                txtSetupModel.Top = 174;
            }
            ShowScreen(AiScreen.Setup);
            ActiveControl = _provider == "custom" ? (Control)txtSetupUrl : (Control)txtSetupKey;
        }

        private void StartChat()
        {
            Config c = AppConfig.Current;
            AiSettings a = c.Ai ?? (c.Ai = new AiSettings());
            a.Provider = _provider;
            if (_provider == "custom")
            {
                a.CustomUrl = txtSetupUrl.Text.Trim();
                a.CustomKey = txtSetupKey.Text.Trim();
                a.CustomModel = txtSetupModel.Text.Trim();
                if (string.IsNullOrEmpty(a.CustomUrl))
                {
                    MessageBox.Show(this, "请填写接口地址。", "AI 问答", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }
            else
            {
                a.OpenRouterKey = txtSetupKey.Text.Trim();
                a.OpenRouterModel = txtSetupModel.Text.Trim();
                if (string.IsNullOrEmpty(a.OpenRouterKey))
                {
                    MessageBox.Show(this, "请填写 OpenRouter 的 API Key。\n可点击下方链接打开 OpenRouter Keys 页面创建。", "AI 问答", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }
            if (string.IsNullOrEmpty(txtSetupModel.Text.Trim()))
            {
                MessageBox.Show(this, "请填写模型名称。", "AI 问答", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            AppConfig.Save();
            if (_history.Count == 0) NewChat();
            ShowScreen(AiScreen.Chat);
        }

        private void NewChat()
        {
            if (_busy) return;
            _history.Clear();
            rtbChat.Clear();
            AppendSystemLine("已开始新对话。");
            lblChatStatus.Text = "Enter 发送 · Shift+Enter 换行";
        }

        private void SendQuestion()
        {
            if (_busy) return;
            string q = (txtAsk.Text ?? "").Trim();
            if (q.Length == 0) return;
            if (_history.Count == 0) rtbChat.Clear();

            txtAsk.Text = "";
            AppendBubble("你", q, Accent);
            _history.Add(new AiMessage("user", q));
            TrimHistory();

            string endpoint, key, model;
            AiSettings a = AppConfig.Current.Ai;
            if (_provider == "custom")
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
            messages.Add(new AiMessage("system", SystemPrompt));
            messages.AddRange(_history);

            _busy = true;
            btnSend.Enabled = false;
            txtAsk.Enabled = false;
            lblChatStatus.Text = "正在思考…";

            ThreadPool.QueueUserWorkItem(delegate
            {
                string answer = null;
                string error = null;
                try { answer = AiClient.Ask(endpoint, key, model, messages, 90000); }
                catch (Exception ex) { error = ex.Message; }
                try
                {
                    if (IsDisposed) return;
                    BeginInvoke((Action)delegate
                    {
                        _busy = false;
                        if (!IsDisposed)
                        {
                            btnSend.Enabled = true;
                            txtAsk.Enabled = true;
                            txtAsk.Focus();
                        }
                        string avatar = (_provider == "openrouter") ? AvatarOpenRouterHex : AvatarGenericHex;
                        string who = (_provider == "openrouter") ? "OpenRouter" : "AI";
                        if (error != null)
                        {
                            AppendBubble("错误", error, Color.FromArgb(240, 150, 150), avatar);
                            lblChatStatus.Text = "请求失败，可修改后重试";
                        }
                        else
                        {
                            string text = (answer ?? "").Trim();
                            if (text.Length == 0) text = "（没有返回内容）";
                            _history.Add(new AiMessage("assistant", text));
                            TrimHistory();
                            AppendBubble(who, text, TextMain, avatar);
                            lblChatStatus.Text = "完成 · Enter 继续提问";
                        }
                    });
                }
                catch { }
            });
        }

        private void TrimHistory()
        {
            while (_history.Count > 16) _history.RemoveAt(0);
        }

        private void AppendSystemLine(string text)
        {
            rtbChat.SelectionStart = rtbChat.TextLength;
            rtbChat.SelectionLength = 0;
            rtbChat.SelectionColor = TextMuted;
            rtbChat.SelectionFont = new Font(rtbChat.Font, FontStyle.Regular);
            rtbChat.AppendText(text + "\n\n");
        }

        // Small provider avatars (20x20 PNG) embedded as RTF hex for the chat transcript.
        private const string AvatarOpenRouterHex = "89504e470d0a1a0a0000000d49484452000000140000001408060000008d891d0d000000017352474200aece1ce90000000467414d410000b18f0bfc6105000000097048597300000ec300000ec301c76fa8640000010549444154384f635053d3fa4f4dcc802e40291e351082434323ff1f3f7eeaffbb771ffffff9f30f2fdeb469eb7f2b2b3bdc064e9c38054313217cf6ec79ec06969757a228aaad6df89f9494fa7ffefc85ffbf7efd8e61103206a943315057d710eec59d3bf7600d067c86821c83622048034cd2d1d115c340105eb3663d864130ece717846a20c87b2089172f5e611884ae061d832c82a9811b080a03980290f7d10d03e1193366a318044a09204b90d5c00d343131872b04c534ba61a0a401723d2e97611808c2a0d84436146409481c14beb76fdfc5f02a3643510c0479f5ca956b189a0861ac61886c287a5811836161896120328e8e8e271ac38207af81e4e0c16f2000f8d76ced1bbb57040000000049454e44ae426082";
        private const string AvatarGenericHex = "89504e470d0a1a0a0000000d49484452000000140000001408060000008d891d0d000000017352474200aece1ce90000000467414d410000b18f0bfc6105000000097048597300000ec300000ec301c76fa8640000018249444154384fad94bf4b026118c7fd6b240d4b12c512a904fb25923508815343d4104412141404d220b4b93504ae6d0e4e4d2d81e4d2d274938338dde2e4f48def9be7ddfb3ee7a9d0c167b87bdee773eff33e774f281c8ee23f09990f4c9613db886f9627c45279b1662ee15aae82bdbb77949e2dc1c1fd0752c54b91e32b8cc492d83a7b11123ff2576f88ae66a60b192c3c7e8ac4208a4fdfda3168c2dcc5ab489887dd9bb61426f7cfc5c245d8283fe842ff5207e882d708ade6f8597b08d836aac65a963e11f20ca46c9c8c11fa36d0eff40285841e254cec9c8a20695800ac01aa9d912b0910f2d894305dba1641a7dc6edb42a969a3ef941d20cc9cd4fe84be0d5112fd52650708b931258c678f44502bd3537e907065bde076995d72833db4bc8d20aa414334a6080feb3f588ac45d21eb37dfb808fc5db5ef90f669c36016c5da979a019a90f00cb8753361169c4c8e434c1b3688e3c94cf2833bf3ca7c8584e5672b7521f0c23373ca9c29f4c2299d3ebe554de300e03d5f68ae73f80566aaa62b028dcc6c0000000049454e44ae426082";

        private void AppendAvatar(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return;
            IDataObject oldClip = null;
            try
            {
                try { oldClip = Clipboard.GetDataObject(); } catch { oldClip = null; }
                byte[] bytes = HexToBytes(hex);
                using (MemoryStream ms = new MemoryStream(bytes))
                using (Image img = Image.FromStream(ms))
                using (Bitmap bmp = new Bitmap(img))
                {
                    try { Clipboard.SetImage(bmp); } catch { }
                    rtbChat.SelectionStart = rtbChat.TextLength;
                    rtbChat.SelectionLength = 0;
                    bool wasReadOnly = rtbChat.ReadOnly;
                    rtbChat.ReadOnly = false;
                    rtbChat.Paste();
                    rtbChat.ReadOnly = wasReadOnly;
                }
            }
            catch { }
            finally
            {
                try
                {
                    if (oldClip != null) Clipboard.SetDataObject(oldClip, true);
                    else Clipboard.Clear();
                }
                catch { }
            }
        }

        private static byte[] HexToBytes(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return new byte[0];
            int len = hex.Length / 2;
            byte[] bytes = new byte[len];
            for (int i = 0; i < len; i++)
                bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            return bytes;
        }

        private void AppendBubble(string who, string text, Color color)
        {
            AppendBubble(who, text, color, null);
        }

        private void AppendBubble(string who, string text, Color color, string avatarHex)
        {
            rtbChat.SelectionStart = rtbChat.TextLength;
            rtbChat.SelectionLength = 0;
            if (!string.IsNullOrEmpty(avatarHex))
            {
                AppendAvatar(avatarHex);
                rtbChat.SelectionStart = rtbChat.TextLength;
                rtbChat.SelectionLength = 0;
                rtbChat.SelectionColor = color;
                rtbChat.SelectionFont = new Font(rtbChat.Font, FontStyle.Bold);
                rtbChat.AppendText(" " + who + "\n");
            }
            else
            {
                rtbChat.SelectionColor = color;
                rtbChat.SelectionFont = new Font(rtbChat.Font, FontStyle.Bold);
                rtbChat.AppendText(who + "\n");
            }
            rtbChat.SelectionStart = rtbChat.TextLength;
            rtbChat.SelectionLength = 0;
            rtbChat.SelectionColor = TextMain;
            rtbChat.SelectionFont = new Font(rtbChat.Font, FontStyle.Regular);
            rtbChat.AppendText(text + "\n\n");
            rtbChat.SelectionStart = rtbChat.TextLength;
            rtbChat.ScrollToCaret();
        }

        // Opens Doubao inside the window using a WebView2 control (the modern equivalent of an
        // embedded iframe). The first use creates the browser environment under the data folder.
        private async void ShowDoubao()
        {
            ShowScreen(AiScreen.Web);
            if (_webReady)
            {
                webView.Visible = true;
                lblWebLoading.Visible = false;
                lblWebError.Visible = false;
                lnkWebExternal.Visible = false;
                return;
            }
            if (_webInitStarted) return;
            _webInitStarted = true;
            ShowWebLoading();
            try
            {
                string userData = Path.Combine(AppPaths.DataDir, "WebView2");
                Directory.CreateDirectory(userData);
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, userData, null);
                if (IsDisposed) return;
                await webView.EnsureCoreWebView2Async(env);
                if (IsDisposed) return;

                CoreWebView2 core = webView.CoreWebView2;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = true;
                core.Settings.IsZoomControlEnabled = true;
                core.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs e)
                {
                    try
                    {
                        e.Handled = true;
                        string uri = e.Uri ?? "";
                        if (uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                            uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                            core.Navigate(uri);
                        else if (uri.Length > 0 && !uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
                            OpenUrl(uri);
                    }
                    catch { }
                };

                _webReady = true;
                webView.Visible = true;
                lblWebLoading.Visible = false;
                core.Navigate(DoubaoUrl);
                Log.Write("AI: Doubao embedded (WebView2 " + env.BrowserVersionString + ")");
            }
            catch (Exception ex)
            {
                Log.Write("AI WebView2 init failed: " + ex.Message);
                _webInitStarted = false;
                ShowWebError("无法加载内置网页：" + ex.Message);
            }
        }

        private void ReloadDoubao()
        {
            if (_webReady)
            {
                try
                {
                    webView.Visible = true;
                    lblWebError.Visible = false;
                    lnkWebExternal.Visible = false;
                    webView.Reload();
                }
                catch { }
            }
            else if (!_webInitStarted)
            {
                ShowDoubao();
            }
        }

        private void ShowWebLoading()
        {
            webView.Visible = false;
            lblWebError.Visible = false;
            lnkWebExternal.Visible = false;
            lblWebLoading.Visible = true;
            lblWebLoading.BringToFront();
        }

        private void ShowWebError(string message)
        {
            webView.Visible = false;
            lblWebLoading.Visible = false;
            lblWebError.Text = message + "\r\n\r\n可点击下方链接改用默认浏览器打开。";
            lblWebError.Visible = true;
            lnkWebExternal.Visible = true;
            lblWebError.BringToFront();
            lnkWebExternal.BringToFront();
        }

        private void OpenUrl(string url)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(url);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开网页：" + ex.Message, "AI 问答", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ---------------------------------------------------------------- control helpers

        private Label MakeLabel(string text, int x, int y, float size, bool bold, Color color)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Location = new Point(x, y);
            l.ForeColor = color;
            l.Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
            _buildHost.Controls.Add(l);
            return l;
        }

        private TextBox MakeInput(bool password, int y, int width)
        {
            TextBox t = new TextBox();
            t.Location = new Point(26, y);
            t.Size = new Size(width, 26);
            t.BackColor = Color.FromArgb(40, 40, 45);
            t.ForeColor = TextMain;
            t.BorderStyle = BorderStyle.FixedSingle;
            t.Font = new Font("Microsoft YaHei UI", 10f);
            if (password)
            {
                t.PasswordChar = '●';
                t.ImeMode = ImeMode.Disable; // keys never contain IME composition
            }
            _buildHost.Controls.Add(t);
            return t;
        }

        private Button MakeButton(string text, int x, int y, int w, bool accent)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, 36);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = accent ? 0 : 1;
            b.FlatAppearance.BorderColor = Border;
            b.BackColor = accent ? Accent : Color.FromArgb(52, 52, 58);
            b.ForeColor = accent ? AccentText : TextMain;
            b.Font = new Font("Microsoft YaHei UI", 9.5f, accent ? FontStyle.Bold : FontStyle.Regular);
            b.Cursor = Cursors.Hand;
            return b;
        }

        private Button MakeCard(string title, string subtitle, int x, int y)
        {
            Button b = new Button();
            b.Text = title + "\r\n" + subtitle;
            b.TextAlign = ContentAlignment.MiddleLeft;
            b.Padding = new Padding(16, 0, 12, 0);
            b.Location = new Point(x, y);
            b.Size = new Size(508, 88);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = Border;
            b.BackColor = Card;
            b.ForeColor = TextMain;
            b.Font = new Font("Microsoft YaHei UI", 10f);
            b.Cursor = Cursors.Hand;
            b.MouseEnter += delegate { b.BackColor = CardHover; };
            b.MouseLeave += delegate { b.BackColor = Card; };
            _buildHost.Controls.Add(b);
            return b;
        }
    }
}
