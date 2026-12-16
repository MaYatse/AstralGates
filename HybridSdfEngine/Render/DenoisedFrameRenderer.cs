using System.Numerics;

namespace HybridSdfEngine.Render;

/// <summary>Captures per-pixel guides and filters indirect light in linear space.</summary>
internal sealed class DenoisedFrameRenderer
{
    private Vector3[] _indirect = [], _direct = [];
    private SurfaceGuide[] _guides = [];
    internal long Bytes => (_direct.LongLength + _indirect.LongLength) * 12 +
        _guides.LongLength * System.Runtime.CompilerServices.Unsafe.SizeOf<SurfaceGuide>();
    private readonly SpatialDenoiser _denoiser = new();

    public void Reset()
    {
        // Release references to old surfaces. Reuse storage when the resolution decreases.
        Array.Clear(_guides);
    }

    public void Render(Vector3[] buffer, (int Width, int Height) size,
        Func<Vector2, Vector2, RaySample> sampleShader, int samples, bool gamma, TemporalAccumulator? history, FrameContext? targets)
    {
        var (resolutionX, resolutionY) = size;
        var resolution = new Vector2(resolutionX, resolutionY);
        if (_guides.Length < buffer.Length)
        {
            _guides = new SurfaceGuide[buffer.Length];
            _indirect = new Vector3[buffer.Length];
            _direct = new Vector3[buffer.Length];
        }
        Tiles.For(resolutionX, resolutionY, (x, y) =>
        {
            int index = y * resolutionX + x;
            if (history?.IsDone(index) == true) return;
            CapturePixel(resolution, index, sampleShader, samples, x, y);
            if (history != null) _indirect[index] = history.Add(index, _indirect[index]);
        });
        _denoiser.Filter(_indirect, _guides, buffer, resolutionX, resolutionY);
        Tiles.For(resolutionX, resolutionY, (x, y) =>
        {
            int index = y * resolutionX + x;
            targets?.Capture(index, _guides[index], Vector3.Zero);
            Vector3 color = buffer[index] + _direct[index];
            buffer[index] = gamma ? Shader.GammaCorrection(color) : color;
        });
    }

    private void CapturePixel(Vector2 resolution, int index,
        Func<Vector2, Vector2, RaySample> sample, int samples, int x, int y)
    {
        Vector3 color = Vector3.Zero, direct = Vector3.Zero;
        SurfaceGuide guide = default;
        for (int i = 0; i < samples; i++)
        {
            RaySample current = sample(Shader.SamplePosition(x, y, samples, i), resolution);
            color += current.Color;
            direct += current.DirectRadiance;
            if (i == 0) guide = current.Surface;
            else if (!current.Surface.Filterable || !SpatialDenoiser.Compatible(guide, current.Surface))
                guide = guide with { Filterable = false };
        }
        _direct[index] = direct / samples;
        _indirect[index] = Vector3.Max(color / samples - _direct[index], Vector3.Zero);
        _guides[index] = guide;
    }

}
