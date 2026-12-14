using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace RamReclaim
{
    internal sealed class InventoryPalette
    {
        internal Color Surface, Content, Bar, Rule, ControlBorder, Ink, Selected;
        internal Color Accent, AccentInk, Disabled, AccentHover, AccentPressed;
    }

    internal sealed class InventoryPaletteFamily
    {
        internal static readonly IReadOnlyList<InventoryPaletteFamily> Options =
            Array.AsReadOnly(new[]
            {
                new InventoryPaletteFamily("mineral-blue", "Mineral Blue", "Fjord Slate",
                    new InventoryPalette
                    {
                        Surface = Rgb(0xE0E7EB), Content = Rgb(0xE7EDF0), Bar = Rgb(0xD1DEE5),
                        Rule = Rgb(0xB5C7D0), ControlBorder = Rgb(0x617A89), Ink = Rgb(0x273B48),
                        Selected = Rgb(0xC5DAE6), Accent = Rgb(0x365D73), AccentInk = Rgb(0xE7EDF0),
                        Disabled = Rgb(0x576B77), AccentHover = Rgb(0x2D5268), AccentPressed = Rgb(0x26485B)
                    },
                    new InventoryPalette
                    {
                        Surface = Rgb(0x34444D), Content = Rgb(0x3C4E58), Bar = Rgb(0x2F3F48),
                        Rule = Rgb(0x5C707B), ControlBorder = Rgb(0x8B9FAA), Ink = Rgb(0xE3EBF0),
                        Selected = Rgb(0x495F70), Accent = Rgb(0xA6C8DC), AccentInk = Rgb(0x243640),
                        Disabled = Rgb(0xA9BAC3), AccentHover = Rgb(0xB5D2E2), AccentPressed = Rgb(0x94B9D0)
                    }),
                new InventoryPaletteFamily("warm-stone", "Warm Stone", "Warm Graphite",
                    new InventoryPalette
                    {
                        Surface = Rgb(0xE4DCCF), Content = Rgb(0xEBE5D9), Bar = Rgb(0xD8CBBB),
                        Rule = Rgb(0xC9B9A4), ControlBorder = Rgb(0x7C6852), Ink = Rgb(0x42372C),
                        Selected = Rgb(0xDCCDB1), Accent = Rgb(0x695439), AccentInk = Rgb(0xF1ECE1),
                        Disabled = Rgb(0x736654), AccentHover = Rgb(0x5D4831), AccentPressed = Rgb(0x523D28)
                    },
                    new InventoryPalette
                    {
                        Surface = Rgb(0x403D38), Content = Rgb(0x4A453F), Bar = Rgb(0x37352F),
                        Rule = Rgb(0x696052), ControlBorder = Rgb(0xA69A83), Ink = Rgb(0xEDE6DB),
                        Selected = Rgb(0x5F5444), Accent = Rgb(0xD4B687), AccentInk = Rgb(0x3C3021),
                        Disabled = Rgb(0xB8AB98), AccentHover = Rgb(0xE2C69A), AccentPressed = Rgb(0xC6A87A)
                    }),
                new InventoryPaletteFamily("lilac-grey", "Lilac Grey", "Smoky Plum",
                    new InventoryPalette
                    {
                        Surface = Rgb(0xE3DFE8), Content = Rgb(0xEBE7EE), Bar = Rgb(0xD8D0E2),
                        Rule = Rgb(0xC8BBD2), ControlBorder = Rgb(0x756582), Ink = Rgb(0x3D3248),
                        Selected = Rgb(0xD9CCE4), Accent = Rgb(0x614B79), AccentInk = Rgb(0xF0ECF3),
                        Disabled = Rgb(0x685A75), AccentHover = Rgb(0x543F6C), AccentPressed = Rgb(0x4A355F)
                    },
                    new InventoryPalette
                    {
                        Surface = Rgb(0x403848), Content = Rgb(0x4B4154), Bar = Rgb(0x383041),
                        Rule = Rgb(0x685B72), ControlBorder = Rgb(0x9D8BAA), Ink = Rgb(0xEDE6F0),
                        Selected = Rgb(0x5D4D68), Accent = Rgb(0xC8B2D7), AccentInk = Rgb(0x382B43),
                        Disabled = Rgb(0xBCAFC6), AccentHover = Rgb(0xD3BFDF), AccentPressed = Rgb(0xBBA4CC)
                    }),
            });

        internal readonly string Id;
        internal readonly string LightName;
        internal readonly string DarkName;
        internal readonly InventoryPalette Light;
        internal readonly InventoryPalette Dark;

        private InventoryPaletteFamily(string id, string lightName, string darkName, InventoryPalette light, InventoryPalette dark)
        {
            Id = id;
            LightName = lightName;
            DarkName = darkName;
            Light = light;
            Dark = dark;
        }

        internal static InventoryPaletteFamily FromId(string id)
        {
            return Options.FirstOrDefault(option => option.Id == id) ?? Options[0];
        }

        private static Color Rgb(int colour)
        {
            return Color.FromArgb(unchecked((int)0xFF000000) | colour);
        }
    }
}
