using HybridSdfEngine.Graphics;
using HybridSdfEngine.SDF;
using HybridSdfEngine.Render;
using LX;

namespace AstralGates;

internal static class LXRenderer
{
    public static void Run(int width, int height)
    {
        Image? preview = null;
        void OpenPreview()
        {
            Window.Title = "AstralGates";
            Window.Size = new SizeF(width, height);
            preview = RenderPreview(width, height);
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

    private static Image RenderPreview(int width, int height)
    {
        var renderer = new FrameRenderer(new DemoScene().CreatePipeline());
        var output = new RgbaOutput(width, height);
        var settings = new RenderSettings { Mode = RenderMode.Bsdf };
        // This memory target completes inline on the LXUI thread.
        renderer.RenderToAsync(settings, output, SceneChanges.All).GetAwaiter().GetResult();
        return Image.LoadFromRGBA(width, height, output.Pixels);
    }
}
