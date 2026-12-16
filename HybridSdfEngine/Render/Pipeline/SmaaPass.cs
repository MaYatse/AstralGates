using System.Numerics;

namespace HybridSdfEngine.Render;

/// <summary>CPU SMAA 1x variant. Integrate line coverage directly instead of sampling a GPU area texture.</summary>
public sealed class SmaaPass : IRenderPass
{
    private const byte West = 1, North = 2;
    private const int SearchLimit = 16;
    private byte[] _edges = [];
    private Vector4[] _weights = [];
    private Vector3[] _result = [];
    public string Name => "SMAA";
    public FrameBuffers Inputs => FrameBuffers.Display;
    public FrameBuffers Outputs => FrameBuffers.Display;
    public long ScratchBytes => _edges.LongLength + _weights.LongLength * 16 + _result.LongLength * 12;

    public void Execute(FrameContext frame)
    {
        int w = frame.Width, h = frame.Height;
        var source = frame.Display;
        if (_edges.Length != source.Length)
        {
            _edges = new byte[source.Length];
            _weights = new Vector4[source.Length];
            _result = new Vector3[source.Length];
        }
        Tiles.For(w, h, (x, y) => _edges[y * w + x] = Edges(source, w, h, x, y));
        Tiles.For(w, h, (x, y) =>
        {
            int i = y * w + x;
            var vertical = (_edges[i] & West) != 0 ? Coverage(i, West, 1, w, y, h) : default;
            var horizontal = (_edges[i] & North) != 0 ? Coverage(i, North, w, 1, x, w) : default;
            _weights[i] = new Vector4(vertical.X, vertical.Y, horizontal.X, horizontal.Y);
        });
        Tiles.For(w, h, (x, y) => Blend(source, w, h, x, y));
        _result.CopyTo(source, 0);
    }

    private static float Luma(Vector3 color) => Vector3.Dot(color, new Vector3(0.2126f, 0.7152f, 0.0722f));

    private static byte Edges(Vector3[] rgb, int w, int h, int x, int y)
    {
        int i = y * w + x;
        float center = Luma(rgb[i]);
        float west = x > 0 ? MathF.Abs(center - Luma(rgb[i - 1])) : 0;
        float north = y > 0 ? MathF.Abs(center - Luma(rgb[i - w])) : 0;
        float max = MathF.Max(west, north);
        if (max < 0.07f) return 0;
        if (x + 1 < w) max = MathF.Max(max, MathF.Abs(center - Luma(rgb[i + 1])));
        if (y + 1 < h) max = MathF.Max(max, MathF.Abs(center - Luma(rgb[i + w])));
        if (x > 1) max = MathF.Max(max, MathF.Abs(Luma(rgb[i - 1]) - Luma(rgb[i - 2])));
        if (y > 1) max = MathF.Max(max, MathF.Abs(Luma(rgb[i - w]) - Luma(rgb[i - 2 * w])));
        float threshold = MathF.Max(0.07f, max * 0.5f);
        return (byte)((west >= threshold ? West : 0) | (north >= threshold ? North : 0));
    }

    private int Crossing(int i, int across, byte perpendicular)
    {
        bool positive = (_edges[i] & perpendicular) != 0;
        bool negative = (_edges[i - across] & perpendicular) != 0;
        if (positive == negative) return 0;
        return positive ? 1 : -1;
    }

    private Vector2 Coverage(int i, byte edge, int across, int along, int position, int length)
    {
        byte cross = edge == West ? North : West;
        int left = 0, right = 0;
        while (left < Math.Min(SearchLimit, position) && (_edges[i - (left + 1) * along] & edge) != 0)
            left++;
        while (right < Math.Min(SearchLimit, length - position - 1) && (_edges[i + (right + 1) * along] & edge) != 0)
            right++;
        int a = Crossing(i - left * along, across, cross);
        int b = position + right + 1 < length ? Crossing(i + (right + 1) * along, across, cross) : 0;
        if (a == 0 && b == 0) return default;
        // A one-pixel Z pattern crosses the pixel center. Each triangle covers one eighth.
        if (left + right == 0 && a * b < 0) return new Vector2(0.125f);
        float t = (left + 0.5f) / (left + right + 1);
        float area = 0.5f * (a * (1 - t) + b * t);
        if (a == b) area *= 0.25f; // Preserve corners and narrow strokes.
        return new Vector2(Math.Max(0, area), Math.Max(0, -area));
    }

    private void Blend(Vector3[] source, int w, int h, int x, int y)
    {
        int i = y * w + x;
        float left = _weights[i].X, up = _weights[i].Z;
        float right = x + 1 < w ? _weights[i + 1].Y : 0;
        float down = y + 1 < h ? _weights[i + w].W : 0;
        bool horizontal = Math.Max(left, right) >= Math.Max(up, down);
        float minus = horizontal ? left : up, plus = horizontal ? right : down;
        int offset = horizontal ? 1 : w;
        Vector3 color = source[i] * (1 - minus - plus);
        if (minus > 0) color += source[i - offset] * minus;
        if (plus > 0) color += source[i + offset] * plus;
        _result[i] = color;
    }
}
