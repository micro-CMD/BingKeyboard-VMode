using System;
using System.Threading;
using System.Windows.Automation;

namespace BingVMode
{
    public static class ImeWatcher
    {
        public static volatile bool IsBingChinese = false;
        public static volatile bool IsBing = false;
        public static volatile bool IsChineseMode = false;
        public static volatile string ImeName = "";
        public static volatile string RawInfo = "";
        private static Thread _thread;
        private static string _lastLogged = "";

        public static void Start()
        {
            if (_thread != null) return;
            // Do one synchronous poll so the first key press doesn't miss Bing detection.
            try { Poll(); } catch (Exception ex) { Log.Write("ImeWatcher initial poll: " + ex.Message); }
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Name = "VModeImeWatcher";
            _thread.SetApartmentState(ApartmentState.MTA);
            _thread.Start();
        }

        private static void Loop()
        {
            while (true)
            {
                try { Poll(); }
                catch (Exception ex) { Log.Write("ImeWatcher: " + ex.Message); }
                Thread.Sleep(280);
            }
        }

        public static void Poll()
        {
            AutomationElement root = AutomationElement.RootElement;
            if (root == null) return;
            AutomationElement tray = root.FindFirst(TreeScope.Children,
                new PropertyCondition(AutomationElement.ClassNameProperty, "Shell_TrayWnd"));
            if (tray == null) return;
            AutomationElementCollection all = tray.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ClassNameProperty, "SystemTray.NormalButton"));
            bool cn = false, en = false;
            string ime = "";
            for (int i = 0; i < all.Count; i++)
            {
                string n = null;
                try { n = all[i].Current.Name; } catch { }
                if (string.IsNullOrEmpty(n)) continue;
                if (n.IndexOf("任务栏输入指示", StringComparison.Ordinal) < 0) continue;
                if (n.IndexOf("英文模式", StringComparison.Ordinal) >= 0) en = true;
                if (n.IndexOf("中文模式", StringComparison.Ordinal) >= 0) cn = true;
                if (n.IndexOf("简体中文", StringComparison.Ordinal) >= 0)
                {
                    string[] lines = n.Split(new char[] {'\r', '\n'}, StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length >= 2) ime = lines[1].Trim();
                }
            }
            if (cn && !en) IsChineseMode = true;
            else if (en && !cn) IsChineseMode = false;
            if (ime.Length > 0) ImeName = ime;
            // Bing Keyboard's taskbar profile description is "中文输入法".
            IsBing = (ImeName == "中文输入法");
            IsBingChinese = IsBing && IsChineseMode;
            RawInfo = "cn=" + cn + " en=" + en + " ime=" + ImeName + " bing=" + IsBing + " cnMode=" + IsChineseMode;
            string key = IsChineseMode + "|" + ImeName + "|" + cn + "|" + en;
            if (key != _lastLogged)
            {
                _lastLogged = key;
                Log.Write("ImeWatcher: " + RawInfo);
            }
        }
    }
}
