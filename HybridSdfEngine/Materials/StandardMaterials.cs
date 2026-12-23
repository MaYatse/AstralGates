using HybridSdfEngine.Textures;
using System.Numerics;

namespace HybridSdfEngine.Materials;

/// <summary>Built-in material presets, in gallery order.</summary>
public enum MaterialPreset
{
    Gold, Silver, Copper, Steel, Aluminum, GoldLeaf,
    Matte, Plastic, Ceramic, Rubber, Leather, Fabric,
    Wood, Marble, Granite, Concrete, Brick, Sandstone,
    Mirror, Glass, FrostedGlass, Water, Ice, Emissive
}

/// <summary>Each factory creates an independent material and texture graph. Colors are linear RGB.</summary>
public static class StandardMaterials
{
    public static IMaterial Create(MaterialPreset preset) => preset switch
    {
        MaterialPreset.Gold => Gold(),
        MaterialPreset.Silver => Silver(),
        MaterialPreset.Copper => Copper(),
        MaterialPreset.Steel => Steel(),
        MaterialPreset.Aluminum => Aluminum(),
        MaterialPreset.GoldLeaf => GoldLeaf(),
        MaterialPreset.Matte => Matte(),
        MaterialPreset.Plastic => Plastic(),
        MaterialPreset.Ceramic => Ceramic(),
        MaterialPreset.Rubber => Rubber(),
        MaterialPreset.Leather => Leather(),
        MaterialPreset.Fabric => Fabric(),
        MaterialPreset.Wood => Wood(),
        MaterialPreset.Marble => Marble(),
        MaterialPreset.Granite => Granite(),
        MaterialPreset.Concrete => Concrete(),
        MaterialPreset.Brick => Brick(),
        MaterialPreset.Sandstone => Sandstone(),
        MaterialPreset.Mirror => Mirror(),
        MaterialPreset.Glass => Glass(),
        MaterialPreset.FrostedGlass => FrostedGlass(),
        MaterialPreset.Water => Water(),
        MaterialPreset.Ice => Ice(),
        MaterialPreset.Emissive => Emissive(),
        _ => throw new ArgumentOutOfRangeException(nameof(preset))
    };

    public static PbrMaterial Gold(float roughness = 0.19f) => Metal(new(1f, 0.64f, 0.16f), roughness);
    public static PbrMaterial Silver(float roughness = 0.12f) => Metal(new(0.97f, 0.95f, 0.91f), roughness);
    public static PbrMaterial Copper(float roughness = 0.27f) => Metal(new(0.96f, 0.44f, 0.24f), roughness);
    public static PbrMaterial Steel(float roughness = 0.32f) => Metal(new(0.49f, 0.53f, 0.58f), roughness);
    public static PbrMaterial Aluminum(float roughness = 0.52f) => Metal(new(0.87f, 0.89f, 0.92f), roughness);
    public static PbrMaterial Mirror() => Metal(Vector3.One, 0);

    public static MetalFoilMaterial GoldLeaf(float scale = 1, int seed = 37) =>
        new(new(1f, 0.51f, 0.085f), scale, seed);

    public static DiffuseMaterial Matte(Vector3? color = null) =>
        new(Albedo(color ?? new Vector3(0.68f, 0.18f, 0.09f)));

    public static PbrMaterial Plastic(Vector3? color = null, float roughness = 0.28f) =>
        Surface(Albedo(color ?? new Vector3(0.015f, 0.18f, 0.55f)), roughness);

    public static PbrMaterial Ceramic(Vector3? color = null) =>
        Surface(Albedo(color ?? new Vector3(0.83f, 0.78f, 0.65f)), 0.17f);

    public static PbrMaterial Rubber(Vector3? color = null) =>
        Surface(Albedo(color ?? new Vector3(0.023f, 0.026f, 0.031f)), 0.85f,
            new BumpTexture(new NoiseTexture(72, 2), 0.05f));

    public static PbrMaterial Leather(Vector3? color = null, float scale = 24, int seed = 11)
    {
        var grain = new VoronoiTexture(scale, VoronoiFeature.F2MinusF1, seed: seed);
        var tint = color ?? new Vector3(0.3f, 0.065f, 0.024f);
        var dye = new ColorRampTexture(grain, (0f, tint * 0.38f), (0.14f, tint * 0.8f), (1f, tint));
        return Surface(dye, 0.53f, new BumpTexture(grain, 0.1f));
    }

    public static PbrMaterial Fabric(Vector3? color = null, float scale = 32)
    {
        var weave = new WeaveTexture(scale);
        var tint = color ?? new Vector3(0.018f, 0.34f, 0.29f);
        return Surface(new ColorRampTexture(weave, tint * 0.28f, tint), 0.94f, new BumpTexture(weave, 0.085f));
    }

    public static PbrMaterial Wood(float scale = 9, int seed = 42) =>
        Surface(new WoodTexture(scale, seed) { Offset = new(0.38f, -0.21f, 0) }, 0.44f);

    public static PbrMaterial Marble(float scale = 1.5f, int seed = 7) =>
        Surface(new MarbleTexture(scale, seed: seed), 0.23f);

    public static PbrMaterial Granite(float scale = 34, int seed = 13)
    {
        var stone = new NoiseTexture(scale, 3, 0.65f, seed);
        var minerals = new ColorRampTexture(stone,
            (0.24f, new Vector3(0.018f, 0.022f, 0.03f)), (0.42f, new Vector3(0.12f, 0.13f, 0.17f)),
            (0.5f, new Vector3(0.48f, 0.28f, 0.22f)), (0.72f, new Vector3(0.78f, 0.75f, 0.7f)));
        return Surface(minerals, 0.42f);
    }

    public static PbrMaterial Concrete(float scale = 5, int seed = 23)
    {
        var aggregate = new NoiseTexture(scale, 4, 0.6f, seed);
        var gray = new ColorRampTexture(aggregate, new Vector3(0.12f), new Vector3(0.51f, 0.5f, 0.46f));
        return Surface(gray, 0.88f, new BumpTexture(new NoiseTexture(scale * 10, 2, seed: seed), 0.12f));
    }

    public static PbrMaterial Brick(float scale = 10, int seed = 5)
    {
        var wall = new BrickTexture(scale, seed: seed);
        return Surface(wall, 0.8f, new BumpTexture(wall, 0.014f));
    }

    public static PbrMaterial Sandstone(float scale = 7, int seed = 17)
    {
        var layers = new WaveTexture(scale, WavePattern.BandsY, distortion: 1.6f, seed: seed);
        var sand = new ColorRampTexture(layers, new Vector3(0.49f, 0.2f, 0.08f), new Vector3(0.87f, 0.56f, 0.29f));
        return Surface(sand, 0.84f, new BumpTexture(new NoiseTexture(scale * 9, 2, seed: seed), 0.09f));
    }

    public static DielectricMaterial Glass(Vector3? tint = null) =>
        Transparent(tint ?? Vector3.One, 1.5f, 0);

    public static DielectricMaterial FrostedGlass(Vector3? tint = null) =>
        Transparent(tint ?? new Vector3(0.92f, 0.97f, 1f), 1.5f, 0.4f,
            new BumpTexture(new NoiseTexture(160, 1, seed: 3), 0.12f));

    public static DielectricMaterial Water(float scale = 4, int seed = 3) =>
        Transparent(new(0.64f, 0.9f, 0.98f), 1.333f, 0.035f,
            new BumpTexture(new NoiseTexture(scale, 3, seed: seed), 0.045f));

    public static DielectricMaterial Ice(float scale = 3, int seed = 9) =>
        Transparent(new(0.82f, 0.94f, 1f), 1.31f, 0.19f,
            new BumpTexture(new VoronoiTexture(scale, VoronoiFeature.F2MinusF1, seed: seed), 0.085f));

    public static DiffuseMaterial Emissive(Vector3? color = null, float intensity = 2)
    {
        if (!float.IsFinite(intensity) || intensity < 0) throw new ArgumentOutOfRangeException(nameof(intensity));
        var radiance = (color ?? new Vector3(1f, 0.32f, 0.06f)) * intensity;
        MaterialValidation.Color(radiance, nameof(color));
        if (Vector3.Min(radiance, Vector3.Zero) != Vector3.Zero) throw new ArgumentOutOfRangeException(nameof(color));
        return new DiffuseMaterial(Vector3.Zero) { Emission = new ConstantTexture<Vector3>(radiance) };
    }

    private static ConstantTexture<Vector3> Albedo(Vector3 color)
    {
        MaterialValidation.Color(color, nameof(color));
        return new(color);
    }

    private static PbrMaterial Metal(Vector3 color, float roughness)
    {
        var material = Surface(Albedo(color), roughness);
        material.Metallic = new ConstantTexture<float>(1);
        return material;
    }

    private static PbrMaterial Surface(ITexture<Vector3> color, float roughness, BumpTexture? bump = null)
    {
        if (!(roughness >= 0 && roughness <= 1)) throw new ArgumentOutOfRangeException(nameof(roughness));
        return new PbrMaterial(color) { Roughness = new ConstantTexture<float>(roughness), NormalMap = bump };
    }

    private static DielectricMaterial Transparent(Vector3 tint, float ior, float roughness, BumpTexture? bump = null) =>
        new(Albedo(tint))
        {
            IndexOfRefraction = new ConstantTexture<float>(ior),
            Roughness = new ConstantTexture<float>(roughness),
            NormalMap = bump
        };
}
