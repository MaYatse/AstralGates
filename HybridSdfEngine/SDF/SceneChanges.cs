namespace HybridSdfEngine.SDF;

/// <summary>Changes since the last prepared frame. Use All when mutations are not tracked.</summary>
[Flags]
public enum SceneChanges
{
    None = 0,
    Transform = 1,
    Geometry = 2,
    Material = 4,
    Lighting = 8,
    Membership = 16,
    All = Transform | Geometry | Material | Lighting | Membership
}
