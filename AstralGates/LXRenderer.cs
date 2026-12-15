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
        var pipeline = new RenderPipeline();
        var shader = new Shader(width, height, pipeline.RenderPixel);
        using var frame = pipeline.PrepareFrame();
        var pixels = shader.RenderWithGamma();
        var rgba = new byte[checked(pixels.Length * 4)];
        for (int i = 0; i < pixels.Length; ++i)
        {
            rgba[i * 4] = Channel(pixels[i].X);
            rgba[i * 4 + 1] = Channel(pixels[i].Y);
            rgba[i * 4 + 2] = Channel(pixels[i].Z);
            rgba[i * 4 + 3] = byte.MaxValue;
        }
        return Image.LoadFromRGBA(width, height, rgba);
    }

    private static byte Channel(float value) => value > 0f ? (byte)MathF.Min(value * 255f, 255f) : (byte)0;
}
