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
    // Artwork for the things the pet chases (desktop cursor, in-game overlay) and the app icon.
    static class YarnArt
    {
        // Order matters (saved by index). Add new toys at the end.
        public static readonly string[] ToyNames = new string[] { "Yarn - pink", "Yarn - blue", "Yarn - green", "Yarn - purple", "Yarn - yellow", "Fish", "Laser dot", "Carrot" };
        const int Fish = 5, Laser = 6, Carrot = 7;
        static bool Pointed(int toy) { return toy == Fish || toy == Carrot; } // drawn nose-first from the click point

        // dark outline, main, light wrap, deep wrap
        static readonly int[][] YarnCols = new int[][] {
            new int[] { 0x7A1F36, 0xE5486B, 0xF796AC, 0xB8304F },
            new int[] { 0x1F3F7A, 0x4884E5, 0x96BAF7, 0x3060B8 },
            new int[] { 0x1F6A3A, 0x43C06F, 0x96E8B0, 0x2E9552 },
            new int[] { 0x4B1F7A, 0x9A56E0, 0xC7A0F5, 0x7437B8 },
            new int[] { 0x7A5A10, 0xF2C14E, 0xFBE39A, 0xC99A2A }
        };
        static int Clamp(int toy) { return Math.Max(0, Math.Min(ToyNames.Length - 1, toy)); }
        static Color[] Cols(int toy)
        {
            int[] c = YarnCols[toy < YarnCols.Length ? toy : 0];
            return new Color[] { Palette.C(c[0]), Palette.C(c[1]), Palette.C(c[2]), Palette.C(c[3]) };
        }

        // Where things are on the 32x32 cursor grid: the click point, and the middle of the toy (what the pet runs to).
        public static void Anchor(int toy, out float hotX, out float hotY, out float midX, out float midY)
        {
            toy = Clamp(toy);
            if (toy == Laser) { hotX = 16; hotY = 16; midX = 16; midY = 16; }
            else if (Pointed(toy)) { hotX = 2; hotY = 2; midX = 11; midY = 11; }
            else { hotX = 2; hotY = 2; midX = 19.5f; midY = 19.5f; }
        }

        static Graphics Begin(Bitmap b)
        {
            Graphics g = Graphics.FromImage(b);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            return g;
        }

        static void DrawYarnBall(Graphics g, float cx, float cy, float r, Color[] c)
        {
            float ow = r * 0.114f, lw = r * 0.124f;
            using (SolidBrush bo = new SolidBrush(c[0])) g.FillEllipse(bo, cx - r - ow, cy - r - ow, 2 * (r + ow), 2 * (r + ow));
            using (SolidBrush bm = new SolidBrush(c[1])) g.FillEllipse(bm, cx - r, cy - r, 2 * r, 2 * r);
            GraphicsState st = g.Save();
            using (GraphicsPath clip = new GraphicsPath())
            {
                clip.AddEllipse(cx - r, cy - r, 2 * r, 2 * r);
                g.SetClip(clip, CombineMode.Intersect);
                using (Pen pd = new Pen(c[3], lw)) using (Pen pl = new Pen(c[2], lw))
                {
                    for (int i = -2; i <= 2; i++)
                    {
                        float o = i * r * 0.42f;
                        g.DrawEllipse(pd, cx - r * 1.6f + o, cy - r * 0.55f + o * 0.5f, r * 3.2f, r * 1.1f);
                    }
                    g.TranslateTransform(cx, cy); g.RotateTransform(62f); g.TranslateTransform(-cx, -cy);
                    for (int i = -1; i <= 1; i++)
                    {
                        float o = i * r * 0.5f;
                        g.DrawEllipse(pl, cx - r * 1.5f, cy - r * 0.5f + o, r * 3f, r * 1.0f);
                    }
                }
            }
            g.Restore(st);
            using (SolidBrush hl = new SolidBrush(Color.FromArgb(120, 255, 255, 255))) g.FillEllipse(hl, cx - r * 0.62f, cy - r * 0.68f, r * 0.5f, r * 0.34f);
        }

        static void DrawStrand(Graphics g, PointF a, PointF c1, PointF c2, PointF d, float wOut, float wIn, Color[] c)
        {
            using (Pen po = new Pen(c[0], wOut)) using (Pen pi = new Pen(c[1], wIn))
            {
                po.StartCap = LineCap.Round; po.EndCap = LineCap.Round; pi.StartCap = LineCap.Round; pi.EndCap = LineCap.Round;
                g.DrawBezier(po, a, c1, c2, d);
                g.DrawBezier(pi, a, c1, c2, d);
            }
        }

        // Fish on the 32-unit grid, nose (the click point) at (2,2), body running down-right.
        static void DrawFish(Graphics g)
        {
            Color body = Palette.C(0x3FA7D6), edge = Palette.C(0x1B4F72), belly = Palette.C(0xBEE6F5);
            GraphicsState st = g.Save();
            g.TranslateTransform(2, 2); g.RotateTransform(45f);
            using (SolidBrush be = new SolidBrush(edge)) using (SolidBrush bb = new SolidBrush(body)) using (SolidBrush bl = new SolidBrush(belly))
            {
                g.FillPolygon(be, new PointF[] { new PointF(19, 0), new PointF(30, -7.5f), new PointF(30, 7.5f) });
                g.FillPolygon(bb, new PointF[] { new PointF(21, 0), new PointF(28.6f, -5.2f), new PointF(28.6f, 5.2f) });
                g.FillEllipse(be, 12 - 12.2f, -7.2f, 24.4f, 14.4f);
                g.FillEllipse(bb, 1, -6, 22, 12);
                GraphicsState st2 = g.Save();
                using (GraphicsPath clip = new GraphicsPath())
                {
                    clip.AddEllipse(1, -6, 22, 12);
                    g.SetClip(clip, CombineMode.Intersect);
                    g.FillEllipse(bl, 0, 1, 22, 8);
                }
                g.Restore(st2);
                using (Pen gp = new Pen(edge, 1.0f)) g.DrawArc(gp, 3, -5, 10, 10, -57, 114);
                g.FillEllipse(Brushes.White, 4.6f - 1.7f, -1.8f - 1.7f, 3.4f, 3.4f);
                using (SolidBrush pu = new SolidBrush(Palette.C(0x141E28))) g.FillEllipse(pu, 4.3f - 0.9f, -1.8f - 0.9f, 1.8f, 1.8f);
            }
            g.Restore(st);
        }

        // Carrot on the 32-unit grid, tip (the click point) at (2,2), leaves at the far end.
        static void DrawCarrot(Graphics g)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(2, 2); g.RotateTransform(45f);
            using (SolidBrush leaf = new SolidBrush(Palette.C(0x4CAF50))) using (Pen leafEdge = new Pen(Palette.C(0x2E7D32), 1.6f))
            {
                float[] lx = new float[] { 26f, 26f, 27.5f }, ly = new float[] { -4.2f, 4.2f, 0f };
                for (int i = 0; i < 3; i++)
                {
                    g.DrawEllipse(leafEdge, lx[i] - 4.8f, ly[i] - 2.3f, 9.6f, 4.6f);
                    g.FillEllipse(leaf, lx[i] - 4.8f, ly[i] - 2.3f, 9.6f, 4.6f);
                }
            }
            PointF[] body = new PointF[] { new PointF(0, 0), new PointF(20, -6.2f), new PointF(23.5f, 0), new PointF(20, 6.2f) };
            using (Pen edge = new Pen(Palette.C(0xB8560A), 2.4f)) using (SolidBrush fill = new SolidBrush(Palette.C(0xF28C28)))
            {
                edge.LineJoin = LineJoin.Round;
                g.DrawPolygon(edge, body);
                g.FillPolygon(fill, body);
            }
            using (Pen ridge = new Pen(Palette.C(0xD06E12), 1.0f))
            {
                ridge.StartCap = LineCap.Round; ridge.EndCap = LineCap.Round;
                g.DrawLine(ridge, 8f, -1.4f, 9.2f, 0f);
                g.DrawLine(ridge, 13f, -2.6f, 14.2f, 0f);
                g.DrawLine(ridge, 17.5f, -3.6f, 18.7f, 0f);
            }
            g.Restore(st);
        }

        static void DrawPointed(Graphics g, int toy) { if (toy == Carrot) DrawCarrot(g); else DrawFish(g); }

        static void DrawLaser(Graphics g, float cx, float cy, float r)
        {
            float[] q = new float[] { 1.0f, 0.72f, 0.48f };
            int[] a = new int[] { 36, 78, 255 };
            for (int i = 0; i < 3; i++)
                using (SolidBrush b = new SolidBrush(Color.FromArgb(a[i], 255, 45, 45))) g.FillEllipse(b, cx - r * q[i], cy - r * q[i], 2 * r * q[i], 2 * r * q[i]);
            using (SolidBrush w = new SolidBrush(Color.FromArgb(255, 255, 235, 235))) g.FillEllipse(w, cx - r * 0.2f, cy - r * 0.2f, r * 0.4f, r * 0.4f);
        }

        // App / tray icon: a plain pink ball.
        public static Bitmap RenderIcon(int px)
        {
            Bitmap b = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (Graphics g = Begin(b)) { g.ScaleTransform(px / 32f, px / 32f); DrawYarnBall(g, 16, 16, 13.5f, Cols(0)); }
            return b;
        }

        // Desktop cursor image, px by px, drawn on the 32-unit grid (see Anchor for the click point).
        public static Bitmap RenderCursor(int toy, int px)
        {
            toy = Clamp(toy);
            Bitmap b = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (Graphics g = Begin(b))
            {
                g.ScaleTransform(px / 32f, px / 32f);
                if (toy == Laser) DrawLaser(g, 16, 16, 11);
                else if (Pointed(toy)) DrawPointed(g, toy);
                else
                {
                    Color[] c = Cols(toy);
                    DrawStrand(g, new PointF(2.2f, 2.2f), new PointF(11f, 1.5f), new PointF(3f, 12f), new PointF(12.5f, 12.5f), 4.2f, 2.0f, c);
                    DrawYarnBall(g, 19.5f, 19.5f, 10.5f, c);
                }
            }
            return b;
        }

        // Toy sized to sit on top of a game cursor of 'sz' pixels. (padX, padY) is the click point inside the bitmap;
        // (midX, midY) is the middle of the toy measured from the click point.
        public static Bitmap RenderGame(int toy, int sz, out int padX, out int padY, out float midX, out float midY)
        {
            toy = Clamp(toy);
            if (toy == Laser)
            {
                int n = (int)Math.Ceiling(sz * 1.4f) | 1;
                Bitmap lb = new Bitmap(n, n, PixelFormat.Format32bppArgb);
                using (Graphics g = Begin(lb)) DrawLaser(g, n / 2f, n / 2f, n * 0.46f);
                padX = n / 2; padY = n / 2; midX = 0; midY = 0;
                return lb;
            }
            if (Pointed(toy))
            {
                float k = sz * 1.5f / 32f;
                int n = (int)Math.Ceiling(32 * k) + 2;
                Bitmap fb = new Bitmap(n, n, PixelFormat.Format32bppArgb);
                using (Graphics g = Begin(fb)) { g.ScaleTransform(k, k); DrawPointed(g, toy); }
                padX = (int)Math.Round(2 * k); padY = padX; midX = 9 * k; midY = 9 * k;
                return fb;
            }
            int pad = (int)Math.Ceiling(sz * 0.10f) + 2;
            int px = (int)Math.Ceiling(pad + sz * 1.30f) + 3;
            Bitmap b = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (Graphics g = Begin(b))
            {
                Color[] c = Cols(toy);
                DrawStrand(g, new PointF(pad, pad), new PointF(pad + sz * 0.20f, pad), new PointF(pad + sz * 0.02f, pad + sz * 0.20f), new PointF(pad + sz * 0.20f, pad + sz * 0.20f), sz * 0.135f, sz * 0.065f, c);
                DrawYarnBall(g, pad + sz * 0.54f, pad + sz * 0.54f, sz * 0.64f, c);
            }
            padX = pad; padY = pad; midX = sz * 0.54f; midY = sz * 0.54f;
            return b;
        }
    }
}
