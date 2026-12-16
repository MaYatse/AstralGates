using System.Numerics;

namespace HybridSdfEngine.Textures;

/// <summary>Maps a scalar texture to linear RGB. Positions must be strictly increasing within [0,1].</summary>
public sealed class ColorRampTexture : ITexture<Vector3>
{
    private readonly (float Position, Vector3 Color)[] _stops;
    public ITexture<float> Source { get; }

    public ColorRampTexture(ITexture<float> source, Vector3 first, Vector3 second)
        : this(source, (0f, first), (1f, second)) { }

    public ColorRampTexture(ITexture<float> source, params (float Position, Vector3 Color)[] stops)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(stops);
        if (stops.Length < 2) throw new ArgumentException("At least two stops are required.", nameof(stops));
        float last = -1;
        foreach (var (position, color) in stops)
        {
            if (!(position >= 0 && position <= 1 && position > last))
                throw new ArgumentException("Expected increasing positions in [0,1].", nameof(stops));
            ProceduralTexture.ValidateVector(color, nameof(stops));
            last = position;
        }
        Source = source;
        _stops = stops.ToArray();
    }

    public Vector3 Sample(in TextureContext context)
    {
        float t = Source.Sample(context);
        if (!(t > _stops[0].Position)) return _stops[0].Color;
        for (int i = 1; i < _stops.Length; i++)
        {
            var next = _stops[i];
            if (t > next.Position) continue;
            var prev = _stops[i - 1];
            float blend = (t - prev.Position) / (next.Position - prev.Position);
            return Vector3.Lerp(prev.Color, next.Color, blend);
        }
        return _stops[^1].Color;
    }
}
