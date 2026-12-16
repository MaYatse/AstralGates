using HybridSdfEngine.Diagnostics;
using HybridSdfEngine.SDF;

namespace HybridSdfEngine.Render;

/// <summary>Return null for a cached frame or a UI-only update. Complete all writes before returning.</summary>
public interface IFramePipeline
{
    ValueTask<FrameCost?> RenderToAsync(RenderSettings settings, IFrameOutput output,
        SceneChanges changes, IFrameOverlay? overlay = null, double updateMs = 0,
        CancellationToken cancellationToken = default);
}

[Flags]
public enum FrameBuffers
{
    None = 0, Linear = 1, Surface = 2, DiffuseAmbient = 4, Occlusion = 8, Display = 16
}

[Flags]
public enum HistoryChanges
{
    None = 0, Camera = 1, Scene = 2, Resolution = 4, Renderer = 8, Sampling = 16, Quality = 32,
    All = Camera | Scene | Resolution | Renderer | Sampling | Quality
}

public enum PassScale { Full = 1, Half = 2 }

public interface IRenderPass
{
    string Name { get; }
    FrameBuffers Inputs { get; }
    FrameBuffers Outputs { get; }
    PassScale Scale => PassScale.Full;
    int QualityLevels => 1;
    HistoryChanges ResetHistoryOn => HistoryChanges.None;
    long ScratchBytes => 0;
    void Execute(FrameContext frame);
}

/// <summary>Wall time, resident output and scratch storage, and the quality used for this frame.</summary>
public readonly record struct PassMetrics(string Name, double Milliseconds, long BufferBytes, int Quality, int Levels);
