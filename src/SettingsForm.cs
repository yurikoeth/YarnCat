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
    // Animated pet preview used on the Pets tab.
    class PreviewBox : Control
    {
        public readonly CatRenderer R = new CatRenderer();
        public PreviewBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.FromArgb(255, 236, 239, 245));
            float k = Math.Min(Width / CatRenderer.CW, Height / CatRenderer.CH);
            g.TranslateTransform((Width - CatRenderer.CW * k) / 2f, (Height - CatRenderer.CH * k) / 2f);
            R.Draw(g, k);
            g.ResetTransform();
        }
    }

    // Lets the user pick a running app to add to the overlay list.
    class PickForm : Form
    {
        class Entry
        {
            public string Proc, Title;
            public override string ToString() { return Title + "   [" + Proc + ".exe]"; }
        }

        public GameProfile Picked;
        readonly ListBox list = new ListBox();

        public PickForm(Config cfg)
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Add a running app or game";
            Font = new Font("Segoe UI", 9F);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(440, 330);

            Label hint = new Label();
            hint.Text = "Start the game first, then pick it here. Only apps with a visible window are listed.";
            hint.SetBounds(12, 10, 416, 34);
            list.SetBounds(12, 48, 416, 232);
            list.IntegralHeight = false;
            Button ok = new Button(); ok.Text = "Add"; ok.SetBounds(248, 290, 86, 28);
            Button cancel = new Button(); cancel.Text = "Cancel"; cancel.SetBounds(342, 290, 86, 28);
            cancel.DialogResult = DialogResult.Cancel;
            ok.Click += delegate { Accept(); };
            list.DoubleClick += delegate { Accept(); };
            AcceptButton = ok; CancelButton = cancel;
            Controls.Add(hint); Controls.Add(list); Controls.Add(ok); Controls.Add(cancel);
            ResumeLayout(false);

            int me = Process.GetCurrentProcess().Id;
            List<string> seen = new List<string>();
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == me || p.MainWindowHandle == IntPtr.Zero) continue;
                    string t = p.MainWindowTitle;
                    if (string.IsNullOrEmpty(t)) continue;
                    string name = p.ProcessName;
                    if (seen.Contains(name.ToLowerInvariant()) || cfg.Find(name.ToLowerInvariant()) != null) continue;
                    seen.Add(name.ToLowerInvariant());
                    Entry en = new Entry();
                    en.Proc = name; en.Title = t.Length > 60 ? t.Substring(0, 60) + "..." : t;
                    list.Items.Add(en);
                }
                catch { }
                finally { p.Dispose(); }
            }
        }

        void Accept()
        {
            Entry en = list.SelectedItem as Entry;
            if (en == null) return;
            Picked = new GameProfile();
            Picked.Match = en.Proc.ToLowerInvariant();
            Picked.Name = en.Title;
            DialogResult = DialogResult.OK;
        }
    }

    class SettingsForm : Form
    {
        readonly CatForm owner;
        readonly Config cfg;
        bool loading;

        readonly PreviewBox preview = new PreviewBox();
        readonly ListBox petList = new ListBox();
        readonly Button addPet = new Button(), delPet = new Button(), randPet = new Button();
        readonly Random rng = new Random();
        readonly ComboBox animalBox = new ComboBox(), sizeBox = new ComboBox(), coatBox = new ComboBox(), accBox = new ComboBox(), toyBox = new ComboBox(), modeBox = new ComboBox();
        readonly List<int> coatMap = new List<int>(); // coat combo row -> index into Palette.All
        CheckBox gameMaster, coverBox, yarnBox, fsBox, startBox, hotkeyBox;
        readonly CheckedListBox gameList = new CheckedListBox();
        readonly Button addBtn = new Button(), removeBtn = new Button();
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer();
        readonly Stopwatch sw = new Stopwatch();

        static Label Lbl(Control parent, string text, int x, int y, int w, int h)
        {
            Label l = new Label(); l.Text = text; l.SetBounds(x, y, w, h); parent.Controls.Add(l); return l;
        }
        static CheckBox Chk(Control parent, string text, int x, int y, int w)
        {
            CheckBox c = new CheckBox(); c.Text = text; c.SetBounds(x, y, w, 24); parent.Controls.Add(c); return c;
        }
        static void Combo(Control parent, ComboBox box, string[] items, int x, int y, int w)
        {
            box.DropDownStyle = ComboBoxStyle.DropDownList; box.SetBounds(x, y, w, 24);
            foreach (string s in items) box.Items.Add(s);
            parent.Controls.Add(box);
        }

        static void Field(FlowLayoutPanel parent, string label, ComboBox box, string[] items)
        {
            Label l = new Label(); l.Text = label; l.AutoSize = true; l.Margin = new Padding(0, 4, 0, 2);
            box.DropDownStyle = ComboBoxStyle.DropDownList; box.Width = 290; box.Margin = new Padding(0, 0, 0, 6);
            foreach (string s in items) box.Items.Add(s);
            parent.Controls.Add(l); parent.Controls.Add(box);
        }

        PetSpec SelPet
        {
            get { int i = petList.SelectedIndex; return i >= 0 && i < cfg.Pets.Count ? cfg.Pets[i] : null; }
        }

        public SettingsForm(CatForm owner)
        {
            this.owner = owner; cfg = owner.Cfg;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "YarnCat settings";
            Font = new Font("Segoe UI", 9F);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(540, 458);
            if (owner.AppIcon != null) Icon = owner.AppIcon;

            TabControl tabs = new TabControl();
            tabs.SetBounds(10, 10, 520, 400);
            TabPage pet = new TabPage("Pets"), games = new TabPage("Games"), general = new TabPage("General");
            pet.UseVisualStyleBackColor = true; games.UseVisualStyleBackColor = true; general.UseVisualStyleBackColor = true;
            tabs.TabPages.Add(pet); tabs.TabPages.Add(games); tabs.TabPages.Add(general);

            // ---- Pets (auto-sized layout so labels never overlap the dropdowns at any DPI / scaling)
            pet.AutoScroll = true;
            TableLayoutPanel petGrid = new TableLayoutPanel();
            petGrid.Dock = DockStyle.Fill;
            petGrid.ColumnCount = 2; petGrid.RowCount = 1;
            petGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 186));
            petGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            petGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            petGrid.Padding = new Padding(6, 6, 6, 0);
            pet.Controls.Add(petGrid);

            TableLayoutPanel left = new TableLayoutPanel();
            left.Dock = DockStyle.Fill; left.ColumnCount = 2; left.RowCount = 4;
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            petList.IntegralHeight = false; petList.Dock = DockStyle.Fill;
            left.Controls.Add(petList, 0, 0); left.SetColumnSpan(petList, 2);
            addPet.Text = "Add pet"; addPet.AutoSize = true; addPet.Dock = DockStyle.Fill;
            delPet.Text = "Remove"; delPet.AutoSize = true; delPet.Dock = DockStyle.Fill;
            left.Controls.Add(addPet, 0, 1); left.Controls.Add(delPet, 1, 1);
            preview.Dock = DockStyle.Fill;
            left.Controls.Add(preview, 0, 2); left.SetColumnSpan(preview, 2);
            randPet.Text = "Random look"; randPet.AutoSize = true; randPet.Dock = DockStyle.Fill;
            left.Controls.Add(randPet, 0, 3); left.SetColumnSpan(randPet, 2);
            petGrid.Controls.Add(left, 0, 0);

            FlowLayoutPanel right = new FlowLayoutPanel();
            right.Dock = DockStyle.Fill; right.FlowDirection = FlowDirection.TopDown; right.WrapContents = false;
            right.Padding = new Padding(10, 0, 0, 0);
            petGrid.Controls.Add(right, 1, 0);
            Field(right, "Animal", animalBox, Species.Names);
            Field(right, "Coat", coatBox, new string[0]);
            Field(right, "Accessory", accBox, Accessory.Names);
            Field(right, "Size", sizeBox, Config.SizeNames);
            Field(right, "Toy they chase (shared by all pets)", toyBox, YarnArt.ToyNames);
            Field(right, "Behaviour (all pets)", modeBox, new string[] { "Follow the toy everywhere", "Free roam - wander, pounce when it comes close" });

            // ---- Games
            gameMaster = Chk(games, "Draw the toy over the cursor in these apps and games", 16, 12, 480);
            gameList.SetBounds(16, 42, 360, 190);
            gameList.CheckOnClick = true; gameList.IntegralHeight = false;
            games.Controls.Add(gameList);
            addBtn.Text = "Add running app..."; addBtn.SetBounds(388, 42, 112, 28);
            removeBtn.Text = "Remove"; removeBtn.SetBounds(388, 76, 112, 28);
            games.Controls.Add(addBtn); games.Controls.Add(removeBtn);
            coverBox = Chk(games, "In the selected app, cover every cursor (not just the normal pointer)", 16, 238, 480);
            Lbl(games, "YarnCat learns each app's normal pointer in the first minute or so and covers only that one, so special cursors (attack, loot, resize) still show. Works in windowed and borderless modes; exclusive fullscreen is not supported. The laser dot does not hide the game's own cursor.", 16, 266, 484, 66);

            // ---- General
            yarnBox = Chk(general, "Turn the desktop cursor into the toy", 16, 14, 480);
            fsBox = Chk(general, "Hide the pets while other fullscreen apps are in front", 16, 42, 480);
            hotkeyBox = Chk(general, "Ctrl+Alt+Y shows / hides the pets", 16, 70, 480);
            startBox = Chk(general, "Start YarnCat with Windows", 16, 98, 480);
            Label notice = Lbl(general, "YarnCat is an overlay. It only draws on top of your screen; it never reads, modifies or injects into any game. Some games have their own rules about overlays, so check a game's terms before using YarnCat there.", 16, 140, 484, 64);
            notice.ForeColor = Color.FromArgb(255, 90, 90, 100);
            Lbl(general, "YarnCat " + Application.ProductVersion, 16, 304, 300, 18).ForeColor = Color.Gray;

            Button close = new Button();
            close.Text = "Close"; close.SetBounds(440, 420, 90, 28);
            close.Click += delegate { Close(); };
            Controls.Add(tabs); Controls.Add(close);
            ResumeLayout(false);

            LoadFromConfig();

            petList.SelectedIndexChanged += delegate { if (loading) return; LoadPet(); };
            animalBox.SelectedIndexChanged += delegate
            {
                PetSpec p = SelPet;
                if (loading || p == null || animalBox.SelectedIndex < 0) return;
                if (Palette.All[p.Coat].Species != animalBox.SelectedIndex) p.Coat = Palette.FirstOf(animalBox.SelectedIndex);
                PetChanged();
            };
            coatBox.SelectedIndexChanged += delegate
            {
                PetSpec p = SelPet;
                int row = coatBox.SelectedIndex;
                if (loading || p == null || row < 0 || row >= coatMap.Count) return;
                p.Coat = coatMap[row]; PetChanged();
            };
            accBox.SelectedIndexChanged += delegate { PetSpec p = SelPet; if (loading || p == null) return; p.Acc = accBox.SelectedIndex; PetChanged(); };
            sizeBox.SelectedIndexChanged += delegate { PetSpec p = SelPet; if (loading || p == null) return; p.SizeIdx = sizeBox.SelectedIndex; PetChanged(); };
            toyBox.SelectedIndexChanged += delegate { if (loading) return; cfg.Toy = toyBox.SelectedIndex; owner.ConfigChanged(); };
            modeBox.SelectedIndexChanged += delegate { if (loading) return; cfg.Roam = modeBox.SelectedIndex == 1; owner.ConfigChanged(); };
            randPet.Click += delegate
            {
                PetSpec p = SelPet;
                if (p == null) return;
                int coat = p.Coat, acc = p.Acc;
                for (int tries = 0; tries < 20 && coat == p.Coat && acc == p.Acc; tries++)
                {
                    coat = rng.Next(Palette.All.Length);
                    acc = rng.Next(3) == 0 ? 0 : 1 + rng.Next(Accessory.Names.Length - 1); // bare-headed about a third of the time
                }
                p.Coat = coat; p.Acc = acc;
                PetChanged();
            };
            addPet.Click += delegate
            {
                if (cfg.Pets.Count >= Config.MaxPets) return;
                PetSpec p = new PetSpec();
                p.Coat = cfg.Pets.Count % Palette.All.Length;
                cfg.Pets.Add(p);
                RefreshPets(cfg.Pets.Count - 1);
                owner.ConfigChanged();
            };
            delPet.Click += delegate
            {
                int i = petList.SelectedIndex;
                if (cfg.Pets.Count <= 1 || i < 0) return;
                cfg.Pets.RemoveAt(i);
                RefreshPets(Math.Min(i, cfg.Pets.Count - 1));
                owner.ConfigChanged();
            };

            gameMaster.CheckedChanged += delegate { if (loading) return; cfg.GameMode = gameMaster.Checked; UpdateGameButtons(); owner.ConfigChanged(); };
            yarnBox.CheckedChanged += delegate { if (loading) return; cfg.YarnCursor = yarnBox.Checked; owner.ConfigChanged(); };
            fsBox.CheckedChanged += delegate { if (loading) return; cfg.HideFullscreen = fsBox.Checked; owner.ConfigChanged(); };
            hotkeyBox.CheckedChanged += delegate { if (loading) return; cfg.Hotkey = hotkeyBox.Checked; owner.ConfigChanged(); };
            startBox.CheckedChanged += delegate { if (loading) return; CatForm.SetStartup(startBox.Checked); };
            gameList.ItemCheck += delegate(object sender, ItemCheckEventArgs e)
            {
                if (loading) return;
                ((GameProfile)gameList.Items[e.Index]).Enabled = e.NewValue == CheckState.Checked;
                owner.ConfigChanged();
            };
            gameList.SelectedIndexChanged += delegate { UpdateGameButtons(); };
            coverBox.CheckedChanged += delegate
            {
                GameProfile sel = gameList.SelectedItem as GameProfile;
                if (loading || sel == null) return;
                sel.CoverAll = coverBox.Checked; owner.ConfigChanged();
            };
            addBtn.Click += delegate
            {
                using (PickForm pick = new PickForm(cfg))
                {
                    if (pick.ShowDialog(this) == DialogResult.OK && pick.Picked != null)
                    {
                        cfg.Games.Add(pick.Picked);
                        RefreshGames(); owner.ConfigChanged();
                    }
                }
            };
            removeBtn.Click += delegate
            {
                GameProfile sel = gameList.SelectedItem as GameProfile;
                if (sel == null) return;
                cfg.Games.Remove(sel);
                RefreshGames(); owner.ConfigChanged();
            };

            anim.Interval = 33;
            anim.Tick += delegate { Animate(); };
            sw.Start();
            anim.Start();
            FormClosed += delegate { anim.Stop(); anim.Dispose(); };
        }

        void LoadFromConfig()
        {
            loading = true;
            toyBox.SelectedIndex = Math.Max(0, Math.Min(toyBox.Items.Count - 1, cfg.Toy));
            modeBox.SelectedIndex = cfg.Roam ? 1 : 0;
            gameMaster.Checked = cfg.GameMode;
            yarnBox.Checked = cfg.YarnCursor;
            fsBox.Checked = cfg.HideFullscreen;
            hotkeyBox.Checked = cfg.Hotkey;
            startBox.Checked = CatForm.StartupEnabled();
            loading = false;
            RefreshPets(0);
            RefreshGames();
        }

        // ---- pets
        void RefreshPets(int select)
        {
            loading = true;
            petList.Items.Clear();
            for (int i = 0; i < cfg.Pets.Count; i++) petList.Items.Add("Pet " + (i + 1) + ": " + Species.Names[Palette.All[cfg.Pets[i].Coat].Species] + " - " + Palette.All[cfg.Pets[i].Coat].Name);
            if (cfg.Pets.Count > 0) petList.SelectedIndex = Math.Max(0, Math.Min(cfg.Pets.Count - 1, select));
            loading = false;
            LoadPet();
        }

        void LoadPet()
        {
            PetSpec p = SelPet;
            loading = true;
            addPet.Enabled = cfg.Pets.Count < Config.MaxPets;
            delPet.Enabled = cfg.Pets.Count > 1 && p != null;
            randPet.Enabled = p != null;
            animalBox.Enabled = p != null; coatBox.Enabled = p != null; accBox.Enabled = p != null; sizeBox.Enabled = p != null;
            if (p != null)
            {
                int species = Palette.All[p.Coat].Species;
                animalBox.SelectedIndex = species;
                coatBox.Items.Clear(); coatMap.Clear();
                for (int i = 0; i < Palette.All.Length; i++)
                    if (Palette.All[i].Species == species) { coatMap.Add(i); coatBox.Items.Add(Palette.All[i].Name); }
                coatBox.SelectedIndex = coatMap.IndexOf(p.Coat);
                accBox.SelectedIndex = p.Acc; sizeBox.SelectedIndex = p.SizeIdx;
                preview.R.Pal = Palette.All[p.Coat]; preview.R.Acc = p.Acc;
            }
            loading = false;
        }

        void PetChanged()
        {
            RefreshPets(petList.SelectedIndex);
            owner.ConfigChanged();
        }

        // ---- games
        void RefreshGames()
        {
            loading = true;
            gameList.Items.Clear();
            foreach (GameProfile g in cfg.Games) gameList.Items.Add(g, g.Enabled);
            loading = false;
            UpdateGameButtons();
        }

        void UpdateGameButtons()
        {
            GameProfile sel = gameList.SelectedItem as GameProfile;
            bool was = loading;
            loading = true;
            gameList.Enabled = cfg.GameMode; addBtn.Enabled = cfg.GameMode;
            removeBtn.Enabled = cfg.GameMode && sel != null;
            coverBox.Enabled = cfg.GameMode && sel != null;
            coverBox.Checked = sel != null && sel.CoverAll;
            loading = was;
        }

        void Animate()
        {
            double dt = sw.Elapsed.TotalSeconds; sw.Restart();
            CatRenderer r = preview.R;
            r.Clock += dt; r.StateTime += dt;
            double c = r.Clock % 12.0;
            CatState want = c < 3.0 ? CatState.Sit : (c < 5.0 ? CatState.Play : CatState.Run);
            if (want != r.State) { r.State = want; r.StateTime = 0; }
            r.View = c < 7.5 ? 0 : (c < 9.75 ? 1 : 2); // show the side, front and back runs in turn
            if (r.State == CatState.Run) r.RunPhase += dt * 14;
            preview.Invalidate();
        }
    }
}
