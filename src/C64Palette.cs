using Raylib_cs;

namespace Alite;

/// <summary>
/// Authentic Commodore 64 VIC-II (Colodore) 16-color palette and UI semantic colors.
/// </summary>
public static class C64Palette
{
    public static readonly Color Black      = new(0x00, 0x00, 0x00, 0xFF);
    public static readonly Color White      = new(0xFF, 0xFF, 0xFF, 0xFF);
    public static readonly Color Red        = new(0x81, 0x33, 0x38, 0xFF);
    public static readonly Color Cyan       = new(0x75, 0xCE, 0xC8, 0xFF);
    public static readonly Color Purple     = new(0x8E, 0x3C, 0x97, 0xFF);
    public static readonly Color Green      = new(0x56, 0xAC, 0x4D, 0xFF);
    public static readonly Color Blue       = new(0x2E, 0x2C, 0x9B, 0xFF);
    public static readonly Color Yellow     = new(0xED, 0xF1, 0x71, 0xFF);
    public static readonly Color Orange     = new(0x8E, 0x50, 0x29, 0xFF);
    public static readonly Color Brown      = new(0x55, 0x38, 0x00, 0xFF);
    public static readonly Color LightRed   = new(0xC4, 0x6C, 0x71, 0xFF);
    public static readonly Color DarkGrey   = new(0x4A, 0x4A, 0x4A, 0xFF);
    public static readonly Color Grey       = new(0x7B, 0x7B, 0x7B, 0xFF);
    public static readonly Color LightGreen = new(0xA9, 0xFF, 0x9F, 0xFF);
    public static readonly Color LightBlue  = new(0x70, 0x6D, 0xEB, 0xFF);
    public static readonly Color LightGrey  = new(0xB2, 0xB2, 0xB2, 0xFF);

    public static readonly Color DeepSpace  = new(0x05, 0x05, 0x0B, 0xFF);
    public static readonly Color PanelBg    = new(0x0E, 0x0E, 0x1A, 0xFF);
    public static readonly Color PanelEdge  = new(0x3B, 0x3A, 0x8F, 0xFF);
    public static readonly Color Scanline   = new(0x00, 0x00, 0x00, 0x38);

    public static Color WithAlpha(Color c, byte alpha) => new(c.R, c.G, c.B, alpha);
}
