using System;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace BingVMode
{
    public class CmdForm : Form
    {
        private TextBox txtCmd;
        private RichTextBox rtbOut;
        private Button btnRun, btnStop, btnClear;
        private RadioButton rbPs, rbCmd;
        private Label lblStatus;
        private Process _proc;
        private volatile bool _running;
        private readonly object _procLock = new object();

        public CmdForm()
        {
            Text = "Bing V 模式 · 命令执行";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimumSize = new Size(640, 420);
            Size = new Size(760, 520);
            BackColor = Color.FromArgb(32, 32, 36);
            ForeColor = Color.FromArgb(240, 240, 245);
            Font = new Font("Microsoft YaHei UI", 9.5f);
            ShowInTaskbar = false;
            KeyPreview = true;

            Label title = new Label();
            title.Text = "命令执行";
            title.Font = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold);
            title.ForeColor = Color.White;
            title.AutoSize = true;
            title.Location = new Point(16, 14);
            Controls.Add(title);

            rbPs = new RadioButton();
            rbPs.Text = "PowerShell";
            rbPs.ForeColor = Color.FromArgb(220, 220, 225);
            rbPs.Location = new Point(140, 20);
            rbPs.AutoSize = true;
            rbPs.Checked = true;
            Controls.Add(rbPs);

            rbCmd = new RadioButton();
            rbCmd.Text = "CMD";
            rbCmd.ForeColor = Color.FromArgb(220, 220, 225);
            rbCmd.Location = new Point(250, 20);
            rbCmd.AutoSize = true;
            Controls.Add(rbCmd);

            Label lbl = new Label();
            lbl.Text = "命令（Enter 执行，Shift+Enter 换行）";
            lbl.ForeColor = Color.FromArgb(154, 154, 164);
            lbl.AutoSize = true;
            lbl.Location = new Point(18, 52);
            Controls.Add(lbl);

            txtCmd = new TextBox();
            txtCmd.Location = new Point(18, 74);
            txtCmd.Size = new Size(620, 56);
            txtCmd.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            txtCmd.Multiline = true;
            txtCmd.ScrollBars = ScrollBars.Vertical;
            txtCmd.BackColor = Color.FromArgb(45, 45, 50);
            txtCmd.ForeColor = Color.FromArgb(240, 240, 245);
            txtCmd.BorderStyle = BorderStyle.FixedSingle;
            txtCmd.Font = new Font("Consolas", 10.5f);
            txtCmd.AcceptsReturn = true;
            txtCmd.KeyDown += TxtCmd_KeyDown;
            Controls.Add(txtCmd);

            btnRun = MakeButton("运行", 648, 74, 86, true);
            btnRun.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnRun.Click += delegate { RunCommand(); };
            Controls.Add(btnRun);

            btnStop = MakeButton("停止", 648, 110, 86, false);
            btnStop.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnStop.Enabled = false;
            btnStop.Click += delegate { StopCommand(); };
            Controls.Add(btnStop);

            btnClear = MakeButton("清空输出", 648, 146, 86, false);
            btnClear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClear.Click += delegate { rtbOut.Clear(); };
            Controls.Add(btnClear);

            rtbOut = new RichTextBox();
            rtbOut.Location = new Point(18, 146);
            rtbOut.Size = new Size(620, 300);
            rtbOut.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            rtbOut.BackColor = Color.FromArgb(20, 20, 22);
            rtbOut.ForeColor = Color.FromArgb(220, 220, 225);
            rtbOut.BorderStyle = BorderStyle.FixedSingle;
            rtbOut.ReadOnly = true;
            rtbOut.Font = new Font("Consolas", 10f);
            rtbOut.WordWrap = false;
            rtbOut.ScrollBars = RichTextBoxScrollBars.Both;
            Controls.Add(rtbOut);

            lblStatus = new Label();
            lblStatus.Text = "就绪。命令在本机执行，请谨慎运行。";
            lblStatus.ForeColor = Color.FromArgb(154, 154, 164);
            lblStatus.AutoSize = false;
            lblStatus.Location = new Point(18, 456);
            lblStatus.Size = new Size(716, 20);
            lblStatus.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(lblStatus);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { txtCmd.Focus(); } catch { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            StopCommand();
            base.OnFormClosed(e);
        }

        private void TxtCmd_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && !e.Shift)
            {
                e.SuppressKeyPress = true;
                RunCommand();
            }
        }

        private Button MakeButton(string text, int x, int y, int w, bool primary)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, 30);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = primary ? 0 : 1;
            b.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 96);
            b.BackColor = primary ? Color.FromArgb(61, 123, 237) : Color.FromArgb(52, 52, 58);
            b.ForeColor = Color.White;
            b.Font = new Font("Microsoft YaHei UI", 9.5f, primary ? FontStyle.Bold : FontStyle.Regular);
            return b;
        }

        private void RunCommand()
        {
            if (_running) return;
            string cmd = (txtCmd.Text ?? "").Trim();
            if (cmd.Length == 0) return;

            bool ps = rbPs.Checked;
            AppendOutput((ps ? "PS> " : "CMD> ") + cmd + "\r\n", Color.FromArgb(140, 194, 255));
            lblStatus.Text = "运行中...";
            btnRun.Enabled = false;
            btnStop.Enabled = true;
            _running = true;

            ThreadPool.QueueUserWorkItem(delegate
            {
                int exitCode = -1;
                string err = null;
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    if (ps)
                    {
                        psi.FileName = "powershell.exe";
                        psi.Arguments = "-NoLogo -NoProfile -ExecutionPolicy Bypass -Command " + QuoteForCmd(cmd);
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
                    psi.StandardOutputEncoding = Encoding.GetEncoding(936);
                    psi.StandardErrorEncoding = Encoding.GetEncoding(936);
                    psi.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

                    Process p = new Process();
                    p.StartInfo = psi;
                    p.EnableRaisingEvents = true;
                    lock (_procLock) { _proc = p; }
                    p.Start();

                    Thread outT = new Thread(delegate() { ReadStream(p.StandardOutput, false); });
                    Thread errT = new Thread(delegate() { ReadStream(p.StandardError, true); });
                    outT.IsBackground = true; errT.IsBackground = true;
                    outT.Start(); errT.Start();
                    p.WaitForExit();
                    outT.Join();
                    errT.Join();
                    exitCode = p.ExitCode;
                }
                catch (Exception ex)
                {
                    err = ex.Message;
                }
                finally
                {
                    lock (_procLock) { _proc = null; }
                }

                try
                {
                    BeginInvoke((Action)delegate
                    {
                        _running = false;
                        btnRun.Enabled = true;
                        btnStop.Enabled = false;
                        if (err != null)
                        {
                            AppendOutput("[错误] " + err + "\r\n", Color.FromArgb(240, 150, 150));
                            lblStatus.Text = "执行失败。";
                        }
                        else
                        {
                            AppendOutput("[退出码 " + exitCode + "]\r\n\r\n", Color.FromArgb(154, 154, 164));
                            lblStatus.Text = "完成，退出码 " + exitCode + "。";
                        }
                    });
                }
                catch { }
            });
        }

        private void ReadStream(System.IO.StreamReader reader, bool isErr)
        {
            try
            {
                char[] buf = new char[2048];
                int n;
                while ((n = reader.Read(buf, 0, buf.Length)) > 0)
                {
                    string text = new string(buf, 0, n);
                    Color c = isErr ? Color.FromArgb(255, 190, 120) : Color.FromArgb(220, 220, 225);
                    try { BeginInvoke((Action)delegate { AppendOutput(text, c); }); } catch { break; }
                }
            }
            catch { }
        }

        private void StopCommand()
        {
            try
            {
                Process p;
                lock (_procLock) { p = _proc; }
                if (p != null)
                {
                    try { p.Kill(); } catch { }
                }
            }
            catch { }
        }

        private void AppendOutput(string text, Color color)
        {
            if (IsDisposed) return;
            rtbOut.SelectionStart = rtbOut.TextLength;
            rtbOut.SelectionLength = 0;
            rtbOut.SelectionColor = color;
            rtbOut.AppendText(text);
            rtbOut.SelectionStart = rtbOut.TextLength;
            rtbOut.ScrollToCaret();
        }

        private static string QuoteForCmd(string s)
        {
            // Wrap for cmd.exe -Command argument: use double quotes and escape inner quotes.
            if (s == null) return "\"\"";
            return "\"" + s.Replace("\"", "\\\"") + "\"";
        }
    }
}
