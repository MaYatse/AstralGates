using HybridSdfEngine.Graphics;

namespace AstralGates;

/// <summary>Shared layout and RGBA output for the LXUI sample sheets.</summary>
internal sealed class GallerySheet(int columns, int count, int tileWidth, int tileHeight)
{
    private const int Gap = 12, Margin = 22, Header = 68, Caption = 36;
    internal int Width { get; } = Margin * 2 + columns * tileWidth + (columns - 1) * Gap;
    internal int Height { get; } = Header + ((count + columns - 1) / columns) * (tileHeight + Caption + Gap) - Gap + Margin;

    internal delegate string DrawTile(int[] pixels, int index, int left, int top);

    internal byte[] Render(string title, DrawTile draw)
    {
        var pixels = new int[Width * Height];
        Array.Fill(pixels, 0x10141C);
        PixelFont.Draw(pixels, Width, 6, 6, 4, title, 0xF5F7FF);
        const string subtitle = "HYBRID SDF ENGINE";
        PixelFont.Draw(pixels, Width, (Width - Margin) / 2 - PixelFont.Measure(subtitle), 15, 2, subtitle, 0x7FE2D9);
        Parallel.For(0, count, i =>
        {
            int left = Margin + i % columns * (tileWidth + Gap);
            int top = Header + i / columns * (tileHeight + Caption + Gap);
            string label = draw(pixels, i, left, top);
            DrawCaption(pixels, i, left, top + tileHeight, label);
        });

        var rgba = new byte[pixels.Length * 4];
        for (int i = 0; i < pixels.Length; i++)
        {
            rgba[i * 4] = (byte)(pixels[i] >> 16);
            rgba[i * 4 + 1] = (byte)(pixels[i] >> 8);
            rgba[i * 4 + 2] = (byte)pixels[i];
            rgba[i * 4 + 3] = 255;
        }
        return rgba;
    }

    private void DrawCaption(int[] pixels, int index, int left, int line, string name)
    {
        for (int y = 0; y < Caption; y++)
            pixels.AsSpan((line + y) * Width + left, tileWidth).Fill(0x1D2532);
        // PixelFont takes positions in the unscaled glyph grid.
        int captionY = (line + (Caption - PixelFont.Height * 2) / 2) / 2;
        PixelFont.Draw(pixels, Width, left / 2 + 6, captionY, 2, $"{index + 1:00}", 0x7FE2D9);
        PixelFont.Draw(pixels, Width, left / 2 + 22, captionY, 2, name, 0xF5F7FF);
    }
}
