using Raylib_cs;

namespace Alite;

/// <summary>
/// An 8x8 1bpp bitmap font (96 ASCII glyphs 32..127, 768 bytes) rendered as crisp pixel text via a GPU
/// Texture2D atlas. The built-in glyphs come from <see cref="AliteFont"/>.
/// </summary>
public sealed class BitmapFont : IDisposable
{
    public const int FirstChar = 32;
    public const int GlyphCount = 96;
    public const int GlyphWidth = 8;
    public const int GlyphHeight = 8;
    private const int AtlasColumns = 16;
    private const int AtlasRows = 6;

    private readonly byte[] _fontBytes;
    private Texture2D _atlas;
    private bool _hasTexture;

    public BitmapFont(byte[] fontBytes)
    {
        if (fontBytes.Length != GlyphCount * GlyphHeight)
            throw new InvalidDataException($"Expected {GlyphCount * GlyphHeight} font bytes, got {fontBytes.Length}.");

        _fontBytes = fontBytes;
    }

    public static BitmapFont CreateBuiltIn() => new(AliteFont.Build());

    /// <summary>
    /// Creates the Raylib GPU texture atlas. Call after Raylib.InitWindow().
    /// </summary>
    public void InitializeTexture()
    {
        if (_hasTexture) return;

        int width = AtlasColumns * GlyphWidth;
        int height = AtlasRows * GlyphHeight;
        Image img = Raylib.GenImageColor(width, height, new Color(0, 0, 0, 0));

        for (int g = 0; g < GlyphCount; g++)
        {
            int gx = (g % AtlasColumns) * GlyphWidth;
            int gy = (g / AtlasColumns) * GlyphHeight;

            for (int row = 0; row < GlyphHeight; row++)
            {
                byte bits = _fontBytes[g * GlyphHeight + row];
                for (int col = 0; col < GlyphWidth; col++)
                {
                    if ((bits & (0x80 >> col)) != 0)
                    {
                        Raylib.ImageDrawPixel(ref img, gx + col, gy + row, Color.White);
                    }
                }
            }
        }

        _atlas = Raylib.LoadTextureFromImage(img);
        Raylib.SetTextureFilter(_atlas, TextureFilter.Point);
        Raylib.UnloadImage(img);
        _hasTexture = true;
    }

    public int GlyphCountLoaded => _fontBytes.Length / GlyphHeight;

    public bool IsPixelSet(char ch, int x, int y)
    {
        if (x < 0 || x >= GlyphWidth || y < 0 || y >= GlyphHeight) return false;
        int idx = GlyphIndex(ch);
        byte bits = _fontBytes[idx * GlyphHeight + y];
        return (bits & (0x80 >> x)) != 0;
    }

    /// <summary>Maps typographic characters the font lacks onto ASCII look-alikes.</summary>
    private static char Fold(char c) => c switch
    {
        '\u2014' or '\u2013' or '\u2012' or '\u2212' => '-',
        '\u2018' or '\u2019' or '\u00B4' => '\'',
        '\u201C' or '\u201D' => '"',
        '\u2026' => '.',
        '\u00D7' => 'X',
        '\u00B7' or '\u2022' => '*',
        '\u00A0' => ' ',
        _ => c,
    };

    private int GlyphIndex(char c)
    {
        int idx = Fold(c) - FirstChar;
        return idx < 0 || idx >= GlyphCount ? '?' - FirstChar : idx;
    }

    public int MeasureText(string text, int scale = 2)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        return text.Length * GlyphWidth * scale;
    }

    public void DrawText(string text, float x, float y, int scale, Color color)
    {
        if (!_hasTexture || string.IsNullOrEmpty(text)) return;

        float cursorX = MathF.Round(x);
        float cursorY = MathF.Round(y);
        float advance = GlyphWidth * scale;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\n')
            {
                cursorX = MathF.Round(x);
                cursorY += GlyphHeight * scale + scale;
                continue;
            }

            int idx = GlyphIndex(c);

            if (c != ' ')
            {
                int col = idx % AtlasColumns;
                int row = idx / AtlasColumns;
                Rectangle src = new(col * GlyphWidth, row * GlyphHeight, GlyphWidth, GlyphHeight);
                Rectangle dst = new(cursorX, cursorY, GlyphWidth * scale, GlyphHeight * scale);
                Raylib.DrawTexturePro(_atlas, src, dst, System.Numerics.Vector2.Zero, 0f, color);
            }

            cursorX += advance;
        }
    }

    public void DrawTextCentered(string text, float centerX, float y, int scale, Color color)
    {
        int w = MeasureText(text, scale);
        DrawText(text, centerX - w * 0.5f, y, scale, color);
    }

    public void DrawTextRight(string text, float rightX, float y, int scale, Color color)
    {
        int w = MeasureText(text, scale);
        DrawText(text, rightX - w, y, scale, color);
    }

    public void Dispose()
    {
        if (_hasTexture)
        {
            Raylib.UnloadTexture(_atlas);
            _hasTexture = false;
        }
    }
}
