using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace BingVMode
{
    public class Config
    {
        public bool Enabled { get; set; }
        public bool AutoStart { get; set; }
        public bool ShowRmb { get; set; }
        public bool ShowExpr { get; set; }
        public Dictionary<string, double> Rates { get; set; }
        public List<string> Phrases { get; set; }
        public AiSettings Ai { get; set; }

        public Config()
        {
            Enabled = true;
            AutoStart = true;
            ShowRmb = true;
            ShowExpr = true;
            Rates = DefaultRates();
            Phrases = DefaultPhrases();
            Ai = new AiSettings();
        }

        public static Dictionary<string, double> DefaultRates()
        {
            Dictionary<string, double> r = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            r["CNY"] = 1.0;
            r["USD"] = 7.20;
            r["EUR"] = 7.80;
            r["JPY"] = 0.048;
            r["HKD"] = 0.92;
            r["GBP"] = 9.10;
            r["KRW"] = 0.0052;
            r["AUD"] = 4.70;
            r["CAD"] = 5.20;
            r["SGD"] = 5.35;
            r["TWD"] = 0.225;
            r["RUB"] = 0.078;
            r["INR"] = 0.085;
            r["THB"] = 0.20;
            r["MYR"] = 1.60;
            r["CHF"] = 8.10;
            r["NZD"] = 4.30;
            r["MOP"] = 0.89;
            r["VND"] = 0.00028;
            r["PHP"] = 0.125;
            r["IDR"] = 0.00045;
            r["TRY"] = 0.21;
            r["SAR"] = 1.92;
            r["AED"] = 1.96;
            r["BRL"] = 1.25;
            r["ZAR"] = 0.39;
            return r;
        }

        public static List<string> DefaultPhrases()
        {
            List<string> p = new List<string>();
            p.Add("您好，请问有什么可以帮您？");
            p.Add("收到，我马上处理。");
            p.Add("稍等，我确认一下。");
            p.Add("谢谢！");
            p.Add("好的，没问题。");
            p.Add("我的邮箱：");
            p.Add("我的电话：");
            p.Add("地址：");
            return p;
        }
    }

    public class AiSettings
    {
        // "openrouter" or "custom" (last used provider); "doubao" is web-only and not persisted.
        public string Provider { get; set; }
        public string OpenRouterKey { get; set; }
        public string OpenRouterModel { get; set; }
        public string CustomUrl { get; set; }
        public string CustomKey { get; set; }
        public string CustomModel { get; set; }

        public AiSettings()
        {
            Provider = "openrouter";
            OpenRouterKey = "";
            OpenRouterModel = "openai/gpt-4o-mini";
            CustomUrl = "";
            CustomKey = "";
            CustomModel = "gpt-4o-mini";
        }
    }

    public class ClipItem
    {
        public string Text { get; set; }
        public long Time { get; set; }
    }

    public static class AppPaths
    {
        public static string DataDir
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BingKeyboardVMode");
                try { Directory.CreateDirectory(dir); } catch { }
                return dir;
            }
        }
        public static string ConfigPath { get { return Path.Combine(DataDir, "config.json"); } }
        public static string HistoryPath { get { return Path.Combine(DataDir, "clipboard.json"); } }
        public static string LogPath { get { return Path.Combine(DataDir, "host.log"); } }
        public static string ExePath
        {
            get { return System.Reflection.Assembly.GetExecutingAssembly().Location; }
        }
    }

    public static class AppConfig
    {
        private static JavaScriptSerializer _js = new JavaScriptSerializer();
        public static Config Current = new Config();

        public static void Load()
        {
            try
            {
                if (File.Exists(AppPaths.ConfigPath))
                {
                    string json = File.ReadAllText(AppPaths.ConfigPath, Encoding.UTF8);
                    Config c = _js.Deserialize<Config>(json);
                    if (c != null)
                    {
                        if (c.Rates == null || c.Rates.Count == 0) c.Rates = Config.DefaultRates();
                        if (c.Phrases == null) c.Phrases = Config.DefaultPhrases();
                        if (c.Ai == null) c.Ai = new AiSettings();
                        // Migrate old "opencode" provider/config to OpenRouter.
                        if (string.Equals(c.Ai.Provider, "opencode", StringComparison.OrdinalIgnoreCase))
                            c.Ai.Provider = "openrouter";
                        try
                        {
                            Dictionary<string, object> root = _js.Deserialize<Dictionary<string, object>>(json);
                            object aiObj;
                            if (root != null && root.TryGetValue("Ai", out aiObj))
                            {
                                Dictionary<string, object> ai = aiObj as Dictionary<string, object>;
                                if (ai != null)
                                {
                                    object v;
                                    if (string.IsNullOrEmpty(c.Ai.OpenRouterKey) && ai.TryGetValue("OpenCodeKey", out v) && v != null)
                                        c.Ai.OpenRouterKey = v.ToString();
                                    if ((string.IsNullOrEmpty(c.Ai.OpenRouterModel) || c.Ai.OpenRouterModel == "openai/gpt-4o-mini")
                                        && ai.TryGetValue("OpenCodeModel", out v) && v != null && v.ToString().Length > 0)
                                        c.Ai.OpenRouterModel = v.ToString();
                                }
                            }
                        }
                        catch { }
                        // Make sure CNY exists and is 1.
                        if (!c.Rates.ContainsKey("CNY")) c.Rates["CNY"] = 1.0;
                        Current = c;
                        return;
                    }
                }
            }
            catch (Exception ex) { Log.Write("Config.Load: " + ex.Message); }
            Current = new Config();
        }

        public static void Save()
        {
            try
            {
                string json = _js.Serialize(Current);
                File.WriteAllText(AppPaths.ConfigPath, json, Encoding.UTF8);
            }
            catch (Exception ex) { Log.Write("Config.Save: " + ex.Message); }
        }
    }

    public static class Log
    {
        private static bool _enabled = false;
        private static readonly object _lock = new object();
        public static void Init(bool enabled)
        {
            _enabled = enabled;
            if (_enabled)
            {
                try
                {
                    if (File.Exists(AppPaths.LogPath) && new FileInfo(AppPaths.LogPath).Length > 512 * 1024)
                        File.Delete(AppPaths.LogPath);
                }
                catch { }
            }
        }
        public static void Write(string msg)
        {
            if (!_enabled) return;
            lock (_lock)
            {
                try
                {
                    File.AppendAllText(AppPaths.LogPath,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + msg + "\r\n", Encoding.UTF8);
                }
                catch { }
            }
        }
    }
}
