using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

[assembly: System.Reflection.AssemblyTitle("Claude Alarm")]
[assembly: System.Reflection.AssemblyProduct("Claude Alarm")]
[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]

namespace ClaudeAlarm
{
    // ---------------------------------------------------------------- paths
    static class Paths
    {
        public static string Exe { get { return System.Reflection.Assembly.GetExecutingAssembly().Location; } }

        public static string DataDir
        {
            get
            {
                string d = Environment.GetEnvironmentVariable("CLAUDE_ALARM_DATA");
                if (string.IsNullOrEmpty(d)) d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClaudeAlarm");
                Directory.CreateDirectory(d);
                return d;
            }
        }
        public static string SettingsFile { get { return Path.Combine(DataDir, "settings.json"); } }
        public static string StopFile { get { return Path.Combine(DataDir, "stop.stamp"); } }
        public static string PromptStamp { get { return Path.Combine(DataDir, "prompt.stamp"); } }
        public static string StateDir
        {
            get { string d = Path.Combine(DataDir, "state"); Directory.CreateDirectory(d); return d; }
        }

        // Name of a per-user kernel object; isolated per data folder when CLAUDE_ALARM_DATA is set (testing).
        public static string Kernel(string name)
        {
            string d = Environment.GetEnvironmentVariable("CLAUDE_ALARM_DATA");
            string n = "Local\\" + name;
            return string.IsNullOrEmpty(d) ? n : n + "_" + (d.ToLowerInvariant().GetHashCode() & 0x7fffffff);
        }

        public static string ClaudeDir
        {
            get
            {
                string e = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
                if (!string.IsNullOrEmpty(e)) return e;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
            }
        }
        public static string ClaudeSettings { get { return Path.Combine(ClaudeDir, "settings.json"); } }

        // Stable location for the exe that hooks point to (ASCII path without spaces if possible).
        public static string InstallDir
        {
            get
            {
                string o = Environment.GetEnvironmentVariable("CLAUDE_ALARM_INSTALL_DIR");
                if (!string.IsNullOrEmpty(o)) return o;
                string pd = Environment.GetEnvironmentVariable("ProgramData");
                if (!string.IsNullOrEmpty(pd))
                {
                    try
                    {
                        string d = Path.Combine(pd, "ClaudeAlarm");
                        Directory.CreateDirectory(d);
                        string probe = Path.Combine(d, ".w");
                        File.WriteAllText(probe, "1"); File.Delete(probe);
                        return d;
                    }
                    catch { }
                }
                string l = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaudeAlarm");
                Directory.CreateDirectory(l);
                return l;
            }
        }
    }

    // ---------------------------------------------------------------- files
    static class FileUtil
    {
        // Write to a temp file and swap it in, so a crash or a concurrent reader never sees a half-written file.
        public static void WriteAtomic(string path, string text)
        {
            string tmp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            for (int i = 0; ; i++)
            {
                try
                {
                    if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                    return;
                }
                catch
                {
                    if (i >= 10)
                    {
                        // last resort (e.g. file system without Replace support)
                        File.Copy(tmp, path, true);
                        try { File.Delete(tmp); } catch { }
                        return;
                    }
                    Thread.Sleep(50); // a hook process may be reading the file right now
                }
            }
        }
    }

    // ---------------------------------------------------------------- json
    static class Json
    {
        public static object Parse(string s)
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;
            return ser.DeserializeObject(s);
        }

        public static string Write(object o)
        {
            StringBuilder sb = new StringBuilder();
            W(sb, o, 0);
            sb.Append('\n');
            return sb.ToString();
        }

        static void Str(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        static void W(StringBuilder sb, object o, int ind)
        {
            if (o == null) { sb.Append("null"); return; }
            if (o is string) { Str(sb, (string)o); return; }
            if (o is bool) { sb.Append((bool)o ? "true" : "false"); return; }
            IDictionary d = o as IDictionary;
            if (d != null)
            {
                if (d.Count == 0) { sb.Append("{}"); return; }
                sb.Append("{\n");
                bool first = true;
                foreach (DictionaryEntry e in d)
                {
                    if (!first) sb.Append(",\n");
                    first = false;
                    sb.Append(' ', (ind + 1) * 2);
                    Str(sb, (string)e.Key);
                    sb.Append(": ");
                    W(sb, e.Value, ind + 1);
                }
                sb.Append('\n').Append(' ', ind * 2).Append('}');
                return;
            }
            IEnumerable en = o as IEnumerable;
            if (en != null)
            {
                List<object> items = new List<object>();
                foreach (object x in en) items.Add(x);
                if (items.Count == 0) { sb.Append("[]"); return; }
                sb.Append("[\n");
                for (int i = 0; i < items.Count; i++)
                {
                    if (i > 0) sb.Append(",\n");
                    sb.Append(' ', (ind + 1) * 2);
                    W(sb, items[i], ind + 1);
                }
                sb.Append('\n').Append(' ', ind * 2).Append(']');
                return;
            }
            IFormattable f = o as IFormattable;
            if (f != null) { sb.Append(f.ToString(null, CultureInfo.InvariantCulture)); return; }
            Str(sb, o.ToString());
        }
    }

    // ---------------------------------------------------------------- settings
    public class EventCfg
    {
        public bool Enabled = true;
        public string Sound = "builtin:chime";
        public int Volume = 80;
        public string Mode = "once";      // once | repeat | until
        public int Repeat = 3;
        public int Interval = 5;          // seconds between repeats
        public int MaxSeconds = 90;       // cap for "until"
        public bool Speak = false;
        public string Speech = "";
        public bool Popup = true;
        public string Command = "";
    }

    public class Cfg
    {
        public bool Muted = false;
        public long MuteUntil = 0;        // UTC ticks
        public bool QuietOn = false;
        public string QuietFrom = "23:00";
        public string QuietTo = "08:00";
        public int Volume = 80;
        public bool StopOnRespond = true;
        public bool MinOn = false;               // ring for a finished reply only if it took longer than MinMinutes
        public double MinMinutes = 1.0;
        public int MinSeconds = 0;              // legacy (v1.0), migrated into MinOn/MinMinutes on load
        public string Voice = "";
        public string Lang = "en";              // en | ru
        public string Mode = "notify";          // notify | alarm
        public bool FinalOnly = true;           // ring on Stop only when no background task is pending
        public int BgWaitMinutes = 10;          // if a background task hangs this long with no activity, ring anyway (0 = never)
        public string AlarmSound = "builtin:alarm";
        public bool AlarmBuzz = true;
        public bool AlarmForceVolume = true;
        public bool AlarmFlash = true;
        public int AlarmMaxMinutes = 30;        // 0 = unlimited
        public int AlarmSnoozeMinutes = 5;
        public string AlarmTopic = "";          // ntfy topic or full URL (optional phone push)
        public bool AutoStartWithClaude = false;
        public Dictionary<string, EventCfg> Events = new Dictionary<string, EventCfg>();

        public static readonly string[] Keys = { "Stop", "Permission", "Idle", "Other", "SubagentStop", "SessionStart", "SessionEnd" };

        public static string Title(string key)
        {
            switch (key)
            {
                case "Stop": return T.S("Ответ завершён");
                case "Permission": return T.S("Ждёт разрешения");
                case "Idle": return T.S("Ждёт вашего ввода (простой)");
                case "Other": return T.S("Другие уведомления / вопрос");
                case "SubagentStop": return T.S("Субагент завершил работу");
                case "SessionStart": return T.S("Сессия началась");
                case "SessionEnd": return T.S("Сессия закончилась");
            }
            return key;
        }

        public static string Hint(string key)
        {
            switch (key)
            {
                case "Stop": return T.S("Хук Stop: Claude закончил отвечать.");
                case "Permission": return T.S("Хук Notification (permission_prompt): Claude остановился и ждёт, пока вы разрешите действие.");
                case "Idle": return T.S("Хук Notification (idle_prompt): Claude закончил и давно ждёт ваш следующий запрос.");
                case "Other": return T.S("Хук Notification (прочие): вопросы к вам, авторизация и т.п.");
                case "SubagentStop": return T.S("Хук SubagentStop: закончил работу субагент (Task). Может быть шумно.");
                case "SessionStart": return T.S("Хук SessionStart: запуск или возобновление сессии.");
                case "SessionEnd": return T.S("Хук SessionEnd: сессия завершена.");
            }
            return "";
        }

        public static string HookFor(string key)
        {
            if (key == "Permission" || key == "Idle" || key == "Other") return "Notification";
            return key;
        }

        static EventCfg E(bool en, string snd, int vol, string mode, int rep, int iv, int max, bool speak, string speech)
        {
            EventCfg e = new EventCfg();
            e.Enabled = en; e.Sound = snd; e.Volume = vol; e.Mode = mode; e.Repeat = rep;
            e.Interval = iv; e.MaxSeconds = max; e.Speak = speak; e.Speech = speech; e.Popup = true;
            return e;
        }

        public static EventCfg DefaultFor(string key)
        {
            switch (key)
            {
                case "Stop": return E(true, "builtin:chime", 80, "once", 1, 5, 60, false, Sp("Stop"));
                case "Permission": return E(true, "builtin:alarm", 90, "until", 3, 6, 90, true, Sp("Permission"));
                case "Idle": return E(true, "builtin:bell", 70, "once", 1, 5, 60, false, Sp("Idle"));
                case "Other": return E(true, "builtin:beep", 70, "once", 1, 5, 60, false, Sp("Other"));
                case "SubagentStop": return E(false, "builtin:beep", 50, "once", 1, 5, 60, false, Sp("SubagentStop"));
                case "SessionStart": return E(false, "builtin:melody", 60, "once", 1, 5, 60, false, Sp("SessionStart"));
                case "SessionEnd": return E(false, "builtin:bell", 60, "once", 1, 5, 60, false, Sp("SessionEnd"));
            }
            return new EventCfg();
        }

        public static string RuSpeech(string key)
        {
            switch (key)
            {
                case "Stop": return /*nt*/"Claude закончил в проекте {project}";
                case "Permission": return /*nt*/"Claude ждёт разрешения в проекте {project}";
                case "Idle": return /*nt*/"Claude ждёт вашего ответа";
                case "Other": return /*nt*/"Claude хочет вашего внимания";
                case "SubagentStop": return /*nt*/"Субагент закончил";
                case "SessionStart": return /*nt*/"Сессия началась";
                case "SessionEnd": return /*nt*/"Сессия закончилась";
            }
            return "";
        }

        static string Sp(string key) { return T.S(RuSpeech(key)); }

        // after a language switch: replace untouched default phrases with the new language's defaults
        public void LocalizeDefaults()
        {
            foreach (string k in Keys)
            {
                EventCfg e = Events[k];
                string ru = RuSpeech(k);
                if (e.Speech == ru || e.Speech == T.En(ru)) e.Speech = T.S(ru);
            }
        }

        public static Cfg Load()
        {
            Cfg c = null;
            try
            {
                if (File.Exists(Paths.SettingsFile))
                    c = new JavaScriptSerializer().Deserialize<Cfg>(File.ReadAllText(Paths.SettingsFile, Encoding.UTF8));
            }
            catch { c = null; }
            if (c == null) c = new Cfg();
            T.Ru = c.Lang == "ru";
            if (c.MinSeconds > 0) { c.MinOn = true; c.MinMinutes = Math.Max(0.1, c.MinSeconds / 60.0); c.MinSeconds = 0; }
            if (c.MinMinutes <= 0) c.MinMinutes = 1.0;
            if (c.Events == null) c.Events = new Dictionary<string, EventCfg>();
            foreach (string k in Keys)
                if (!c.Events.ContainsKey(k) || c.Events[k] == null) c.Events[k] = DefaultFor(k);
            c.LocalizeDefaults();
            return c;
        }

        public void Save()
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            string pretty = Json.Write(Json.Parse(ser.Serialize(this)));
            FileUtil.WriteAtomic(Paths.SettingsFile, pretty);
        }

        public bool IsSilenced()
        {
            if (Muted) return true;
            if (MuteUntil > DateTime.UtcNow.Ticks) return true;
            if (QuietOn && Mode != "alarm")
            {
                TimeSpan from, to;
                if (TimeSpan.TryParse(QuietFrom, out from) && TimeSpan.TryParse(QuietTo, out to))
                {
                    TimeSpan now = DateTime.Now.TimeOfDay;
                    if (from <= to) { if (now >= from && now < to) return true; }
                    else { if (now >= from || now < to) return true; }
                }
            }
            return false;
        }
    }

    // ---------------------------------------------------------------- sound synthesis
    static class Synth
    {
        const int SR = 22050;

        class Buf
        {
            public List<float> S = new List<float>();
            public int Pos = 0;
            void Ensure(int n) { while (S.Count < n) S.Add(0f); }

            public void Tone(double f, double ms, double amp, double decayMs, double[] partials, double advMs)
            {
                int n = (int)(SR * ms / 1000.0);
                int start = Pos;
                Ensure(start + n);
                int fade = (int)(SR * 0.004);
                for (int i = 0; i < n; i++)
                {
                    double t = i / (double)SR;
                    double env = decayMs > 0 ? Math.Exp(-t * 1000.0 / decayMs) : 1.0;
                    if (i < fade) env *= i / (double)fade;
                    if (n - i < fade) env *= (n - i) / (double)fade;
                    double v = 0;
                    for (int p = 0; p + 1 < partials.Length; p += 2)
                        v += partials[p + 1] * Math.Sin(2 * Math.PI * f * partials[p] * t);
                    S[start + i] += (float)(v * env * amp);
                }
                Pos = start + (int)(SR * advMs / 1000.0);
                Ensure(Pos);
            }

            public void Gap(double ms) { Pos += (int)(SR * ms / 1000.0); Ensure(Pos); }
        }

        static readonly double[] Sine = { 1, 1.0 };
        static readonly double[] Harsh = { 1, 1.0, 3, 0.35, 5, 0.15 };
        static readonly double[] BellP = { 1, 1.0, 2.4, 0.5, 3.0, 0.35, 4.2, 0.2, 5.4, 0.1 };

        public static int LastMs;

        public static byte[] Build(string name, double vol)
        {
            Buf b = new Buf();
            switch (name)
            {
                case "bell":
                    b.Tone(880, 1700, 0.5, 450, BellP, 1700);
                    break;
                case "alarm":
                    for (int r = 0; r < 2; r++)
                    {
                        for (int i = 0; i < 4; i++) { b.Tone(2000, 90, 0.55, 0, Harsh, 160); }
                        b.Gap(260);
                    }
                    break;
                case "buzz":
                    {
                        int n = (int)(SR * 1.0);
                        for (int i = 0; i < n; i++)
                        {
                            double t = i / (double)SR;
                            double saw = 2 * ((t * 130) % 1.0) - 1;
                            double am = Math.Sin(2 * Math.PI * 28 * t) > 0 ? 1.0 : 0.12;
                            double fade = Math.Min(1.0, Math.Min(i / 150.0, (n - i) / 150.0));
                            b.S.Add((float)(0.8 * saw * am * fade));
                        }
                    }
                    break;
                case "beep":
                    for (int i = 0; i < 3; i++) b.Tone(1000, 120, 0.7, 0, Sine, 220);
                    break;
                case "melody":
                    {
                        double[] f = { 523.25, 659.25, 783.99, 659.25, 783.99, 1046.5 };
                        for (int i = 0; i < f.Length; i++)
                            b.Tone(f[i], i == f.Length - 1 ? 600 : 170, 0.6, i == f.Length - 1 ? 300 : 0, Sine, i == f.Length - 1 ? 600 : 140);
                    }
                    break;
                case "siren":
                    {
                        int n = (int)(SR * 1.4);
                        b.Pos = 0;
                        double ph = 0;
                        for (int i = 0; i < n; i++)
                        {
                            double t = i / (double)n;
                            double fr = 650 + 450 * (0.5 - 0.5 * Math.Cos(2 * Math.PI * t * 2));
                            ph += 2 * Math.PI * fr / SR;
                            b.S.Add((float)(0.6 * Math.Sin(ph) * Math.Min(1.0, Math.Min(i / 400.0, (n - i) / 400.0))));
                        }
                    }
                    break;
                default: // chime
                    {
                        double[] f = { 784, 988, 1175, 1568 };
                        for (int i = 0; i < f.Length; i++)
                            b.Tone(f[i], i == 3 ? 900 : 300, 0.55, 260, Sine, i == 3 ? 900 : 150);
                    }
                    break;
            }
            double v = Math.Pow(Math.Max(0, Math.Min(1, vol)), 1.5);
            int count = b.S.Count;
            LastMs = (int)(count * 1000L / SR);
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms))
            {
                int dataLen = count * 2;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + dataLen);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
                w.Write((short)1); w.Write((short)1); w.Write(SR); w.Write(SR * 2); w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(dataLen);
                for (int i = 0; i < count; i++)
                {
                    double x = b.S[i] * v;
                    if (x > 1) x = 1; if (x < -1) x = -1;
                    w.Write((short)(x * 32000));
                }
                w.Flush();
                return ms.ToArray();
            }
        }

        public static string[][] Presets { get { return new string[][] {
            new string[] { "builtin:chime", T.S("Колокольчик") },
            new string[] { "builtin:bell", T.S("Звонок (колокол)") },
            new string[] { "builtin:alarm", T.S("Будильник (бип-бип-бип)") },
            new string[] { "builtin:siren", T.S("Сирена") },
            new string[] { "builtin:beep", T.S("Три бипа") },
            new string[] { "builtin:buzz", T.S("Жужжалка (зуммер)") },
            new string[] { "builtin:melody", T.S("Мелодия") }
        }; } }
    }

    // ---------------------------------------------------------------- hooks in Claude Code settings.json
    static class Hooks
    {
        static bool IsOurs(string cmd)
        {
            return cmd != null && cmd.IndexOf("ClaudeAlarm.exe", StringComparison.OrdinalIgnoreCase) >= 0 && (cmd.IndexOf(" hook ", StringComparison.Ordinal) >= 0 || cmd.EndsWith(" tray", StringComparison.Ordinal));
        }

        static IList AsList(object o) { return o as IList; }

        static Dictionary<string, object> LoadRoot()
        {
            string p = Paths.ClaudeSettings;
            if (!File.Exists(p)) return new Dictionary<string, object>();
            string t = File.ReadAllText(p, Encoding.UTF8);
            if (t.Trim().Length == 0) return new Dictionary<string, object>();
            Dictionary<string, object> root;
            try { root = Json.Parse(t) as Dictionary<string, object>; }
            catch (Exception ex) { throw new Exception(T.S("Не удалось разобрать ") + p + ": " + ex.Message + T.S("\nФайл не изменён.")); }
            if (root == null) throw new Exception(T.S("Неожиданный формат ") + p + T.S(". Файл не изменён."));
            return root;
        }

        static void SaveRoot(Dictionary<string, object> root)
        {
            string p = Paths.ClaudeSettings;
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            if (File.Exists(p))
            {
                string bak = p + ".bak-claudealarm";
                if (!File.Exists(bak)) File.Copy(p, bak);
            }
            FileUtil.WriteAtomic(p, Json.Write(root));
        }

        static void RemoveOurs(Dictionary<string, object> root)
        {
            Dictionary<string, object> hooks = root.ContainsKey("hooks") ? root["hooks"] as Dictionary<string, object> : null;
            if (hooks == null) return;
            foreach (string key in new List<string>(hooks.Keys))
            {
                IList arr = AsList(hooks[key]);
                if (arr == null) continue;
                List<object> newArr = new List<object>();
                foreach (object g in arr)
                {
                    Dictionary<string, object> gd = g as Dictionary<string, object>;
                    IList inner = gd != null && gd.ContainsKey("hooks") ? AsList(gd["hooks"]) : null;
                    if (inner == null) { newArr.Add(g); continue; }
                    List<object> keep = new List<object>();
                    foreach (object h in inner)
                    {
                        Dictionary<string, object> hd = h as Dictionary<string, object>;
                        string c = hd != null && hd.ContainsKey("command") ? hd["command"] as string : null;
                        if (IsOurs(c)) continue;
                        keep.Add(h);
                    }
                    if (keep.Count == 0) continue;
                    gd["hooks"] = keep.ToArray();
                    newArr.Add(gd);
                }
                if (newArr.Count == 0) hooks.Remove(key); else hooks[key] = newArr.ToArray();
            }
            if (hooks.Count == 0) root.Remove("hooks");
        }

        public static bool IsInstalled()
        {
            try
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> hooks = root.ContainsKey("hooks") ? root["hooks"] as Dictionary<string, object> : null;
                if (hooks == null) return false;
                foreach (object v in hooks.Values)
                {
                    IList arr = AsList(v); if (arr == null) continue;
                    foreach (object g in arr)
                    {
                        Dictionary<string, object> gd = g as Dictionary<string, object>;
                        IList inner = gd != null && gd.ContainsKey("hooks") ? AsList(gd["hooks"]) : null;
                        if (inner == null) continue;
                        foreach (object h in inner)
                        {
                            Dictionary<string, object> hd = h as Dictionary<string, object>;
                            if (hd != null && hd.ContainsKey("command") && IsOurs(hd["command"] as string)) return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public static string EnsureExe()
        {
            string target = Path.Combine(Paths.InstallDir, "ClaudeAlarm.exe");
            string self = Paths.Exe;
            if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            {
                try { File.Copy(self, target, true); }
                catch
                {
                    // the old copy is locked (running): rename it aside and copy again
                    try
                    {
                        File.Move(target, target + ".old" + DateTime.Now.Ticks);
                        File.Copy(self, target, true);
                    }
                    catch { if (!File.Exists(target)) throw; }
                }
                try { foreach (string f in Directory.GetFiles(Path.GetDirectoryName(target), "ClaudeAlarm.exe.old*")) { try { File.Delete(f); } catch { } } } catch { }
            }
            return target;
        }

        public static List<string> NeededHooks(Cfg cfg)
        {
            List<string> n = new List<string>();
            foreach (string k in Cfg.Keys)
            {
                if (!cfg.Events[k].Enabled) continue;
                string h = Cfg.HookFor(k);
                if (!n.Contains(h)) n.Add(h);
            }
            n.Add("UserPromptSubmit");
            if (cfg.StopOnRespond) n.Add("PostToolUse");
            return n;
        }

        public static void Install(Cfg cfg)
        {
            Dictionary<string, object> root = LoadRoot();
            string exe = EnsureExe().Replace('\\', '/');
            if (exe.IndexOf(' ') >= 0) exe = "\"" + exe + "\"";
            RemoveOurs(root);
            Dictionary<string, object> hooks = root.ContainsKey("hooks") ? root["hooks"] as Dictionary<string, object> : null;
            if (hooks == null) { hooks = new Dictionary<string, object>(); root["hooks"] = hooks; }
            foreach (string name in NeededHooks(cfg))
            {
                List<object> list = new List<object>();
                if (hooks.ContainsKey(name) && AsList(hooks[name]) != null) foreach (object o in AsList(hooks[name])) list.Add(o);
                Dictionary<string, object> h = new Dictionary<string, object>();
                h["type"] = "command";
                h["command"] = exe + " hook " + name;
                h["timeout"] = 10;
                Dictionary<string, object> g = new Dictionary<string, object>();
                g["hooks"] = new object[] { h };
                list.Add(g);
                hooks[name] = list.ToArray();
            }
            if (cfg.AutoStartWithClaude)
            {
                List<object> ss = new List<object>();
                if (hooks.ContainsKey("SessionStart") && AsList(hooks["SessionStart"]) != null) foreach (object o in AsList(hooks["SessionStart"])) ss.Add(o);
                Dictionary<string, object> th = new Dictionary<string, object>();
                th["type"] = "command"; th["command"] = exe + " tray"; th["timeout"] = 10;
                Dictionary<string, object> tg = new Dictionary<string, object>();
                tg["hooks"] = new object[] { th };
                ss.Add(tg);
                hooks["SessionStart"] = ss.ToArray();
            }
            SaveRoot(root);
        }

        public static void Uninstall()
        {
            Dictionary<string, object> root = LoadRoot();
            RemoveOurs(root);
            if (File.Exists(Paths.ClaudeSettings)) SaveRoot(root);
        }
    }

}











