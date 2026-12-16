using System.Numerics;

namespace HybridSdfEngine.Textures;

/// <summary>Stateless integer lattice and signed gradient noise shared by procedural textures.</summary>
internal static class TextureNoise
{
    internal static Vector3 Floor(Vector3 p) => new(MathF.Floor(p.X), MathF.Floor(p.Y), MathF.Floor(p.Z));

    // Mixing cell coordinates directly keeps samples independent of traversal order and process hash salts.
    internal static uint Hash(int x, int y, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)x * 0x8DA6B343u + (uint)y * 0xD8163841u + (uint)z * 0xCB1AB31Fu + (uint)seed * 0x85EBCA6Bu;
            h += 0x9E3779B9u;
            h = (h ^ (h >> 16)) * 0x7FEB352Du;
            h = (h ^ (h >> 15)) * 0x846CA68Bu;
            return h ^ (h >> 16);
        }
    }

    internal static float Value(uint hash) => (hash >> 8) * (1f / 16777216f);

    internal static Vector3 Channels(uint hash) =>
        new Vector3(hash & 1023, (hash >> 10) & 1023, (hash >> 20) & 1023) * (1f / 1024);

    private static readonly Vector3[] Gradients =
    [
        new(1, 1, 0), new(-1, 1, 0), new(1, -1, 0), new(-1, -1, 0),
        new(1, 0, 1), new(-1, 0, 1), new(1, 0, -1), new(-1, 0, -1),
        new(0, 1, 1), new(0, -1, 1), new(0, 1, -1), new(0, -1, -1),
        new(1, 1, 0), new(-1, 1, 0), new(0, -1, 1), new(0, -1, -1)
    ];

    private static float Dot(int x, int y, int z, int seed, Vector3 delta) =>
        Vector3.Dot(Gradients[Hash(x, y, z, seed) & 15], delta);

    private static float Plane(int x, int y, int z, int seed, Vector3 f, Vector3 weight)
    {
        float a = float.Lerp(Dot(x, y, z, seed, f),
            Dot(x + 1, y, z, seed, f - Vector3.UnitX), weight.X);
        float b = float.Lerp(Dot(x, y + 1, z, seed, f - Vector3.UnitY),
            Dot(x + 1, y + 1, z, seed, f - new Vector3(1, 1, 0)), weight.X);
        return float.Lerp(a, b, weight.Y);
    }

    internal static float Gradient(Vector3 p, int seed)
    {
        Vector3 cell = Floor(p);
        Vector3 f = p - cell;
        Vector3 fade = f * f * f * (f * (f * 6 - new Vector3(15)) + new Vector3(10));
        int x = (int)cell.X, y = (int)cell.Y, z = (int)cell.Z;
        float a = Plane(x, y, z, seed, f, fade);
        if (f.Z <= 0) return a;
        return float.Lerp(a, Plane(x, y, z + 1, seed, f - Vector3.UnitZ, fade), fade.Z);
    }

    internal static float Fractal(Vector3 p, int seed, int octaves, float persistence, bool turbulence = false)
    {
        float sum = 0, weight = 0, amplitude = 1;
        for (int i = 0; i < octaves; i++)
        {
            float n = Gradient(p, unchecked(seed + i));
            sum += amplitude * (turbulence ? MathF.Abs(n) : n);
            weight += amplitude;
            p *= 2;
            amplitude *= persistence;
        }
        return sum / weight;
    }
}
