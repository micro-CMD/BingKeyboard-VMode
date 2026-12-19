using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BingVMode
{
    public static class AutoStartManager
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "BingKeyboardVMode";
        private const string StartupShortcutName = "Bing V 模式.lnk";

        public static string StartupShortcutPath
        {
            get
            {
                try { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), StartupShortcutName); }
                catch { return ""; }
            }
        }

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (k != null)
                    {
                        object v = k.GetValue(ValueName);
                        if (v != null && v.ToString().Length > 0) return true;
                    }
                }
            }
            catch { }
            try
            {
                string sc = StartupShortcutPath;
                return sc.Length > 0 && System.IO.File.Exists(sc);
            }
            catch { return false; }
        }

        public static void SetEnabled(bool enabled)
        {
            // 1) HKCU Run entry (primary).
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (k != null)
                    {
                        if (enabled)
                            k.SetValue(ValueName, "\"" + AppPaths.ExePath + "\" --tray");
                        else
                            k.DeleteValue(ValueName, false);
                    }
                }
            }
            catch (Exception ex) { Log.Write("AutoStartManager.Run: " + ex.Message); }

            // 2) Startup folder shortcut (backup, independent of the Run entry).
            try
            {
                string sc = StartupShortcutPath;
                if (sc.Length > 0)
                {
                    if (enabled) CreateStartupShortcut(sc, AppPaths.ExePath, "--tray");
                    else if (System.IO.File.Exists(sc)) System.IO.File.Delete(sc);
                }
            }
            catch (Exception ex) { Log.Write("AutoStartManager.StartupFolder: " + ex.Message); }
        }

        private static void CreateStartupShortcut(string shortcutPath, string target, string args)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            object shell = Activator.CreateInstance(shellType);
            object sc = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
            Type scType = sc.GetType();
            scType.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { target });
            scType.InvokeMember("Arguments", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { args });
            scType.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { AppPaths.DataDir });
            scType.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { "Bing V 模式扩展（开机自启动）" });
            scType.InvokeMember("WindowStyle", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { 7 });
            scType.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
        }
    }

    public class SettingsForm : Form
    {
        private CheckBox chkEnabled, chkAuto, chkRmb, chkExpr;
        private TextBox txtRates, txtPhrases;
        private Label lblStatus;
        public Action OnExit;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public SettingsForm()
        {
            Text = "Bing V 模式设置";
            ClientSize = new Size(548, 624);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Color.FromArgb(28, 28, 31);
            ForeColor = Color.FromArgb(244, 244, 247);
            Font = new Font("Microsoft YaHei UI", 9.5f);
            ShowInTaskbar = true;

            Label title = new Label();
            title.Text = "Bing Keyboard · V 模式扩展";
            title.Font = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold);
            title.ForeColor = Color.White;
            title.AutoSize = true;
            title.Location = new Point(24, 18);
            Controls.Add(title);

            Label sub = new Label();
            sub.Text = "保留 Bing 输入法的界面与主体，在 Bing 中文模式下输入 v 呼出增强 V 面板。";
            sub.ForeColor = Color.FromArgb(154, 154, 164);
            sub.AutoSize = true;
            sub.Location = new Point(26, 56);
            Controls.Add(sub);

            chkEnabled = MakeCheck("启用 V 模式（接管 Bing 输入法中文模式下的 v 键）", 26, 92);
            chkAuto = MakeCheck("开机自动启动（当前用户登录后自动运行）", 26, 124);
            chkRmb = MakeCheck("计算结果显示人民币大写与中文读法", 26, 156);
            chkExpr = MakeCheck("显示完整算式、辅助换算与进制候选", 26, 188);

            Label lr = MakeLabel("自定义汇率（每行一条，格式 USD=7.20，表示 1 美元 = 7.20 人民币；CNY 固定为 1）", 26, 232);
            txtRates = MakeBox(26, 256, 496, 112);
            txtRates.Font = new Font("Consolas", 10f);

            Label lp = MakeLabel("常用语（每行一条，在 V 面板按 3 打开）", 26, 384);
            txtPhrases = MakeBox(26, 408, 496, 130);

            LinkLabel link = new LinkLabel();
            link.Text = "打开数据目录";
            link.LinkColor = Color.FromArgb(140, 194, 255);
            link.ActiveLinkColor = Color.White;
            link.AutoSize = true;
            link.Location = new Point(26, 580);
            link.LinkClicked += delegate { try { System.Diagnostics.Process.Start("explorer.exe", AppPaths.DataDir); } catch { } };
            Controls.Add(link);

            LinkLabel linkExit = new LinkLabel();
            linkExit.Text = "退出扩展";
            linkExit.LinkColor = Color.FromArgb(154, 154, 164);
            linkExit.ActiveLinkColor = Color.White;
            linkExit.AutoSize = true;
            linkExit.Location = new Point(136, 580);
            linkExit.LinkClicked += delegate { if (OnExit != null) OnExit(); };
            Controls.Add(linkExit);

            lblStatus = new Label();
            lblStatus.Text = "";
            lblStatus.ForeColor = Color.FromArgb(76, 201, 132);
            lblStatus.AutoSize = true;
            lblStatus.Location = new Point(26, 546);
            Controls.Add(lblStatus);

            Button btnClose = MakeButton("关闭", 288, 568, 78);
            btnClose.Click += delegate { Close(); };
            Controls.Add(btnClose);

            Button btnSave = MakeButton("保存并应用", 376, 568, 148);
            btnSave.BackColor = Color.FromArgb(48, 126, 235);
            btnSave.ForeColor = Color.White;
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += delegate { SaveSettings(); };
            Controls.Add(btnSave);

            LoadFromConfig();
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

        private CheckBox MakeCheck(string text, int x, int y)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.AutoSize = true;
            c.Location = new Point(x, y);
            c.ForeColor = Color.FromArgb(232, 232, 236);
            Controls.Add(c);
            return c;
        }

        private Label MakeLabel(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.ForeColor = Color.FromArgb(185, 185, 195);
            l.Font = new Font("Microsoft YaHei UI", 9f);
            l.Location = new Point(x, y);
            Controls.Add(l);
            return l;
        }

        private TextBox MakeBox(int x, int y, int w, int h)
        {
            TextBox t = new TextBox();
            t.Multiline = true;
            t.ScrollBars = ScrollBars.Vertical;
            t.WordWrap = false;
            t.Location = new Point(x, y);
            t.Size = new Size(w, h);
            t.BackColor = Color.FromArgb(40, 40, 45);
            t.ForeColor = Color.FromArgb(240, 240, 244);
            t.BorderStyle = BorderStyle.FixedSingle;
            Controls.Add(t);
            return t;
        }

        private Button MakeButton(string text, int x, int y, int w)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, 36);
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = Color.FromArgb(52, 52, 58);
            b.ForeColor = Color.FromArgb(240, 240, 244);
            b.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
            b.Cursor = Cursors.Hand;
            return b;
        }

        private void LoadFromConfig()
        {
            Config c = AppConfig.Current;
            chkEnabled.Checked = c.Enabled;
            chkAuto.Checked = c.AutoStart;
            chkRmb.Checked = c.ShowRmb;
            chkExpr.Checked = c.ShowExpr;

            StringBuilder sb = new StringBuilder();
            List<string> codes = new List<string>(c.Rates.Keys);
            codes.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (string code in codes)
            {
                if (string.Equals(code, "CNY", StringComparison.OrdinalIgnoreCase)) continue;
                sb.AppendLine(code.ToUpperInvariant() + "=" + c.Rates[code].ToString("0.##########", CultureInfo.InvariantCulture));
            }
            txtRates.Text = sb.ToString();

            StringBuilder pb = new StringBuilder();
            foreach (string p in c.Phrases) pb.AppendLine(p);
            txtPhrases.Text = pb.ToString();
        }

        private void SaveSettings()
        {
            Config c = AppConfig.Current;
            c.Enabled = chkEnabled.Checked;
            c.AutoStart = chkAuto.Checked;
            c.ShowRmb = chkRmb.Checked;
            c.ShowExpr = chkExpr.Checked;

            Dictionary<string, double> rates = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            rates["CNY"] = 1.0;
            string[] lines = txtRates.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) eq = line.IndexOf('：');
                if (eq <= 0) eq = line.IndexOf(':');
                if (eq <= 0) continue;
                string code = line.Substring(0, eq).Trim().ToUpperInvariant();
                string num = line.Substring(eq + 1).Trim();
                double v;
                if (code.Length == 0) continue;
                if (!double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                if (v <= 0) continue;
                rates[code] = v;
            }
            c.Rates = rates;

            List<string> phrases = new List<string>();
            string[] plines = txtPhrases.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (string raw in plines)
            {
                string p = raw.Trim();
                if (p.Length > 0) phrases.Add(p);
            }
            c.Phrases = phrases;

            AppConfig.Save();
            AutoStartManager.SetEnabled(c.AutoStart);
            lblStatus.Text = "已保存并立即生效 ✓";
            Log.Write("Settings saved: Enabled=" + c.Enabled + " AutoStart=" + c.AutoStart + " rates=" + c.Rates.Count + " phrases=" + c.Phrases.Count);
        }
    }
}
