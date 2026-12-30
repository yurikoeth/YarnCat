using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace YarnCat
{
    // bare click-through, always-on-top layered window (used for the in-game yarn overlay)
    class LayerForm : Form
    {
        public LayerForm()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Text = "YarnCatYarn";
        }
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x00080000 | 0x00000020 | 0x00000080 | 0x08000000 | 0x00000008; return cp; }
        }
        protected override bool ShowWithoutActivation { get { return true; } }
    }

    // One pet on screen: its own click-through window, renderer and chase behaviour.
    class Pet
    {
        public readonly CatRenderer R = new CatRenderer();
        public float SizeFactor = 1f, SpeedMul = 1f;
        public double X, Y;      // feet position, screen pixels
        public int Side = -1;    // which side of the toy it sits on (-1 = left)
        double idleTime, alertDur, playDur = 2.5, nextPlay;
        readonly Random rng;
        readonly LayerForm win = new LayerForm();
        Bitmap canvas; int canvasW, canvasH;

        public Pet(int seed, double x, double y)
        {
            rng = new Random(seed);
            X = x; Y = y;
            nextPlay = 2 + rng.NextDouble() * 4;
            R.Seed = (float)(rng.NextDouble() * 10);
            win.Show();
        }

        public void KeepOnTop()
        {
            Native.SetWindowPos(win.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); // topmost, no move/size/activate
        }

        public void UpdateSide(double bx, float s)
        {
            if (X < bx - 24 * s) Side = -1; else if (X > bx + 24 * s) Side = 1;
        }

        // free-roam state
        bool chasing, hasSpot; double spotX, spotY, spotWait;
        // liveliness state
        double jumpT = -1, squashT, petTime; bool pounced;

        void Hop() { if (jumpT < 0) jumpT = 0; }

        // (bx, by) is the middle of the toy. rank = how many pets are already queued on this pet's side.
        // roam = wander along the bottom of the pet's monitor and only chase when the toy comes close.
        // cur = raw cursor position, click = the left button just went down, toySpeed = how fast the toy is moving (px/s).
        public void Step(double dt, double bx, double by, int rank, float s, Rectangle vs, bool roam, Native.POINT cur, bool click, double toySpeed)
        {
            R.Clock += dt;
            bool idle = R.State == CatState.Sit || R.State == CatState.Play || R.State == CatState.Sleep;
            bool wander = false;
            if (roam)
            {
                double cd = Math.Sqrt((bx - X) * (bx - X) + (by - Y) * (by - Y));
                if (chasing) { if (cd > 460 * s) chasing = false; }
                else if (cd < 150 * s) { chasing = true; hasSpot = false; }
                wander = !chasing;
            }
            else { chasing = false; hasSpot = false; }

            double gx, gy;
            if (wander)
            {
                if (idle) spotWait -= dt;
                if (!hasSpot || (idle && spotWait <= 0))
                {
                    Rectangle wa;
                    try { wa = Screen.FromPoint(new Point((int)X, (int)Y)).WorkingArea; } catch { wa = vs; }
                    spotX = wa.Left + 40 * s + rng.NextDouble() * Math.Max(1.0, wa.Width - 80 * s);
                    spotY = wa.Bottom - 2;
                    hasSpot = true;
                    // mostly short pauses; now and then a long one, which turns into a nap
                    spotWait = rng.Next(5) == 0 ? 25 + rng.NextDouble() * 20 : 3 + rng.NextDouble() * 6;
                }
                gx = spotX; gy = spotY;
            }
            else { gx = bx + Side * (48 + 46 * rank) * s; gy = by + 16 * s; }
            gx = Math.Max(vs.Left + 30 * s, Math.Min(vs.Right - 30 * s, gx));
            gy = Math.Max(vs.Top + 70 * s, Math.Min(vs.Bottom - 2, gy));
            double dx = gx - X, dy = gy - Y, dist = Math.Sqrt(dx * dx + dy * dy);

            R.StateTime += dt;
            switch (R.State)
            {
                case CatState.Sit:
                case CatState.Play:
                case CatState.Sleep:
                    idleTime += dt;
                    if (!wander) R.FaceRight = X <= bx;
                    if (dist > 70 * s)
                    {
                        if (wander && R.State != CatState.Sleep) { R.State = CatState.Run; R.StateTime = 0; } // just stroll off, no "!"
                        else
                        {
                            alertDur = (R.State == CatState.Sleep ? 0.9 : 0.28) + rank * 0.12;
                            R.State = CatState.Alert; R.StateTime = 0;
                        }
                    }
                    else if (R.State == CatState.Play)
                    {
                        if (R.StateTime > playDur) { R.State = CatState.Sit; R.StateTime = 0; nextPlay = 3 + rng.NextDouble() * 4; }
                    }
                    else if (R.State == CatState.Sit)
                    {
                        if (idleTime > (wander ? 10 : 25 + rank * 4)) { R.State = CatState.Sleep; R.StateTime = 0; }
                        else if (!wander && !R.Happy && toySpeed > 1400 * s) { R.State = CatState.Play; R.StateTime = 0; playDur = 1.2; } // toy is being wiggled right there
                        else if (!wander && !R.Happy && R.StateTime > nextPlay) { R.State = CatState.Play; R.StateTime = 0; playDur = 1.0 + rng.NextDouble() * 1.2; }
                    }
                    break;
                case CatState.Alert:
                    if (!wander) R.FaceRight = X <= bx;
                    if (R.StateTime > alertDur) { R.State = CatState.Run; R.StateTime = 0; }
                    break;
                case CatState.Run:
                    {
                        double speed = wander
                            ? Math.Min(190 * s, Math.Max(70 * s, dist * 2.0))                       // amble
                            : Math.Min(1100 * s, Math.Max(140 * s, dist * 5.5)) * SpeedMul;        // chase
                        double step = speed * dt;
                        // which way to face: side on unless the path is clearly up or down the screen
                        double adx = Math.Abs(dx), ady = Math.Abs(dy);
                        if (R.View == 0) { if (ady > adx * 1.5 && dist > 40 * s) R.View = dy > 0 ? 1 : 2; }
                        else if (ady < adx * 0.9 || dist < 12 * s) R.View = 0;
                        else R.View = dy > 0 ? 1 : 2;
                        float tiltTo = R.View == 0 ? (float)Math.Max(-16.0, Math.Min(16.0, Math.Atan2(dy, adx + 0.001) * 180.0 / Math.PI * 0.45)) : 0f;
                        R.Tilt += (tiltTo - R.Tilt) * (float)Math.Min(1.0, dt * 9);
                        if (!wander && !pounced && dist < 60 * s) { pounced = true; Hop(); } // leap the last stretch onto the toy
                        if (step >= dist || dist < 3 * s)
                        {
                            X = gx; Y = gy; idleTime = 0; R.StateTime = 0; pounced = false; R.View = 0; R.Tilt = 0;
                            if (wander) R.State = CatState.Sit;
                            else { R.FaceRight = X <= bx; R.State = CatState.Play; playDur = 1.6 + rng.NextDouble() * 1.4; }
                        }
                        else
                        {
                            X += dx / dist * step; Y += dy / dist * step;
                            if (Math.Abs(dx) > 4 * s) R.FaceRight = dx > 0;
                            R.RunPhase += step / (7.5 * s);
                        }
                    }
                    break;
            }

            // ---- liveliness: petting, clicks, hops, eye tracking
            idle = R.State == CatState.Sit || R.State == CatState.Play || R.State == CatState.Sleep;
            double pxn = (cur.x - X) / (26 * s), pyn = (cur.y - (Y - 42 * s)) / (42 * s);
            bool over = pxn * pxn + pyn * pyn < 1.0;
            if (idle && over) petTime += dt; else petTime = Math.Max(0, petTime - dt * 2);
            R.Happy = idle && petTime > 0.35;
            if (R.Happy) { R.Hearts = 1.2; if (R.State != CatState.Sleep) idleTime = 0; }
            else R.Hearts = Math.Max(0, R.Hearts - dt);
            if (click && over)
            {
                // clicked on: happy hop (and wake up)
                Hop(); R.Hearts = 1.6;
                if (R.State == CatState.Sleep) { R.State = CatState.Sit; R.StateTime = 0; idleTime = 0; }
            }

            if (jumpT >= 0)
            {
                const double jumpDur = 0.32;
                jumpT += dt;
                if (jumpT >= jumpDur) { jumpT = -1; squashT = 0.16; R.Jump = 0; }
                else R.Jump = (float)(Math.Sin(Math.PI * jumpT / jumpDur) * 13);
            }
            else R.Jump = 0;
            if (R.State == CatState.Run && R.Pal.Species == Species.Bunny)
                R.Jump = Math.Max(R.Jump, (float)Math.Abs(Math.Sin(R.RunPhase * 0.5)) * 7f); // bunnies hop
            if (squashT > 0) { squashT -= dt; R.Squash = (float)(Math.Max(0, squashT) / 0.16 * 0.10); }
            else R.Squash = 0;

            // eyes follow the toy (or look straight ahead when it is far away during free roam)
            double ex = bx - (X + (R.FaceRight ? 4 : -4) * s), ey = by - (Y - 45 * s), el = Math.Sqrt(ex * ex + ey * ey);
            float tx = 0, ty = 0;
            if (el > 1 && !(wander && el > 520 * s))
            {
                double k = Math.Min(1.0, el / (60 * s));
                tx = (float)(ex / el * k) * (R.FaceRight ? 1 : -1);
                ty = (float)(ey / el * k);
            }
            float ease = (float)Math.Min(1.0, dt * 10);
            R.LookX += (tx - R.LookX) * ease;
            R.LookY += (ty - R.LookY) * ease;
        }

        public void Render(float s, bool hidden)
        {
            int w = (int)Math.Ceiling(CatRenderer.CW * s), h = (int)Math.Ceiling(CatRenderer.CH * s);
            if (canvas == null || w != canvasW || h != canvasH)
            {
                if (canvas != null) canvas.Dispose();
                canvas = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                canvasW = w; canvasH = h;
            }
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                R.Draw(g, s);
            }
            CatForm.Push(win.Handle, canvas, (int)Math.Round(X - CatRenderer.FootX * s), (int)Math.Round(Y - CatRenderer.FootY * s), hidden ? (byte)0 : (byte)255);
        }

        public void Close()
        {
            win.Close();
            if (canvas != null) { canvas.Dispose(); canvas = null; }
        }
    }

    // The app host: an invisible window that runs the frame timer and owns the pets, the tray icon,
    // the desktop toy cursor and the in-game toy overlay.
    class CatForm : Form
    {
        public readonly Config Cfg;
        public Icon AppIcon;
        readonly List<Pet> pets = new List<Pet>();
        static readonly float[] Speeds = new float[] { 1.0f, 0.86f, 1.12f, 0.78f };

        float dpi = 1f;          // monitor scale (1.0 = 96 dpi)
        bool paused;

        // in-game overlay state
        LayerForm toyWin;
        Bitmap gameToy; int gameToyFor = -1, gameToyKind = -1, gamePadX, gamePadY; float gameMidX, gameMidY; bool toyShown;
        IntPtr lastCur = IntPtr.Zero; bool lastCurOk; int curSize; uint curHash;
        readonly Dictionary<IntPtr, GameProfile> profCache = new Dictionary<IntPtr, GameProfile>(); // window -> profile (or null)
        readonly Dictionary<string, double> learn = new Dictionary<string, double>();               // "match:cursorHash" -> seconds seen
        double cacheAge;

        bool hiddenNow;
        double fsCheck, topCheck;
        readonly Stopwatch watch = new Stopwatch();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        NotifyIcon tray;
        bool cursorApplied, hotkeyOn; int appliedToy = -1;
        bool wasDown, haveLast; Native.POINT lastCp; double toySpeed;
        SettingsForm settings;

        public CatForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "YarnCat";
            IntPtr dc = Native.GetDC(IntPtr.Zero);
            dpi = Native.GetDeviceCaps(dc, 88) / 96f; // LOGPIXELSX
            Native.ReleaseDC(IntPtr.Zero, dc);
            if (dpi < 0.5f) dpi = 1f;

            Cfg = Config.Load();
            foreach (GameProfile g in Cfg.Games) if (g.HasDef) learn[g.Match + ":" + g.DefHash] = 20; // remembered pointer gets a head start

            using (Bitmap b = YarnArt.RenderIcon(32))
            {
                IntPtr h = b.GetHicon();
                AppIcon = (Icon)Icon.FromHandle(h).Clone();
                Native.DestroyIcon(h);
            }
            BuildTray();
            if (Cfg.YarnCursor) ApplyCursor();
            Application.ApplicationExit += delegate { RestoreCursor(); Cfg.Save(); if (tray != null) tray.Visible = false; };
            AppDomain.CurrentDomain.UnhandledException += delegate { RestoreCursor(); };
            SystemEvents.SessionEnding += delegate { RestoreCursor(); };

            timer.Interval = 15;
            timer.Tick += delegate { Step(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // LAYERED | TRANSPARENT (click-through) | TOOLWINDOW | NOACTIVATE  (never painted, so it stays invisible)
                cp.ExStyle |= 0x00080000 | 0x00000020 | 0x00000080 | 0x08000000;
                return cp;
            }
        }
        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            toyWin = new LayerForm();
            toyWin.Show();
            SyncPets();
            UpdateHotkey();
            watch.Start();
            timer.Start();
            Step();
            if (Cfg.FirstRun) { Cfg.FirstRun = false; Cfg.Save(); ShowSettings(); }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == 1) paused = !paused; // WM_HOTKEY
            base.WndProc(ref m);
        }

        // ---------------------------------------------------------------- settings plumbing
        public void ShowSettings()
        {
            if (settings == null || settings.IsDisposed) settings = new SettingsForm(this);
            settings.Show();
            settings.Activate();
        }

        // Make the on-screen pets match Cfg.Pets.
        void SyncPets()
        {
            while (pets.Count > Cfg.Pets.Count)
            {
                pets[pets.Count - 1].Close();
                pets.RemoveAt(pets.Count - 1);
            }
            while (pets.Count < Cfg.Pets.Count)
            {
                Native.POINT p; Native.GetCursorPos(out p);
                int i = pets.Count;
                pets.Add(new Pet(Environment.TickCount + i * 7919, p.x - (200 + 70 * i) * dpi, p.y + (120 + 30 * (i % 2)) * dpi));
            }
            for (int i = 0; i < pets.Count; i++)
            {
                PetSpec spec = Cfg.Pets[i];
                pets[i].R.Pal = Palette.All[spec.Coat];
                pets[i].R.Acc = spec.Acc;
                pets[i].SizeFactor = Config.Sizes[spec.SizeIdx];
                pets[i].SpeedMul = Speeds[i % Speeds.Length];
            }
        }

        // Called by the settings window after it changes Cfg.
        public void ConfigChanged()
        {
            SyncPets();
            profCache.Clear();
            if (Cfg.YarnCursor) { if (!cursorApplied || appliedToy != Cfg.Toy) ApplyCursor(); } else RestoreCursor();
            UpdateHotkey();
            Cfg.Save();
        }

        void UpdateHotkey()
        {
            if (!IsHandleCreated) return;
            if (Cfg.Hotkey && !hotkeyOn) hotkeyOn = Native.RegisterHotKey(Handle, 1, 0x0001 | 0x0002, (uint)Keys.Y); // Ctrl+Alt+Y
            else if (!Cfg.Hotkey && hotkeyOn) { Native.UnregisterHotKey(Handle, 1); hotkeyOn = false; }
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool StartupEnabled()
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false)) { return k != null && k.GetValue("YarnCat") != null; } }
            catch { return false; }
        }
        public static void SetStartup(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (on) k.SetValue("YarnCat", "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue("YarnCat", false);
                }
            }
            catch { }
        }

        void BuildTray()
        {
            tray = new NotifyIcon();
            tray.Text = "YarnCat";
            tray.Icon = AppIcon;
            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem setItem = new ToolStripMenuItem("Settings...");
            setItem.Click += delegate { ShowSettings(); };
            ToolStripMenuItem pauseItem = new ToolStripMenuItem("Hide pets");
            pauseItem.Click += delegate { paused = !paused; };
            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += delegate { Application.Exit(); };
            menu.Opening += delegate { pauseItem.Checked = paused; };
            menu.Items.Add(setItem); menu.Items.Add(pauseItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { ShowSettings(); };
            tray.Visible = true;
        }

        // ---------------------------------------------------------------- desktop toy cursor
        void ApplyCursor()
        {
            try
            {
                int px = (int)Math.Round(32 * dpi);
                float hx, hy, mx, my;
                YarnArt.Anchor(Cfg.Toy, out hx, out hy, out mx, out my);
                using (Bitmap b = YarnArt.RenderCursor(Cfg.Toy, px))
                {
                    IntPtr hIcon = b.GetHicon();
                    Native.ICONINFO ii;
                    if (Native.GetIconInfo(hIcon, out ii))
                    {
                        ii.fIcon = false;
                        ii.xHotspot = (int)Math.Round(hx * px / 32f);
                        ii.yHotspot = (int)Math.Round(hy * px / 32f);
                        IntPtr cur = Native.CreateIconIndirect(ref ii);
                        if (ii.hbmColor != IntPtr.Zero) Native.DeleteObject(ii.hbmColor);
                        if (ii.hbmMask != IntPtr.Zero) Native.DeleteObject(ii.hbmMask);
                        if (cur != IntPtr.Zero && Native.SetSystemCursor(cur, Native.OCR_NORMAL)) { cursorApplied = true; appliedToy = Cfg.Toy; }
                    }
                    Native.DestroyIcon(hIcon);
                }
            }
            catch { }
        }
        void RestoreCursor()
        {
            if (!cursorApplied) return;
            cursorApplied = false; appliedToy = -1;
            Native.SystemParametersInfo(Native.SPI_SETCURSORS, 0, IntPtr.Zero, 0); // reload the user's normal cursors
        }

        // ---------------------------------------------------------------- game detection
        GameProfile ProfileFor(IntPtr root)
        {
            if (root == IntPtr.Zero) return null;
            GameProfile gp;
            if (profCache.TryGetValue(root, out gp)) return gp;
            gp = null;
            try
            {
                uint pid; Native.GetWindowThreadProcessId(root, out pid);
                using (Process pr = Process.GetProcessById((int)pid)) gp = Cfg.Find(pr.ProcessName.ToLowerInvariant());
            }
            catch { }
            profCache[root] = gp;
            return gp;
        }

        // size + fingerprint of a cursor image (works on another process's cursor handle)
        static bool ReadCursor(IntPtr hCur, out int size, out uint hash)
        {
            size = 32; hash = 0;
            Native.ICONINFO ii;
            try { if (!Native.GetIconInfo(hCur, out ii)) return false; }
            catch { return false; }
            try
            {
                IntPtr hb = ii.hbmColor != IntPtr.Zero ? ii.hbmColor : ii.hbmMask;
                if (hb == IntPtr.Zero) return false;
                using (Bitmap b = Image.FromHbitmap(hb))
                {
                    size = Math.Max(16, Math.Min(256, b.Width));
                    BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    byte[] buf = new byte[Math.Abs(d.Stride) * d.Height];
                    Marshal.Copy(d.Scan0, buf, 0, buf.Length);
                    b.UnlockBits(d);
                    uint h = 2166136261;
                    unchecked { for (int i = 0; i < buf.Length; i++) { h ^= buf[i]; h *= 16777619; } }
                    hash = h;
                }
                return true;
            }
            catch { return false; }
            finally
            {
                if (ii.hbmColor != IntPtr.Zero) Native.DeleteObject(ii.hbmColor);
                if (ii.hbmMask != IntPtr.Zero) Native.DeleteObject(ii.hbmMask);
            }
        }

        // Is the mouse over the view of an enabled app that is showing a cursor we should cover?
        bool GameCursorActive(Native.POINT cp, double dt)
        {
            if (!Cfg.GameMode) return false;
            IntPtr under = Native.WindowFromPoint(cp);
            if (under == IntPtr.Zero) return false;
            IntPtr root = Native.GetAncestor(under, 2); // GA_ROOT
            GameProfile gp = ProfileFor(root);
            if (gp == null || !gp.Enabled) return false;
            Native.POINT c = cp; Native.RECT cr;
            if (!Native.ScreenToClient(root, ref c) || !Native.GetClientRect(root, out cr)) return false;
            if (c.x < 0 || c.y < 0 || c.x >= cr.right || c.y >= cr.bottom) return false; // title bar / borders use the Windows cursor
            Native.CURSORINFO ci = new Native.CURSORINFO();
            ci.cbSize = Marshal.SizeOf(typeof(Native.CURSORINFO));
            if (!Native.GetCursorInfo(ref ci) || (ci.flags & 1) == 0 || ci.hCursor == IntPtr.Zero) return false; // hidden (e.g. mouselook)
            if (ci.hCursor != lastCur) { lastCur = ci.hCursor; lastCurOk = ReadCursor(ci.hCursor, out curSize, out curHash); }
            if (!lastCurOk) return false;
            // learn which cursor image is the app's normal pointer: the one seen for the longest
            string key = gp.Match + ":" + curHash;
            double t; learn.TryGetValue(key, out t); t += dt; learn[key] = t;
            double bt = 0;
            if (gp.HasDef) learn.TryGetValue(gp.Match + ":" + gp.DefHash, out bt);
            if (!gp.HasDef || t > bt) { gp.DefHash = curHash; gp.HasDef = true; }
            return gp.CoverAll || curHash == gp.DefHash;
        }

        bool ForegroundIsFullscreen()
        {
            try
            {
                IntPtr fg = Native.GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == Handle) return false;
                if (Cfg.GameMode)
                {
                    GameProfile gp = ProfileFor(fg);
                    if (gp != null && gp.Enabled) return false; // keep the pets around in borderless supported apps
                }
                StringBuilder sb = new StringBuilder(64);
                Native.GetClassName(fg, sb, 64);
                string cls = sb.ToString();
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return false;
                Native.RECT r; if (!Native.GetWindowRect(fg, out r)) return false;
                Rectangle b = Screen.FromHandle(fg).Bounds;
                return r.left <= b.Left && r.top <= b.Top && r.right >= b.Right && r.bottom >= b.Bottom;
            }
            catch { return false; }
        }

        // ---------------------------------------------------------------- frame
        void Step()
        {
            double dt = watch.Elapsed.TotalSeconds; watch.Restart();
            if (dt > 0.1) dt = 0.1;

            fsCheck -= dt;
            if (fsCheck <= 0) { fsCheck = 0.5; hiddenNow = Cfg.HideFullscreen && ForegroundIsFullscreen(); }
            topCheck -= dt;
            bool retop = topCheck <= 0;
            if (retop) topCheck = 2.0;
            cacheAge += dt;
            if (cacheAge > 10) { cacheAge = 0; profCache.Clear(); lastCur = IntPtr.Zero; }

            Native.POINT cp; Native.GetCursorPos(out cp);
            // (bx, by): the middle of the toy, which is what the pets run to
            double bx = cp.x + 6 * dpi, by = cp.y + 10 * dpi;
            if (Cfg.YarnCursor)
            {
                float hx, hy, mx, my;
                YarnArt.Anchor(Cfg.Toy, out hx, out hy, out mx, out my);
                bx = cp.x + (mx - hx) * dpi; by = cp.y + (my - hy) * dpi;
            }

            bool inGame = false;
            try { inGame = GameCursorActive(cp, dt); } catch { }
            if (inGame)
            {
                if (gameToy == null || gameToyFor != curSize || gameToyKind != Cfg.Toy)
                {
                    if (gameToy != null) gameToy.Dispose();
                    gameToy = YarnArt.RenderGame(Cfg.Toy, curSize, out gamePadX, out gamePadY, out gameMidX, out gameMidY);
                    gameToyFor = curSize; gameToyKind = Cfg.Toy;
                }
                Push(toyWin.Handle, gameToy, cp.x - gamePadX, cp.y - gamePadY, 255);
                toyShown = true;
                bx = cp.x + gameMidX; by = cp.y + gameMidY;
            }
            else if (toyShown && gameToy != null)
            {
                Push(toyWin.Handle, gameToy, cp.x - gamePadX, cp.y - gamePadY, 0);
                toyShown = false;
            }

            // mouse activity the pets react to
            bool down = (Native.GetAsyncKeyState(0x01) & 0x8000) != 0;
            bool click = down && !wasDown;
            wasDown = down;
            if (haveLast && dt > 0.0001)
            {
                double mx = cp.x - lastCp.x, my = cp.y - lastCp.y;
                toySpeed = toySpeed * 0.8 + Math.Sqrt(mx * mx + my * my) / dt * 0.2;
            }
            lastCp = cp; haveLast = true;

            Rectangle vs = SystemInformation.VirtualScreen;
            bool hide = hiddenNow || paused;
            int left = 0, right = 0;
            foreach (Pet pet in pets)
            {
                float s = dpi * pet.SizeFactor;
                pet.UpdateSide(bx, s);
                int rank = pet.Side < 0 ? left++ : right++;
                pet.Step(dt, bx, by, rank, s, vs, Cfg.Roam, cp, click && !hide, toySpeed);
                pet.Render(s, hide);
                if (retop) pet.KeepOnTop();
            }
        }

        public static void Push(IntPtr hwnd, Bitmap bmp, int left, int top, byte alpha)
        {
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(memDc, hBmp);
                Native.SIZE size = new Native.SIZE(bmp.Width, bmp.Height);
                Native.POINT src = new Native.POINT(0, 0);
                Native.POINT dst = new Native.POINT(left, top);
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                blend.BlendOp = 0; blend.BlendFlags = 0; blend.SourceConstantAlpha = alpha; blend.AlphaFormat = 1; // AC_SRC_ALPHA
                Native.UpdateLayeredWindow(hwnd, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2); // ULW_ALPHA
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, screenDc);
                if (hBmp != IntPtr.Zero) { Native.SelectObject(memDc, old); Native.DeleteObject(hBmp); }
                Native.DeleteDC(memDc);
            }
        }
    }
}
