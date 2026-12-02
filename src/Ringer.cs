using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ClaudeAlarm
{
    // ---------------------------------------------------------------- system volume (Core Audio)
    static class SysVolume
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class MMDeviceEnumeratorCom { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            int RegisterControlChangeNotify(IntPtr p);
            int UnregisterControlChangeNotify(IntPtr p);
            int GetChannelCount(out int n);
            int SetMasterVolumeLevel(float db, ref Guid ctx);
            int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
            int GetMasterVolumeLevel(out float db);
            int GetMasterVolumeLevelScalar(out float level);
            int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
            int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
            int GetChannelVolumeLevel(uint ch, out float db);
            int GetChannelVolumeLevelScalar(uint ch, out float level);
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }

        static IAudioEndpointVolume Endpoint()
        {
            IMMDeviceEnumerator en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            IMMDevice dev;
            if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0) return null; // eRender, eMultimedia
            Guid iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
            object o;
            if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return null;
            return (IAudioEndpointVolume)o;
        }

        public static bool Force(out float oldLevel, out bool oldMute)
        {
            oldLevel = 1f; oldMute = false;
            try
            {
                IAudioEndpointVolume v = Endpoint();
                if (v == null) return false;
                Guid ctx = Guid.Empty;
                v.GetMasterVolumeLevelScalar(out oldLevel);
                v.GetMute(out oldMute);
                v.SetMute(false, ref ctx);
                v.SetMasterVolumeLevelScalar(1.0f, ref ctx);
                return true;
            }
            catch { return false; }
        }

        public static void Restore(float level, bool mute)
        {
            try
            {
                IAudioEndpointVolume v = Endpoint();
                if (v == null) return;
                Guid ctx = Guid.Empty;
                v.SetMasterVolumeLevelScalar(level, ref ctx);
                v.SetMute(mute, ref ctx);
            }
            catch { }
        }
    }

    // ---------------------------------------------------------------- transcript: pending background tasks
    static class Transcript
    {
        // Number of background tasks (run_in_background) started in the current turn that have not reported completion yet.
        public static int Pending(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return 0;
                HashSet<string> started = new HashSet<string>();
                HashSet<string> done = new HashSet<string>();
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.IndexOf("<task-notification>", StringComparison.Ordinal) >= 0)
                        {
                            foreach (Match m in Regex.Matches(line, "<tool-use-id>([^<]+)</tool-use-id>")) done.Add(m.Groups[1].Value);
                            continue;
                        }
                        // a real user prompt starts a new turn: forget earlier background tasks
                        if (line.IndexOf("\"role\":\"user\"", StringComparison.Ordinal) >= 0 &&
                            line.IndexOf("\"type\":\"user\"", StringComparison.Ordinal) >= 0 &&
                            line.IndexOf("tool_result", StringComparison.Ordinal) < 0)
                        {
                            started.Clear(); done.Clear();
                            continue;
                        }
                        if (line.IndexOf("\"run_in_background\":true", StringComparison.Ordinal) >= 0 &&
                            line.IndexOf("\"tool_use\"", StringComparison.Ordinal) >= 0)
                        {
                            try
                            {
                                Dictionary<string, object> o = Json.Parse(line) as Dictionary<string, object>;
                                Dictionary<string, object> msg = o != null && o.ContainsKey("message") ? o["message"] as Dictionary<string, object> : null;
                                System.Collections.IList content = msg != null && msg.ContainsKey("content") ? msg["content"] as System.Collections.IList : null;
                                if (content != null)
                                    foreach (object b in content)
                                    {
                                        Dictionary<string, object> bd = b as Dictionary<string, object>;
                                        if (bd == null || !bd.ContainsKey("type") || (bd["type"] as string) != "tool_use") continue;
                                        Dictionary<string, object> inp = bd.ContainsKey("input") ? bd["input"] as Dictionary<string, object> : null;
                                        if (inp != null && inp.ContainsKey("run_in_background") && inp["run_in_background"] is bool && (bool)inp["run_in_background"])
                                            started.Add(bd["id"] as string);
                                    }
                            }
                            catch { }
                        }
                    }
                }
                int n = 0;
                foreach (string s in started) if (!done.Contains(s)) n++;
                return n;
            }
            catch { return 0; }
        }
    }

    // ---------------------------------------------------------------- ringing
    class Ringer
    {
        [DllImport("winmm.dll", CharSet = CharSet.Auto)]
        static extern int mciSendString(string cmd, StringBuilder ret, int len, IntPtr cb);

        readonly Cfg cfg; readonly EventCfg ec; readonly string key; readonly DateTime start;
        readonly string cwd, msg; readonly bool alarm;
        volatile bool cancelled;

        public Ringer(Cfg cfg, EventCfg ec, string key, DateTime startUtc, string cwd, string msg, bool alarm)
        {
            this.cfg = cfg; this.ec = ec; this.key = key; this.start = startUtc; this.cwd = cwd; this.msg = msg; this.alarm = alarm;
        }

        public void Cancel() { cancelled = true; }

        public bool StoppedByUser
        {
            get
            {
                if (cancelled) return true;
                // An alarm for "finished" is dismissed by my next prompt (or the button), not by any tool activity.
                string f = (alarm && key != "Permission") ? Paths.PromptStamp : Paths.StopFile;
                return File.GetLastWriteTimeUtc(f) > start;
            }
        }

        bool Stopped()
        {
            if (StoppedByUser) return true;
            if (alarm)
            {
                if (cfg.AlarmMaxMinutes > 0 && DateTime.UtcNow > start.AddMinutes(cfg.AlarmMaxMinutes)) return true;
                return false;
            }
            if (ec.Mode == "until" && DateTime.UtcNow > start.AddSeconds(Math.Max(5, ec.MaxSeconds))) return true;
            return false;
        }

        bool Wait(int ms)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < end)
            {
                if (Stopped()) return false;
                Thread.Sleep(40);
            }
            return !Stopped();
        }

        string Project { get { try { return string.IsNullOrEmpty(cwd) ? "" : Path.GetFileName(cwd.TrimEnd('\\', '/')); } catch { return ""; } } }

        string Fill(string t)
        {
            return (t ?? "").Replace("{project}", Project).Replace("{message}", msg ?? "").Replace("{event}", Cfg.Title(key));
        }

        public void Run()
        {
            if (!string.IsNullOrEmpty(ec.Command)) RunCommand();
            if (alarm) { RunAlarm(); return; }
            int rounds = ec.Mode == "once" ? 1 : ec.Mode == "repeat" ? Math.Max(1, ec.Repeat) : int.MaxValue;
            for (int i = 0; i < rounds; i++)
            {
                if (Stopped()) break;
                try { PlaySound(ec.Sound, Vol); } catch { }
                if (Stopped()) break;
                if (ec.Speak && !string.IsNullOrEmpty(ec.Speech)) { try { Speak(Fill(ec.Speech)); } catch { } }
                if (i + 1 < rounds)
                {
                    if (!Wait(Math.Max(1, ec.Interval) * 1000)) break;
                }
            }
        }

        void RunAlarm()
        {
            if (!string.IsNullOrEmpty(cfg.AlarmTopic))
            {
                string title = "Claude Code: " + Cfg.Title(key);
                string body = (Project.Length > 0 ? Project : "Claude Code") + (string.IsNullOrEmpty(msg) ? "" : " — " + msg);
                string topic = cfg.AlarmTopic;
                Thread th = new Thread(delegate () { Push(topic, title, body); });
                th.Start();
            }
            float oldLevel = 1f; bool oldMute = false; bool forced = false;
            if (cfg.AlarmForceVolume && Environment.GetEnvironmentVariable("CLAUDE_ALARM_SILENT") != "1") forced = SysVolume.Force(out oldLevel, out oldMute);
            try
            {
                while (!Stopped())
                {
                    try { PlaySound(cfg.AlarmSound, 1.0); } catch { }
                    if (Stopped()) break;
                    if (cfg.AlarmBuzz) { try { PlaySound("builtin:buzz", 1.0); } catch { } }
                    if (Stopped()) break;
                    if (ec.Speak && !string.IsNullOrEmpty(ec.Speech)) { try { Speak(Fill(ec.Speech)); } catch { } }
                    Wait(150);
                }
            }
            finally
            {
                if (forced) SysVolume.Restore(oldLevel, oldMute);
            }
        }

        static void Push(string topic, string title, string body)
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
                string url = topic.Trim();
                if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = "https://ntfy.sh/" + Uri.EscapeDataString(url);
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST"; req.Timeout = 8000; req.ReadWriteTimeout = 8000;
                req.Headers["Title"] = "=?UTF-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(title)) + "?=";
                req.Headers["Priority"] = "urgent";
                req.Headers["Tags"] = "alarm_clock";
                byte[] data = Encoding.UTF8.GetBytes(body);
                using (Stream s = req.GetRequestStream()) s.Write(data, 0, data.Length);
                using (req.GetResponse()) { }
            }
            catch { }
        }

        void RunCommand()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c " + ec.Command);
                psi.UseShellExecute = false; psi.CreateNoWindow = true;
                psi.EnvironmentVariables["CLAUDE_ALARM_EVENT"] = key;
                psi.EnvironmentVariables["CLAUDE_ALARM_PROJECT"] = Project;
                psi.EnvironmentVariables["CLAUDE_ALARM_CWD"] = cwd ?? "";
                psi.EnvironmentVariables["CLAUDE_ALARM_MESSAGE"] = msg ?? "";
                Process.Start(psi);
            }
            catch { }
        }

        double Vol { get { return Math.Max(0, Math.Min(100, ec.Volume)) * Math.Max(0, Math.Min(100, cfg.Volume)) / 10000.0; } }

        void PlaySound(string s, double vol)
        {
            if (Environment.GetEnvironmentVariable("CLAUDE_ALARM_SILENT") == "1") { Wait(400); return; }
            s = s ?? "builtin:chime";
            if (vol <= 0) return;
            if (s.StartsWith("builtin:"))
            {
                byte[] wav = Synth.Build(s.Substring(8), vol);
                int ms = Synth.LastMs;
                using (MemoryStream m = new MemoryStream(wav))
                using (SoundPlayer sp = new SoundPlayer(m))
                {
                    sp.Play();
                    Wait(ms + 80);
                    sp.Stop();
                }
                return;
            }
            string path = s.StartsWith("win:")
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", s.Substring(4))
                : (s.StartsWith("file:") ? s.Substring(5) : s);
            if (!File.Exists(path)) { SystemSounds.Asterisk.Play(); Wait(600); return; }
            PlayMci(path, vol);
        }

        void PlayMci(string path, double vol)
        {
            string alias = "ca" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string type = path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? "waveaudio" : "mpegvideo";
            if (mciSendString("open \"" + path + "\" type " + type + " alias " + alias, null, 0, IntPtr.Zero) != 0)
            {
                SystemSounds.Asterisk.Play(); Wait(600); return;
            }
            try
            {
                mciSendString("setaudio " + alias + " volume to " + (int)(Math.Pow(vol, 1.5) * 1000), null, 0, IntPtr.Zero);
                mciSendString("play " + alias, null, 0, IntPtr.Zero);
                DateTime cap = DateTime.UtcNow.AddMinutes(5);
                Thread.Sleep(80);
                StringBuilder sb = new StringBuilder(64);
                while (DateTime.UtcNow < cap && !Stopped())
                {
                    sb.Length = 0;
                    mciSendString("status " + alias + " mode", sb, 64, IntPtr.Zero);
                    if (sb.ToString() != "playing") break;
                    Thread.Sleep(50);
                }
            }
            finally
            {
                mciSendString("stop " + alias, null, 0, IntPtr.Zero);
                mciSendString("close " + alias, null, 0, IntPtr.Zero);
            }
        }

        void Speak(string text)
        {
            using (System.Speech.Synthesis.SpeechSynthesizer s = new System.Speech.Synthesis.SpeechSynthesizer())
            {
                if (!string.IsNullOrEmpty(cfg.Voice)) { try { s.SelectVoice(cfg.Voice); } catch { } }
                s.Volume = alarm ? 100 : (int)Math.Max(1, Math.Min(100, Math.Round(Vol * 100)));
                s.SpeakAsync(text);
                DateTime cap = DateTime.UtcNow.AddSeconds(30);
                Thread.Sleep(100);
                while (s.State == System.Speech.Synthesis.SynthesizerState.Speaking && DateTime.UtcNow < cap)
                {
                    if (Stopped()) { s.SpeakAsyncCancelAll(); break; }
                    Thread.Sleep(50);
                }
            }
        }
    }
}


