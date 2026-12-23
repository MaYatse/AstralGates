using HybridSdfEngine.Textures;
using System.Numerics;

namespace AstralGates;

/// <summary>Deterministic material samples. The checker uses the existing UV implementation.</summary>
internal static class TextureGallery
{
    private const int TileWidth = 240, TileHeight = 156;
    private const TextureSpace Uv = TextureSpace.UV;
    private static readonly (string Name, ITexture<Vector3> Texture)[] Samples =
    [
        ("NOISE", new NoiseTexture(scale: 4, octaves: 5, seed: 37, space: Uv)),
        ("MAGIC", new MagicTexture(scale: 1.65f, distortion: 1.8f, space: Uv)),
        ("VORONOI", new VoronoiTexture(scale: 6, feature: VoronoiFeature.Cell, seed: 84, space: Uv)),
        ("WHITE NOISE", new WhiteNoiseTexture(scale: 52, seed: 5, space: Uv)),
        ("MUSGRAVE", new ColorRampTexture(new MusgraveTexture(scale: 2, seed: 42, space: Uv),
            (0f, new Vector3(0.005f, 0.015f, 0.034f)), (0.4f, new Vector3(0.016f, 0.22f, 0.25f)),
            (0.72f, new Vector3(0.4f, 0.72f, 0.58f)), (1f, Vector3.One))),
        ("GABOR", new GaborTexture(scale: 5, angle: -0.75f, spread: 0.48f, seed: 4)),
        ("WAVE", new ColorRampTexture(new WaveTexture(5, WavePattern.Rings, distortion: 0.8f, space: Uv)
            { Offset = new(-0.74f, -0.5f, 0) }, new Vector3(0.012f, 0.028f, 0.085f), new Vector3(0.15f, 0.66f, 0.96f))),
        ("GRADIENT", new ColorRampTexture(new GradientTexture(GradientType.Diagonal, scale: 0.79f, repeat: true),
            (0f, new Vector3(0.014f, 0.009f, 0.082f)), (0.4f, new Vector3(0.22f, 0.05f, 0.53f)),
            (0.75f, new Vector3(0.99f, 0.17f, 0.15f)), (1f, new Vector3(1f, 0.79f, 0.37f)))),
        ("BRICK", new BrickTexture(scale: 3.5f, seed: 23)),
        ("WOOD", new WoodTexture(scale: 10, space: Uv) { Offset = new(-0.18f, -0.6f, 0) }),
        ("MARBLE", new MarbleTexture(scale: 2, seed: 7, space: Uv)),
        ("CHECKER", new CheckerTexture<Vector3>(new(0.77f, 0.82f, 0.9f), new(0.04f, 0.06f, 0.095f), 8, Uv))
    ];

    private static readonly GallerySheet Sheet = new(4, Samples.Length, TileWidth, TileHeight);
    internal static int Width => Sheet.Width;
    internal static int Height => Sheet.Height;
    internal static byte[] Render() => Sheet.Render("PROCEDURAL TEXTURES", DrawSample);

    private static string DrawSample(int[] pixels, int index, int left, int top)
    {
        var (name, texture) = Samples[index];
        var context = TextureContext.ForWorld(Vector3.Zero, Vector3.UnitZ);
        for (int y = 0; y < TileHeight; y++)
        {
            for (int x = 0; x < TileWidth; x++)
            {
                var uv = new Vector2(x + 0.5f, y + 0.5f) / TileHeight;
                var color = texture.Sample(context with { UV = uv });
                pixels[(top + y) * Width + left + x] = (Channel(color.X) << 16) | (Channel(color.Y) << 8) | Channel(color.Z);
            }
        }
        return name;
    }

    private static int Channel(float linear) => (int)(MathF.Pow(Math.Clamp(linear, 0, 1), 1 / 2.2f) * 255);
}
