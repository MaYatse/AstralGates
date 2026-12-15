namespace HybridSdfEngine.Diagnostics;

public readonly record struct OutputTiming(double EncodeMs, double WriteMs, int Bytes)
{
    public double TotalMs => EncodeMs + WriteMs;
}

public readonly record struct FrameCost(double UpdateMs, double PrepareMs, double RenderMs,
    OutputTiming Output, double TotalMs);
