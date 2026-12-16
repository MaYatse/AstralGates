using System.Numerics;

namespace HybridSdfEngine.Textures;

/// <summary>Blends two linear RGB sources. A binary mask samples only the selected source.</summary>
public sealed class MixTexture : ITexture<Vector3>
{
    public ITexture<Vector3> First { get; }
    public ITexture<Vector3> Second { get; }
    public ITexture<float> Mask { get; }

    public MixTexture(ITexture<Vector3> first, ITexture<Vector3> second, ITexture<float> mask)
    {
        First = first ?? throw new ArgumentNullException(nameof(first));
        Second = second ?? throw new ArgumentNullException(nameof(second));
        Mask = mask ?? throw new ArgumentNullException(nameof(mask));
    }

    public Vector3 Sample(in TextureContext context)
    {
        float t = Mask.Sample(context);
        if (!(t > 0)) return First.Sample(context);
        if (t >= 1) return Second.Sample(context);
        return Vector3.Lerp(First.Sample(context), Second.Sample(context), t);
    }
}
