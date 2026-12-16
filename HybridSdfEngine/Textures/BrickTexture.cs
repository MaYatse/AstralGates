using System.Numerics;

namespace HybridSdfEngine.Textures;

/// <summary>Staggered 2:1 bricks on the XY plane. The scalar output is zero in mortar and one on bricks.</summary>
public sealed class BrickTexture : ProceduralTexture
{
    public float MortarWidth { get; }
    public float Stagger { get; }
    public int Seed { get; }
    public Vector3 First { get; }
    public Vector3 Second { get; }
    public Vector3 Mortar { get; }

    public BrickTexture(float scale = 5, float mortarWidth = 0.04f, float stagger = 0.5f,
        int seed = 0, TextureSpace space = TextureSpace.UV)
        : this(new(0.65f, 0.19f, 0.08f), new(0.26f, 0.043f, 0.016f), new(0.5f, 0.46f, 0.42f),
               scale, mortarWidth, stagger, seed, space) { }

    public BrickTexture(Vector3 first, Vector3 second, Vector3 mortar, float scale = 5,
        float mortarWidth = 0.04f, float stagger = 0.5f, int seed = 0, TextureSpace space = TextureSpace.UV)
        : base(scale, space)
    {
        ValidateVector(first, nameof(first));
        ValidateVector(second, nameof(second));
        ValidateVector(mortar, nameof(mortar));
        if (!(mortarWidth >= 0 && mortarWidth < 0.5f)) throw new ArgumentOutOfRangeException(nameof(mortarWidth));
        First = first;
        Second = second;
        Mortar = mortar;
        MortarWidth = mortarWidth;
        Stagger = Unit(stagger, nameof(stagger));
        Seed = seed;
    }

    private bool IsBrick(Vector3 point, out int column, out int row)
    {
        float y = point.Y * 2;
        row = (int)MathF.Floor(y);
        float x = point.X + (row & 1) * Stagger;
        column = (int)MathF.Floor(x);
        float u = Fraction(x), v = Fraction(y);
        return Math.Min(u, 1 - u) >= MortarWidth * 0.5f && Math.Min(v, 1 - v) >= MortarWidth;
    }

    protected override float Factor(Vector3 point) => IsBrick(point, out _, out _) ? 1 : 0;

    protected override Vector3 Color(Vector3 point)
    {
        if (!IsBrick(point, out int x, out int y)) return Mortar;
        return Vector3.Lerp(First, Second, TextureNoise.Value(TextureNoise.Hash(x, y, 0, Seed)));
    }
}
