using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.Threading;
using System.Windows.Forms;

namespace ClaudeAlarm
{
    // ---------------------------------------------------------------- notification popup
    class PopupForm : Form
    {
        public event Action Dismissed;
        System.Windows.Forms.Timer closeTimer = new System.Windows.Forms.Timer();
        Color accent;

        public PopupForm(string title, string sub, Color accent)
        {
            this.accent = accent;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.FromArgb(32, 33, 40);
            Size = new Size(380, 92);
            Font = new Font("Segoe UI", 9f);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - 16, wa.Bottom - Height - 16);

            Label t = new Label();
            t.Text = title; t.ForeColor = Color.White; t.Font = new Font("Segoe UI Semibold", 11f);
            t.SetBounds(18, 10, 350, 24); t.AutoEllipsis = true;
            Label s = new Label();
            s.Text = sub; s.ForeColor = Color.FromArgb(185, 188, 200);
            s.SetBounds(18, 36, 350, 34); s.AutoEllipsis = true;
            Label x = new Label();
            x.Text = T.S("нажмите, чтобы выключить"); x.ForeColor = Color.FromArgb(110, 114, 130); x.Font = new Font("Segoe UI", 7.5f);
            x.SetBounds(18, 70, 350, 16);
            Controls.Add(t); Controls.Add(s); Controls.Add(x);
            EventHandler click = delegate { Dismiss(); };
            Click += click; t.Click += click; s.Click += click; x.Click += click;
            Cursor = Cursors.Hand; t.Cursor = Cursors.Hand; s.Cursor = Cursors.Hand; x.Cursor = Cursors.Hand;
        }

        void Dismiss()
        {
            if (Dismissed != null) Dismissed();
            Close();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x80 | 0x8; // NOACTIVATE | TOOLWINDOW | TOPMOST
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (SolidBrush b = new SolidBrush(accent)) e.Graphics.FillRectangle(b, 0, 0, 6, Height);
            using (Pen p = new Pen(Color.FromArgb(70, 72, 84))) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        public void ScheduleClose(int lingerMs)
        {
            if (lingerMs <= 0) { Close(); return; }
            closeTimer.Interval = lingerMs;
            closeTimer.Tick += delegate { closeTimer.Stop(); Close(); };
            closeTimer.Start();
        }
    }

    // ---------------------------------------------------------------- full-screen alarm overlay
    class AlarmForm : Form
    {
        public event Action Dismissed;
        public event Action Snoozed;
        System.Windows.Forms.Timer flash = new System.Windows.Forms.Timer();
        bool on; int tick;
        static readonly Color A = Color.FromArgb(200, 25, 25), B = Color.FromArgb(40, 0, 0);

        public AlarmForm(Screen scr, string title, string sub, int snoozeMin)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = scr.Bounds;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = A;
            Font = new Font("Segoe UI", 12f);

            Label t = new Label();
            t.Text = title; t.ForeColor = Color.White; t.Font = new Font("Segoe UI Semibold", 44f); t.TextAlign = ContentAlignment.MiddleCenter;
            t.SetBounds(0, Height / 2 - 220, Width, 110);
            Label s = new Label();
            s.Text = sub; s.ForeColor = Color.FromArgb(255, 220, 220); s.Font = new Font("Segoe UI", 20f); s.TextAlign = ContentAlignment.MiddleCenter;
            s.SetBounds(0, Height / 2 - 100, Width, 60);
            Button off = new Button();
            off.Text = T.S("Я проснулся — выключить"); off.Font = new Font("Segoe UI Semibold", 18f);
            off.SetBounds(Width / 2 - 430, Height / 2 + 10, 520, 100);
            off.BackColor = Color.White; off.ForeColor = Color.Black; off.FlatStyle = FlatStyle.Flat;
            off.Click += delegate { if (Dismissed != null) Dismissed(); };
            Button sn = new Button();
            sn.Text = T.S("Отложить на ") + snoozeMin + T.S(" мин"); sn.Font = new Font("Segoe UI", 16f);
            sn.SetBounds(Width / 2 + 110, Height / 2 + 10, 320, 100);
            sn.BackColor = Color.FromArgb(70, 20, 20); sn.ForeColor = Color.White; sn.FlatStyle = FlatStyle.Flat;
            sn.Click += delegate { if (Snoozed != null) Snoozed(); };
            Controls.Add(t); Controls.Add(s); Controls.Add(off); Controls.Add(sn);

            flash.Interval = 450;
            flash.Tick += delegate
            {
                on = !on; BackColor = on ? B : A;
                if (++tick % 4 == 0) { TopMost = true; BringToFront(); }
            };
            flash.Start();
        }
    }

    // ---------------------------------------------------------------- program
    static class Program
    {
        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "hook") return HookRunner.Run(args[1]);
            if (args.Length >= 1 && args[0] == "play") return Play(args);
            if (args.Length >= 1 && args[0] == "tray") return LaunchTray();
            if (args.Length >= 1 && args[0].StartsWith("--") && args[0] != "--tray") return Cli(args);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool hidden = args.Length >= 1 && args[0] == "--tray";
            Mutex mx = null;
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CLAUDE_ALARM_SNAP")))
            {
                bool created;
                mx = new Mutex(true, Paths.Kernel("ClaudeAlarmTray"), out created);
                if (!created)
                {
                    // already running in the tray: just bring its window up (unless this is an autostart)
                    if (!hidden) { try { EventWaitHandle.OpenExisting(Paths.Kernel("ClaudeAlarmShow")).Set(); } catch { } }
                    return 0;
                }
            }
            Application.Run(new MainForm(hidden));
            GC.KeepAlive(mx);
            return 0;
        }

        // Hook-side launcher: start the tray app if it is not running yet, return at once.
        static int LaunchTray()
        {
            try { Mutex.OpenExisting(Paths.Kernel("ClaudeAlarmTray")).Close(); return 0; } catch { }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Paths.Exe, "--tray");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch { }
            return 0;
        }

        static Color Accent(string key)
        {
            switch (key)
            {
                case "Permission": return Color.FromArgb(235, 90, 70);
                case "Stop": return Color.FromArgb(80, 190, 120);
                case "Idle": return Color.FromArgb(240, 180, 60);
                default: return Color.FromArgb(110, 150, 240);
            }
        }

        public static int Play(string[] a)
        {
            // play KEY ticks cwd msg transcript sid delaySec flags
            if (a.Length < 9) return 1;
            string key = a[1];
            long ticks; long.TryParse(a[2], out ticks);
            DateTime start = ticks > 0 ? new DateTime(ticks, DateTimeKind.Utc) : DateTime.UtcNow;
            string cwd = HookRunner.Dec(a[3]), msg = HookRunner.Dec(a[4]), transcript = HookRunner.Dec(a[5]), sid = HookRunner.Dec(a[6]);
            int delay; int.TryParse(a[7], out delay);
            string flags = a[8] == "-" ? "" : a[8];
            bool test = flags.Contains("t"), snoozed = flags.Contains("s"), forceAlarm = flags.Contains("a");

            Cfg cfg = Cfg.Load();
            EventCfg ec;
            if (!cfg.Events.TryGetValue(key, out ec)) return 1;

            if (!test)
            {
                bool waited = false;
                if (delay > 0)
                {
                    DateTime due = start.AddSeconds(delay);
                    while (DateTime.UtcNow < due)
                    {
                        if (HookRunner.Activity(sid) > start) return 0; // I came back: nothing to wake me for
                        Thread.Sleep(500);
                    }
                    waited = true;
                }
                if (key == "Stop" && cfg.FinalOnly && !snoozed && Transcript.Pending(transcript) > 0)
                {
                    // Claude only launched a background task and will continue later: this is not the final answer.
                    if (cfg.BgWaitMinutes <= 0) return 0;
                    DateTime until = DateTime.UtcNow.AddMinutes(cfg.BgWaitMinutes);
                    while (DateTime.UtcNow < until)
                    {
                        if (HookRunner.Activity(sid) > start) return 0;
                        Thread.Sleep(1000);
                    }
                    waited = true;
                }
                if (waited)
                {
                    start = DateTime.UtcNow;
                    cfg = Cfg.Load();
                    if (cfg.IsSilenced()) return 0;
                    if (!cfg.Events.TryGetValue(key, out ec) || !ec.Enabled) return 0;
                }
            }

            bool alarm = forceAlarm || cfg.Mode == "alarm";
            Mutex alarmLock = null;
            if (alarm)
            {
                bool created;
                alarmLock = new Mutex(true, Paths.Kernel("ClaudeAlarmRinging"), out created);
                if (!created) return 0; // an alarm is already ringing: one is enough to wake you
            }
            Ringer r = new Ringer(cfg, ec, key, start, cwd, msg, alarm);

            string snap = Environment.GetEnvironmentVariable("CLAUDE_ALARM_SNAP");
            string proj = "";
            try { proj = string.IsNullOrEmpty(cwd) ? "" : Path.GetFileName(cwd.TrimEnd('\\', '/')); } catch { }
            string sub = proj;
            if (!string.IsNullOrEmpty(msg)) sub = (sub.Length > 0 ? sub + " — " : "") + msg;
            if (sub.Length == 0) sub = "Claude Code";

            Form primary = null;
            Action<int> sched = null;
            Action<Form> onShown = null;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (alarm && cfg.AlarmFlash)
            {
                List<AlarmForm> forms = new List<AlarmForm>();
                List<Screen> screens = new List<Screen>(Screen.AllScreens);
                screens.Sort(delegate (Screen x, Screen y) { return (y.Primary ? 1 : 0) - (x.Primary ? 1 : 0); });
                int snoozeMin = Math.Max(1, cfg.AlarmSnoozeMinutes);
                foreach (Screen sc in screens) forms.Add(new AlarmForm(sc, Cfg.Title(key) + "!", sub, snoozeMin));
                Action closeAll = delegate { foreach (AlarmForm x in forms) { try { x.Close(); } catch { } } };
                foreach (AlarmForm f in forms)
                {
                    f.Dismissed += delegate { r.Cancel(); closeAll(); };
                    f.Snoozed += delegate
                    {
                        r.Cancel();
                        try { HookRunner.SpawnEx(key, cwd, msg, transcript, sid, snoozeMin * 60, "s" + (forceAlarm ? "a" : "")); } catch { }
                        closeAll();
                    };
                }
                primary = forms[0];
                sched = delegate (int ms) { closeAll(); };
                onShown = delegate (Form p) { for (int i = 1; i < forms.Count; i++) forms[i].Show(); };
            }
            else if (ec.Popup || alarm || ec.Mode == "until")
            {
                PopupForm f = new PopupForm("Claude Code: " + Cfg.Title(key), sub, Accent(key));
                f.Dismissed += delegate { r.Cancel(); };
                primary = f;
                sched = f.ScheduleClose;
            }

            if (primary == null) { r.Run(); return 0; }

            Form pf = primary;
            Thread t = new Thread(delegate ()
            {
                r.Run();
                int linger = (r.StoppedByUser || alarm) ? 0 : 6000;
                try { pf.BeginInvoke(new MethodInvoker(delegate { sched(linger); })); } catch { }
            });
            pf.Shown += delegate
            {
                if (onShown != null) onShown(pf);
                if (!string.IsNullOrEmpty(snap))
                {
                    Bitmap bmp = new Bitmap(pf.Width, pf.Height);
                    pf.DrawToBitmap(bmp, new Rectangle(0, 0, pf.Width, pf.Height));
                    bmp.Save(snap + (alarm ? ".alarm.png" : ".popup.png"));
                }
                t.Start();
            };
            Application.Run(pf);
            r.Cancel();
            t.Join(3000);
            GC.KeepAlive(alarmLock);
            return 0;
        }

        static void Say(string s) { try { Console.WriteLine(s); } catch { } }

        static int Cli(string[] a)
        {
            AttachConsole(-1);
            Cfg.Load(); // sets the UI language
            string c = a[0].ToLowerInvariant();
            try
            {
                if (c == "--install") { Hooks.Install(Cfg.Load()); Say(T.S("Хуки подключены: ") + Paths.ClaudeSettings); return 0; }
                if (c == "--uninstall") { Hooks.Uninstall(); Say(T.S("Хуки отключены.")); return 0; }
                if (c == "--status") { Say(Hooks.IsInstalled() ? "installed" : "not installed"); return 0; }
                if (c == "--pending") { Say(Transcript.Pending(a.Length > 1 ? a[1] : "").ToString()); return 0; }
                if (c == "--shortcut") { string p = Shortcut.CreateDesktop(); Say(T.S("Ярлык: ") + p); return 0; }
                if (c == "--stop") { HookRunner.SignalPrompt(); Say(T.S("Звон остановлен.")); return 0; }
                if (c == "--unmute") { Cfg g = Cfg.Load(); g.Muted = false; g.MuteUntil = 0; g.Save(); Say(T.S("Звук включён.")); return 0; }
                if (c == "--mode")
                {
                    Cfg g = Cfg.Load();
                    g.Mode = (a.Length > 1 && a[1].ToLowerInvariant().StartsWith("a")) ? "alarm" : "notify";
                    g.Save(); Say(T.S("Режим: ") + g.Mode); return 0;
                }
                if (c == "--mute")
                {
                    Cfg g = Cfg.Load();
                    int min; if (a.Length > 1 && int.TryParse(a[1], out min)) g.MuteUntil = DateTime.UtcNow.AddMinutes(min).Ticks; else g.Muted = true;
                    g.Save(); Say(T.S("Звук выключен.")); return 0;
                }
                if (c == "--test")
                {
                    string key = a.Length > 1 ? a[1] : "Stop";
                    HookRunner.SpawnTest(key, Environment.CurrentDirectory, T.S("Тестовый сигнал"), false);
                    return 0;
                }
                Say(T.S("ClaudeAlarm.exe [--install | --uninstall | --status | --mode notify|alarm | --test <Stop|Permission|Idle|Other> | --stop | --mute [минуты] | --unmute]"));
                return 0;
            }
            catch (Exception ex) { Say(T.S("Ошибка: ") + ex.Message); return 1; }
        }
    }

    static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool IsEnabled()
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("ClaudeAlarm") != null; }
            catch { return false; }
        }
        public static void Set(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on)
                    {
                        string exe = Hooks.EnsureExe();
                        k.SetValue("ClaudeAlarm", "\"" + exe + "\" --tray");
                    }
                    else if (k.GetValue("ClaudeAlarm") != null) k.DeleteValue("ClaudeAlarm");
                }
            }
            catch { }
        }
    }

    static class Shortcut
    {
        public static string CreateDesktop()
        {
            string exe = Hooks.EnsureExe();
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Claude Alarm.lnk");
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object sh = Activator.CreateInstance(t);
            object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { path });
            Type lt = lnk.GetType();
            lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { exe });
            lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(exe) });
            lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { exe + ",0" });
            lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { T.S("Claude Alarm: звук для Claude Code") });
            lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
            return path;
        }
    }

    // ---------------------------------------------------------------- main window
    class Item
    {
        public string Text, Value;
        public Item(string v, string t) { Value = v; Text = t; }
        public override string ToString() { return Text; }
    }

    class MainForm : Form
    {
        Cfg cfg;
        TabControl tabs;
        Label lblStatus, lblPath, lblSnooze, lblHint, lblVol, lblSaved;
        Button btnToggle;
        RadioButton rbNotify, rbAlarm;
        CheckBox chkMuted, chkQuiet, chkStopResp, chkSpeak, chkPopup, chkFinal, chkBuzz, chkForce, chkFlash;
        DateTimePicker dtFrom, dtTo;
        NumericUpDown numMin, numRepeat, numInterval, numMax, numBg, numAlarmMax, numAlarmSnooze;
        TrackBar tbMaster, tbVol;
        ComboBox cbVoice, cbSound, cbMode, cbAlarmSound;
        CheckedListBox lbEvents;
        TextBox txtSpeech, txtCmd, txtTopic;
        int cur = -1;
        bool loading;
        bool startHidden, shownOnce, reallyExit, balloonShown;
        NotifyIcon tray;
        ToolStripMenuItem miNotify, miAlarm;
        CheckBox chkWin, chkWithClaude, chkMinOn;
        EventWaitHandle showEvt;

        protected override void SetVisibleCore(bool value)
        {
            if (startHidden && !shownOnce) { if (!IsHandleCreated) CreateHandle(); base.SetVisibleCore(false); return; }
            base.SetVisibleCore(value);
        }

        public MainForm(bool hidden)
        {
            startHidden = hidden;
            cfg = Cfg.Load();
            Text = T.S("Claude Alarm — звук для Claude Code");
            Font = new Font("Segoe UI", 9f);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ClientSize = new Size(840, 700);
            try { Icon = Icon.ExtractAssociatedIcon(Paths.Exe); } catch { }
            Build();
            LoadGeneral();
            RefreshStatus();
            lbEvents.SelectedIndex = 0;
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CLAUDE_ALARM_SNAP"))) BuildTray();

            string snap = Environment.GetEnvironmentVariable("CLAUDE_ALARM_SNAP");
            if (!string.IsNullOrEmpty(snap))
            {
                Shown += delegate
                {
                    for (int i = 0; i < tabs.TabCount; i++)
                    {
                        tabs.SelectedIndex = i;
                        Application.DoEvents();
                        Bitmap bmp = new Bitmap(Width, Height);
                        DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                        bmp.Save(snap + ".main" + i + ".png");
                    }
                    Close();
                };
            }
        }

        Label L(Control p, string t, int x, int y, int w, int h)
        {
            Label l = new Label(); l.Text = t; l.SetBounds(x, y, w, h); p.Controls.Add(l); return l;
        }
        Button B(Control p, string t, int x, int y, int w, int h, EventHandler on)
        {
            Button b = new Button(); b.Text = t; b.SetBounds(x, y, w, h); b.UseVisualStyleBackColor = true; b.Click += on; p.Controls.Add(b); return b;
        }
        NumericUpDown N(Control p, int x, int y, int w, int min, int max)
        {
            NumericUpDown n = new NumericUpDown(); n.SetBounds(x, y, w, 24); n.Minimum = min; n.Maximum = max; p.Controls.Add(n); return n;
        }
        CheckBox C(Control p, string t, int x, int y, int w)
        {
            CheckBox c = new CheckBox(); c.Text = t; c.SetBounds(x, y, w, 24); p.Controls.Add(c); return c;
        }
        GroupBox G(Control p, string t, int x, int y, int w, int h)
        {
            GroupBox g = new GroupBox(); g.Text = t; g.SetBounds(x, y, w, h); p.Controls.Add(g); return g;
        }

        void Build()
        {
            tabs = new TabControl(); tabs.SetBounds(8, 8, 824, 640); Controls.Add(tabs);
            TabPage p1 = new TabPage(T.S("Основное")), p2 = new TabPage(T.S("События")), p3 = new TabPage(T.S("Будильник"));
            tabs.TabPages.Add(p1); tabs.TabPages.Add(p2); tabs.TabPages.Add(p3);
            int W = 794;

            // ============ tab 1
            GroupBox g1 = G(p1, T.S("Подключение к Claude Code"), 8, 8, W, 80);
            lblStatus = L(g1, "", 16, 22, 540, 24); lblStatus.Font = new Font("Segoe UI Semibold", 11f);
            lblPath = L(g1, T.S("Хуки пишутся в: ") + Paths.ClaudeSettings, 16, 50, 540, 20); lblPath.ForeColor = Color.Gray; lblPath.AutoEllipsis = true;
            btnToggle = B(g1, "", 568, 18, 212, 48, delegate { OnToggle(); }); btnToggle.Font = new Font("Segoe UI Semibold", 10f);

            GroupBox gm = G(p1, T.S("Режим"), 8, 94, W, 82);
            rbNotify = new RadioButton(); rbNotify.Text = T.S("Уведомление — короткий сигнал и маленькое окошко (звук настраивается на вкладке «События»)"); rbNotify.SetBounds(16, 22, 760, 24); gm.Controls.Add(rbNotify);
            rbAlarm = new RadioButton(); rbAlarm.Text = T.S("Будильник — звонит и жужжит без остановки, пока вы не нажмёте «Я проснулся» (вкладка «Будильник»)"); rbAlarm.SetBounds(16, 48, 760, 24); gm.Controls.Add(rbAlarm);

            GroupBox gf = G(p1, T.S("Какие ответы озвучивать"), 8, 182, W, 112);
            chkFinal = C(gf, T.S("Только финальный ответ: молчать, если Claude лишь запустил фоновую задачу и скоро продолжит"), 16, 22, 760);
            L(gf, T.S("Если фоновая задача висит дольше этого и Claude молчит — всё равно позвонить через"), 32, 54, 480, 20);
            numBg = N(gf, 518, 51, 56, 0, 600);
            L(gf, T.S("мин (0 = не звонить)"), 580, 54, 160, 20);
            chkMinOn = C(gf, T.S("Только долгие ответы: звонить, если ответ занял больше"), 16, 82, 412);
            numMin = N(gf, 432, 81, 64, 0, 600); numMin.DecimalPlaces = 1; numMin.Increment = 0.5M; numMin.Minimum = 0.1M;
            L(gf, T.S("мин (короткие обсуждения не будут звенеть)"), 502, 84, 286, 20);
            chkMinOn.CheckedChanged += delegate { numMin.Enabled = chkMinOn.Checked; };

            GroupBox g2 = G(p1, T.S("Общие настройки"), 8, 300, W, 144);
            chkMuted = C(g2, T.S("Выключить все звуки"), 16, 22, 170);
            lblSnooze = L(g2, "", 192, 26, 320, 20); lblSnooze.ForeColor = Color.FromArgb(200, 90, 40);
            B(g2, T.S("30 мин"), 500, 20, 66, 28, delegate { Snooze(30); });
            B(g2, T.S("1 час"), 570, 20, 66, 28, delegate { Snooze(60); });
            B(g2, T.S("До завтра"), 640, 20, 86, 28, delegate { Snooze(TomorrowMinutes()); });
            B(g2, T.S("Снять"), 730, 20, 54, 28, delegate { cfg.MuteUntil = 0; chkMuted.Checked = false; RefreshSnooze(); });

            chkQuiet = C(g2, T.S("Тихие часы (для режима «Уведомление»): с"), 16, 54, 270);
            dtFrom = new DateTimePicker(); dtFrom.Format = DateTimePickerFormat.Custom; dtFrom.CustomFormat = "HH:mm"; dtFrom.ShowUpDown = true; dtFrom.SetBounds(290, 54, 64, 24); g2.Controls.Add(dtFrom);
            L(g2, T.S("до"), 360, 58, 20, 20);
            dtTo = new DateTimePicker(); dtTo.Format = DateTimePickerFormat.Custom; dtTo.CustomFormat = "HH:mm"; dtTo.ShowUpDown = true; dtTo.SetBounds(382, 54, 64, 24); g2.Controls.Add(dtTo);

            L(g2, T.S("Общая громкость:"), 480, 58, 110, 20);
            tbMaster = new TrackBar(); tbMaster.AutoSize = false; tbMaster.SetBounds(590, 49, 150, 30); tbMaster.Minimum = 0; tbMaster.Maximum = 100; tbMaster.TickFrequency = 10; g2.Controls.Add(tbMaster);
            lblVol = L(g2, "", 742, 58, 46, 20);
            tbMaster.ValueChanged += delegate { lblVol.Text = tbMaster.Value + "%"; };

            chkStopResp = C(g2, T.S("Останавливать звон, когда я ответил или разрешил действие"), 16, 86, 420);
            L(g2, T.S("Голос:"), 470, 90, 50, 20);
            cbVoice = new ComboBox(); cbVoice.DropDownStyle = ComboBoxStyle.DropDownList; cbVoice.SetBounds(520, 86, 264, 24); g2.Controls.Add(cbVoice);


            cbVoice.Items.Add(new Item("", T.S("(по умолчанию)")));
            try
            {
                using (System.Speech.Synthesis.SpeechSynthesizer s = new System.Speech.Synthesis.SpeechSynthesizer())
                    foreach (System.Speech.Synthesis.InstalledVoice v in s.GetInstalledVoices())
                        cbVoice.Items.Add(new Item(v.VoiceInfo.Name, v.VoiceInfo.Name));
            }
            catch { }

            GroupBox gs = G(p1, T.S("Запуск"), 8, 450, W, 112);
            chkWin = C(gs, T.S("Запускать вместе с Windows (сразу в трее)"), 16, 22, 420);
            chkWithClaude = C(gs, T.S("Запускать вместе с Claude Code (иконка в трее появится при старте сессии; нужно подключение выше)"), 16, 48, 770);
            B(gs, T.S("Создать ярлык на рабочем столе"), 16, 76, 240, 28, delegate
            {
                try { string p = Shortcut.CreateDesktop(); MessageBox.Show(this, T.S("Ярлык создан:\n") + p, "Claude Alarm"); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Claude Alarm", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            });
            L(gs, T.S("Закрытие окна крестиком не выключает программу: она остаётся в трее (значок у часов)."), 270, 80, 520, 20).ForeColor = Color.Gray;

            // ============ tab 2
            GroupBox g3 = G(p2, T.S("События (галочка = включено)"), 8, 8, W, 410);
            lbEvents = new CheckedListBox(); lbEvents.SetBounds(12, 24, 250, 190); lbEvents.CheckOnClick = false; lbEvents.IntegralHeight = false;
            foreach (string k in Cfg.Keys) lbEvents.Items.Add(Cfg.Title(k));
            g3.Controls.Add(lbEvents);
            lbEvents.SelectedIndexChanged += delegate { SwitchEvent(); };
            lbEvents.ItemCheck += delegate (object s, ItemCheckEventArgs e)
            {
                if (loading) return;
                cfg.Events[Cfg.Keys[e.Index]].Enabled = e.NewValue == CheckState.Checked;
            };
            lbEvents.MouseDown += delegate (object s, MouseEventArgs e)
            {
                int i = lbEvents.IndexFromPoint(e.Location);
                if (i >= 0 && e.X < 22) lbEvents.SetItemChecked(i, !lbEvents.GetItemChecked(i));
            };
            lblHint = L(g3, "", 12, 222, 250, 110); lblHint.ForeColor = Color.Gray;

            int x0 = 280;
            L(g3, T.S("Звук:"), x0, 28, 70, 20);
            cbSound = new ComboBox(); cbSound.DropDownStyle = ComboBoxStyle.DropDownList; cbSound.SetBounds(x0 + 70, 24, 270, 24); g3.Controls.Add(cbSound);
            B(g3, T.S("Файл…"), x0 + 346, 23, 60, 26, delegate { BrowseSound(cbSound); });
            B(g3, "▶", x0 + 410, 23, 36, 26, delegate { TestCurrent(); });
            B(g3, "■", x0 + 450, 23, 36, 26, delegate { HookRunner.SignalPrompt(); });
            FillSounds(cbSound);

            L(g3, T.S("Громкость:"), x0, 62, 70, 20);
            tbVol = new TrackBar(); tbVol.AutoSize = false; tbVol.SetBounds(x0 + 66, 56, 300, 30); tbVol.Minimum = 0; tbVol.Maximum = 100; tbVol.TickFrequency = 10; g3.Controls.Add(tbVol);

            L(g3, T.S("Режим:"), x0, 98, 70, 20);
            cbMode = new ComboBox(); cbMode.DropDownStyle = ComboBoxStyle.DropDownList; cbMode.SetBounds(x0 + 70, 94, 270, 24);
            cbMode.Items.Add(new Item("once", T.S("Один раз")));
            cbMode.Items.Add(new Item("repeat", T.S("Повторить несколько раз")));
            cbMode.Items.Add(new Item("until", T.S("Пока не выключу")));
            g3.Controls.Add(cbMode);
            cbMode.SelectedIndexChanged += delegate { UpdateEnabled(); };

            L(g3, T.S("Повторов:"), x0, 134, 70, 20); numRepeat = N(g3, x0 + 70, 131, 60, 1, 99);
            L(g3, T.S("пауза, сек:"), x0 + 150, 134, 70, 20); numInterval = N(g3, x0 + 224, 131, 60, 1, 600);
            L(g3, T.S("Макс. длительность звона (режим «Пока не выключу»), сек:"), x0, 168, 340, 20);
            numMax = N(g3, x0 + 346, 165, 70, 5, 3600);

            chkSpeak = C(g3, T.S("Проговорить фразу:"), x0, 200, 170);
            txtSpeech = new TextBox(); txtSpeech.SetBounds(x0 + 4, 226, 500, 24); g3.Controls.Add(txtSpeech);
            L(g3, T.S("{project} — папка проекта, {message} — текст уведомления"), x0 + 4, 252, 500, 18).ForeColor = Color.Gray;

            chkPopup = C(g3, T.S("Показать всплывающее окно (клик по нему выключает звон)"), x0, 278, 420);

            L(g3, T.S("Своя команда:"), x0, 312, 90, 20);
            txtCmd = new TextBox(); txtCmd.SetBounds(x0 + 90, 308, 416, 24); g3.Controls.Add(txtCmd);
            L(g3, T.S("Через cmd. Переменные: CLAUDE_ALARM_EVENT / _PROJECT / _CWD / _MESSAGE"), x0, 336, 520, 18).ForeColor = Color.Gray;

            B(g3, T.S("Проверить это событие"), x0, 362, 190, 30, delegate { TestCurrent(); });

            // ============ tab 3
            GroupBox ga = G(p3, T.S("Режим «Будильник» — чтобы разбудить"), 8, 8, W, 470);
            L(ga, T.S("Мелодия:"), 16, 32, 80, 20);
            cbAlarmSound = new ComboBox(); cbAlarmSound.DropDownStyle = ComboBoxStyle.DropDownList; cbAlarmSound.SetBounds(100, 28, 380, 24); ga.Controls.Add(cbAlarmSound);
            B(ga, T.S("Файл…"), 490, 27, 70, 26, delegate { BrowseSound(cbAlarmSound); });
            FillSounds(cbAlarmSound);

            chkBuzz = C(ga, T.S("Жужжать (резкий зуммер) между звонками"), 16, 68, 520);
            chkForce = C(ga, T.S("Выставлять громкость Windows на максимум и снимать «Без звука» (после выключения вернуть как было)"), 16, 96, 740);
            chkFlash = C(ga, T.S("Мигать красным на весь экран (на всех мониторах) с большой кнопкой «Я проснулся»"), 16, 124, 740);

            L(ga, T.S("Звонить не дольше (мин, 0 = пока не выключите):"), 16, 160, 330, 20);
            numAlarmMax = N(ga, 350, 157, 70, 0, 600);
            L(ga, T.S("Кнопка «Отложить» откладывает на (мин):"), 16, 192, 330, 20);
            numAlarmSnooze = N(ga, 350, 189, 70, 1, 120);

            Label hn = L(ga, T.S("Будильник игнорирует «Тихие часы» (иначе ночью он бы молчал), но уважает «Выключить все звуки» и «Тишина на…». ") +
                T.S("Если «Останавливать звон, когда я ответил» включено, то по «Ответ завершён» будильник выключается только вашим следующим сообщением в Claude Code или кнопкой; ") +
                T.S("по «Ждёт разрешения» — ещё и разрешением действия."), 16, 226, 760, 60);
            hn.ForeColor = Color.Gray;

            L(ga, T.S("Push на телефон (необязательно): тема ntfy или полный URL"), 16, 296, 520, 20);
            txtTopic = new TextBox(); txtTopic.SetBounds(16, 320, 520, 24); ga.Controls.Add(txtTopic);
            Label hn2 = L(ga, T.S("Установите приложение ntfy на телефон и подпишитесь на тему. Срочное уведомление пробьёт «Не беспокоить» и зазвонит/завибрирует. ") +
                T.S("Придумайте длинную случайную тему: текст уведомления (проект и сообщение Claude) уходит на сервер ntfy.sh, а любой, кто знает тему, может его прочитать."), 16, 350, 760, 48);
            hn2.ForeColor = Color.Gray;

            Button bt = B(ga, T.S("Проверить будильник (БУДЕТ ГРОМКО)"), 16, 414, 280, 34, delegate { TestAlarm(); });
            bt.Font = new Font("Segoe UI Semibold", 9.5f);
            B(ga, T.S("Остановить"), 306, 414, 120, 34, delegate { HookRunner.SignalPrompt(); });

            // ============ bottom
            B(this, T.S("Сохранить и применить"), 12, 658, 190, 32, delegate { DoSave(true); });
            B(this, T.Ru ? "English" : /*nt*/"Русский", 560, 658, 130, 32, delegate { ToggleLanguage(); });
            lblSaved = L(this, "", 212, 666, 330, 20); lblSaved.ForeColor = Color.FromArgb(40, 140, 70);
            B(this, T.S("Папка настроек"), 700, 658, 128, 32, delegate { Process.Start("explorer.exe", Paths.DataDir); });
        }

        void FillSounds(ComboBox cb)
        {
            cb.Items.Clear();
            foreach (string[] p in Synth.Presets) cb.Items.Add(new Item(p[0], "♪ " + p[1]));
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media");
                foreach (string f in Directory.GetFiles(dir, "*.wav"))
                {
                    string n = Path.GetFileName(f);
                    cb.Items.Add(new Item("win:" + n, "Windows: " + Path.GetFileNameWithoutExtension(n)));
                }
            }
            catch { }
        }

        void SelectSound(ComboBox cb, string v)
        {
            for (int i = 0; i < cb.Items.Count; i++)
                if (((Item)cb.Items[i]).Value == v) { cb.SelectedIndex = i; return; }
            if (v != null && v.StartsWith("file:"))
            {
                Item it = new Item(v, T.S("Файл: ") + Path.GetFileName(v.Substring(5)));
                cb.Items.Add(it); cb.SelectedItem = it; return;
            }
            cb.SelectedIndex = 0;
        }

        string SoundValue(ComboBox cb, string def)
        {
            return cb.SelectedItem == null ? def : ((Item)cb.SelectedItem).Value;
        }

        void BrowseSound(ComboBox cb)
        {
            OpenFileDialog d = new OpenFileDialog();
            d.Filter = T.S("Звуки (*.wav;*.mp3;*.wma;*.m4a)|*.wav;*.mp3;*.wma;*.m4a|Все файлы|*.*");
            if (d.ShowDialog(this) == DialogResult.OK) SelectSound(cb, "file:" + d.FileName);
        }

        void UpdateEnabled()
        {
            string m = cbMode.SelectedItem == null ? "once" : ((Item)cbMode.SelectedItem).Value;
            numRepeat.Enabled = m == "repeat";
            numInterval.Enabled = m != "once";
            numMax.Enabled = m == "until";
            chkPopup.Enabled = m != "until";
            if (m == "until") chkPopup.Checked = true;
        }

        void SwitchEvent()
        {
            if (lbEvents.SelectedIndex < 0) return;
            if (cur >= 0) SaveDetail();
            cur = lbEvents.SelectedIndex;
            LoadDetail();
        }

        void LoadDetail()
        {
            loading = true;
            string k = Cfg.Keys[cur];
            EventCfg e = cfg.Events[k];
            lblHint.Text = Cfg.Hint(k);
            SelectSound(cbSound, e.Sound);
            tbVol.Value = Math.Max(0, Math.Min(100, e.Volume));
            for (int i = 0; i < cbMode.Items.Count; i++) if (((Item)cbMode.Items[i]).Value == e.Mode) cbMode.SelectedIndex = i;
            if (cbMode.SelectedIndex < 0) cbMode.SelectedIndex = 0;
            numRepeat.Value = Math.Max(1, Math.Min(99, e.Repeat));
            numInterval.Value = Math.Max(1, Math.Min(600, e.Interval));
            numMax.Value = Math.Max(5, Math.Min(3600, e.MaxSeconds));
            chkSpeak.Checked = e.Speak;
            txtSpeech.Text = e.Speech;
            chkPopup.Checked = e.Popup;
            txtCmd.Text = e.Command;
            UpdateEnabled();
            loading = false;
        }

        void SaveDetail()
        {
            if (cur < 0) return;
            EventCfg e = cfg.Events[Cfg.Keys[cur]];
            e.Sound = SoundValue(cbSound, e.Sound);
            e.Volume = tbVol.Value;
            if (cbMode.SelectedItem != null) e.Mode = ((Item)cbMode.SelectedItem).Value;
            e.Repeat = (int)numRepeat.Value; e.Interval = (int)numInterval.Value; e.MaxSeconds = (int)numMax.Value;
            e.Speak = chkSpeak.Checked; e.Speech = txtSpeech.Text; e.Popup = chkPopup.Checked; e.Command = txtCmd.Text.Trim();
        }

        void LoadGeneral()
        {
            loading = true;
            rbAlarm.Checked = cfg.Mode == "alarm"; rbNotify.Checked = !rbAlarm.Checked;
            chkFinal.Checked = cfg.FinalOnly;
            numBg.Value = Math.Max(0, Math.Min(600, cfg.BgWaitMinutes));
            chkWin.Checked = Autostart.IsEnabled();
            chkWithClaude.Checked = cfg.AutoStartWithClaude;
            chkMuted.Checked = cfg.Muted;
            chkQuiet.Checked = cfg.QuietOn;
            TimeSpan a, b;
            if (!TimeSpan.TryParse(cfg.QuietFrom, out a)) a = new TimeSpan(23, 0, 0);
            if (!TimeSpan.TryParse(cfg.QuietTo, out b)) b = new TimeSpan(8, 0, 0);
            dtFrom.Value = DateTime.Today.Add(a); dtTo.Value = DateTime.Today.Add(b);
            tbMaster.Value = Math.Max(0, Math.Min(100, cfg.Volume));
            lblVol.Text = tbMaster.Value + "%";
            chkStopResp.Checked = cfg.StopOnRespond;
            chkMinOn.Checked = cfg.MinOn;
            numMin.Value = (decimal)Math.Max(0.1, Math.Min(600, cfg.MinMinutes));
            numMin.Enabled = cfg.MinOn;
            cbVoice.SelectedIndex = 0;
            for (int i = 0; i < cbVoice.Items.Count; i++) if (((Item)cbVoice.Items[i]).Value == cfg.Voice) cbVoice.SelectedIndex = i;
            for (int i = 0; i < Cfg.Keys.Length; i++) lbEvents.SetItemChecked(i, cfg.Events[Cfg.Keys[i]].Enabled);
            SelectSound(cbAlarmSound, cfg.AlarmSound);
            chkBuzz.Checked = cfg.AlarmBuzz; chkForce.Checked = cfg.AlarmForceVolume; chkFlash.Checked = cfg.AlarmFlash;
            numAlarmMax.Value = Math.Max(0, Math.Min(600, cfg.AlarmMaxMinutes));
            numAlarmSnooze.Value = Math.Max(1, Math.Min(120, cfg.AlarmSnoozeMinutes));
            txtTopic.Text = cfg.AlarmTopic ?? "";
            RefreshSnooze();
            loading = false;
        }

        void CollectGeneral()
        {
            SaveDetail();
            cfg.Mode = rbAlarm.Checked ? "alarm" : "notify";
            cfg.FinalOnly = chkFinal.Checked;
            cfg.BgWaitMinutes = (int)numBg.Value;
            cfg.AutoStartWithClaude = chkWithClaude.Checked;
            cfg.Muted = chkMuted.Checked;
            cfg.QuietOn = chkQuiet.Checked;
            cfg.QuietFrom = dtFrom.Value.ToString("HH:mm");
            cfg.QuietTo = dtTo.Value.ToString("HH:mm");
            cfg.Volume = tbMaster.Value;
            cfg.StopOnRespond = chkStopResp.Checked;
            cfg.MinOn = chkMinOn.Checked;
            cfg.MinMinutes = (double)numMin.Value;
            cfg.Voice = cbVoice.SelectedItem == null ? "" : ((Item)cbVoice.SelectedItem).Value;
            cfg.AlarmSound = SoundValue(cbAlarmSound, cfg.AlarmSound);
            cfg.AlarmBuzz = chkBuzz.Checked; cfg.AlarmForceVolume = chkForce.Checked; cfg.AlarmFlash = chkFlash.Checked;
            cfg.AlarmMaxMinutes = (int)numAlarmMax.Value; cfg.AlarmSnoozeMinutes = (int)numAlarmSnooze.Value;
            cfg.AlarmTopic = txtTopic.Text.Trim();
        }

        void Snooze(int minutes)
        {
            cfg.MuteUntil = DateTime.UtcNow.AddMinutes(minutes).Ticks;
            cfg.Save();
            RefreshSnooze();
        }

        int TomorrowMinutes()
        {
            DateTime t = DateTime.Today.AddDays(1).AddHours(8);
            return (int)Math.Max(1, (t - DateTime.Now).TotalMinutes);
        }

        void RefreshSnooze()
        {
            if (cfg.MuteUntil > DateTime.UtcNow.Ticks)
                lblSnooze.Text = T.S("Тишина до ") + new DateTime(cfg.MuteUntil, DateTimeKind.Utc).ToLocalTime().ToString("dd.MM HH:mm");
            else lblSnooze.Text = "";
        }

        void RefreshStatus()
        {
            bool on = Hooks.IsInstalled();
            lblStatus.Text = on ? T.S("● Подключено: Claude Code будет звонить") : T.S("○ Не подключено");
            lblStatus.ForeColor = on ? Color.FromArgb(30, 140, 70) : Color.Gray;
            btnToggle.Text = on ? T.S("Отключить от Claude Code") : T.S("Подключить к Claude Code");
        }

        void OnToggle()
        {
            try
            {
                CollectGeneral(); cfg.Save();
                if (Hooks.IsInstalled()) Hooks.Uninstall();
                else
                {
                    Hooks.Install(cfg);
                    MessageBox.Show(this, T.S("Готово. Хуки добавлены в\n") + Paths.ClaudeSettings +
                        T.S("\n\nОткройте /hooks в Claude Code или перезапустите уже запущенные сессии, чтобы они подхватили хуки."),
                        "Claude Alarm", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Claude Alarm", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            RefreshStatus();
        }

        void DoSave(bool report)
        {
            try
            {
                CollectGeneral();
                cfg.Save();
                if (Hooks.IsInstalled()) Hooks.Install(cfg);
                if (Autostart.IsEnabled() != chkWin.Checked) Autostart.Set(chkWin.Checked);
                RefreshTray();
                if (report) lblSaved.Text = T.S("Сохранено ") + DateTime.Now.ToString("HH:mm:ss");
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Claude Alarm", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            RefreshStatus();
        }

        void TestCurrent()
        {
            if (cur < 0) return;
            try
            {
                CollectGeneral(); cfg.Save();
                HookRunner.SpawnTest(Cfg.Keys[cur], @"C:\Projects\demo-project", T.S("Тестовый сигнал"), false);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message); }
        }

        void TestAlarm()
        {
            try
            {
                CollectGeneral(); cfg.Save();
                HookRunner.SpawnTest("Stop", @"C:\Projects\demo-project", T.S("Тест будильника"), true);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message); }
        }

        void ToggleLanguage()
        {
            try
            {
                CollectGeneral();
                cfg.Lang = T.Ru ? "en" : "ru";
                T.Ru = cfg.Lang == "ru";
                cfg.LocalizeDefaults();
                cfg.Save();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message); }
            SuspendLayout();
            List<Control> old = new List<Control>(); foreach (Control x in Controls) old.Add(x);
            foreach (Control ctl in old) { Controls.Remove(ctl); ctl.Dispose(); }
            cur = -1;
            Build();
            LoadGeneral();
            RefreshStatus();
            Text = T.S("Claude Alarm — звук для Claude Code");
            lbEvents.SelectedIndex = 0;
            if (tray != null) { BuildTrayMenu(); RefreshTray(); }
            ResumeLayout(true);
        }

        // ---------------- tray
        void BuildTray()
        {
            tray = new NotifyIcon();
            tray.Icon = Icon ?? SystemIcons.Application;
            tray.Visible = true;
            BuildTrayMenu();
            tray.MouseDoubleClick += delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowFromTray(); };
            RefreshTray();

            showEvt = new EventWaitHandle(false, EventResetMode.AutoReset, Paths.Kernel("ClaudeAlarmShow"));
            Thread th = new Thread(delegate ()
            {
                while (true)
                {
                    showEvt.WaitOne();
                    try { BeginInvoke(new MethodInvoker(ShowFromTray)); } catch { return; }
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void BuildTrayMenu()
        {
            ContextMenuStrip old = tray.ContextMenuStrip;
            ContextMenuStrip m = new ContextMenuStrip();
            m.Items.Add(T.S("Открыть настройки"), null, delegate { ShowFromTray(); });
            m.Items.Add(new ToolStripSeparator());
            miNotify = new ToolStripMenuItem(T.S("Режим: Уведомление"), null, delegate { SetModeFromTray("notify"); });
            miAlarm = new ToolStripMenuItem(T.S("Режим: Будильник"), null, delegate { SetModeFromTray("alarm"); });
            m.Items.Add(miNotify); m.Items.Add(miAlarm);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(T.S("Тишина на 30 минут"), null, delegate { MuteFromTray(30); });
            m.Items.Add(T.S("Тишина на 1 час"), null, delegate { MuteFromTray(60); });
            m.Items.Add(T.S("Тишина до завтра (8:00)"), null, delegate { MuteFromTray(TomorrowMinutes()); });
            m.Items.Add(T.S("Снять тишину"), null, delegate { MuteFromTray(0); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(T.S("Остановить звон"), null, delegate { HookRunner.SignalPrompt(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(T.S("Выход"), null, delegate { reallyExit = true; Close(); });
            m.Opening += delegate { cfg = Cfg.Load(); miNotify.Checked = cfg.Mode != "alarm"; miAlarm.Checked = cfg.Mode == "alarm"; };
            tray.ContextMenuStrip = m;
            if (old != null) old.Dispose();
        }

        void RefreshTray()
        {
            if (tray == null) return;
            Cfg c = Cfg.Load();
            string t = "Claude Alarm — " + (c.Mode == "alarm" ? T.S("будильник") : T.S("уведомление"));
            if (c.Muted) t += T.S(" (звук выключен)");
            else if (c.MuteUntil > DateTime.UtcNow.Ticks) t += T.S(" (тишина до ") + new DateTime(c.MuteUntil, DateTimeKind.Utc).ToLocalTime().ToString("HH:mm") + ")";
            tray.Text = t.Length > 63 ? t.Substring(0, 63) : t;
        }

        void SetModeFromTray(string mode)
        {
            Cfg c = Cfg.Load(); c.Mode = mode; c.Save();
            ReloadAfterTray();
        }

        void MuteFromTray(int minutes)
        {
            Cfg c = Cfg.Load();
            if (minutes <= 0) { c.MuteUntil = 0; c.Muted = false; } else c.MuteUntil = DateTime.UtcNow.AddMinutes(minutes).Ticks;
            c.Save();
            ReloadAfterTray();
        }

        void ReloadAfterTray()
        {
            cfg = Cfg.Load();
            LoadGeneral(); if (cur >= 0) LoadDetail();
            RefreshTray();
        }

        void ShowFromTray()
        {
            shownOnce = true;
            cfg = Cfg.Load();
            LoadGeneral(); if (cur >= 0) LoadDetail();
            RefreshStatus();
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            bool snapMode = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CLAUDE_ALARM_SNAP"));
            if (!snapMode && Visible) DoSave(false); // when hidden there is nothing unsaved (and controls may be stale)
            if (!snapMode && tray != null && !reallyExit && (e.CloseReason == CloseReason.UserClosing || e.CloseReason == CloseReason.None))
            {
                e.Cancel = true;
                Hide();
                if (!balloonShown)
                {
                    balloonShown = true;
                    tray.ShowBalloonTip(3000, T.S("Claude Alarm продолжает работать"), T.S("Значок остался в трее у часов. Правый клик — меню, «Выход» — закрыть совсем."), ToolTipIcon.Info);
                }
                return;
            }
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            base.OnFormClosing(e);
        }
    }
}











