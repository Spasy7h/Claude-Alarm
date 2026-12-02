using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ClaudeAlarm
{
    // ---------------------------------------------------------------- hook entry point
    static class HookRunner
    {
        public static string Get(Dictionary<string, object> d, string k)
        {
            if (d == null || !d.ContainsKey(k) || d[k] == null) return "";
            return d[k].ToString();
        }

        static string ReadStdin(int timeoutMs)
        {
            string result = "";
            Thread t = new Thread(delegate ()
            {
                try
                {
                    using (Stream s = Console.OpenStandardInput())
                    using (StreamReader r = new StreamReader(s, new UTF8Encoding(false)))
                        result = r.ReadToEnd();
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
            t.Join(timeoutMs);
            return result;
        }

        public static string Enc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "-";
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(s)).Replace('+', '-').Replace('/', '_');
        }

        public static string Dec(string s)
        {
            if (string.IsNullOrEmpty(s) || s == "-") return "";
            s = s.Replace('-', '+').Replace('_', '/');
            while (s.Length % 4 != 0) s += "=";
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); } catch { return ""; }
        }

        static string Safe(string sid)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in sid ?? "") if (char.IsLetterOrDigit(c) || c == '-') sb.Append(c);
            return sb.Length == 0 ? "default" : sb.ToString();
        }

        static string StateFile(string sid, string ext) { return Path.Combine(Paths.StateDir, Safe(sid) + ext); }

        // "something happened in this session" marker; a waiting alarm for the same session is cancelled by it
        public static void Touch(string sid)
        {
            try { File.WriteAllText(StateFile(sid, ".act"), DateTime.UtcNow.Ticks.ToString()); } catch { }
        }

        public static DateTime Activity(string sid) { return File.GetLastWriteTimeUtc(StateFile(sid, ".act")); }

        public static void SignalStop()
        {
            try { File.WriteAllText(Paths.StopFile, DateTime.UtcNow.Ticks.ToString()); } catch { }
        }

        public static void SignalPrompt()
        {
            try { File.WriteAllText(Paths.PromptStamp, DateTime.UtcNow.Ticks.ToString()); } catch { }
            SignalStop();
        }

        // flags: t = test (skip all checks), a = force alarm behaviour, s = snoozed re-ring
        public static void SpawnEx(string key, string cwd, string msg, string transcript, string sid, int delaySec, string flags)
        {
            string args = "play " + key + " " + DateTime.UtcNow.Ticks + " " + Enc(cwd) + " " + Enc(msg) + " " + Enc(transcript) + " " + Enc(sid) + " " + delaySec + " " + (string.IsNullOrEmpty(flags) ? "-" : flags);
            ProcessStartInfo psi = new ProcessStartInfo(Paths.Exe, args);
            psi.UseShellExecute = true; // no handle inheritance, so Claude Code never waits for us
            Process.Start(psi);
        }

        public static void SpawnTest(string key, string cwd, string msg, bool forceAlarm)
        {
            SpawnEx(key, cwd, msg, "", "", 0, forceAlarm ? "ta" : "t");
        }

        public static int Run(string hook)
        {
            string json = ReadStdin(2500);

            if (hook == "PostToolUse")
            {
                Match m = Regex.Match(json, "\"session_id\"\\s*:\\s*\"([^\"]+)\"");
                if (m.Success) Touch(m.Groups[1].Value);
                SignalStop();
                return 0;
            }

            Dictionary<string, object> d = null;
            try { d = Json.Parse(json) as Dictionary<string, object>; } catch { }
            string sid = Get(d, "session_id"), cwd = Get(d, "cwd"), msg = Get(d, "message"), ntype = Get(d, "notification_type");
            string transcript = Get(d, "transcript_path");
            Cfg cfg = Cfg.Load();

            if (hook == "UserPromptSubmit")
            {
                Touch(sid);
                try
                {
                    File.WriteAllText(StateFile(sid, ".txt"), DateTime.UtcNow.Ticks.ToString());
                    foreach (string f in Directory.GetFiles(Paths.StateDir))
                        if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-2)) File.Delete(f);
                }
                catch { }
                if (cfg.StopOnRespond) SignalPrompt();
                return 0;
            }

            string key = hook;
            if (hook == "Stop") Touch(sid);
            if (hook == "Notification")
            {
                string m = msg.ToLowerInvariant();
                if (ntype == "permission_prompt" || (ntype == "" && m.Contains("permission"))) key = "Permission";
                else if (ntype == "idle_prompt" || (ntype == "" && m.Contains("waiting for your input"))) key = "Idle";
                else key = "Other";
            }
            EventCfg ec;
            if (!cfg.Events.TryGetValue(key, out ec) || !ec.Enabled) return 0;
            if (cfg.IsSilenced()) return 0;

            if (key == "Stop" && cfg.MinOn && cfg.MinMinutes > 0)
            {
                try
                {
                    string f = StateFile(sid, ".txt");
                    if (File.Exists(f))
                    {
                        long t = long.Parse(File.ReadAllText(f).Trim());
                        if ((DateTime.UtcNow - new DateTime(t, DateTimeKind.Utc)).TotalSeconds < cfg.MinMinutes * 60) return 0; // a quick back-and-forth: stay silent
                    }
                }
                catch { }
            }
            try { SpawnEx(key, cwd, msg, key == "Stop" ? transcript : "", sid, 0, ""); } catch { }
            return 0;
        }
    }
}


