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
    // One app the toy overlay is active in. Match is a lowercase process-name prefix ("wow" matches Wow.exe, WowClassic.exe).
    class GameProfile
    {
        public string Match = "", Name = "";
        public bool Enabled = true, CoverAll;
        public bool HasDef; public uint DefHash;   // learned "normal pointer" image for this app
        public override string ToString() { return Name + "   [" + Match + "]"; }
    }

    // One pet on screen.
    class PetSpec
    {
        public int Coat, Acc, SizeIdx = 1;
    }

    class Config
    {
        public const int MaxPets = 4;
        public static readonly float[] Sizes = new float[] { 0.75f, 1.0f, 1.4f, 1.9f };
        public static readonly string[] SizeNames = new string[] { "Small", "Medium", "Large", "Huge" };

        public int Toy;
        public bool Roam;   // free roam: pets wander on their own and only chase when the toy comes close
        public bool YarnCursor = true, HideFullscreen = true, GameMode = true, Hotkey = true, FirstRun = true;
        public readonly List<PetSpec> Pets = new List<PetSpec>();
        public readonly List<GameProfile> Games = new List<GameProfile>();

        public static string FilePath
        {
            get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "YarnCat"), "settings.txt"); }
        }

        static string Clean(string v) { return v.Replace("|", " ").Replace(";", " ").Replace("\r", " ").Replace("\n", " ").Trim(); }
        static int Range(int v, int count) { return Math.Max(0, Math.Min(count - 1, v)); }

        void AddDefaultGames()
        {
            string[,] d = new string[,] { { "wow", "World of Warcraft" }, { "ffxiv", "Final Fantasy XIV" }, { "pathofexile", "Path of Exile 1 & 2" } };
            for (int i = 0; i < d.GetLength(0); i++)
            {
                GameProfile g = new GameProfile(); g.Match = d[i, 0]; g.Name = d[i, 1];
                Games.Add(g);
            }
        }

        public static Config Load()
        {
            Config c = new Config();
            bool sawGames = false;
            int oldSize = 1, oldColor = 0, oldHat = 0; // settings from before pets were a list
            try
            {
                if (File.Exists(FilePath))
                {
                    c.FirstRun = false;
                    foreach (string raw in File.ReadAllText(FilePath).Split(new char[] { '\n', '\r', ';' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int eq = raw.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = raw.Substring(0, eq).Trim(), v = raw.Substring(eq + 1).Trim();
                        if (k == "app")
                        {
                            string[] f = v.Split('|');
                            if (f.Length < 4 || f[0].Length == 0) continue;
                            GameProfile g = new GameProfile();
                            g.Match = f[0].ToLowerInvariant(); g.Name = f[1]; g.Enabled = f[2] == "1"; g.CoverAll = f[3] == "1";
                            uint h;
                            if (f.Length > 4 && uint.TryParse(f[4], out h)) { g.HasDef = true; g.DefHash = h; }
                            c.Games.Add(g); sawGames = true;
                            continue;
                        }
                        if (k == "pet")
                        {
                            string[] f = v.Split('|');
                            int a, b, d;
                            if (f.Length < 3 || !int.TryParse(f[0], out a) || !int.TryParse(f[1], out b) || !int.TryParse(f[2], out d)) continue;
                            if (c.Pets.Count >= MaxPets) continue;
                            PetSpec ps = new PetSpec();
                            ps.Coat = Range(a, Palette.All.Length); ps.Acc = Range(b, Accessory.Names.Length); ps.SizeIdx = Range(d, Sizes.Length);
                            c.Pets.Add(ps);
                            continue;
                        }
                        if (k == "apps") { sawGames = true; continue; } // marker: the list was saved (possibly empty)
                        int n; if (!int.TryParse(v, out n)) continue;
                        if (k == "size") oldSize = n;
                        else if (k == "color") oldColor = n;
                        else if (k == "hat") oldHat = n;
                        else if (k == "toy") c.Toy = Range(n, YarnArt.ToyNames.Length);
                        else if (k == "roam") c.Roam = n != 0;
                        else if (k == "yarn") c.YarnCursor = n != 0;
                        else if (k == "hidefs") c.HideFullscreen = n != 0;
                        else if (k == "game") c.GameMode = n != 0;
                        else if (k == "hotkey") c.Hotkey = n != 0;
                    }
                }
            }
            catch { }
            if (!sawGames) c.AddDefaultGames();
            if (c.Pets.Count == 0)
            {
                PetSpec ps = new PetSpec();
                ps.Coat = Range(oldColor, Palette.All.Length); ps.Acc = oldHat != 0 ? 1 : 0; ps.SizeIdx = Range(oldSize, Sizes.Length);
                c.Pets.Add(ps);
            }
            return c;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("toy=" + Toy);
                sb.AppendLine("roam=" + (Roam ? 1 : 0));
                sb.AppendLine("yarn=" + (YarnCursor ? 1 : 0));
                sb.AppendLine("hidefs=" + (HideFullscreen ? 1 : 0));
                sb.AppendLine("game=" + (GameMode ? 1 : 0));
                sb.AppendLine("hotkey=" + (Hotkey ? 1 : 0));
                foreach (PetSpec p in Pets) sb.AppendLine("pet=" + p.Coat + "|" + p.Acc + "|" + p.SizeIdx);
                sb.AppendLine("apps=" + Games.Count);
                foreach (GameProfile g in Games)
                    sb.AppendLine("app=" + Clean(g.Match) + "|" + Clean(g.Name) + "|" + (g.Enabled ? 1 : 0) + "|" + (g.CoverAll ? 1 : 0) + "|" + (g.HasDef ? g.DefHash.ToString() : ""));
                File.WriteAllText(FilePath, sb.ToString());
            }
            catch { }
        }

        public GameProfile Find(string processNameLower)
        {
            foreach (GameProfile g in Games)
                if (g.Match.Length > 0 && processNameLower.StartsWith(g.Match)) return g;
            return null;
        }
    }
}
