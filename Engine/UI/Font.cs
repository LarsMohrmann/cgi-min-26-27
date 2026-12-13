using Engine.OpenGL;
using OpenTK.Mathematics;
using StbTrueTypeSharp;
using static StbTrueTypeSharp.StbTrueType;

namespace Engine.UI;

// A font from a TrueType file (.ttf). When loading, every letter is rendered once as a signed distance
// field (SDF) into one texture, the font atlas. The atlas stores per texel the distance to the outline
// of the letter (0.5 = on the outline). The shader decides per screen pixel "inside or outside" -
// that is why the letters stay sharp at every size, and outlines and shadows cost almost nothing.
//
// Sizes: a text with size 40 is 40 canvas units high from the top of the highest letter to the
// bottom of the lowest (ascent - descent). All glyph metrics are stored relative to the size 1.
public sealed class Font : IDisposable
{
    // One letter: where it is in the atlas and where it is drawn relative to the pen position.
    internal readonly record struct Glyph(
        Box2 AtlasRect,     // in atlas pixels, origin top left
        Vector2 Offset,     // from the pen position on the baseline to the top left corner (relative to size 1)
        Vector2 Size,       // size of the quad (relative to size 1)
        float Advance);     // how far the pen moves to the right (relative to size 1)

    private readonly Dictionary<char, Glyph> _glyphs = new();
    private readonly stbtt_fontinfo _fontInfo;
    private readonly float _fontScale;      // font units -> size 1

    public Texture Atlas { get; }

    // Height of the letters above the baseline and below it (negative), relative to size 1.
    // Ascent - Descent = 1.
    public float Ascent { get; }
    public float Descent { get; }

    // Additional space between two lines, relative to size 1.
    public float LineGap { get; }

    // How far the next line starts below the current one.
    public float GetLineHeight(float size) => size * (Ascent - Descent + LineGap);

    // glyphSize: height of the letters in the atlas in pixels (larger = finer corners, larger atlas).
    // padding: how many pixels around every letter the distance is stored; limits outline and softness.
    // Characters 32..255 (Latin-1: also ä, ö, ü, ß, é, ...).
    public static Font FromFile(string path, int glyphSize = 48, int padding = 8) =>
        new(File.ReadAllBytes(path), glyphSize, padding);

    private unsafe Font(byte[] ttfData, int glyphSize, int padding)
    {
        _fontInfo = CreateFont(ttfData, 0) ?? throw new InvalidDataException("Not a valid TrueType font.");
        float pixelScale = stbtt_ScaleForPixelHeight(_fontInfo, glyphSize);
        _fontScale = pixelScale / glyphSize;

        int ascent, descent, lineGap;
        stbtt_GetFontVMetrics(_fontInfo, &ascent, &descent, &lineGap);
        Ascent = ascent * _fontScale;
        Descent = descent * _fontScale;
        LineGap = lineGap * _fontScale;

        // 1. render the distance field of every letter (stb_truetype calculates it from the outline)
        const byte onEdgeValue = 128;                       // distance value on the outline (0.5)
        float distanceScale = (float)onEdgeValue / padding; // "padding" pixels outside -> 0
        var bitmaps = new List<(char Character, byte[] Pixels, int Width, int Height, int XOffset, int YOffset)>();
        for (int code = 32; code <= 255; code++)
        {
            if (stbtt_FindGlyphIndex(_fontInfo, code) == 0) continue;     // the font does not have it

            int advance, leftSideBearing;
            stbtt_GetCodepointHMetrics(_fontInfo, code, &advance, &leftSideBearing);

            int width, height, xOffset, yOffset;
            byte* sdf = stbtt_GetCodepointSDF(_fontInfo, pixelScale, code, padding, onEdgeValue, distanceScale,
                &width, &height, &xOffset, &yOffset);
            byte[] pixels = [];
            if (sdf != null)    // a space has no outline and therefore no bitmap
            {
                pixels = new ReadOnlySpan<byte>(sdf, width * height).ToArray();
                stbtt_FreeSDF(sdf, null);
            }
            else
            {
                width = height = xOffset = yOffset = 0;
            }
            bitmaps.Add(((char)code, pixels, width, height, xOffset, yOffset));
            _glyphs[(char)code] = new Glyph(default, Vector2.Zero, Vector2.Zero, advance * _fontScale);
        }

        // 2. pack the bitmaps into one texture: row by row ("shelf packing"), from left to right;
        //    when a row is full, the next one starts below the highest letter of the row
        const int atlasWidth = 1024;
        int x = 0, y = 0, rowHeight = 0;
        var positions = new Vector2i[bitmaps.Count];
        for (int i = 0; i < bitmaps.Count; i++)
        {
            if (x + bitmaps[i].Width > atlasWidth)
            {
                x = 0;
                y += rowHeight + 1;
                rowHeight = 0;
            }
            positions[i] = new Vector2i(x, y);
            x += bitmaps[i].Width + 1;      // 1 pixel gap, so that linear filtering never reads the neighbor
            rowHeight = Math.Max(rowHeight, bitmaps[i].Height);
        }
        int atlasHeight = y + rowHeight;

        // 3. copy the bitmaps into the atlas and note where each letter is
        var atlas = new byte[atlasWidth * atlasHeight];
        for (int i = 0; i < bitmaps.Count; i++)
        {
            var (character, pixels, width, height, xOffset, yOffset) = bitmaps[i];
            Vector2i position = positions[i];
            for (int row = 0; row < height; row++)
                Array.Copy(pixels, row * width, atlas, (position.Y + row) * atlasWidth + position.X, width);

            _glyphs[character] = _glyphs[character] with
            {
                AtlasRect = new Box2(position.X, position.Y, position.X + width, position.Y + height),
                Offset = new Vector2(xOffset, yOffset) / glyphSize,
                Size = new Vector2(width, height) / glyphSize
            };
        }
        Atlas = Texture.FromSingleChannel(atlasWidth, atlasHeight, atlas);
    }

    // Letters the font does not contain are drawn as '?'.
    internal Glyph GetGlyph(char character)
    {
        if (_glyphs.TryGetValue(character, out Glyph glyph)) return glyph;
        return _glyphs.TryGetValue('?', out glyph) ? glyph : default;
    }

    // Kerning: some pairs of letters move closer together (e.g. "AV", "To"). Relative to size 1.
    internal float GetKerning(char left, char right) =>
        stbtt_GetCodepointKernAdvance(_fontInfo, left, right) * _fontScale;

    // Width and height of a text in canvas units; '\n' starts a new line.
    public Vector2 MeasureText(string text, float size)
    {
        ArgumentNullException.ThrowIfNull(text);
        float width = 0, lineWidth = 0;
        int lines = 1;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                lines++;
                lineWidth = 0;
                continue;
            }
            lineWidth += GetGlyph(text[i]).Advance * size;
            if (i + 1 < text.Length) lineWidth += GetKerning(text[i], text[i + 1]) * size;
            width = Math.Max(width, lineWidth);
        }
        return new Vector2(width, (lines - 1) * GetLineHeight(size) + size);
    }

    public void Dispose()
    {
        Atlas.Dispose();
        _fontInfo.Dispose();
    }
}
