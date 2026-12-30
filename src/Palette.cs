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
    // A pet's look: which animal, its colors and its pattern.
    class Palette
    {
        public string Name; public Color Fur, Dark, Outline, Cream, Eye, Pupil;
        public int Pat;     // 0 tabby stripes, 1 solid, 2 white socks + face (tuxedo / husky), 3 calico, 4 color points (siamese)
        public int Species; // index into Species.Names
        public Palette(string name, int fur, int dark, int outline, int cream, int eye, int pupil, int pat, int species)
        {
            Name = name; Fur = C(fur); Dark = C(dark); Outline = C(outline); Cream = C(cream); Eye = C(eye); Pupil = C(pupil); Pat = pat; Species = species;
        }
        public static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        // Order matters: the index is what gets saved in settings. Add new coats at the end.
        public static readonly Palette[] All = new Palette[] {
            new Palette("Orange tabby", 0xF4A259, 0xC9722E, 0x5B3A1E, 0xFFE8C7, 0x3A2412, 0x3A2412, 0, 0),
            new Palette("Gray tabby",   0x9AA3AD, 0x6F7882, 0x2F343A, 0xE8ECEF, 0x22262B, 0x22262B, 0, 0),
            new Palette("Black",        0x3C3C46, 0x2B2B33, 0x101014, 0x5C5C68, 0xE8D44D, 0x101014, 1, 0),
            new Palette("White",        0xF6F3EE, 0xD9D2C7, 0x5A5148, 0xFFFFFF, 0x3E6FB0, 0x1B1B1B, 1, 0),
            new Palette("Tuxedo",       0x2E2E36, 0x222228, 0x101014, 0xFFFFFF, 0x8BC34A, 0x101014, 2, 0),
            new Palette("Calico",       0xF6F3EE, 0xD9D2C7, 0x5A5148, 0xFFFFFF, 0x3A2412, 0x3A2412, 3, 0),
            new Palette("Siamese",      0xF1E4D0, 0x5B4636, 0x3E2F24, 0xF1E4D0, 0x4A90D9, 0x101014, 4, 0),
            new Palette("Red",          0xE8792B, 0x3A2A22, 0x4A2A14, 0xFFFFFF, 0x3A2412, 0x3A2412, 1, 1),
            new Palette("Arctic",       0xF4F6FA, 0xB9C2CE, 0x5A6470, 0xFFFFFF, 0x2A3A4A, 0x2A3A4A, 1, 1),
            new Palette("Shiba",        0xE8A95B, 0xC98236, 0x5B3A1E, 0xFFF1DC, 0x3A2412, 0x3A2412, 1, 2),
            new Palette("Chocolate lab",0x7B4A2A, 0x5C3620, 0x2E1A0E, 0xA87850, 0x1E120A, 0x1E120A, 1, 2),
            new Palette("Husky",        0x8E98A3, 0x5E6872, 0x2F343A, 0xFFFFFF, 0x4A90D9, 0x101014, 2, 2),
            new Palette("White",        0xF6F3EE, 0xD9D2C7, 0x5A5148, 0xFFFFFF, 0x3A2412, 0x3A2412, 1, 3),
            new Palette("Gray",         0xA9A9B0, 0x85858E, 0x3A3A42, 0xECECF0, 0x222228, 0x222228, 1, 3),
            new Palette("Brown",        0xB98A5E, 0x936940, 0x4A301A, 0xF3E4D0, 0x2A1A0E, 0x2A1A0E, 1, 3)
        };
        public static int FirstOf(int species)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].Species == species) return i;
            return 0;
        }
        public static readonly Color PatchA = C(0xF4A259), PatchB = C(0x3C3C46); // calico patches
    }

    enum CatState { Sit, Play, Sleep, Alert, Run }

    static class Species
    {
        public const int Cat = 0, Fox = 1, Dog = 2, Bunny = 3;
        public static readonly string[] Names = new string[] { "Cat", "Fox", "Dog", "Bunny" };
    }

    static class Accessory
    {
        // Order matters (saved by index). 0 = none.
        public static readonly string[] Names = new string[] { "None", "Witch hat", "Wizard hat", "Party hat", "Crown", "Top hat", "Bow" };
    }
}
