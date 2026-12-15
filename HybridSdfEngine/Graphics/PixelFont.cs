namespace HybridSdfEngine.Graphics;

/// <summary>Five-row bitmap font for the terminal's half-block pixel grid.</summary>
public static class PixelFont
{
    public const int Height = 5;

    public static int Measure(string text)
    {
        int width = 0;
        foreach (char c in text) width += Width(c) + 1;
        return Math.Max(0, width - 1);
    }

    public static void Draw(Span<int> pixels, int stride, int x, int y, double scale, string text, int color)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stride);
        if (!double.IsFinite(scale) || scale < 1) throw new ArgumentOutOfRangeException(nameof(scale));
        foreach (char c in text)
        {
            int width = Width(c);
            if (c != ' ') DrawGlyph(pixels, stride, x, y, scale, c, color);
            x += width + 1;
        }
    }

    private static void DrawGlyph(Span<int> pixels, int stride, int x, int y, double scale, char c, int color)
    {
        int width = Width(c);
        int bits = Glyph(c);
        // Round each glyph once in local coordinates so repeated letters have identical strokes.
        int left = (int)Math.Floor(x * scale);
        int top = (int)Math.Floor(y * scale);
        int scaledWidth = (int)Math.Floor((width + 1) * scale) - (int)Math.Floor(scale);
        int scaledHeight = (int)Math.Round(Height * scale);
        for (int row = 0; row < Height; row++)
        {
            int y0 = top + Edge(row, scaledHeight, Height);
            int y1 = top + Edge(row + 1, scaledHeight, Height);
            for (int col = 0; col < width; col++)
            {
                int bit = (Height - row) * width - col - 1;
                if ((bits & (1 << bit)) == 0) continue;
                int x0 = left + Edge(col, scaledWidth, width);
                int x1 = left + Edge(col + 1, scaledWidth, width);
                x0 = Math.Max(0, x0);
                x1 = Math.Min(stride, x1);
                if (x1 <= x0) continue;
                for (int line = Math.Max(0, y0); line < Math.Min(pixels.Length / stride, y1); line++)
                    pixels.Slice(line * stride + x0, x1 - x0).Fill(color);
            }
        }
    }

    private static int Edge(int cell, int size, int cells) => (cell * size + cells / 2) / cells;

    private static int Width(char c) => c switch
    {
        ' ' or '.' or ':' => 1,
        'M' or 'W' or 'N' or '←' or '→' => 5,
        _ => 3
    };

    // Each group holds one row from left to right, starting at the top.
    private static int Glyph(char c) => c switch
    {
        '0' => 0b111_101_101_101_111,
        '1' => 0b010_110_010_010_111,
        '2' => 0b111_001_111_100_111,
        '3' => 0b111_001_111_001_111,
        '4' => 0b101_101_111_001_001,
        '5' => 0b111_100_111_001_111,
        '6' => 0b111_100_111_101_111,
        '7' => 0b111_001_010_010_010,
        '8' => 0b111_101_111_101_111,
        '9' => 0b111_101_111_001_111,
        'A' => 0b010_101_111_101_101,
        'B' => 0b110_101_110_101_110,
        'C' => 0b111_100_100_100_111,
        'D' => 0b110_101_101_101_110,
        'E' => 0b111_100_110_100_111,
        'F' => 0b111_100_110_100_100,
        'G' => 0b111_100_101_101_111,
        'H' => 0b101_101_111_101_101,
        'I' => 0b111_010_010_010_111,
        'J' => 0b001_001_001_101_111,
        'K' => 0b101_101_110_101_101,
        'L' => 0b100_100_100_100_111,
        'M' => 0b10001_11011_10101_10001_10001,
        'N' => 0b10001_11001_10101_10011_10001,
        'O' => 0b010_101_101_101_010,
        'P' => 0b111_101_111_100_100,
        'Q' => 0b010_101_101_111_011,
        'R' => 0b110_101_110_101_101,
        'S' => 0b111_100_111_001_111,
        'T' => 0b111_010_010_010_010,
        'U' => 0b101_101_101_101_111,
        'V' => 0b101_101_101_101_010,
        'W' => 0b10001_10001_10101_10101_01010,
        'X' => 0b101_101_010_101_101,
        'Y' => 0b101_101_010_010_010,
        'Z' => 0b111_001_010_100_111,
        '←' => 0b00100_01000_11111_01000_00100,
        '→' => 0b00100_00010_11111_00010_00100,
        '↑' => 0b010_111_010_010_010,
        '↓' => 0b010_010_010_111_010,
        '>' => 0b100_010_001_010_100,
        '/' => 0b001_001_010_100_100,
        '%' => 0b101_001_010_100_101,
        '+' => 0b000_010_111_010_000,
        '-' => 0b000_000_111_000_000,
        '.' => 0b0_0_0_0_1,
        ':' => 0b0_1_0_1_0,
        _ => 0b111_001_010_000_010
    };
}
