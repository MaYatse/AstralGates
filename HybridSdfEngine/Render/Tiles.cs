namespace HybridSdfEngine.Render;

internal static class Tiles
{
    // Keep fine-grained parallelism in small terminals. Larger images use contiguous 32x8 tiles.
    public static void For(int width, int height, Action<int, int> pixel)
    {
        const int tileWidth = 32;
        int tileHeight = height < 128 ? 4 : 8;
        int columns = (width - 1) / tileWidth + 1;
        int rows = (height - 1) / tileHeight + 1;
        Parallel.For(0, columns * rows, tile =>
        {
            int left = tile % columns * tileWidth, top = tile / columns * tileHeight;
            int right = Math.Min(left + tileWidth, width), bottom = Math.Min(top + tileHeight, height);
            for (int y = top; y < bottom; y++)
            {
                for (int x = left; x < right; x++) pixel(x, y);
            }
        });
    }
}
