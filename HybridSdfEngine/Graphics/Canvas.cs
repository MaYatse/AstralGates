using HybridSdfEngine.Render;
using System.Numerics;

namespace HybridSdfEngine.Graphics;

/// <summary>Reusable display-space surface. Writes never change the renderer's history.</summary>
public sealed class Canvas
{
    private Vector3[] _buffer = [];
    private ReadOnlyMemory<Vector3> _scene;
    private bool _copied;
    public int Width { get; private set; }
    public int Height { get; private set; }
    internal FrameImage Image => new(Width, Height, _copied ? _buffer.AsMemory(0, Width * Height) : _scene);

    internal void Begin(int width, int height, int sourceWidth, int sourceHeight, Vector3[] scene)
    {
        Width = width;
        Height = height;
        _scene = scene;
        _copied = false;
        if (width == sourceWidth && height == sourceHeight) return;

        Allocate();
        for (int y = 0; y < height; y++)
        {
            int row = (int)((long)y * sourceHeight / height) * sourceWidth;
            for (int x = 0; x < width; x++)
                _buffer[y * width + x] = scene[row + (int)((long)x * sourceWidth / width)];
        }
    }

    private void Allocate()
    {
        int count = checked(Width * Height);
        if (_buffer.Length < count) _buffer = new Vector3[count];
        _copied = true;
    }

    /// <summary>Mutable final RGB, valid only during Draw. The first edit copies the scene if needed.</summary>
    public Span<Vector3> Pixels
    {
        get
        {
            if (!_copied)
            {
                Allocate();
                _scene.Span.CopyTo(_buffer);
            }
            return _buffer.AsSpan(0, Width * Height);
        }
    }

    public void DrawRgb(int x, int y, int width, int height, ReadOnlySpan<int> rgb)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        if (x < 0 || x > Width - width) throw new ArgumentOutOfRangeException(nameof(x));
        if (y < 0 || y > Height - height) throw new ArgumentOutOfRangeException(nameof(y));
        if (rgb.Length != checked(width * height)) throw new ArgumentException("Expected 0xRRGGBB pixels.", nameof(rgb));
        var target = Pixels;
        for (int row = 0; row < height; row++)
        {
            for (int col = 0; col < width; col++)
            {
                int c = rgb[row * width + col];
                target[(row + y) * Width + x + col] = new Vector3((c >> 16) & 255, (c >> 8) & 255, c & 255) / 255f;
            }
        }
    }
}
