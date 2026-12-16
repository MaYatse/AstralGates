using System.Diagnostics;
using System.Numerics;
using HybridSdfEngine.SDF.Objects;

namespace HybridSdfEngine.Render;

public readonly record struct AdaptiveMetrics(int Candidates, int Refined, double MaskMs);

/// <summary>One center sample everywhere. Replace the highest priority edges with the regular four-sample result.</summary>
internal sealed class AdaptiveSampler
{
    private readonly record struct Guide(ISdfObject? Object, Vector3 Normal, float Depth, float Luma);
    private Guide[] _guides = [];
    private byte[] _scores = [];
    internal long Bytes => _scores.LongLength + _guides.LongLength * System.Runtime.CompilerServices.Unsafe.SizeOf<Guide>();

    public AdaptiveMetrics Render(Vector3[] pixels, (int Width, int Height) size, int limit,
        Func<Vector2, Vector2, RaySample> sample, Func<Vector2, Vector2, Vector3> color, bool gamma, FrameContext? targets)
    {
        var (width, height) = size;
        if (_guides.Length < pixels.Length)
        {
            _guides = new Guide[pixels.Length];
            _scores = new byte[pixels.Length];
        }
        var resolution = new Vector2(width, height);
        Tiles.For(width, height, (x, y) =>
        {
            int i = y * width + x;
            RaySample center = sample(new Vector2(x, y), resolution);
            pixels[i] = center.Color;
            targets?.Capture(i, center.Surface, center.DiffuseAmbient);
            var hit = center.Surface;
            float luma = Vector3.Dot(center.Color, new Vector3(0.2126f, 0.7152f, 0.0722f));
            _guides[i] = new(hit.Object, hit.Normal, hit.Depth, luma);
        });

        long start = Stopwatch.GetTimestamp();
        Tiles.For(width, height, (x, y) => Score(x, y, width, height));
        int candidates = Select(_scores.AsSpan(0, pixels.Length), limit);
        double maskMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        Tiles.For(width, height, (x, y) =>
        {
            int i = y * width + x;
            Vector3 linear = pixels[i];
            if (_scores[i] != 0 && targets != null) linear = targets.Sample(sample, resolution, x, y, 4);
            else if (_scores[i] != 0)
            {
                linear = Vector3.Zero;
                for (int j = 0; j < 4; j++)
                    linear += color(Shader.SamplePosition(x, y, 4, j), resolution);
                linear *= 0.25f;
            }
            pixels[i] = gamma ? Shader.GammaCorrection(linear) : linear;
        });
        return new(candidates, Math.Min(limit, candidates), maskMs);
    }

    private void Score(int x, int y, int width, int height)
    {
        int i = y * width + x;
        ref readonly Guide center = ref _guides[i];
        int score = 0;
        if (x > 0) score = Contrast(center, _guides[i - 1]);
        if (x + 1 < width) score = Math.Max(score, Contrast(center, _guides[i + 1]));
        if (y > 0) score = Math.Max(score, Contrast(center, _guides[i - width]));
        if (y + 1 < height) score = Math.Max(score, Contrast(center, _guides[i + width]));
        // Stable screen-space tie breaker. One new edge must not shift every later sample.
        int tie = (int)(unchecked((uint)i * 2654435761u) >> 27);
        _scores[i] = score == 0 ? (byte)0 : (byte)(score + tie);
    }

    private static int Contrast(in Guide a, in Guide b)
    {
        if (!ReferenceEquals(a.Object, b.Object)) return 224;
        float delta = MathF.Abs(a.Luma - b.Luma);
        int score = delta > 0.04f ? 1 + (int)(MathF.Min(1, delta) * 145) : 0;
        if (a.Object is null) return score;
        if (Vector3.Dot(a.Normal, b.Normal) < 0.95f) return 192;
        if (MathF.Abs(a.Depth - b.Depth) > 0.08f * MathF.Max(0.01f, MathF.Min(a.Depth, b.Depth)))
            return Math.Max(128, score);
        return score;
    }

    // A histogram gives a hard cap without sorting the image or racing for the last sample.
    private static int Select(Span<byte> scores, int limit)
    {
        Span<int> bins = stackalloc int[256];
        bins.Clear();
        foreach (byte score in scores) bins[score]++;
        int count = scores.Length - bins[0];
        if (count <= limit) return count;

        int cutoff = 255;
        while (bins[cutoff] <= limit) limit -= bins[cutoff--];
        foreach (ref byte score in scores)
        {
            if (score < cutoff || (score == cutoff && limit == 0)) score = 0;
            else if (score == cutoff) limit--;
        }
        return count;
    }
}
