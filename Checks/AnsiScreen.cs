namespace AstralGates.Checks;

/// <summary>Replay the cursor, true-color SGR and UTF-8 half blocks emitted by ConsoleDisplay.</summary>
internal sealed class AnsiScreen(int width, int height)
{
    internal int[] Pixels { get; } = new int[width * height];

    internal int Replay(MemoryStream output)
    {
        ReadOnlySpan<byte> bytes = output.GetBuffer().AsSpan(0, checked((int)output.Length));
        int x = 0, y = 0, foreground = -1, background = -1, cells = 0;
        while (!bytes.IsEmpty)
        {
            if (bytes[0] == 27)
            {
                ParseCommand(ref bytes, ref x, ref y, ref foreground, ref background);
                continue;
            }

            Consume(ref bytes, "▀"u8);
            if ((uint)x >= width || (uint)y >= height || foreground < 0 || background < 0)
                throw new InvalidDataException("Invalid half block.");
            Pixels[y * width + x] = foreground;
            if (y + 1 < height) Pixels[(y + 1) * width + x] = background;
            else if (background != 0) throw new InvalidDataException("Expected black padding.");
            x++;
            cells++;
        }
        output.SetLength(0);
        return cells;
    }

    private static void ParseCommand(ref ReadOnlySpan<byte> bytes, ref int x, ref int y,
        ref int foreground, ref int background)
    {
        Consume(ref bytes, "\u001b["u8);
        int code = Number(ref bytes);
        if (code == 0)
        {
            Consume(ref bytes, "m"u8);
            foreground = background = -1;
            return;
        }
        Consume(ref bytes, ";"u8);
        int parameter = Number(ref bytes);
        if (bytes[0] == (byte)'H')
        {
            x = parameter - 1;
            y = (code - 1) * 2;
            bytes = bytes[1..];
            return;
        }
        if (code is not (38 or 48) || parameter != 2) throw new InvalidDataException("Expected true color.");
        int rgb = 0;
        for (int i = 0; i < 3; i++)
        {
            Consume(ref bytes, ";"u8);
            int value = Number(ref bytes);
            if ((uint)value > 255) throw new InvalidDataException("Invalid color channel.");
            rgb = (rgb << 8) | value;
        }
        Consume(ref bytes, "m"u8);
        if (code == 38) foreground = rgb;
        else background = rgb;
    }

    private static int Number(ref ReadOnlySpan<byte> bytes)
    {
        if (!System.Buffers.Text.Utf8Parser.TryParse(bytes, out int value, out int length))
            throw new InvalidDataException("Expected number in ANSI command.");
        bytes = bytes[length..];
        return value;
    }

    private static void Consume(ref ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> token)
    {
        if (!bytes.StartsWith(token)) throw new InvalidDataException("Unexpected ANSI sequence.");
        bytes = bytes[token.Length..];
    }
}
