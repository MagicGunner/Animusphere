namespace Animusphere.Visualization3D.Prototype.Models;

public enum SectionKind
{
    CSection = 0,
    HatSection = 1,
    St170Tube = 2
}

public enum SyntheticModeKind
{
    LocalBuckling = 0,
    DistortionalBuckling = 1,
    GlobalFlexural = 2,
    GlobalFlexuralTorsional = 3
}

public enum BoundaryConditionKind
{
    SimplySupported = 0,
    ClampedClamped = 1,
    SimplyClamped = 2
}

public enum MeshDensityTier
{
    Coarse2k = 0,
    Target10k = 1,
    Medium30k = 2,
    High50k = 3,
    Stress100k = 4,
    Extreme200k = 5
}

public enum StripRegionKind
{
    Flat = 0,
    Corner = 1,
    Web = 2,
    Flange = 3,
    Lip = 4
}
