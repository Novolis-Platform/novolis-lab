using System.Numerics;

namespace SpaceflightHelm.Simulation;

/// <summary>
/// Training craft-shaped training craft. Frame: +X forward, +Y port, +Z up.
/// Mass figures are helm-lab defaults for empty / loaded / asymmetric drills.
/// </summary>
public sealed class HelmDartDefinition
{
    public string Name { get; private set; } = "Training craft";
    public HelmMassKind MassKind { get; private set; } = HelmMassKind.Empty;
    public double MassKg { get; private set; } = 420_000;
    public Vector3 InertiaDiagonalKgM2 { get; private set; } = new(1.90e7f, 1.72e8f, 1.68e8f);
    public Vector3 CenterOfMassBody { get; private set; } = Vector3.Zero;
    public double PropellantCapacityKg { get; private set; } = 180_000;
    public const double IspSeconds = 280;
    public double EngineRatedN { get; } = 520_000;
    public double NominalForceN { get; } = 120_000;
    public double NominalTorqueNm { get; } = 12_000_000;
    public IReadOnlyList<ThrusterDefinition> Thrusters { get; }

    public HelmDartDefinition()
    {
        Thrusters =
        [
            new("ENG", new Vector3(-32.0f, 0, 0), Vector3.UnitX, EngineRatedN, true),
            new("RCS-AFT", new Vector3(-30.0f, 0, 0), Vector3.UnitX, 120_000, false),
            new("RCS-FWD", new Vector3(30.0f, 0, 0), -Vector3.UnitX, 120_000, false),
            new("RCS-PORT", new Vector3(0, -9.2f, 0), Vector3.UnitY, 120_000, false),
            new("RCS-STBD", new Vector3(0, 9.2f, 0), -Vector3.UnitY, 120_000, false),
            new("RCS-UP", new Vector3(0, 0, -5.4f), Vector3.UnitZ, 120_000, false),
            new("RCS-DN", new Vector3(0, 0, 5.4f), -Vector3.UnitZ, 120_000, false),
            new("RCS-PITCH-UP", new Vector3(28.0f, 0, -4.2f), Vector3.UnitZ, 220_000, false),
            new("RCS-PITCH-DN", new Vector3(28.0f, 0, 4.2f), -Vector3.UnitZ, 220_000, false),
            new("RCS-PITCH-UP-AFT", new Vector3(-28.0f, 0, 4.2f), Vector3.UnitZ, 220_000, false),
            new("RCS-PITCH-DN-AFT", new Vector3(-28.0f, 0, -4.2f), -Vector3.UnitZ, 220_000, false),
            new("RCS-YAW-PORT", new Vector3(28.0f, -4.2f, 0), Vector3.UnitY, 220_000, false),
            new("RCS-YAW-STBD", new Vector3(28.0f, 4.2f, 0), -Vector3.UnitY, 220_000, false),
            new("RCS-YAW-PORT-AFT", new Vector3(-28.0f, 4.2f, 0), Vector3.UnitY, 220_000, false),
            new("RCS-YAW-STBD-AFT", new Vector3(-28.0f, -4.2f, 0), -Vector3.UnitY, 220_000, false),
            new("RCS-ROLL-PORT", new Vector3(0, 9.2f, 4.0f), Vector3.UnitZ, 180_000, false),
            new("RCS-ROLL-STBD", new Vector3(0, -9.2f, 4.0f), -Vector3.UnitZ, 180_000, false),
            new("RCS-ROLL-PORT-DN", new Vector3(0, 9.2f, -4.0f), -Vector3.UnitZ, 180_000, false),
            new("RCS-ROLL-STBD-DN", new Vector3(0, -9.2f, -4.0f), Vector3.UnitZ, 180_000, false),
        ];
        ApplyMass(HelmMassKind.Empty);
    }

    public void ApplyMass(HelmMassKind kind)
    {
        MassKind = kind;
        switch (kind)
        {
            case HelmMassKind.Loaded:
                Name = "Training craft loaded";
                MassKg = 780_000;
                InertiaDiagonalKgM2 = new Vector3(3.55e7f, 3.20e8f, 3.12e8f);
                CenterOfMassBody = Vector3.Zero;
                PropellantCapacityKg = 360_000;
                break;
            case HelmMassKind.Asymmetric:
                Name = "Training craft asymmetric";
                MassKg = 780_000;
                InertiaDiagonalKgM2 = new Vector3(3.70e7f, 3.28e8f, 3.18e8f);
                CenterOfMassBody = new Vector3(-4.5f, 2.2f, -0.8f);
                PropellantCapacityKg = 360_000;
                break;
            default:
                Name = "Training craft empty";
                MassKg = 420_000;
                InertiaDiagonalKgM2 = new Vector3(1.90e7f, 1.72e8f, 1.68e8f);
                CenterOfMassBody = Vector3.Zero;
                PropellantCapacityKg = 180_000;
                break;
        }
    }

    public static HelmDartDefinition Instance { get; } = new();
}
