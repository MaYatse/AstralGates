namespace HybridSdfEngine.Terminal;

public enum TerminalColorMode { Exact, Rgb555, Rgb666, Bayer4, Bayer8, Shadows }

/// <summary>Color policy captured at submission. The default keeps all eight bits per channel.</summary>
public readonly record struct TerminalPalette(TerminalColorMode Mode, byte Threshold = 0)
{
    internal void Apply(Span<int> pixels, int width, ReadOnlySpan<int> previous)
    {
        switch (Mode)
        {
            case TerminalColorMode.Exact: break;
            case TerminalColorMode.Rgb555:
                foreach (ref int rgb in pixels)
                {
                    int high = rgb & 0xF8F8F8;
                    rgb = high | ((high >> 5) & 0x070707);
                }
                break;
            case TerminalColorMode.Rgb666:
                foreach (ref int rgb in pixels)
                {
                    int high = rgb & 0xFCFCFC;
                    rgb = high | ((high >> 6) & 0x030303);
                }
                break;
            case TerminalColorMode.Shadows:
                var table = ShadowLevels;
                foreach (ref int rgb in pixels)
                    rgb = (table[(rgb >> 16) & 255] << 16) | (table[(rgb >> 8) & 255] << 8) | table[rgb & 255];
                break;
            case TerminalColorMode.Bayer4: Bayer.Four.Apply(pixels, width); break;
            case TerminalColorMode.Bayer8: Bayer.Eight.Apply(pixels, width); break;
            default: throw new ArgumentOutOfRangeException(nameof(Mode));
        }

        if (Threshold == 0 || previous.IsEmpty) return;
        for (int i = 0; i < pixels.Length; i++)
            if (BelowThreshold(pixels[i], previous[i])) pixels[i] = previous[i];
    }

    // Spend 32 of 64 levels on the darkest quarter of display-space RGB. Round to the nearest level.
    private static readonly byte[] ShadowLevels = BuildShadowLevels();

    private static byte[] BuildShadowLevels()
    {
        Span<int> levels = stackalloc int[64];
        for (int i = 0; i < levels.Length; i++)
            levels[i] = i switch
            {
                < 32 => i * 2,
                < 48 => 64 + (i - 32) * 4,
                _ => 128 + ((i - 48) * 127 + 7) / 15
            };
        var table = new byte[256];
        int level = 0;
        for (int v = 0; v < table.Length; v++)
        {
            if (level < 63 && v * 2 > levels[level] + levels[level + 1]) level++;
            table[v] = (byte)levels[level];
        }
        return table;
    }

    private bool BelowThreshold(int a, int b) =>
        Math.Abs((a >> 16) - (b >> 16)) <= Threshold &&
        Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) <= Threshold &&
        Math.Abs((a & 255) - (b & 255)) <= Threshold;

    // One map per matrix position. Keep the same threshold for R, G and B to preserve neutral grays.
    private sealed class Bayer
    {
        internal static readonly Bayer Four = new(4), Eight = new(8);
        private readonly int _size;
        private readonly byte[] _values;

        private Bayer(int size)
        {
            _size = size;
            int count = size * size;
            _values = new byte[count * 256];
            for (int cell = 0; cell < count; cell++)
            {
                int rank = Rank(cell % size, cell / size, size);
                for (int value = 0; value < 256; value++)
                {
                    int lower = value * 31 / 255;
                    int upper = Math.Min(31, lower + 1);
                    int low = (lower << 3) | (lower >> 2);
                    int high = (upper << 3) | (upper >> 2);
                    bool roundUp = (value - low) * 2 * count > (2 * rank + 1) * (high - low);
                    _values[cell * 256 + value] = (byte)(roundUp ? high : low);
                }
            }
        }

        private static int Rank(int x, int y, int size)
        {
            int rank = 0;
            for (int bit = 1; bit < size; bit <<= 1)
            {
                int quadrant = ((x ^ y) & bit) != 0 ? 2 : 0;
                rank = 4 * rank + quadrant + ((y & bit) != 0 ? 1 : 0);
            }
            return rank;
        }

        public void Apply(Span<int> pixels, int width)
        {
            int mask = _size - 1;
            for (int start = 0, y = 0; start < pixels.Length; start += width, y++)
            {
                int row = (y & mask) * _size;
                for (int x = 0; x < width; x++)
                {
                    int index = (row + (x & mask)) << 8;
                    int rgb = pixels[start + x];
                    pixels[start + x] = (_values[index + ((rgb >> 16) & 255)] << 16)
                        | (_values[index + ((rgb >> 8) & 255)] << 8) | _values[index + (rgb & 255)];
                }
            }
        }
    }
}
