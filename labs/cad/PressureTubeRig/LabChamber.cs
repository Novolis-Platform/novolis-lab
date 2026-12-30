namespace PressureTubeRig;

internal sealed class LabChamber
{
    public LabChamber(string name, double volumeM3, double pressurePa)
    {
        if (volumeM3 <= 0.0)
            throw new ArgumentOutOfRangeException(nameof(volumeM3), name + " volume must be positive.");
        Name = name;
        VolumeM3 = volumeM3;
        MassKg = LabAir.Mass(pressurePa, volumeM3);
    }

    public string Name { get; }

    public double VolumeM3 { get; }

    public double MassKg { get; private set; }

    public double PressurePa => LabAir.Pressure(MassKg, VolumeM3);

    public void AddMass(double massKg) => MassKg = Math.Max(0.0, MassKg + massKg);
}
