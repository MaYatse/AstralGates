using HybridSdfEngine.Graphics;
using HybridSdfEngine.Materials;
using HybridSdfEngine.SDF;
using System.Numerics;

namespace AstralGates.Checks;

internal static class OutputChecks
{
    internal static async Task RunAsync()
    {
        CheckTextureGallery();
        CheckMaterialGallery();
        CheckRelayDemo();
        var demo = new DemoScene();
        var pipeline = demo.CreatePipeline();
        var shader = new Shader(80, 45, pipeline.RenderPixel);
        var renderer = new FrameRenderer(pipeline);
        var settings = new RenderSettings { Mode = RenderMode.Bsdf };
        var preview = new RgbaOutput(80, 45);
        Vector3[] expected;
        using (pipeline.PrepareFrame()) expected = shader.RenderWithGamma();
        await renderer.RenderToAsync(settings, preview, SceneChanges.All);
        for (int i = 0; i < expected.Length; i++)
        {
            var color = expected[i];
            if (preview.Pixels[i * 4] != Channel(color.X) || preview.Pixels[i * 4 + 1] != Channel(color.Y)
                || preview.Pixels[i * 4 + 2] != Channel(color.Z) || preview.Pixels[i * 4 + 3] != 255)
                throw new InvalidOperationException("The RGBA preview changed.");
        }

        demo.Angle = 1;
        settings.AntiAliasing = AntiAliasing.Ssaa4;
        for (int i = 0; i < 3; i++)
        {
            demo.Update(1f / 25);
            using (pipeline.PrepareFrame(SceneChanges.Transform)) expected = shader.RenderWithGammaSsaa4();
            var actual = renderer.Render(settings, 80, 45, SceneChanges.Transform);
            if (actual is null || !expected.SequenceEqual(actual))
                throw new InvalidOperationException("The GIF source pixels changed.");
        }
        Console.WriteLine("LXUI RGBA and three BSDF SSAA4 export frames match the original shader path.");
    }

    private static void CheckRelayDemo()
    {
        var demo = new RelayDemo();
        var renderer = new FrameRenderer(demo.Pipeline);
        var first = renderer.Render(demo.Settings, 80, 50, SceneChanges.All)!.ToArray();
        demo.Shape.Time = MathF.PI / 2;
        var second = renderer.Render(demo.Settings, 80, 50, SceneChanges.Geometry);
        if (second is null || first.SequenceEqual(second) || second.Any(c => !float.IsFinite(c.LengthSquared())))
            throw new InvalidOperationException("The animated SDF must produce different finite frames.");
    }

    private static void CheckTextureGallery()
    {
        var pixels = TextureGallery.Render();
        if (pixels.Length != TextureGallery.Width * TextureGallery.Height * 4 ||
            !pixels.AsSpan().SequenceEqual(TextureGallery.Render()))
            throw new InvalidOperationException("The procedural gallery must produce repeatable RGBA frames.");
        for (int i = 3; i < pixels.Length; i += 4)
            if (pixels[i] != 255) throw new InvalidOperationException("Unexpected transparency in texture gallery.");
    }

    private static void CheckMaterialGallery()
    {
        foreach (var preset in Enum.GetValues<MaterialPreset>())
        {
            if (!AstralGates.Program.TryMaterial(preset.ToString().ToLowerInvariant(), out var parsed) || parsed != preset)
                throw new InvalidOperationException($"Unavailable material preview for {preset}.");
        }
        if (AstralGates.Program.TryMaterial("0", out _) || AstralGates.Program.TryMaterial("unknown", out _) ||
            !AstralGates.Program.TryMaterial("Frosted Glass", out var glass) || glass != MaterialPreset.FrostedGlass)
            throw new InvalidOperationException("Invalid material selection.");
        var pixels = MaterialGallery.Render();
        if (pixels.Length != MaterialGallery.Width * MaterialGallery.Height * 4)
            throw new InvalidOperationException("Unexpected dimensions of the material gallery.");
        for (int i = 3; i < pixels.Length; i += 4)
            if (pixels[i] != 255) throw new InvalidOperationException("Unexpected transparency in material gallery.");
    }

    private static byte Channel(float value) => value > 0f ? (byte)MathF.Min(value * 255f, 255f) : (byte)0;
}
