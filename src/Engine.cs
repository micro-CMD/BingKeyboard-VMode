using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace BingVMode
{
    public class Candidate
    {
        public string Text { get; set; }
        public string Sub { get; set; }
        public string Kind { get; set; }
        public Candidate(string text, string sub, string kind)
        {
            Text = text; Sub = sub; Kind = kind;
        }
    }

    public class UnitInfo
    {
        public string Cat;
        public double Factor;
        public string Display;
        public string Key;
    }

    public static class Engine
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static Dictionary<string, UnitInfo> _units = BuildUnits();
        private static Dictionary<string, string> _curAlias = BuildCurrencyAliases();
        private static Dictionary<string, string> _curDisplay = BuildCurrencyDisplay();
        private static Dictionary<string, string[]> _defaultTargets = BuildDefaultTargets();

        // ---------------- Unit tables ----------------

        private static void AddUnit(Dictionary<string, UnitInfo> d, string cat, double factor, string display, params string[] keys)
        {
            foreach (string k in keys)
            {
                UnitInfo u = new UnitInfo();
                u.Cat = cat; u.Factor = factor; u.Display = display; u.Key = k;
                d[k.ToLowerInvariant()] = u;
            }
        }

        private static Dictionary<string, UnitInfo> BuildUnits()
        {
            Dictionary<string, UnitInfo> d = new Dictionary<string, UnitInfo>();
            // Temperature (affine, handled by canonical key)
            AddUnit(d, "temp", 0, "°C", "c", "摄氏度", "摄氏");
            AddUnit(d, "temp", 0, "°F", "f", "华氏度", "华氏");
            AddUnit(d, "temp", 0, "K", "k", "开尔文", "开氏度");
            // Length -> m
            AddUnit(d, "length", 1, "m", "m", "米", "meter", "meters", "metre");
            AddUnit(d, "length", 1000, "km", "km", "千米", "公里", "kilometer", "kilometers");
            AddUnit(d, "length", 0.01, "cm", "cm", "厘米", "公分");
            AddUnit(d, "length", 0.001, "mm", "mm", "毫米");
            AddUnit(d, "length", 0.1, "dm", "dm", "分米");
            AddUnit(d, "length", 1e-6, "μm", "um", "μm", "微米");
            AddUnit(d, "length", 1e-9, "nm", "nm", "纳米");
            AddUnit(d, "length", 1609.344, "mi", "mi", "mile", "miles", "英里");
            AddUnit(d, "length", 0.9144, "yd", "yd", "yard", "yards", "码");
            AddUnit(d, "length", 0.3048, "ft", "ft", "foot", "feet", "英尺");
            AddUnit(d, "length", 0.0254, "in", "in", "inch", "inches", "英寸");
            AddUnit(d, "length", 500, "里", "里", "华里");
            AddUnit(d, "length", 1852, "nmi", "nmi", "海里");
            AddUnit(d, "length", 1000.0 / 3.0, "丈", "丈");
            AddUnit(d, "length", 1.0 / 3.0, "尺", "尺", "市尺");
            AddUnit(d, "length", 1.0 / 30.0, "寸", "寸", "市寸");
            // Mass -> kg
            AddUnit(d, "mass", 1, "kg", "kg", "千克", "公斤", "kilogram", "kilograms");
            AddUnit(d, "mass", 0.001, "g", "g", "克", "gram", "grams");
            AddUnit(d, "mass", 1e-6, "mg", "mg", "毫克");
            AddUnit(d, "mass", 1000, "t", "t", "吨", "ton", "tonne");
            AddUnit(d, "mass", 0.45359237, "lb", "lb", "lbs", "pound", "pounds", "磅");
            AddUnit(d, "mass", 0.028349523125, "oz", "oz", "ounce", "ounces", "盎司");
            AddUnit(d, "mass", 0.5, "斤", "斤", "市斤");
            AddUnit(d, "mass", 0.05, "两", "两");
            AddUnit(d, "mass", 50, "担", "担");
            // Area -> m2
            AddUnit(d, "area", 1, "m²", "m2", "平方米", "平米");
            AddUnit(d, "area", 1e6, "km²", "km2", "平方公里", "平方千米");
            AddUnit(d, "area", 1e-4, "cm²", "cm2", "平方厘米");
            AddUnit(d, "area", 1e-6, "mm²", "mm2", "平方毫米");
            AddUnit(d, "area", 10000, "公顷", "ha", "公顷");
            AddUnit(d, "area", 2000.0 / 3.0, "亩", "亩", "市亩");
            AddUnit(d, "area", 4046.8564224, "acre", "acre", "acres", "英亩");
            AddUnit(d, "area", 0.09290304, "ft²", "ft2", "平方英尺");
            // Volume -> L
            AddUnit(d, "volume", 1, "L", "l", "升", "liter", "litre");
            AddUnit(d, "volume", 0.001, "mL", "ml", "毫升");
            AddUnit(d, "volume", 1000, "m³", "m3", "立方米");
            AddUnit(d, "volume", 3.785411784, "gal", "gal", "gallon", "加仑", "美制加仑");
            AddUnit(d, "volume", 4.54609, "英加仑", "英加仑");
            AddUnit(d, "volume", 0.2365882365, "cup", "cup", "杯");
            AddUnit(d, "volume", 0.0295735295625, "fl oz", "floz", "液量盎司");
            AddUnit(d, "volume", 0.473176473, "pt", "pt", "品脱");
            // Time -> s
            AddUnit(d, "time", 1, "s", "s", "sec", "秒");
            AddUnit(d, "time", 0.001, "ms", "ms", "毫秒");
            AddUnit(d, "time", 60, "min", "min", "mins", "分钟", "分");
            AddUnit(d, "time", 3600, "h", "h", "hr", "hour", "hours", "小时", "时");
            AddUnit(d, "time", 86400, "天", "d", "day", "days", "天", "日");
            AddUnit(d, "time", 604800, "周", "week", "weeks", "周", "星期");
            AddUnit(d, "time", 2592000, "个月", "month", "months", "个月", "月");
            AddUnit(d, "time", 31536000, "年", "year", "years", "年");
            // Speed -> m/s
            AddUnit(d, "speed", 1, "m/s", "m/s", "mps", "米每秒", "米/秒");
            AddUnit(d, "speed", 1000.0 / 3600.0, "km/h", "km/h", "kmh", "kph", "公里每小时", "公里/小时", "千米每小时", "千米/小时");
            AddUnit(d, "speed", 0.44704, "mph", "mph", "英里每小时", "英里/小时");
            AddUnit(d, "speed", 1852.0 / 3600.0, "kn", "knot", "knots", "kn", "节");
            // Data -> byte
            AddUnit(d, "data", 1, "B", "b", "byte", "bytes", "字节");
            AddUnit(d, "data", 1024, "KB", "kb", "kib", "千字节");
            AddUnit(d, "data", 1048576, "MB", "mb", "mib", "兆字节");
            AddUnit(d, "data", 1073741824, "GB", "gb", "gib", "吉字节");
            AddUnit(d, "data", 1099511627776, "TB", "tb", "tib", "太字节");
            AddUnit(d, "data", 1125899906842624, "PB", "pb", "pib", "拍字节");
            // Energy -> J
            AddUnit(d, "energy", 1, "J", "j", "焦", "焦耳");
            AddUnit(d, "energy", 1000, "kJ", "kj", "千焦");
            AddUnit(d, "energy", 4.184, "cal", "cal", "卡", "卡路里");
            AddUnit(d, "energy", 4184, "kcal", "kcal", "大卡", "千卡");
            AddUnit(d, "energy", 3600, "Wh", "wh", "瓦时");
            AddUnit(d, "energy", 3600000, "kWh", "kwh", "度电", "千瓦时");
            AddUnit(d, "energy", 1055.05585262, "BTU", "btu");
            // Pressure -> Pa
            AddUnit(d, "pressure", 1, "Pa", "pa", "帕", "帕斯卡");
            AddUnit(d, "pressure", 1000, "kPa", "kpa", "千帕");
            AddUnit(d, "pressure", 1e6, "MPa", "mpa", "兆帕");
            AddUnit(d, "pressure", 100000, "bar", "bar", "巴");
            AddUnit(d, "pressure", 101325, "atm", "atm", "标准大气压");
            AddUnit(d, "pressure", 133.322387415, "mmHg", "mmhg", "毫米汞柱");
            AddUnit(d, "pressure", 6894.757293168, "psi", "psi");
            // Angle -> degree
            AddUnit(d, "angle", 1, "°", "deg", "度", "角度");
            AddUnit(d, "angle", 180.0 / Math.PI, "rad", "rad", "弧度");
            AddUnit(d, "angle", 0.9, "grad", "grad", "gon", "百分度");
            AddUnit(d, "angle", 1.0 / 60.0, "′", "arcmin", "角分");
            AddUnit(d, "angle", 1.0 / 3600.0, "″", "arcsec", "角秒");
            // Power -> W
            AddUnit(d, "power", 1, "W", "w", "瓦", "瓦特");
            AddUnit(d, "power", 1000, "kW", "kw", "千瓦");
            AddUnit(d, "power", 1e6, "MW", "mw", "兆瓦");
            AddUnit(d, "power", 745.6998715822702, "hp", "hp", "英制马力");
            AddUnit(d, "power", 735.49875, "马力", "马力", "公制马力");
            return d;
        }

        private static Dictionary<string, string> BuildCurrencyAliases()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            AddCur(d, "CNY", "cny", "rmb", "元", "人民币", "¥", "￥", "块", "块钱");
            AddCur(d, "USD", "usd", "$", "美元", "美金", "刀");
            AddCur(d, "EUR", "eur", "€", "欧元");
            AddCur(d, "JPY", "jpy", "日元", "日圆", "円", "日币");
            AddCur(d, "HKD", "hkd", "港币", "港元", "hk$");
            AddCur(d, "GBP", "gbp", "£", "英镑");
            AddCur(d, "KRW", "krw", "₩", "韩元", "韩币");
            AddCur(d, "AUD", "aud", "澳元", "澳币", "a$");
            AddCur(d, "CAD", "cad", "加元", "加币", "加拿大元", "c$");
            AddCur(d, "SGD", "sgd", "新元", "新加坡元", "新币", "s$");
            AddCur(d, "TWD", "twd", "新台币", "台币", "nt$");
            AddCur(d, "RUB", "rub", "₽", "卢布");
            AddCur(d, "INR", "inr", "₹", "印度卢比", "卢比");
            AddCur(d, "THB", "thb", "฿", "泰铢");
            AddCur(d, "MYR", "myr", "马币", "林吉特", "马来西亚林吉特");
            AddCur(d, "CHF", "chf", "瑞士法郎", "瑞郎");
            AddCur(d, "NZD", "nzd", "新西兰元", "纽元");
            AddCur(d, "MOP", "mop", "澳门元", "葡币");
            AddCur(d, "VND", "vnd", "₫", "越南盾");
            AddCur(d, "PHP", "php", "₱", "菲律宾比索", "比索");
            AddCur(d, "IDR", "idr", "印尼盾", "卢比印尼");
            AddCur(d, "TRY", "try", "₺", "土耳其里拉", "里拉");
            AddCur(d, "SAR", "sar", "沙特里亚尔");
            AddCur(d, "AED", "aed", "迪拉姆", "阿联酋迪拉姆");
            AddCur(d, "BRL", "brl", "雷亚尔", "巴西雷亚尔");
            AddCur(d, "ZAR", "zar", "兰特", "南非兰特");
            return d;
        }

        private static void AddCur(Dictionary<string, string> d, string code, params string[] aliases)
        {
            foreach (string a in aliases) d[a] = code;
        }

        private static Dictionary<string, string> BuildCurrencyDisplay()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            string[] codes = {"CNY","USD","EUR","JPY","HKD","GBP","KRW","AUD","CAD","SGD","TWD","RUB","INR","THB","MYR","CHF","NZD","MOP","VND","PHP","IDR","TRY","SAR","AED","BRL","ZAR"};
            foreach (string c in codes) d[c] = c;
            return d;
        }

        private static Dictionary<string, string[]> BuildDefaultTargets()
        {
            Dictionary<string, string[]> d = new Dictionary<string, string[]>();
            d["length"] = new string[] {"km", "m", "cm", "mm", "mi", "ft", "in", "里", "尺"};
            d["mass"] = new string[] {"t", "kg", "g", "斤", "两", "lb", "oz"};
            d["area"] = new string[] {"km2", "m2", "亩", "ha", "acre", "ft2"};
            d["volume"] = new string[] {"m3", "l", "ml", "gal", "cup"};
            d["time"] = new string[] {"year", "month", "day", "h", "min", "s", "ms"};
            d["speed"] = new string[] {"km/h", "m/s", "mph", "knot"};
            d["data"] = new string[] {"tb", "gb", "mb", "kb", "b"};
            d["energy"] = new string[] {"kwh", "kcal", "kj", "cal", "j"};
            d["pressure"] = new string[] {"atm", "bar", "kpa", "psi", "mmhg"};
            d["angle"] = new string[] {"deg", "rad", "grad"};
            d["power"] = new string[] {"kw", "w", "hp", "马力"};
            d["temp"] = new string[] {"c", "f", "k"};
            d["currency"] = new string[] {"cny", "usd", "eur", "jpy", "hkd", "gbp", "krw", "aud", "cad", "sgd"};
            return d;
        }

        private static string NormalizeUnit(string raw)
        {
            if (raw == null) return "";
            string u = raw.Trim().ToLowerInvariant();
            u = u.Replace(" ", "");
            u = u.Replace("°c", "c").Replace("°f", "f");
            u = u.Replace("℃", "c").Replace("℉", "f");
            u = u.Replace("°", "deg");
            u = u.Replace("²", "2").Replace("³", "3");
            return u;
        }

        private static bool TryResolveUnit(string raw, Config cfg, out UnitInfo info)
        {
            info = null;
            string key = NormalizeUnit(raw);
            if (key.Length == 0) return false;
            if (_units.TryGetValue(key, out info)) return true;
            string code;
            if (_curAlias.TryGetValue(key, out code))
            {
                double rate = 1.0;
                if (!cfg.Rates.TryGetValue(code, out rate) || rate <= 0) return false;
                UnitInfo u = new UnitInfo();
                u.Cat = "currency"; u.Factor = rate; u.Display = code; u.Key = code.ToLowerInvariant();
                info = u;
                return true;
            }
            return false;
        }

        private static double TempToC(double v, string key)
        {
            if (key == "f") return (v - 32.0) * 5.0 / 9.0;
            if (key == "k") return v - 273.15;
            return v;
        }

        private static double TempFromC(double c, string key)
        {
            if (key == "f") return c * 9.0 / 5.0 + 32.0;
            if (key == "k") return c + 273.15;
            return c;
        }

        private static bool TryConvert(double value, string fromRaw, string toRaw, Config cfg, out double result, out UnitInfo from, out UnitInfo to)
        {
            result = 0; from = null; to = null;
            if (!TryResolveUnit(fromRaw, cfg, out from)) return false;
            if (!TryResolveUnit(toRaw, cfg, out to)) return false;
            if (from.Cat != to.Cat) return false;
            if (from.Cat == "temp")
            {
                string fk = NormalizeUnit(fromRaw), tk = NormalizeUnit(toRaw);
                result = TempFromC(TempToC(value, fk), tk);
            }
            else
            {
                result = value * from.Factor / to.Factor;
            }
            return !double.IsNaN(result) && !double.IsInfinity(result);
        }

        // ---------------- Public entry ----------------

        private static readonly Regex ReDateDiff = new Regex(@"^(\d{4})-(\d{1,2})-(\d{1,2})\s*-\s*(\d{4})-(\d{1,2})-(\d{1,2})$", RegexOptions.Compiled);
        private static readonly Regex ReDatePlus = new Regex(@"^(\d{4})-(\d{1,2})-(\d{1,2})\s*([+-])\s*(\d{1,6})$", RegexOptions.Compiled);
        private static readonly Regex ReDateOnly = new Regex(@"^(\d{4})-(\d{1,2})-(\d{1,2})$", RegexOptions.Compiled);
        private static readonly Regex RePercentOf = new Regex(@"^(-?[\d.,]+)\s*%\s*of\s*(-?[\d.,]+)$", RegexOptions.Compiled);
        private static readonly Regex ReConv = new Regex(@"^(-?\d[\d,]*(?:\.\d+)?(?:[eE][+-]?\d+)?)\s*([a-zA-Z°µμ\u4e00-\u9fa5][a-zA-Z0-9°µμ\u4e00-\u9fa5/²³]*?)\s*(?:to|in|as|→|->|换算成|换算为|转换成|转换为|换成|兑换成|兑换为|兑换|等于|转|换|兑)\s*([a-zA-Z°µμ\u4e00-\u9fa5][a-zA-Z0-9°µμ\u4e00-\u9fa5/²³]*)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ReSingleUnit = new Regex(@"^(-?\d[\d,]*(?:\.\d+)?(?:[eE][+-]?\d+)?)\s*([a-zA-Z°µμ\u4e00-\u9fa5][a-zA-Z0-9°µμ\u4e00-\u9fa5/²³]*)$", RegexOptions.Compiled);
        private static readonly Regex ReBaseConv = new Regex(@"^(0x[0-9a-f]+|0b[01]+|0o[0-7]+|\d+)\s*(?:to|in|→|->|转|换成)\s*(hex|bin|oct|dec|16|2|8|10)(?:进制)?$", RegexOptions.Compiled);

        public static List<Candidate> Evaluate(string raw, Config cfg)
        {
            List<Candidate> list = new List<Candidate>();
            if (raw == null) return list;
            string s = NormalizeInput(raw);
            if (s.Length == 0) return list;
            string low = s.ToLowerInvariant();
            Match m;

            try
            {
                // Date ranges / arithmetic
                m = ReDateDiff.Match(low);
                if (m.Success) { AddDateDiff(list, m); return list; }
                m = ReDatePlus.Match(low);
                if (m.Success) { AddDatePlus(list, m); return list; }
                m = ReDateOnly.Match(low);
                if (m.Success) { AddDateOnly(list, m); return list; }
                if (low == "today" || low == "今天" || low == "日期" || low == "date") { AddToday(list, false); return list; }
                if (low == "now" || low == "现在" || low == "时间" || low == "time") { AddToday(list, true); return list; }

                // Percent of
                m = RePercentOf.Match(low);
                if (m.Success)
                {
                    double a = ParseSimpleNumber(m.Groups[1].Value);
                    double b = ParseSimpleNumber(m.Groups[2].Value);
                    double r = a * b / 100.0;
                    list.Add(new Candidate(FormatNumber(r), a.ToString("0.############", Inv) + "% × " + b.ToString("0.############", Inv) + " = " + FormatNumber(r), "result"));
                    AddAmountCandidates(list, r, cfg);
                    return list;
                }

                // Base conversion
                m = ReBaseConv.Match(low);
                if (m.Success)
                {
                    AddBaseConversion(list, m.Groups[1].Value, m.Groups[2].Value);
                    return list;
                }

                // Explicit unit / currency conversion
                m = ReConv.Match(s);
                if (m.Success)
                {
                    double val = ParseSimpleNumber(m.Groups[1].Value);
                    string fromRaw = m.Groups[2].Value, toRaw = m.Groups[3].Value;
                    double res; UnitInfo fu, tu;
                    if (TryConvert(val, fromRaw, toRaw, cfg, out res, out fu, out tu))
                    {
                        AddConvResult(list, val, res, fu, tu, cfg, fromRaw, toRaw);
                        return list;
                    }
                    // Not a recognised conversion: fall through (e.g. "2 in 3" is not valid math anyway).
                }

                // Single quantity: show equivalents
                m = ReSingleUnit.Match(s);
                if (m.Success)
                {
                    double val = ParseSimpleNumber(m.Groups[1].Value);
                    UnitInfo fu;
                    if (TryResolveUnit(m.Groups[2].Value, cfg, out fu))
                    {
                        AddEquivalents(list, val, fu, m.Groups[2].Value, cfg);
                        return list;
                    }
                }

                // General expression
                double value = EvalExpression(low);
                if (double.IsNaN(value) || double.IsInfinity(value)) return list;
                string resultText = FormatNumber(value);
                list.Add(new Candidate(resultText, "计算结果", "result"));
                string exprDisp = s.Replace("×", "*").Replace("÷", "/");
                if (cfg.ShowExpr && !string.Equals(exprDisp.Replace(" ", ""), resultText, StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(new Candidate(exprDisp + " = " + resultText, "完整算式", "expr"));
                }
                if (cfg.ShowRmb)
                {
                    AddAmountCandidates(list, value, cfg);
                }
                // Hex / binary for integers
                double rounded = Math.Round(value);
                if (Math.Abs(value - rounded) < 1e-9 && Math.Abs(rounded) < 9e15 && rounded >= 0 && cfg.ShowExpr)
                {
                    long iv = (long)rounded;
                    if (iv >= 10)
                    {
                        list.Add(new Candidate("0x" + iv.ToString("X"), "十六进制", "note"));
                        if (iv < 4294967296L)
                            list.Add(new Candidate("0b" + Convert.ToString(iv, 2), "二进制", "note"));
                    }
                }
            }
            catch (Exception)
            {
                // Incomplete or invalid expression: simply no candidates while typing.
            }
            return list;
        }

        private static string NormalizeInput(string raw)
        {
            StringBuilder sb = new StringBuilder(raw.Length);
            foreach (char ch in raw)
            {
                char c = ch;
                if (c == '×' || c == '✕' || c == '＊') c = '*';
                else if (c == '÷' || c == '／') c = '/';
                else if (c == '＋') c = '+';
                else if (c == '－' || c == '−' || c == '—') c = '-';
                else if (c == '（' || c == '【') c = '(';
                else if (c == '）' || c == '】') c = ')';
                else if (c == '，') c = ',';
                else if (c == '。') c = '.';
                else if (c == 'π') c = 'π';
                if (!char.IsControl(c)) sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        private static double ParseSimpleNumber(string txt)
        {
            txt = txt.Replace(",", "").Trim();
            return double.Parse(txt, NumberStyles.Float, Inv);
        }

        // ---------------- Candidate builders ----------------

        private static void AddDateDiff(List<Candidate> list, Match m)
        {
            DateTime d1 = new DateTime(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value));
            DateTime d2 = new DateTime(int.Parse(m.Groups[4].Value), int.Parse(m.Groups[5].Value), int.Parse(m.Groups[6].Value));
            int abs = Math.Abs((int)(d2 - d1).TotalDays);
            DateTime a = d1 <= d2 ? d1 : d2;
            DateTime b = d1 <= d2 ? d2 : d1;
            list.Add(new Candidate(abs + " 天", a.ToString("yyyy-MM-dd") + " → " + b.ToString("yyyy-MM-dd"), "result"));
            int weeks = abs / 7, rem = abs % 7;
            string wk = weeks + " 周" + (rem > 0 ? "零 " + rem + " 天" : "");
            list.Add(new Candidate(wk, "按周换算", "expr"));
            list.Add(new Candidate(abs + " 天 = " + (abs * 24) + " 小时", "按小时换算", "note"));
            list.Add(new Candidate((abs + 1) + " 天", "含首尾两天", "note"));
        }

        private static void AddDatePlus(List<Candidate> list, Match m)
        {
            DateTime d = new DateTime(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value));
            int n = int.Parse(m.Groups[5].Value);
            if (m.Groups[4].Value == "-") n = -n;
            DateTime r = d.AddDays(n);
            string wk = "星期" + "日一二三四五六"[(int)r.DayOfWeek];
            list.Add(new Candidate(r.ToString("yyyy-MM-dd"), d.ToString("yyyy-MM-dd") + (n >= 0 ? " + " : " - ") + Math.Abs(n) + " 天 = " + r.ToString("yyyy-MM-dd") + " " + wk, "result"));
            list.Add(new Candidate(r.ToString("yyyy年M月d日") + " " + wk, "中文日期", "expr"));
            list.Add(new Candidate(wk, "星期", "note"));
            list.Add(new Candidate("当年第 " + r.DayOfYear + " 天", "一年中的第几天", "note"));
        }

        private static void AddDateOnly(List<Candidate> list, Match m)
        {
            DateTime d = new DateTime(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value));
            string wk = "星期" + "日一二三四五六"[(int)d.DayOfWeek];
            list.Add(new Candidate(d.ToString("yyyy年M月d日") + " " + wk, d.ToString("yyyy-MM-dd") + " · 当年第 " + d.DayOfYear + " 天", "result"));
            list.Add(new Candidate(wk, "星期", "expr"));
            System.Globalization.Calendar cal = CultureInfo.InvariantCulture.Calendar;
            int week = cal.GetWeekOfYear(d, CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);
            list.Add(new Candidate("第 " + week + " 周", "ISO 周数", "note"));
            list.Add(new Candidate(d.ToString("yyyy-MM-dd"), "标准格式", "note"));
        }

        private static void AddToday(List<Candidate> list, bool withTime)
        {
            DateTime n = DateTime.Now;
            string wk = "星期" + "日一二三四五六"[(int)n.DayOfWeek];
            if (withTime)
            {
                list.Add(new Candidate(n.ToString("HH:mm:ss"), n.ToString("yyyy年M月d日") + " " + wk, "result"));
                list.Add(new Candidate(n.ToString("yyyy-MM-dd HH:mm:ss"), "完整时间", "expr"));
                list.Add(new Candidate(n.ToString("yyyy年M月d日 HH:mm") + " " + wk, "中文格式", "note"));
            }
            else
            {
                list.Add(new Candidate(n.ToString("yyyy年M月d日") + " " + wk, n.ToString("yyyy-MM-dd") + " · 当年第 " + n.DayOfYear + " 天", "result"));
                list.Add(new Candidate(n.ToString("yyyy-MM-dd"), "标准格式", "expr"));
                list.Add(new Candidate(wk, "星期", "note"));
            }
        }

        private static void AddBaseConversion(List<Candidate> list, string src, string target)
        {
            long v;
            if (src.StartsWith("0x")) v = Convert.ToInt64(src.Substring(2), 16);
            else if (src.StartsWith("0b")) v = Convert.ToInt64(src.Substring(2), 2);
            else if (src.StartsWith("0o")) v = Convert.ToInt64(src.Substring(2), 8);
            else v = Convert.ToInt64(src, 10);
            string hex = "0x" + v.ToString("X");
            string bin = "0b" + Convert.ToString(v, 2);
            string oct = "0o" + Convert.ToString(v, 8);
            string dec = v.ToString(Inv);
            string tn = target;
            if (tn == "16") tn = "hex"; else if (tn == "2") tn = "bin"; else if (tn == "8") tn = "oct"; else if (tn == "10") tn = "dec";
            string main, sub;
            if (tn == "hex") { main = hex; sub = "十六进制"; }
            else if (tn == "bin") { main = bin; sub = "二进制"; }
            else if (tn == "oct") { main = oct; sub = "八进制"; }
            else { main = dec; sub = "十进制"; }
            list.Add(new Candidate(main, sub, "result"));
            AddIfDifferent(list, hex, "十六进制", main);
            AddIfDifferent(list, dec, "十进制", main);
            AddIfDifferent(list, bin, "二进制", main);
            AddIfDifferent(list, oct, "八进制", main);
        }

        private static void AddIfDifferent(List<Candidate> list, string text, string sub, string main)
        {
            if (text == main) return;
            foreach (Candidate c in list) if (c.Text == text) return;
            list.Add(new Candidate(text, sub, "note"));
        }

        private static void AddConvResult(List<Candidate> list, double val, double res, UnitInfo fu, UnitInfo tu, Config cfg, string fromRaw, string toRaw)
        {
            string rt = FormatNumber(res);
            string main = rt + " " + tu.Display;
            string note = fu.Cat == "temp" ? "温度换算" : "单位换算";
            if (fu.Cat == "currency")
            {
                // Show 2 decimals for money when meaningful.
                rt = FormatMoney(res);
                main = rt + " " + tu.Display;
                note = "参考汇率 · 可在设置中修改";
            }
            string sub = FormatNumber(val) + " " + fu.Display + " = " + main + "（" + note + "）";
            list.Add(new Candidate(main, sub, "result"));
            if (fu.Cat == "currency" && tu.Display == "CNY" && cfg.ShowRmb)
            {
                AddAmountCandidates(list, res, cfg);
            }
            else
            {
                // Also give a compact expression candidate.
                list.Add(new Candidate(FormatNumber(val) + " " + fu.Display + " = " + main, "换算结果", "expr"));
                if (fu.Cat == "temp")
                {
                    string[] all = {"c", "f", "k"};
                    foreach (string k in all)
                    {
                        double r2; UnitInfo a, b;
                        if (TryConvert(val, fromRaw, k, cfg, out r2, out a, out b) && !string.Equals(b.Display, tu.Display, StringComparison.OrdinalIgnoreCase))
                        {
                            string txt = FormatNumber(r2) + " " + b.Display;
                            bool dup = false;
                            foreach (Candidate c in list) if (c.Text == txt) dup = true;
                            if (!dup) list.Add(new Candidate(txt, "温度换算", "note"));
                        }
                    }
                }
            }
        }

        private static void AddAmountCandidates(List<Candidate> list, double value, Config cfg)
        {
            if (!cfg.ShowRmb) return;
            if (value < 0 || value > 999999999999.99) return;
            try
            {
                string upper = RmbUpper(value);
                string lower = RmbLower(value);
                list.Add(new Candidate(upper, "人民币大写", "rmb"));
                list.Add(new Candidate(lower, "中文读法", "rmb2"));
            }
            catch { }
        }

        private static void AddEquivalents(List<Candidate> list, double val, UnitInfo fu, string rawUnit, Config cfg)
        {
            list.Add(new Candidate(FormatNumber(val) + " " + fu.Display, "数值", "result"));
            string[] targets;
            if (!_defaultTargets.TryGetValue(fu.Cat, out targets)) return;
            string note = fu.Cat == "currency" ? "参考汇率 · 可在设置中修改" : "单位换算";
            int added = 0;
            foreach (string t in targets)
            {
                double r; UnitInfo a, b;
                if (!TryConvert(val, rawUnit, t, cfg, out r, out a, out b)) continue;
                if (string.Equals(a.Display, b.Display, StringComparison.OrdinalIgnoreCase)) continue;
                if (fu.Cat == "currency")
                {
                    double rate = cfg.Rates.ContainsKey(b.Display) ? cfg.Rates[b.Display] : 0;
                    // Only show rates that are configured (non-zero).
                    if (rate <= 0) continue;
                    list.Add(new Candidate(FormatMoney(r) + " " + b.Display, FormatNumber(val) + " " + a.Display + " ≈ " + FormatMoney(r) + " " + b.Display + "（" + note + "）", "expr"));
                }
                else
                {
                    list.Add(new Candidate(FormatNumber(r) + " " + b.Display, FormatNumber(val) + " " + a.Display + " = " + FormatNumber(r) + " " + b.Display, "expr"));
                }
                added++;
                if (fu.Cat == "currency" && added >= 6) break;
            }
            if (fu.Cat == "currency")
            {
                double cny; UnitInfo a, b;
                if (TryConvert(val, rawUnit, "cny", cfg, out cny, out a, out b) && a.Display != "CNY" && cfg.ShowRmb)
                {
                    AddAmountCandidates(list, cny, cfg);
                }
            }
        }

        // ---------------- Formatting ----------------

        public static string FormatNumber(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "无效";
            if (Math.Abs(v) < 1e-13) v = 0;
            double av = Math.Abs(v);
            if (av >= 1e15 || (av > 0 && av < 1e-9))
                return v.ToString("0.##########e+0", Inv);
            double r = Math.Round(v, 10, MidpointRounding.AwayFromZero);
            if (Math.Abs(r - Math.Round(r)) < 1e-9 && Math.Abs(r) < 1e15)
                return ((long)Math.Round(r)).ToString(Inv);
            string s = r.ToString("0.##########", Inv);
            if (s == "-0") s = "0";
            return s;
        }

        public static string FormatMoney(double v)
        {
            double r = Math.Round(v, 2, MidpointRounding.AwayFromZero);
            if (Math.Abs(r - Math.Round(r)) < 1e-9 && Math.Abs(r) >= 1e6) return ((long)Math.Round(r)).ToString("N0", Inv);
            return r.ToString("0.00", Inv);
        }

        // ---------------- RMB / Chinese numerals ----------------

        private static readonly string[] DigUpper = {"零", "壹", "贰", "叁", "肆", "伍", "陆", "柒", "捌", "玖"};
        private static readonly string[] DigLower = {"零", "一", "二", "三", "四", "五", "六", "七", "八", "九"};
        private static readonly string[] UnitUpper = {"", "拾", "佰", "仟"};
        private static readonly string[] UnitLower = {"", "十", "百", "千"};
        private static readonly string[] SecUnits = {"", "万", "亿", "万亿"};

        private static long Pow10k(int n)
        {
            long r = 1;
            for (int i = 0; i < n; i++) r *= 10000;
            return r;
        }

        private static string FourDigits(long num, string[] dig, string[] unit, bool trimLeadTen)
        {
            string s = "";
            bool zero = false;
            for (int i = 0; i < 4; i++)
            {
                int d = (int)((num / (long)Math.Pow(10, 3 - i)) % 10);
                if (d == 0)
                {
                    if (s.Length > 0) zero = true;
                }
                else
                {
                    if (zero) { s += "零"; zero = false; }
                    s += dig[d] + unit[3 - i];
                }
            }
            if (trimLeadTen && s.StartsWith("一十")) s = s.Substring(1);
            return s;
        }

        private static string IntToChinese(long n, string[] dig, string[] unit, bool trimLeadTen)
        {
            if (n == 0) return "零";
            int maxIdx = 0;
            long tmp = n;
            while (tmp >= 10000) { tmp /= 10000; maxIdx++; }
            string result = "";
            bool needZero = false;
            for (int i = maxIdx; i >= 0; i--)
            {
                long sec = (n / Pow10k(i)) % 10000;
                if (sec == 0)
                {
                    if (result.Length > 0) needZero = true;
                    continue;
                }
                if (result.Length > 0 && (needZero || sec < 1000)) result += "零";
                result += FourDigits(sec, dig, unit, false) + SecUnits[i];
                needZero = false;
            }
            if (trimLeadTen && result.StartsWith("一十")) result = result.Substring(1);
            return result;
        }

        public static string RmbUpper(double value)
        {
            decimal amount = Math.Round((decimal)value, 2, MidpointRounding.AwayFromZero);
            bool neg = amount < 0;
            if (neg) amount = -amount;
            long intPart = (long)decimal.Truncate(amount);
            int frac = (int)Math.Round((amount - intPart) * 100m, MidpointRounding.AwayFromZero);
            if (frac >= 100) { intPart++; frac -= 100; }
            StringBuilder sb = new StringBuilder();
            if (neg) sb.Append("负");
            if (intPart > 0 || frac == 0) sb.Append(IntToChinese(intPart, DigUpper, UnitUpper, false)).Append("元");
            int jiao = frac / 10, fen = frac % 10;
            if (frac == 0) sb.Append("整");
            else
            {
                if (jiao > 0) sb.Append(DigUpper[jiao]).Append("角");
                else if (intPart > 0 && fen > 0) sb.Append("零");
                if (fen > 0) sb.Append(DigUpper[fen]).Append("分");
                else if (jiao > 0) sb.Append("整");
            }
            return sb.ToString();
        }

        public static string RmbLower(double value)
        {
            decimal amount = Math.Round((decimal)value, 2, MidpointRounding.AwayFromZero);
            bool neg = amount < 0;
            if (neg) amount = -amount;
            long intPart = (long)decimal.Truncate(amount);
            int frac = (int)Math.Round((amount - intPart) * 100m, MidpointRounding.AwayFromZero);
            if (frac >= 100) { intPart++; frac -= 100; }
            StringBuilder sb = new StringBuilder();
            if (neg) sb.Append("负");
            if (intPart > 0 || frac == 0) sb.Append(IntToChinese(intPart, DigLower, UnitLower, false)).Append("元");
            int jiao = frac / 10, fen = frac % 10;
            if (frac == 0) sb.Append("整");
            else
            {
                if (jiao > 0) sb.Append(DigLower[jiao]).Append("角");
                else if (intPart > 0 && fen > 0) sb.Append("零");
                if (fen > 0) sb.Append(DigLower[fen]).Append("分");
                else if (jiao > 0) sb.Append("整");
            }
            return sb.ToString();
        }

        // ---------------- Expression parser ----------------

        private abstract class Node { public abstract double Eval(); }
        private class NumNode : Node { private double _v; public NumNode(double v) { _v = v; } public override double Eval() { return _v; } }
        private class NegNode : Node { private Node _n; public NegNode(Node n) { _n = n; } public override double Eval() { return -_n.Eval(); } }
        private class PercentNode : Node { public Node Inner; public PercentNode(Node n) { Inner = n; } public override double Eval() { return Inner.Eval() / 100.0; } }
        private class AddNode : Node
        {
            private Node _l, _r; public AddNode(Node l, Node r) { _l = l; _r = r; }
            public override double Eval()
            {
                double a = _l.Eval();
                PercentNode p = _r as PercentNode;
                if (p != null) return a + a * p.Inner.Eval() / 100.0;
                return a + _r.Eval();
            }
        }
        private class SubNode : Node
        {
            private Node _l, _r; public SubNode(Node l, Node r) { _l = l; _r = r; }
            public override double Eval()
            {
                double a = _l.Eval();
                PercentNode p = _r as PercentNode;
                if (p != null) return a - a * p.Inner.Eval() / 100.0;
                return a - _r.Eval();
            }
        }
        private class MulNode : Node { private Node _l, _r; public MulNode(Node l, Node r) { _l = l; _r = r; } public override double Eval() { return _l.Eval() * _r.Eval(); } }
        private class DivNode : Node { private Node _l, _r; public DivNode(Node l, Node r) { _l = l; _r = r; } public override double Eval() { return _l.Eval() / _r.Eval(); } }
        private class ModNode : Node { private Node _l, _r; public ModNode(Node l, Node r) { _l = l; _r = r; } public override double Eval() { return _l.Eval() % _r.Eval(); } }
        private class PowNode : Node { private Node _l, _r; public PowNode(Node l, Node r) { _l = l; _r = r; } public override double Eval() { return Math.Pow(_l.Eval(), _r.Eval()); } }
        private class FactNode : Node
        {
            private Node _n; public FactNode(Node n) { _n = n; }
            public override double Eval()
            {
                double x = _n.Eval();
                if (x < 0 || Math.Abs(x - Math.Round(x)) > 1e-9 || x > 170) throw new FormatException("阶乘无效");
                int k = (int)Math.Round(x);
                double r = 1; for (int i = 2; i <= k; i++) r *= i; return r;
            }
        }

        private class Parser
        {
            private string _s; private int _pos;
            public Parser(string s) { _s = s; _pos = 0; }

            private void Skip() { while (_pos < _s.Length && char.IsWhiteSpace(_s[_pos])) _pos++; }
            private bool Eat(char c) { Skip(); if (_pos < _s.Length && _s[_pos] == c) { _pos++; return true; } return false; }
            private bool EatWord(string w)
            {
                Skip();
                if (_pos + w.Length > _s.Length) return false;
                if (string.Compare(_s, _pos, w, 0, w.Length, StringComparison.OrdinalIgnoreCase) != 0) return false;
                int after = _pos + w.Length;
                if (after < _s.Length && (char.IsLetter(_s[after]) || _s[after] == '_')) return false;
                _pos = after; return true;
            }
            private bool PeekWord(string w)
            {
                Skip();
                if (_pos + w.Length > _s.Length) return false;
                if (string.Compare(_s, _pos, w, 0, w.Length, StringComparison.OrdinalIgnoreCase) != 0) return false;
                int after = _pos + w.Length;
                if (after < _s.Length && (char.IsLetter(_s[after]) || _s[after] == '_')) return false;
                return true;
            }

            public double Parse()
            {
                double v = ParseExpr().Eval();
                Skip();
                if (_pos < _s.Length) throw new FormatException("无法识别: " + _s.Substring(_pos));
                return v;
            }

            private Node ParseExpr()
            {
                Node left = ParseTerm();
                while (true)
                {
                    Skip();
                    if (Eat('+')) left = new AddNode(left, ParseTerm());
                    else if (Eat('-')) left = new SubNode(left, ParseTerm());
                    else break;

                }
                return left;
            }

            private Node ParseTerm()
            {
                Node left = ParseUnary();
                while (true)
                {
                    Skip();
                    if (_pos >= _s.Length) break;
                    char c = _s[_pos];
                    if (c == '*') { _pos++; left = new MulNode(left, ParseUnary()); }
                    else if (c == '/') { _pos++; left = new DivNode(left, ParseUnary()); }
                    else if (PeekWord("mod")) { EatWord("mod"); left = new ModNode(left, ParseUnary()); }
                    else if (c == '%') { _pos++; left = new ModNode(left, ParseUnary()); }
                    else if (c == '(' || (char.IsLetter(c) && !PeekWord("mod")))
                    {
                        // Implicit multiplication: 2pi, 2(3+4), 2sqrt(9)
                        left = new MulNode(left, ParseUnary());
                    }
                    else break;
                }
                return left;
            }

            private Node ParseUnary()
            {
                Skip();
                if (Eat('-')) return new NegNode(ParseUnary());
                if (Eat('+')) return ParseUnary();
                return ParsePower();
            }

            private Node ParsePower()
            {
                Node b = ParsePostfix();
                Skip();
                if (Eat('^'))
                {
                    Node e = ParseUnary();
                    return new PowNode(b, e);
                }
                return b;
            }

            private Node ParsePostfix()
            {
                Node n = ParsePrimary();
                while (true)
                {
                    Skip();
                    if (Eat('!')) n = new FactNode(n);
                    else if (_pos < _s.Length && _s[_pos] == '%')
                    {
                        // "20%" is a percentage, but "10%3" / "10 % 3" is a modulo: only treat '%' as
                        // percent when no operand follows it.
                        int after = _pos + 1;
                        while (after < _s.Length && char.IsWhiteSpace(_s[after])) after++;
                        char nc = after < _s.Length ? _s[after] : '\0';
                        bool isMod = char.IsDigit(nc) || nc == '(' || (nc == '.' && after + 1 < _s.Length && char.IsDigit(_s[after + 1]));
                        if (isMod) break;
                        _pos++;
                        n = new PercentNode(n);
                    }
                    else break;
                }
                return n;
            }

            private Node ParsePrimary()
            {
                Skip();
                if (_pos >= _s.Length) throw new FormatException("表达式不完整");
                char c = _s[_pos];
                if (c == '(')
                {
                    _pos++;
                    Node n = ParseExpr();
                    if (!Eat(')')) throw new FormatException("缺少右括号");
                    return n;
                }
                if (char.IsDigit(c) || (c == '.' && _pos + 1 < _s.Length && char.IsDigit(_s[_pos + 1])))
                    return ParseNumber();
                if (char.IsLetter(c) || c == '_' || c == 'π')
                    return ParseIdent();
                throw new FormatException("无法识别: " + c);
            }

            private Node ParseNumber()
            {
                Skip();
                int start = _pos;
                if (_s.Length - _pos > 2 && _s[_pos] == '0' && (_s[_pos + 1] == 'x' || _s[_pos + 1] == 'X'))
                {
                    _pos += 2; int hs = _pos;
                    while (_pos < _s.Length && Uri.IsHexDigit(_s[_pos])) _pos++;
                    if (_pos == hs) throw new FormatException("无效的十六进制数");
                    return new NumNode(Convert.ToInt64(_s.Substring(hs, _pos - hs), 16));
                }
                if (_s.Length - _pos > 2 && _s[_pos] == '0' && (_s[_pos + 1] == 'b' || _s[_pos + 1] == 'B'))
                {
                    _pos += 2; int hs = _pos;
                    while (_pos < _s.Length && (_s[_pos] == '0' || _s[_pos] == '1')) _pos++;
                    if (_pos == hs) throw new FormatException("无效的二进制数");
                    return new NumNode(Convert.ToInt64(_s.Substring(hs, _pos - hs), 2));
                }
                if (_s.Length - _pos > 2 && _s[_pos] == '0' && (_s[_pos + 1] == 'o' || _s[_pos + 1] == 'O'))
                {
                    _pos += 2; int hs = _pos;
                    while (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '7') _pos++;
                    if (_pos == hs) throw new FormatException("无效的八进制数");
                    return new NumNode(Convert.ToInt64(_s.Substring(hs, _pos - hs), 8));
                }
                while (_pos < _s.Length && char.IsDigit(_s[_pos])) _pos++;
                if (_pos < _s.Length && _s[_pos] == '.')
                {
                    _pos++;
                    while (_pos < _s.Length && char.IsDigit(_s[_pos])) _pos++;
                }
                if (_pos < _s.Length && (_s[_pos] == 'e' || _s[_pos] == 'E'))
                {
                    int save = _pos;
                    _pos++;
                    if (_pos < _s.Length && (_s[_pos] == '+' || _s[_pos] == '-')) _pos++;
                    int ds = _pos;
                    while (_pos < _s.Length && char.IsDigit(_s[_pos])) _pos++;
                    if (_pos == ds) _pos = save; // not an exponent (e.g. "2e" -> 2*e)
                }
                string txt = _s.Substring(start, _pos - start);
                return new NumNode(double.Parse(txt, NumberStyles.Float, Inv));
            }

            private Node ParseIdent()
            {
                Skip();
                int start = _pos;
                while (_pos < _s.Length && (char.IsLetter(_s[_pos]) || _s[_pos] == '_' || _s[_pos] == 'π')) _pos++;
                string name = _s.Substring(start, _pos - start).ToLowerInvariant();
                Skip();
                if (_pos < _s.Length && _s[_pos] == '(')
                {
                    _pos++;
                    List<double> args = new List<double>();
                    if (!Eat(')'))
                    {
                        while (true)
                        {
                            args.Add(ParseExpr().Eval());
                            if (Eat(',')) continue;
                            if (Eat(')')) break;
                            throw new FormatException("函数参数错误");
                        }
                    }
                    return new NumNode(CallFunction(name, args.ToArray()));
                }
                if (name == "pi" || name == "π") return new NumNode(Math.PI);
                if (name == "e") return new NumNode(Math.E);
                if (name == "tau") return new NumNode(Math.PI * 2);
                if (name == "phi") return new NumNode((1 + Math.Sqrt(5)) / 2);
                throw new FormatException("未知函数或常量: " + name);
            }

            private static double D2R(double d) { return d * Math.PI / 180.0; }
            private static double R2D(double r) { return r * 180.0 / Math.PI; }

            private static double CallFunction(string name, double[] a)
            {
                switch (name)
                {
                    case "sin": Arg(a, 1); return Math.Sin(D2R(a[0]));
                    case "cos": Arg(a, 1); return Math.Cos(D2R(a[0]));
                    case "tan": Arg(a, 1); return Math.Tan(D2R(a[0]));
                    case "asin": Arg(a, 1); return R2D(Math.Asin(a[0]));
                    case "acos": Arg(a, 1); return R2D(Math.Acos(a[0]));
                    case "atan": Arg(a, 1); return R2D(Math.Atan(a[0]));
                    case "atan2": Arg(a, 2); return R2D(Math.Atan2(a[0], a[1]));
                    case "sinh": Arg(a, 1); return Math.Sinh(a[0]);
                    case "cosh": Arg(a, 1); return Math.Cosh(a[0]);
                    case "tanh": Arg(a, 1); return Math.Tanh(a[0]);
                    case "sqrt": Arg(a, 1); return Math.Sqrt(a[0]);
                    case "cbrt": Arg(a, 1); return Math.Sign(a[0]) * Math.Pow(Math.Abs(a[0]), 1.0 / 3.0);
                    case "abs": Arg(a, 1); return Math.Abs(a[0]);
                    case "ln": Arg(a, 1); return Math.Log(a[0]);
                    case "log":
                        if (a.Length == 1) return Math.Log10(a[0]);
                        Arg(a, 2); return Math.Log(a[1], a[0]);
                    case "log10": Arg(a, 1); return Math.Log10(a[0]);
                    case "log2": Arg(a, 1); return Math.Log(a[0], 2);
                    case "exp": Arg(a, 1); return Math.Exp(a[0]);
                    case "floor": Arg(a, 1); return Math.Floor(a[0]);
                    case "ceil": Arg(a, 1); return Math.Ceiling(a[0]);
                    case "round":
                        if (a.Length == 1) return Math.Round(a[0], MidpointRounding.AwayFromZero);
                        Arg(a, 2); return Math.Round(a[0], (int)a[1], MidpointRounding.AwayFromZero);
                    case "sign": Arg(a, 1); return Math.Sign(a[0]);
                    case "pow": Arg(a, 2); return Math.Pow(a[0], a[1]);
                    case "max": if (a.Length < 1) throw new FormatException(); double mx = a[0]; for (int i = 1; i < a.Length; i++) mx = Math.Max(mx, a[i]); return mx;
                    case "min": if (a.Length < 1) throw new FormatException(); double mn = a[0]; for (int i = 1; i < a.Length; i++) mn = Math.Min(mn, a[i]); return mn;
                    case "hypot": Arg(a, 2); return Math.Sqrt(a[0] * a[0] + a[1] * a[1]);
                    case "fact":
                        Arg(a, 1);
                        if (a[0] < 0 || Math.Abs(a[0] - Math.Round(a[0])) > 1e-9 || a[0] > 170) throw new FormatException();
                        { double r = 1; for (int i = 2; i <= (int)Math.Round(a[0]); i++) r *= i; return r; }
                    default: throw new FormatException("未知函数: " + name);
                }
            }

            private static void Arg(double[] a, int n)
            {
                if (a.Length != n) throw new FormatException("参数个数错误");
            }
        }

        public static double EvalExpression(string expr)
        {
            string s = expr.Trim();
            // remove thousands separators inside numbers: 1,000 -> 1000
            s = Regex.Replace(s, @"(?<=\d),(?=\d{3}(\D|$))", "");
            Parser p = new Parser(s);
            double v = p.Parse();
            if (double.IsNaN(v) || double.IsInfinity(v)) throw new FormatException("结果无效");
            return v;
        }
    }
}
