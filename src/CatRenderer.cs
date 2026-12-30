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
    // Draws a pet (cat, fox, dog or bunny share one rig). Knows nothing about windows, so the overlay and the settings preview share it.
    class CatRenderer
    {
        // logical canvas (scaled by 's'): feet rest at (FootX, FootY)
        public const float CW = 120f, CH = 110f, FootX = 60f, FootY = 100f;

        public CatState State = CatState.Sit;
        public double StateTime, Clock, RunPhase;
        public bool FaceRight = true;
        public int Acc;                       // index into Accessory.Names
        // liveliness inputs, set by whoever drives the pet
        public float LookX, LookY;            // where the eyes point, -1..1 (x is in the facing direction, y is down)
        public float Jump;                    // how far off the ground, logical units
        public float Squash;                  // landing squash, 0..~0.1
        public bool Happy;                    // being petted: smiling eyes
        public double Hearts;                 // > 0 while hearts float up
        public float Seed;                    // per-pet offset so pets do not blink / twitch in sync
        public int View;                      // while running: 0 = side on, 1 = toward the viewer, 2 = away from the viewer
        public float Tilt;                    // side-on run: nose up / down, degrees (positive = heading down the screen)
        public Palette Pal = Palette.All[0];

        Graphics G; int pass; Palette P; int sp;
        Color limbC, tailC, earL, earR;
        float hatX, hatY, hatR;
        float turn = 1f;         // how far the face is turned toward the facing side (0 = straight at the viewer)
        const float OW = 2.2f;   // outline thickness (logical units)

        // Draws onto g at the current transform; the canvas is CW*s by CH*s pixels.
        public void Draw(Graphics g, float s)
        {
            G = g; P = Pal;
            limbC = P.Fur; tailC = P.Fur; earL = P.Fur; earR = P.Fur;
            sp = P.Species;
            if (P.Pat == 4) { limbC = P.Dark; tailC = P.Dark; earL = P.Dark; earR = P.Dark; }
            if (sp == Species.Fox) limbC = P.Dark; // dark legs
            if (P.Pat == 3) { tailC = Palette.PatchA; earL = Palette.PatchA; earR = Palette.PatchB; }
            using (Matrix m0 = g.Transform)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.ScaleTransform(s, s);
                // soft ground shadow: shrinks and fades as the pet leaves the ground
                float lift = Math.Max(0f, Math.Min(1f, Jump / 30f));
                float shw = 27f * (1f - lift * 0.45f);
                using (SolidBrush sh = new SolidBrush(Color.FromArgb((int)(26 * (1f - lift * 0.5f)), 0, 0, 0))) g.FillEllipse(sh, FootX - shw, FootY - 3.4f, shw * 2, 8.8f);
                using (SolidBrush sh = new SolidBrush(Color.FromArgb((int)(30 * (1f - lift * 0.5f)), 0, 0, 0))) g.FillEllipse(sh, FootX - shw * 0.72f, FootY - 2.2f, shw * 1.44f, 6.4f);
                g.Transform = m0;
                if (FaceRight) g.ScaleTransform(s, s);
                else { g.TranslateTransform(CW * s, 0); g.ScaleTransform(-s, s); }
                // jump + squash-and-stretch about the feet
                if (Jump != 0f) g.TranslateTransform(0, -Jump);
                if (Squash != 0f)
                {
                    g.TranslateTransform(FootX, FootY);
                    g.ScaleTransform(1f + Squash * 0.6f, 1f - Squash);
                    g.TranslateTransform(-FootX, -FootY);
                }
                bool run = State == CatState.Run;
                if (run && View == 0 && Tilt != 0f)
                {
                    g.TranslateTransform(60, 80); g.RotateTransform(Tilt); g.TranslateTransform(-60, -80);
                }
                for (pass = 0; pass < 2; pass++)
                {
                    if (run && View == 1) DrawRunFront();
                    else if (run && View == 2) DrawRunBack();
                    else if (run) DrawRun();
                    else if (State == CatState.Sleep) DrawSleep();
                    else DrawSit(State == CatState.Play, State == CatState.Alert);
                }
                if (run && View == 2)
                {
                    // seen from behind the tail is in front of the body, so it gets its own outline on top
                    float tb = (float)Math.Sin(2 * RunPhase) * 1.6f;
                    for (pass = 0; pass < 2; pass++) TailUp(60, 86 + tb, (float)Math.Sin(RunPhase) * 9f);
                }
                if (Acc > 0) DrawAccessory();
                // unflipped overlays
                g.Transform = m0;
                g.ScaleTransform(s, s);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                if (State == CatState.Sleep)
                {
                    float hx = FaceRight ? 94f : CW - 100f;
                    for (int i = 0; i < 3; i++)
                    {
                        float ph = (float)((Clock * 0.45 + i / 3.0) % 1.0);
                        int a = (int)(255 * Math.Sin(ph * Math.PI));
                        using (Font f = new Font("Segoe UI", 7f + ph * 7f, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(Math.Max(0, Math.Min(255, a)), 120, 140, 220)))
                            g.DrawString("z", f, b, hx + ph * 14f + (float)Math.Sin(ph * 6f) * 2f, 66f - ph * 46f);
                    }
                }
                if (Hearts > 0)
                {
                    float hx0 = FaceRight ? 66f : CW - 66f;
                    for (int i = 0; i < 3; i++)
                    {
                        float ph = (float)((Clock * 0.7 + Seed + i / 3.0) % 1.0);
                        int a = (int)(235 * Math.Sin(ph * Math.PI) * Math.Min(1.0, Hearts * 2));
                        float cx = hx0 + (i - 1) * 13f + (float)Math.Sin(ph * 5f + i) * 3f, cy = 40f - Jump - ph * 30f, hs = 3.2f + ph * 1.6f;
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(Math.Max(0, Math.Min(255, a)), 240, 84, 120)))
                        {
                            g.FillEllipse(b, cx - hs, cy - hs, hs, hs);
                            g.FillEllipse(b, cx, cy - hs, hs, hs);
                            g.FillPolygon(b, new PointF[] { new PointF(cx - hs * 0.96f, cy - hs * 0.38f), new PointF(cx + hs * 0.96f, cy - hs * 0.38f), new PointF(cx, cy + hs * 0.80f) });
                        }
                    }
                }
                if (State == CatState.Alert)
                {
                    float hx = FaceRight ? 96f : CW - 96f - 6f;
                    using (Font f = new Font("Segoe UI", 16f, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 229, 72, 107)))
                        g.DrawString("!", f, b, hx, 30f);
                }
                g.Transform = m0;
            }
            G = null;
        }

        // ---------------------------------------------------------------- drawing helpers (two passes: outline, then fill)
        void Ell(float cx, float cy, float rx, float ry, Color c)
        {
            if (pass == 0) { using (SolidBrush b = new SolidBrush(P.Outline)) G.FillEllipse(b, cx - rx - OW, cy - ry - OW, 2 * (rx + OW), 2 * (ry + OW)); }
            else
            {
                // top-lit: lighter above, darker below, so the shape reads as round
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(cx - rx - 1, cy - ry - 1, 2 * rx + 2, 2 * ry + 2), c, c, LinearGradientMode.Vertical))
                {
                    ColorBlend cb = new ColorBlend(3);
                    cb.Colors = new Color[] { Lighten(c, 0.16f), c, Darken(c, 0.15f) };
                    cb.Positions = new float[] { 0f, 0.45f, 1f };
                    b.InterpolationColors = cb;
                    b.WrapMode = WrapMode.TileFlipXY;
                    G.FillEllipse(b, cx - rx, cy - ry, 2 * rx, 2 * ry);
                }
            }
        }
        static Color Lighten(Color c, float k)
        {
            return Color.FromArgb(c.A, (int)(c.R + (255 - c.R) * k), (int)(c.G + (255 - c.G) * k), (int)(c.B + (255 - c.B) * k));
        }
        static Color Darken(Color c, float k)
        {
            return Color.FromArgb(c.A, (int)(c.R * (1 - k)), (int)(c.G * (1 - k)), (int)(c.B * (1 - k)));
        }
        static Pen RoundPen(Color c, float w)
        {
            Pen p = new Pen(c, w);
            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
            return p;
        }
        void Limb(float x1, float y1, float x2, float y2, float w, Color c)
        {
            using (Pen p = pass == 0 ? RoundPen(P.Outline, w + 2 * OW) : RoundPen(Darken(c, 0.07f), w)) G.DrawLine(p, x1, y1, x2, y2);
        }
        void Bez(float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4, float w, Color c)
        {
            using (Pen p = pass == 0 ? RoundPen(P.Outline, w + 2 * OW) : RoundPen(c, w)) G.DrawBezier(p, x1, y1, x2, y2, x3, y3, x4, y4);
        }
        void Tri(float x1, float y1, float x2, float y2, float x3, float y3, Color c)
        {
            PointF[] pts = new PointF[] { new PointF(x1, y1), new PointF(x2, y2), new PointF(x3, y3) };
            if (pass == 0)
            {
                using (SolidBrush b = new SolidBrush(P.Outline)) G.FillPolygon(b, pts);
                using (Pen p = RoundPen(P.Outline, 2 * OW)) G.DrawPolygon(p, pts);
            }
            else { using (SolidBrush b = new SolidBrush(c)) G.FillPolygon(b, pts); }
        }
        void Line(float x1, float y1, float x2, float y2, float w, Color c)
        {
            using (Pen p = RoundPen(c, w)) G.DrawLine(p, x1, y1, x2, y2);
        }
        void Dot(float cx, float cy, float rx, float ry, Color c)
        {
            using (SolidBrush b = new SolidBrush(c)) G.FillEllipse(b, cx - rx, cy - ry, 2 * rx, 2 * ry);
        }
        void Poly(Color fill, Color edge, float edgeW, params PointF[] pts)
        {
            using (SolidBrush b = new SolidBrush(fill)) G.FillPolygon(b, pts);
            if (edgeW > 0) { using (Pen p = RoundPen(edge, edgeW)) G.DrawPolygon(p, pts); }
        }
        // a colored patch (px,py,prx,pry) clipped to the ellipse (cx,cy,rx,ry) - only call in the fill pass
        void Patch(float cx, float cy, float rx, float ry, float px, float py, float prx, float pry, Color c)
        {
            GraphicsState st = G.Save();
            using (GraphicsPath clip = new GraphicsPath())
            {
                clip.AddEllipse(cx - rx, cy - ry, 2 * rx, 2 * ry);
                G.SetClip(clip, CombineMode.Intersect);
                Dot(px, py, prx, pry, c);
            }
            G.Restore(st);
        }

        // tail along the given curve; each animal draws its own kind
        void Tail(float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4)
        {
            if (sp == Species.Fox)
            {
                Bez(x1, y1, x2, y2, x3, y3, x4, y4, 11f, P.Fur);       // bushy
                if (pass == 1) Dot(x4, y4, 5f, 5f, P.Cream);            // white tip
            }
            else if (sp == Species.Dog)
            {
                float wag = (float)Math.Sin(Clock * 9) * 3f;
                Bez(x1, y1, x1 - 6, y1 - 2, x1 - 11, y1 - 9, x1 - 9 + wag, y1 - 18, 5f, P.Fur); // short, curls up, wags
            }
            else if (sp == Species.Bunny) Ell(x1 - 2, y1 - 4, 6, 6, P.Cream); // puff
            else Bez(x1, y1, x2, y2, x3, y3, x4, y4, 6f, tailC);
        }

        // head centred at (hx, hy); mood: 0 normal, 1 wide (alert), 2 closed (asleep / blink)
        void Head(float hx, float hy, float r, int mood)
        {
            // ears (behind the head); one ear flicks now and then
            double tc = (Clock + Seed * 3.1) % 5.3;
            float tw = tc < 0.28 ? (float)Math.Sin(tc / 0.28 * Math.PI * 2) * r * 0.10f : 0f;
            if (sp == Species.Fox)
            {
                Tri(hx - r * 0.90f, hy - r * 0.38f, hx - r * 0.80f, hy - r * 1.72f, hx - r * 0.05f, hy - r * 0.84f, P.Fur);
                Tri(hx + r * 0.18f, hy - r * 0.88f, hx + r * 0.88f + tw, hy - r * 1.72f, hx + r * 0.96f, hy - r * 0.36f, P.Fur);
            }
            else if (sp == Species.Dog)
            {
                Ell(hx - r * 0.96f, hy + r * 0.02f, r * 0.34f, r * 0.64f, P.Dark);
                Ell(hx + r * 1.00f, hy + r * 0.02f, r * 0.34f, r * 0.64f, P.Dark);
            }
            else if (sp == Species.Bunny)
            {
                Ell(hx - r * 0.40f, hy - r * 1.50f, r * 0.27f, r * 0.88f, P.Fur);
                Ell(hx + r * 0.46f + tw, hy - r * 1.50f, r * 0.27f, r * 0.88f, P.Fur);
            }
            else
            {
                Tri(hx - r * 0.86f, hy - r * 0.42f, hx - r * 0.70f, hy - r * 1.48f, hx - r * 0.08f, hy - r * 0.86f, earL);
                Tri(hx + r * 0.20f, hy - r * 0.90f, hx + r * 0.80f + tw, hy - r * 1.48f, hx + r * 0.92f, hy - r * 0.40f, earR);
            }
            Ell(hx, hy, r, r * 0.92f, P.Fur);
            hatX = hx; hatY = hy; hatR = r;
            if (pass != 1) return;

            float fx = hx + r * 0.14f * turn; // the face is turned slightly toward the facing side
            Color pink = Color.FromArgb(255, 240, 150, 160);
            Color nose = Color.FromArgb(255, 34, 26, 24);
            Patch(hx, hy, r, r * 0.92f, hx - r * 0.30f, hy - r * 0.52f, r * 0.62f, r * 0.36f, Color.FromArgb(46, 255, 255, 255)); // soft top highlight
            if (sp == Species.Fox)
            {
                // dark ear tips, white cheeks and muzzle
                Poly(P.Dark, Color.Empty, 0, new PointF(hx - r * 0.80f, hy - r * 1.72f), new PointF(hx - r * 0.855f, hy - r * 1.05f), new PointF(hx - r * 0.47f, hy - r * 1.31f));
                Poly(P.Dark, Color.Empty, 0, new PointF(hx + r * 0.88f + tw, hy - r * 1.72f), new PointF(hx + r * 0.56f + tw * 0.5f, hy - r * 1.33f), new PointF(hx + r * 0.92f + tw * 0.4f, hy - r * 1.08f));
                Patch(hx, hy, r, r * 0.92f, fx - r * 0.62f, hy + r * 0.52f, r * 0.62f, r * 0.50f, P.Cream);
                Patch(hx, hy, r, r * 0.92f, fx + r * 0.62f, hy + r * 0.52f, r * 0.62f, r * 0.50f, P.Cream);
                Dot(fx, hy + r * 0.42f, r * 0.40f, r * 0.30f, P.Cream);
            }
            else if (sp == Species.Dog)
            {
                if (P.Pat == 2) Patch(hx, hy, r, r * 0.92f, fx, hy + r * 0.55f, r * 0.62f, r * 0.72f, P.Cream);
                Dot(fx, hy + r * 0.44f, r * 0.50f, r * 0.36f, P.Cream);
            }
            else if (sp == Species.Bunny)
            {
                Dot(hx - r * 0.40f, hy - r * 1.50f, r * 0.12f, r * 0.62f, pink);
                Dot(hx + r * 0.46f + tw, hy - r * 1.50f, r * 0.12f, r * 0.62f, pink);
                Dot(fx - r * 0.17f, hy + r * 0.42f, r * 0.22f, r * 0.19f, P.Cream);
                Dot(fx + r * 0.17f, hy + r * 0.42f, r * 0.22f, r * 0.19f, P.Cream);
            }
            else
            {
                if (P.Pat == 3)
                {
                    Patch(hx, hy, r, r * 0.92f, hx - r * 0.55f, hy - r * 0.45f, r * 0.62f, r * 0.55f, Palette.PatchA);
                    Patch(hx, hy, r, r * 0.92f, hx + r * 0.68f, hy - r * 0.35f, r * 0.50f, r * 0.50f, Palette.PatchB);
                }
                if (P.Pat == 4) Patch(hx, hy, r, r * 0.92f, fx, hy + r * 0.18f, r * 0.66f, r * 0.58f, P.Dark);
                if (P.Pat == 2) Patch(hx, hy, r, r * 0.92f, fx, hy + r * 0.62f, r * 0.50f, r * 0.62f, P.Cream);
                // inner ears
                Poly(pink, Color.Empty, 0, new PointF(hx - r * 0.70f, hy - r * 0.62f), new PointF(hx - r * 0.62f, hy - r * 1.20f), new PointF(hx - r * 0.28f, hy - r * 0.86f));
                Poly(pink, Color.Empty, 0, new PointF(hx + r * 0.38f, hy - r * 0.88f), new PointF(hx + r * 0.72f, hy - r * 1.20f), new PointF(hx + r * 0.78f, hy - r * 0.60f));
                if (P.Pat == 0)
                {
                    Line(hx + r * 0.10f, hy - r * 0.86f, hx + r * 0.10f, hy - r * 0.52f, 1.6f, P.Dark);
                    Line(hx - r * 0.22f, hy - r * 0.80f, hx - r * 0.16f, hy - r * 0.54f, 1.4f, P.Dark);
                    Line(hx + r * 0.42f, hy - r * 0.80f, hx + r * 0.36f, hy - r * 0.54f, 1.4f, P.Dark);
                }
                if (P.Pat != 4) Dot(fx, hy + r * 0.40f, r * 0.46f, r * 0.30f, P.Cream); // muzzle
            }

            // eyes
            bool darkFace = sp == Species.Cat && P.Pat == 4;
            float ex = r * 0.40f, ey = hy + r * 0.02f;
            if (mood == 3)
            {
                // happy: smiling upward arcs
                using (Pen p = RoundPen(darkFace ? P.Cream : P.Outline, 1.7f))
                {
                    G.DrawArc(p, fx - ex - r * 0.19f, ey - r * 0.10f, r * 0.38f, r * 0.34f, 200, 140);
                    G.DrawArc(p, fx + ex - r * 0.19f, ey - r * 0.10f, r * 0.38f, r * 0.34f, 200, 140);
                }
                Dot(fx - r * 0.74f, hy + r * 0.34f, r * 0.17f, r * 0.10f, Color.FromArgb(120, 240, 120, 140)); // blush
                Dot(fx + r * 0.74f, hy + r * 0.34f, r * 0.17f, r * 0.10f, Color.FromArgb(120, 240, 120, 140));
            }
            else if (mood == 2)
            {
                using (Pen p = RoundPen(darkFace ? P.Cream : P.Outline, 1.5f))
                {
                    G.DrawArc(p, fx - ex - r * 0.18f, ey - r * 0.16f, r * 0.36f, r * 0.30f, 20, 140);
                    G.DrawArc(p, fx + ex - r * 0.18f, ey - r * 0.16f, r * 0.36f, r * 0.30f, 20, 140);
                }
            }
            else
            {
                float er = mood == 1 ? r * 0.21f : r * 0.16f, eh = mood == 1 ? r * 0.24f : r * 0.21f;
                // the eyes follow the toy: the whole eye drifts a little, a separate pupil drifts more
                float lx = Math.Max(-1f, Math.Min(1f, LookX)), ly = Math.Max(-1f, Math.Min(1f, LookY));
                float gx = lx * r * 0.07f, gy = ly * r * 0.06f;
                Dot(fx - ex + gx, ey + gy, er, eh, P.Eye); Dot(fx + ex + gx, ey + gy, er, eh, P.Eye);
                if (P.Eye != P.Pupil)
                {
                    float px = gx + lx * er * 0.40f, py = gy + ly * eh * 0.12f;
                    Dot(fx - ex + px, ey + py, er * 0.45f, eh * 0.85f, P.Pupil); Dot(fx + ex + px, ey + py, er * 0.45f, eh * 0.85f, P.Pupil);
                }
                Dot(fx - ex + gx + er * 0.35f, ey + gy - eh * 0.4f, er * 0.32f, er * 0.32f, Color.White);
                Dot(fx + ex + gx + er * 0.35f, ey + gy - eh * 0.4f, er * 0.32f, er * 0.32f, Color.White);
            }

            // nose + mouth
            if (sp == Species.Fox || sp == Species.Dog)
            {
                Dot(fx, hy + r * 0.27f, r * 0.15f, r * 0.11f, nose);
                Line(fx, hy + r * 0.36f, fx - r * 0.11f, hy + r * 0.47f, 1.0f, nose);
                Line(fx, hy + r * 0.36f, fx + r * 0.11f, hy + r * 0.47f, 1.0f, nose);
                if (sp == Species.Dog && mood == 1) Dot(fx, hy + r * 0.62f, r * 0.11f, r * 0.15f, Color.FromArgb(255, 240, 120, 140)); // tongue
            }
            else if (sp == Species.Bunny)
            {
                Poly(pink, Color.Empty, 0, new PointF(fx - r * 0.08f, hy + r * 0.27f), new PointF(fx + r * 0.08f, hy + r * 0.27f), new PointF(fx, hy + r * 0.36f));
                Line(fx, hy + r * 0.36f, fx, hy + r * 0.46f, 1.0f, P.Outline);
            }
            else
            {
                Poly(pink, Color.Empty, 0, new PointF(fx - r * 0.10f, hy + r * 0.26f), new PointF(fx + r * 0.10f, hy + r * 0.26f), new PointF(fx, hy + r * 0.38f));
                Color mouth = darkFace ? Color.FromArgb(255, 32, 24, 18) : P.Outline;
                Line(fx, hy + r * 0.38f, fx - r * 0.10f, hy + r * 0.48f, 1.0f, mouth);
                Line(fx, hy + r * 0.38f, fx + r * 0.10f, hy + r * 0.48f, 1.0f, mouth);
            }
            // whiskers
            if (sp == Species.Cat || sp == Species.Bunny)
            {
                Color wc = Color.FromArgb(150, P.Outline);
                Line(fx + r * 0.55f, hy + r * 0.34f, fx + r * 1.10f, hy + r * 0.24f, 0.8f, wc);
                Line(fx + r * 0.55f, hy + r * 0.44f, fx + r * 1.10f, hy + r * 0.50f, 0.8f, wc);
                Line(fx - r * 0.55f, hy + r * 0.34f, fx - r * 1.05f, hy + r * 0.24f, 0.8f, wc);
                Line(fx - r * 0.55f, hy + r * 0.44f, fx - r * 1.05f, hy + r * 0.50f, 0.8f, wc);
            }
        }

        // back of the head (running away from the viewer): ears and fur, no face
        void HeadBack(float hx, float hy, float r)
        {
            if (sp == Species.Fox)
            {
                Tri(hx - r * 0.92f, hy - r * 0.38f, hx - r * 0.84f, hy - r * 1.72f, hx - r * 0.12f, hy - r * 0.86f, P.Fur);
                Tri(hx + r * 0.12f, hy - r * 0.86f, hx + r * 0.84f, hy - r * 1.72f, hx + r * 0.92f, hy - r * 0.38f, P.Fur);
            }
            else if (sp == Species.Dog)
            {
                Ell(hx - r * 0.98f, hy + r * 0.02f, r * 0.34f, r * 0.64f, P.Dark);
                Ell(hx + r * 0.98f, hy + r * 0.02f, r * 0.34f, r * 0.64f, P.Dark);
            }
            else if (sp == Species.Bunny)
            {
                Ell(hx - r * 0.43f, hy - r * 1.50f, r * 0.27f, r * 0.88f, P.Fur);
                Ell(hx + r * 0.43f, hy - r * 1.50f, r * 0.27f, r * 0.88f, P.Fur);
            }
            else
            {
                Tri(hx - r * 0.90f, hy - r * 0.40f, hx - r * 0.76f, hy - r * 1.48f, hx - r * 0.14f, hy - r * 0.86f, earL);
                Tri(hx + r * 0.14f, hy - r * 0.86f, hx + r * 0.76f, hy - r * 1.48f, hx + r * 0.90f, hy - r * 0.40f, earR);
            }
            Ell(hx, hy, r, r * 0.92f, P.Fur);
            hatX = hx; hatY = hy; hatR = r;
            if (pass != 1) return;
            if (sp == Species.Fox)
            {
                Poly(P.Dark, Color.Empty, 0, new PointF(hx - r * 0.84f, hy - r * 1.72f), new PointF(hx - r * 0.875f, hy - r * 1.05f), new PointF(hx - r * 0.50f, hy - r * 1.31f));
                Poly(P.Dark, Color.Empty, 0, new PointF(hx + r * 0.84f, hy - r * 1.72f), new PointF(hx + r * 0.50f, hy - r * 1.31f), new PointF(hx + r * 0.875f, hy - r * 1.05f));
            }
            if (sp == Species.Cat && P.Pat == 3)
            {
                Patch(hx, hy, r, r * 0.92f, hx - r * 0.55f, hy - r * 0.35f, r * 0.62f, r * 0.60f, Palette.PatchA);
                Patch(hx, hy, r, r * 0.92f, hx + r * 0.68f, hy - r * 0.20f, r * 0.50f, r * 0.55f, Palette.PatchB);
            }
            if (sp == Species.Cat && P.Pat == 0)
            {
                Line(hx - r * 0.30f, hy - r * 0.80f, hx - r * 0.30f, hy - r * 0.42f, 1.6f, P.Dark);
                Line(hx, hy - r * 0.84f, hx, hy - r * 0.42f, 1.6f, P.Dark);
                Line(hx + r * 0.30f, hy - r * 0.80f, hx + r * 0.30f, hy - r * 0.42f, 1.6f, P.Dark);
            }
            Patch(hx, hy, r, r * 0.92f, hx - r * 0.30f, hy - r * 0.52f, r * 0.62f, r * 0.36f, Color.FromArgb(46, 255, 255, 255)); // soft top highlight
        }

        // tail standing up from (x, y), swaying sideways (front and back views)
        void TailUp(float x, float y, float sway)
        {
            if (sp == Species.Fox)
            {
                Bez(x, y, x + 2, y - 9, x + sway * 0.5f, y - 18, x + sway, y - 27, 11f, P.Fur);
                if (pass == 1) Dot(x + sway, y - 27, 5f, 5f, P.Cream);
            }
            else if (sp == Species.Dog) Bez(x, y, x + 1, y - 5, x + sway * 0.5f, y - 10, x + sway, y - 15, 5f, P.Fur);
            else if (sp == Species.Bunny) Ell(x, y - 2, 6, 6, P.Cream);
            else Bez(x, y, x + 2, y - 8, x + sway * 0.5f, y - 16, x + sway, y - 25, 6f, tailC);
        }

        // running toward the viewer
        void DrawRunFront()
        {
            float p = (float)RunPhase;
            float bob = (float)Math.Sin(2 * p) * 1.6f;
            TailUp(62, 72 + bob, (float)Math.Sin(p) * 7f + 8f);
            // hind legs peek out at the sides
            Limb(50, 84 + bob, 49, 97 - Math.Max(0f, (float)Math.Sin(p + Math.PI)) * 5f, 7f, P.Dark);
            Limb(70, 84 + bob, 71, 97 - Math.Max(0f, (float)Math.Sin(p)) * 5f, 7f, P.Dark);
            Ell(60, 79 + bob, 16, 14.5f, P.Fur);
            if (pass == 1)
            {
                if (P.Pat == 3)
                {
                    Patch(60, 79 + bob, 16, 14.5f, 51, 74 + bob, 9, 8, Palette.PatchA);
                    Patch(60, 79 + bob, 16, 14.5f, 69, 87 + bob, 8, 7, Palette.PatchB);
                }
                Patch(60, 79 + bob, 16, 14.5f, 60, 68 + bob, 14, 6, Color.FromArgb(40, 0, 0, 0)); // shadow under the chin
                if (P.Pat != 4) Dot(60, 82 + bob, 8, 8, P.Cream);
            }
            float fy1 = 99 - Math.Max(0f, (float)Math.Sin(p)) * 8f, fy2 = 99 - Math.Max(0f, (float)Math.Sin(p + Math.PI)) * 8f;
            Limb(54, 87 + bob, 54, fy1, 7f, limbC);
            Limb(66, 87 + bob, 66, fy2, 7f, limbC);
            Sock(54, fy1); Sock(66, fy2);
            turn = 0f;
            Head(60, 62 + bob * 1.2f, 15, 1);
            turn = 1f;
        }

        // running away from the viewer (the tail is drawn afterwards by Draw, on top)
        void DrawRunBack()
        {
            float p = (float)RunPhase;
            float bob = (float)Math.Sin(2 * p) * 1.6f;
            // front legs, mostly hidden
            Limb(52, 82 + bob, 52, 94 - Math.Max(0f, (float)Math.Sin(p)) * 5f, 7f, P.Dark);
            Limb(68, 82 + bob, 68, 94 - Math.Max(0f, (float)Math.Sin(p + Math.PI)) * 5f, 7f, P.Dark);
            HeadBack(60, 61 + bob * 1.2f, 14.5f);
            Ell(60, 80 + bob, 16.5f, 14.5f, P.Fur);
            if (pass == 1 && P.Pat == 3)
            {
                Patch(60, 80 + bob, 16.5f, 14.5f, 51, 75 + bob, 10, 9, Palette.PatchA);
                Patch(60, 80 + bob, 16.5f, 14.5f, 70, 86 + bob, 9, 8, Palette.PatchB);
            }
            if (pass == 1 && P.Pat == 0)
            {
                Line(53, 71 + bob, 55, 76 + bob, 2.2f, P.Dark);
                Line(60, 69.5f + bob, 60, 75 + bob, 2.2f, P.Dark);
                Line(67, 71 + bob, 65, 76 + bob, 2.2f, P.Dark);
            }
            float by1 = 99 - Math.Max(0f, (float)Math.Sin(p + Math.PI)) * 8f, by2 = 99 - Math.Max(0f, (float)Math.Sin(p)) * 8f;
            Limb(53, 88 + bob, 52, by1, 7f, limbC);
            Limb(67, 88 + bob, 68, by2, 7f, limbC);
            Sock(52, by1); Sock(68, by2);
        }

        // white "sock" on the end of a limb (tuxedo)
        void Sock(float x, float y)
        {
            if (pass == 1 && P.Pat == 2) Dot(x, y, 3.3f, 3.3f, P.Cream);
        }

        void DrawRun()
        {
            float p = (float)RunPhase;
            float bob = (float)Math.Sin(2 * p) * 1.6f;
            float sw = 13f;
            // tail streams behind
            Tail(38, 72 + bob, 28, 73 + bob, 20, 68, 13, 58 + (float)Math.Sin(p) * 5f);
            // far legs
            Limb(43, 80 + bob, 41 + (float)Math.Sin(p + 3.6f) * sw, 98 - Math.Max(0f, (float)Math.Cos(p + 3.6f)) * 6f, 7f, P.Dark);
            Limb(73, 80 + bob, 77 + (float)Math.Sin(p + 0.9f) * sw, 98 - Math.Max(0f, (float)Math.Cos(p + 0.9f)) * 6f, 7f, P.Dark);
            // body
            Ell(58, 74 + bob, 24, 12, P.Fur);
            if (pass == 1) Patch(58, 74 + bob, 24, 12, 82, 70 + bob, 11, 9, Color.FromArgb(36, 0, 0, 0)); // shadow behind the head
            if (pass == 1 && P.Pat == 3)
            {
                Patch(58, 74 + bob, 24, 12, 46, 70 + bob, 10, 8, Palette.PatchA);
                Patch(58, 74 + bob, 24, 12, 70, 79 + bob, 9, 6, Palette.PatchB);
            }
            // near legs
            float bx = 43 + (float)Math.Sin(p + 3.1f) * sw, by = 99 - Math.Max(0f, (float)Math.Cos(p + 3.1f)) * 6f;
            float fx = 79 + (float)Math.Sin(p) * sw, fy = 99 - Math.Max(0f, (float)Math.Cos(p)) * 6f;
            Limb(45, 81 + bob, bx, by, 7f, limbC);
            Limb(75, 81 + bob, fx, fy, 7f, limbC);
            Sock(bx, by); Sock(fx, fy);
            if (pass == 1 && P.Pat == 0)
            {
                Line(48, 63.5f + bob, 47, 70 + bob, 2.2f, P.Dark);
                Line(56, 62.5f + bob, 55.5f, 69 + bob, 2.2f, P.Dark);
                Line(64, 63f + bob, 64, 69 + bob, 2.2f, P.Dark);
            }
            Head(86, 62 + bob * 0.7f, 14, 1);
        }

        void DrawSit(bool playing, bool alert)
        {
            float t = (float)Clock;
            float wag = (float)Math.Sin(t * (playing ? 7f : 2.6f)) * (playing ? 5f : 3f);
            // tail lies behind, tip flicks
            Tail(48, 95, 36, 100, 26, 96, 27, 82 + wag);
            float breath = (float)Math.Sin((t + Seed) * 2.0f) * 0.45f;
            Ell(60, 81, 17 + breath * 0.5f, 19, P.Fur);
            if (pass == 1) Patch(60, 81, 17, 19, 63, 66.5f, 15, 7, Color.FromArgb(40, 0, 0, 0)); // shadow under the chin
            if (pass == 1 && P.Pat == 3)
            {
                Patch(60, 81, 17, 19, 50, 71, 11, 10, Palette.PatchA);
                Patch(60, 81, 17, 19, 72, 91, 10, 9, Palette.PatchB);
            }
            // hind paws
            Color paw = P.Pat == 2 ? P.Cream : limbC;
            Ell(49, 97, 7, 3.6f, paw);
            Ell(72, 97, 7, 3.6f, paw);
            // front legs
            Limb(56, 84, 56, 97, 6f, limbC);
            Sock(56, 96);
            if (playing)
            {
                float a = (float)StateTime * 13f;
                float px = 84 + (float)Math.Sin(a) * 5f, py = 76 + (float)Math.Cos(a) * 6f;
                Limb(67, 80, px, py, 6f, limbC);
                Sock(px, py);
            }
            else { Limb(66, 84, 66, 97, 6f, limbC); Sock(66, 96); }
            if (pass == 1 && P.Pat != 4) { if (sp == Species.Fox) Dot(61, 80, 8, 10, P.Cream); else Dot(61, 80, 7, 9, P.Cream); } // chest
            bool blink = !alert && ((t + Seed * 1.7f) % 4.2f) < 0.14f;
            float bobh = playing ? (float)Math.Sin(StateTime * 13) * 0.8f : -breath * 0.5f;
            Head(64, 55 + bobh, 15, Happy ? 3 : (alert || playing ? 1 : (blink ? 2 : 0)));
        }

        void DrawSleep()
        {
            float t = (float)Clock;
            float br = (float)Math.Sin(t * 1.6f) * 0.9f;
            Ell(56, 88 - br * 0.5f, 26, 12 + br * 0.5f, P.Fur);
            if (pass == 1 && P.Pat == 3)
            {
                Patch(56, 88, 26, 12, 44, 84, 10, 7, Palette.PatchA);
                Patch(56, 88, 26, 12, 66, 93, 9, 6, Palette.PatchB);
            }
            // tail wraps round the front
            Tail(32, 92, 24, 101, 40, 102, 54, 98);
            if (pass == 1 && P.Pat == 0)
            {
                Line(46, 77.5f, 45, 83, 2.2f, P.Dark);
                Line(54, 76.5f, 53.5f, 82, 2.2f, P.Dark);
                Line(62, 77.5f, 62, 83, 2.2f, P.Dark);
            }
            Head(80, 86, 13, 2);
        }

        // ---------------------------------------------------------------- accessories (drawn over the finished head)
        PointF H(float x, float y) { return new PointF(hatX + x * hatR, hatY + y * hatR); }

        // pointed hat with a bent tip and a brim (witch / wizard)
        void ConeHat(Color hat, Color edge)
        {
            float hx = hatX, hy = hatY, r = hatR;
            using (SolidBrush fb = new SolidBrush(hat)) using (Pen ep = RoundPen(edge, 2.0f))
            {
                G.FillEllipse(fb, hx + 0.05f * r - 1.28f * r, hy - 0.80f * r - 0.24f * r, 2.56f * r, 0.48f * r);
                G.DrawEllipse(ep, hx + 0.05f * r - 1.28f * r, hy - 0.80f * r - 0.24f * r, 2.56f * r, 0.48f * r);
                PointF[] cone = new PointF[] { H(-0.62f, -0.82f), H(-0.18f, -1.90f), H(-0.66f, -2.28f), H(0.10f, -2.00f), H(0.72f, -0.82f) };
                G.FillPolygon(fb, cone);
                G.DrawLines(ep, cone);
            }
        }

        void DrawAccessory()
        {
            float hx = hatX, hy = hatY, r = hatR;
            Color gold = Color.FromArgb(255, 242, 193, 78), rose = Color.FromArgb(255, 229, 72, 107), roseDark = Color.FromArgb(255, 122, 31, 54);
            Color black = Color.FromArgb(255, 27, 27, 34), blackEdge = Color.FromArgb(255, 8, 8, 11), red = Color.FromArgb(255, 214, 48, 74);
            GraphicsState st = G.Save();
            G.TranslateTransform(hx, hy); G.RotateTransform(-7f); G.TranslateTransform(-hx, -hy);
            switch (Acc)
            {
                case 1: // witch hat
                    ConeHat(black, blackEdge);
                    Poly(Color.FromArgb(255, 138, 86, 216), Color.Empty, 0, H(-0.60f, -0.84f), H(-0.523f, -1.058f), H(0.584f, -1.08f), H(0.70f, -0.84f));
                    using (Pen bp = RoundPen(gold, 1.3f)) G.DrawRectangle(bp, hx - 0.06f * r, hy - 1.07f * r, 0.24f * r, 0.22f * r);
                    Line(hx + 0.02f * r, hy - 1.25f * r, hx - 0.10f * r, hy - 1.75f * r, 1.2f, Color.FromArgb(255, 70, 70, 88));
                    break;
                case 2: // wizard hat
                    ConeHat(Color.FromArgb(255, 47, 79, 168), Color.FromArgb(255, 26, 43, 99));
                    Dot(hx - 0.12f * r, hy - 1.28f * r, 0.09f * r, 0.09f * r, gold);
                    Dot(hx + 0.24f * r, hy - 1.12f * r, 0.07f * r, 0.07f * r, gold);
                    Dot(hx - 0.22f * r, hy - 1.66f * r, 0.06f * r, 0.06f * r, gold);
                    Dot(hx + 0.02f * r, hy - 1.02f * r, 0.05f * r, 0.05f * r, gold);
                    break;
                case 3: // party hat
                    {
                        PointF L = H(-0.5f, -0.85f), R = H(0.5f, -0.85f), T = H(0f, -2.1f);
                        Poly(rose, roseDark, 2.0f, L, T, R);
                        float[] ts = new float[] { 0.30f, 0.62f };
                        foreach (float t in ts)
                            Line(L.X + (T.X - L.X) * t + 0.06f * r, L.Y + (T.Y - L.Y) * t, R.X + (T.X - R.X) * t - 0.06f * r, R.Y + (T.Y - R.Y) * t, 0.13f * r, gold);
                        Dot(T.X, T.Y, 0.20f * r, 0.20f * r, roseDark);
                        Dot(T.X, T.Y, 0.14f * r, 0.14f * r, Color.White);
                    }
                    break;
                case 4: // crown
                    Poly(gold, Color.FromArgb(255, 154, 107, 18), 1.8f, H(-0.6f, -0.80f), H(-0.6f, -1.45f), H(-0.3f, -1.12f), H(0f, -1.58f), H(0.3f, -1.12f), H(0.6f, -1.45f), H(0.6f, -0.80f));
                    Dot(hx, hy - 0.97f * r, 0.10f * r, 0.10f * r, red);
                    Dot(hx - 0.36f * r, hy - 0.95f * r, 0.08f * r, 0.08f * r, Color.FromArgb(255, 62, 111, 176));
                    Dot(hx + 0.36f * r, hy - 0.95f * r, 0.08f * r, 0.08f * r, Color.FromArgb(255, 62, 111, 176));
                    break;
                case 5: // top hat
                    using (SolidBrush fb = new SolidBrush(black)) using (Pen ep = RoundPen(blackEdge, 2.0f))
                    {
                        G.FillEllipse(fb, hx - 0.95f * r, hy - 1.00f * r, 2.0f * r, 0.40f * r);
                        G.DrawEllipse(ep, hx - 0.95f * r, hy - 1.00f * r, 2.0f * r, 0.40f * r);
                        G.FillRectangle(fb, hx - 0.55f * r, hy - 1.90f * r, 1.2f * r, 1.08f * r);
                        G.DrawRectangle(ep, hx - 0.55f * r, hy - 1.90f * r, 1.2f * r, 1.08f * r);
                    }
                    using (SolidBrush rb = new SolidBrush(red)) G.FillRectangle(rb, hx - 0.55f * r + 1f, hy - 1.10f * r, 1.2f * r - 2f, 0.24f * r);
                    break;
                case 6: // bow by the ear
                    {
                        PointF c = H(-0.55f, -0.88f);
                        Poly(rose, roseDark, 1.6f, c, new PointF(c.X - 0.46f * r, c.Y - 0.30f * r), new PointF(c.X - 0.46f * r, c.Y + 0.30f * r));
                        Poly(rose, roseDark, 1.6f, c, new PointF(c.X + 0.46f * r, c.Y - 0.30f * r), new PointF(c.X + 0.46f * r, c.Y + 0.30f * r));
                        Dot(c.X, c.Y, 0.15f * r, 0.15f * r, roseDark);
                        Dot(c.X, c.Y, 0.10f * r, 0.10f * r, Color.FromArgb(255, 247, 150, 172));
                    }
                    break;
            }
            G.Restore(st);
        }
    }
}
