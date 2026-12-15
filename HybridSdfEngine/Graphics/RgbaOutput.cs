using HybridSdfEngine.Diagnostics;
using HybridSdfEngine.Render;

namespace HybridSdfEngine.Graphics;

/// <summary>Synchronous, tightly packed RGBA8 output for UI image loaders.</summary>
public sealed class RgbaOutput : IFrameOutput
{
    private readonly int _width, _height;
    public byte[] Pixels { get; }

    public RgbaOutput(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        _width = width;
        _height = height;
        Pixels = new byte[checked(width * height * 4)];
    }

    public (int Width, int Height) GetResolution() => (_width, _height);

    public ValueTask<OutputTiming> PresentAsync(FrameImage frame, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (frame.Width != _width || frame.Height != _height || frame.Pixels.Length != _width * _height)
            throw new ArgumentException("Expected one full RGBA image.", nameof(frame));
        var source = frame.Pixels.Span;
        for (int i = 0; i < source.Length; ++i)
        {
            Pixels[i * 4] = Channel(source[i].X);
            Pixels[i * 4 + 1] = Channel(source[i].Y);
            Pixels[i * 4 + 2] = Channel(source[i].Z);
            Pixels[i * 4 + 3] = byte.MaxValue;
        }
        return ValueTask.FromResult(new OutputTiming(0, 0, Pixels.Length));
    }

    private static byte Channel(float value) => value > 0f ? (byte)MathF.Min(value * 255f, 255f) : (byte)0;
}
