using HybridSdfEngine.Diagnostics;
using HybridSdfEngine.Graphics;
using System.Numerics;

namespace HybridSdfEngine.Render;

/// <summary>Display-space RGB. The memory is borrowed until PresentAsync completes.</summary>
public readonly record struct FrameImage(int Width, int Height, ReadOnlyMemory<Vector3> Pixels);

public interface IFrameOutput
{
    (int Width, int Height) GetResolution();
    ValueTask<OutputTiming> PresentAsync(FrameImage frame, CancellationToken cancellationToken);
}

public interface IOutputQueue
{
    int Dropped { get; }
    int Depth { get; }
}

/// <summary>Read-only dimensions and history state available to the overlay before composition.</summary>
public readonly record struct FrameInfo(int Width, int Height, int RenderWidth, int RenderHeight, int AccumulatedFrames);

/// <summary>Return true from Update to redraw the UI even if no new scene pixels were traced.</summary>
public interface IFrameOverlay
{
    bool Update(FrameInfo info);
    void Draw(Canvas canvas);
}
