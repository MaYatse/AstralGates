using HybridSdfEngine.Materials;
using HybridSdfEngine.Render;
using HybridSdfEngine.Render.Environment;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Light;
using HybridSdfEngine.SDF.Objects;
using HybridSdfEngine.Textures;
using System.Numerics;

namespace AstralGates;

/// <summary>Every sample uses the same camera, unit sphere, checker floor and lighting.</summary>
internal static class MaterialGallery
{
    private const int TileWidth = 184, TileHeight = 146;
    private static readonly MaterialPreset[] Presets = Enum.GetValues<MaterialPreset>();
    private static readonly GallerySheet Sheet = new(6, Presets.Length, TileWidth, TileHeight);
    private static readonly Lazy<IEnvironmentLight> Lighting = new(CaptureRoom);

    internal static int Width => Sheet.Width;
    internal static int Height => Sheet.Height;
    internal static byte[] Render() => Sheet.Render("STANDARD MATERIALS", DrawSample);

    internal static RenderPipeline CreatePreview(MaterialPreset preset)
    {
        var sphere = new SdfSphere(Vector3.Zero, 1) { Material = StandardMaterials.Create(preset) };
        var room = CreateRoom();
        var scene = new Scene([sphere, .. room.Objects], room.Lights);
        var camera = new Camera { Position = new(0, 0.4f, -2.54f) };
        camera.SetRotation(0, -0.18f);
        var pipeline = new RenderPipeline(scene, camera) { Mode = RenderMode.Realtime };
        var renderer = pipeline.RealtimeRenderer;
        renderer.EnvironmentLight = new ConstantEnvironmentLight(new Vector3(0.18f));
        renderer.SetEnvironmentFor(sphere, Lighting.Value);
        renderer.MaxSecondaryRays = 5;
        return pipeline;
    }

    private static IEnvironmentLight CaptureRoom()
    {
        // Only the sphere changes. Share a single filtered reflection of the empty studio.
        var renderer = new RealtimeRenderer(CreateRoom());
        renderer.BakeEnvironment(Vector3.Zero, 64, 64);
        return new StudioReflections(renderer.EnvironmentLight);
    }

    private static Scene CreateRoom()
    {
        var floor = new SdfPlane(-Vector3.UnitY, Vector3.UnitY)
        {
            Material = new DiffuseMaterial(new CheckerTexture<Vector3>(
                new(0.13f, 0.15f, 0.19f), new(0.055f, 0.068f, 0.1f), 1.6f, TextureSpace.UV))
        };
        var wall = new SdfPlane(new(0, 0, 3.5f), -Vector3.UnitZ)
        {
            Material = StandardMaterials.Matte(new(0.065f, 0.085f, 0.13f))
        };
        // Markers on the back wall are only visible through refraction and in reflections.
        var blue = new SdfBox(new(-0.49f, 0, 3.45f), new(0.19f, 1, 0.02f))
        {
            Material = StandardMaterials.Matte(new(0.48f, 0.82f, 1f))
        };
        var amber = new SdfBox(new(0.25f, 0, 3.45f), new(0.08f, 1, 0.02f))
        {
            Material = StandardMaterials.Matte(new(0.96f, 0.62f, 0.28f))
        };
        return new Scene([floor, wall, blue, amber],
        [
            new PointLight(new(-3, 5, -4), new(1, 0.97f, 0.94f), 30),
            new PointLight(new(4, 2, 1), new(0.68f, 0.83f, 1), 8)
        ]);
    }

    private static string DrawSample(int[] pixels, int index, int left, int top)
    {
        var preset = Presets[index];
        var pipeline = CreatePreview(preset);
        var shader = new Shader(TileWidth, TileHeight, pipeline.RenderPixel);
        using var frame = pipeline.PrepareFrame();
        var colors = shader.RenderWithGammaSsaa4();
        for (int y = 0; y < TileHeight; y++)
        {
            for (int x = 0; x < TileWidth; x++)
            {
                var rgb = colors[y * TileWidth + x];
                pixels[(top + y) * Width + left + x] = (Channel(rgb.X) << 16) | (Channel(rgb.Y) << 8) | Channel(rgb.Z);
            }
        }
        return preset switch
        {
            MaterialPreset.GoldLeaf => "GOLD LEAF",
            MaterialPreset.FrostedGlass => "FROSTED GLASS",
            _ => preset.ToString().ToUpperInvariant()
        };
    }

    private static int Channel(float value) => (int)(Math.Clamp(value, 0, 1) * 255);
}
