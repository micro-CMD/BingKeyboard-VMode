using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BingVModeInstaller
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            try
            {
                bool uninstall = false;
                foreach (string a in args)
                    if (string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "/uninstall", StringComparison.OrdinalIgnoreCase))
                        uninstall = true;

                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BingKeyboardVMode");
                string exe = Path.Combine(dir, "VModeHost.exe");
                string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
                string valueName = "BingKeyboardVMode";
                string startup = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Bing V 模式.lnk");
                string startMenu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "Bing V 模式设置.lnk");

                KillRunning();

                if (uninstall)
                {
                    try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(runKey, true)) { if (k != null) k.DeleteValue(valueName, false); } } catch { }
                    TryDelete(startup);
                    TryDelete(startMenu);
                    TryDeleteDir(dir);
                    MessageBox.Show("Bing V 模式扩展已卸载。", "Bing V 模式", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Directory.CreateDirectory(dir);
                ExtractPayload(dir);

                string cmd = "\"" + exe + "\" --tray";
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(runKey))
                {
                    if (k != null) k.SetValue(valueName, cmd);
                }

                CreateShortcut(startup, exe, "--tray", "Bing Keyboard V 模式扩展");
                CreateShortcut(startMenu, exe, "--settings", "打开 Bing V 模式设置");

                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = exe,
                        Arguments = "--tray",
                        WorkingDirectory = dir,
                        UseShellExecute = false
                    });
                }
                catch (Exception ex)
                {
                    MessageBox.Show("已安装，但启动失败：\n" + ex.Message + "\n\n你可以稍后手动运行：\n" + exe, "Bing V 模式", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                MessageBox.Show(
                    "安装完成，Bing V 模式扩展已启动。\n\n" +
                    "使用方法：\n" +
                    "1. 切换到 Bing 输入法中文模式\n" +
                    "2. 按 v 打开 V 面板\n" +
                    "3. 按 8 打开设置，设置里可退出扩展\n\n" +
                    "安装目录：\n" + dir,
                    "Bing V 模式", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("安装失败：\n" + ex, "Bing V 模式", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        static void ExtractPayload(string dir)
        {
            // Preferred: single embedded payload.zip containing the full dist (exe+dlls+data/*).
            Stream zip = GetResource("payload.zip");
            if (zip != null)
            {
                string tmp = Path.Combine(Path.GetTempPath(), "BingVMode_payload_" + Guid.NewGuid().ToString("N") + ".zip");
                try
                {
                    using (zip)
                    using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                        zip.CopyTo(fs);
                    using (ZipArchive za = ZipFile.OpenRead(tmp))
                    {
                        foreach (ZipArchiveEntry entry in za.Entries)
                        {
                            if (string.IsNullOrEmpty(entry.Name))
                            {
                                Directory.CreateDirectory(Path.Combine(dir, entry.FullName));
                                continue;
                            }
                            string outPath = Path.Combine(dir, entry.FullName);
                            string parent = Path.GetDirectoryName(outPath);
                            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                            entry.ExtractToFile(outPath, true);
                        }
                    }
                }
                finally { TryDelete(tmp); }
                return;
            }

            // Backward compat: individual embedded files.
            foreach (string n in new string[] { "VModeHost.exe", "VModeUi.exe", "flutter_windows.dll", "desktop_webview_window_plugin.dll", "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll", "WebView2Loader.dll" })
            {
                Stream s = GetResource(n);
                if (s == null) continue;
                using (s)
                using (FileStream fs = new FileStream(Path.Combine(dir, n), FileMode.Create, FileAccess.Write, FileShare.None))
                    s.CopyTo(fs);
            }
        }

        static Stream GetResource(string name)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            Stream s = asm.GetManifestResourceStream(name);
            if (s != null) return s;
            foreach (string rn in asm.GetManifestResourceNames())
            {
                if (string.Equals(rn, name, StringComparison.OrdinalIgnoreCase) || rn.EndsWith("." + name, StringComparison.OrdinalIgnoreCase))
                    return asm.GetManifestResourceStream(rn);
            }
            return null;
        }

        static void KillRunning()
        {
            foreach (string name in new string[] { "VModeHost", "VModeUi" })
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName(name))
                    {
                        try { p.Kill(); p.WaitForExit(3000); } catch { }
                        try { p.Dispose(); } catch { }
                    }
                }
                catch { }
            }
            System.Threading.Thread.Sleep(400);
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        static void TryDeleteDir(string path)
        {
            try
            {
                if (!Directory.Exists(path)) return;
                Directory.Delete(path, true);
            }
            catch
            {
                // Fallback: best-effort delete payload files only.
                try
                {
                    foreach (string f in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
                    {
                        string n = Path.GetFileName(f);
                        if (IsPayloadName(n) || string.Equals(n, "host.log", StringComparison.OrdinalIgnoreCase) || f.IndexOf("\\data\\", StringComparison.OrdinalIgnoreCase) >= 0)
                            try { File.Delete(f); } catch { }
                    }
                }
                catch { }
            }
        }

        static bool IsPayloadName(string name)
        {
            string[] names = { "VModeHost.exe", "VModeUi.exe", "flutter_windows.dll", "desktop_webview_window_plugin.dll", "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll", "WebView2Loader.dll" };
            foreach (string n in names) if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static void CreateShortcut(string lnkPath, string target, string arguments, string description)
        {
            try
            {
                string dir = Path.GetDirectoryName(lnkPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(t);
                object shortcut = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type st = shortcut.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { target });
                st.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { Path.GetDirectoryName(target) });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { target + ",0" });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
                Marshal.FinalReleaseComObject(shortcut);
                Marshal.FinalReleaseComObject(shell);
            }
            catch { }
        }
    }
}
