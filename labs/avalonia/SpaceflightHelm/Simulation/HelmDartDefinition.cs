using System.Numerics;

namespace SpaceflightHelm.Simulation;

/// <summary>
/// Authored v0 test craft. Numbers are prototype defaults, not Calypso hardware.
/// Frame: +X forward, +Y port, +Z up. Center of mass at the origin.
/// </summary>
public sealed class HelmDartDefinition
{
    public string Name { get; } = "Helm Dart";
    public double MassKg { get; } = 8500;
    public Vector3 InertiaDiagonalKgM2 { get; } = new(42000, 68000, 72000);
    public Vector3 CenterOfMassBody { get; } = Vector3.Zero;
    public double EngineRatedN { get; } = 24000;
    public double NominalForceN { get; } = 6000;
    public double NominalTorqueNm { get; } = 16000;
    public IReadOnlyList<ThrusterDefinition> Thrusters { get; }

    public HelmDartDefinition()
    {
        Thrusters =
        [
            new("ENG", new Vector3(-2.2f, 0, 0), Vector3.UnitX, EngineRatedN, true),
            new("RCS-AFT", new Vector3(-2.0f, 0, 0), Vector3.UnitX, 6000, false),
            new("RCS-FWD", new Vector3(2.0f, 0, 0), -Vector3.UnitX, 6000, false),
            new("RCS-PORT", new Vector3(0, -1.1f, 0), Vector3.UnitY, 5000, false),
            new("RCS-STBD", new Vector3(0, 1.1f, 0), -Vector3.UnitY, 5000, false),
            new("RCS-UP", new Vector3(0, 0, -0.8f), Vector3.UnitZ, 5000, false),
            new("RCS-DN", new Vector3(0, 0, 0.8f), -Vector3.UnitZ, 5000, false),
            new("RCS-PITCH-UP", new Vector3(2.0f, 0, -0.35f), Vector3.UnitZ, 4000, false),
            new("RCS-PITCH-DN", new Vector3(2.0f, 0, 0.35f), -Vector3.UnitZ, 4000, false),
            new("RCS-PITCH-UP-AFT", new Vector3(-2.0f, 0, 0.35f), Vector3.UnitZ, 4000, false),
            new("RCS-PITCH-DN-AFT", new Vector3(-2.0f, 0, -0.35f), -Vector3.UnitZ, 4000, false),
            new("RCS-YAW-PORT", new Vector3(2.0f, -0.35f, 0), Vector3.UnitY, 4000, false),
            new("RCS-YAW-STBD", new Vector3(2.0f, 0.35f, 0), -Vector3.UnitY, 4000, false),
            new("RCS-YAW-PORT-AFT", new Vector3(-2.0f, 0.35f, 0), Vector3.UnitY, 4000, false),
            new("RCS-YAW-STBD-AFT", new Vector3(-2.0f, -0.35f, 0), -Vector3.UnitY, 4000, false),
            new("RCS-ROLL-PORT", new Vector3(0, 1.1f, 0.35f), Vector3.UnitZ, 3500, false),
            new("RCS-ROLL-STBD", new Vector3(0, -1.1f, 0.35f), -Vector3.UnitZ, 3500, false),
            new("RCS-ROLL-PORT-DN", new Vector3(0, 1.1f, -0.35f), -Vector3.UnitZ, 3500, false),
            new("RCS-ROLL-STBD-DN", new Vector3(0, -1.1f, -0.35f), Vector3.UnitZ, 3500, false),
        ];
    }

    public static HelmDartDefinition Instance { get; } = new();
}
