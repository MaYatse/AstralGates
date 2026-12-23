using HybridSdfEngine.Graphics;
using HybridSdfEngine.Materials;
using HybridSdfEngine.SDF;
using HybridSdfEngine.Render;
using LX;

namespace AstralGates;

internal static class LXRenderer
{
    public static void Run(int width, int height) =>
        Show("AstralGates", width, height, () => RenderPreview(width, height,
            new DemoScene().CreatePipeline(), new RenderSettings { Mode = RenderMode.Bsdf }));

    public static void ShowGold() => ShowSphere("Gold", new DemoScene().CreateGoldPreview());

    public static void ShowMaterial(MaterialPreset preset) => ShowSphere(preset.ToString(), MaterialGallery.CreatePreview(preset));

    private static void ShowSphere(string name, RenderPipeline pipeline)
    {
        const int size = 800;
        Show($"AstralGates · {name}", size, size, () => RenderPreview(size, size, pipeline,
            new RenderSettings { Mode = RenderMode.Realtime, AntiAliasing = AntiAliasing.Ssaa4 }));
    }

    public static void ShowMaterials() =>
        Show("AstralGates · Materials", MaterialGallery.Width, MaterialGallery.Height,
            () => Image.LoadFromRGBA(MaterialGallery.Width, MaterialGallery.Height, MaterialGallery.Render()));

    public static void ShowTextures() =>
        Show("AstralGates · Textures", TextureGallery.Width, TextureGallery.Height,
            () => Image.LoadFromRGBA(TextureGallery.Width, TextureGallery.Height, TextureGallery.Render()));

    private static void Show(string title, int width, int height, Func<Image> render)
    {
        Image? preview = null;
        void OpenPreview()
        {
            Window.Title = title;
            Window.Size = new SizeF(width, height);
            preview = render();
            var view = new PictureBox(preview) { ImageAlignment = Alignment.Zoom };
            view.AddToRoot(Alignment.Fill);
        }

        App.OnRun += OpenPreview;
        try { App.Run(); }
        finally
        {
            App.OnRun -= OpenPreview;
            preview?.Dispose();
        }
    }

    private static Image RenderPreview(int width, int height, RenderPipeline pipeline, RenderSettings settings)
    {
        var renderer = new FrameRenderer(pipeline);
        var output = new RgbaOutput(width, height);
        // This memory target completes inline on the LXUI thread.
        renderer.RenderToAsync(settings, output, SceneChanges.All).GetAwaiter().GetResult();
        return Image.LoadFromRGBA(width, height, output.Pixels);
    }
}
