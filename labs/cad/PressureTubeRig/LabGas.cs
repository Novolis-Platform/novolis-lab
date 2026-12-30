namespace PressureTubeRig;

internal sealed class LabGas
{
    public LabGas(LabMeasurements lab, bool chargeBottle)
    {
        Lab = lab;
        Aft = new LabChamber("aft", lab.AftVolumeM3, LabAir.CabinFillPa);
        Cabin = new LabChamber("cabin", lab.CabinVolumeM3, LabAir.CabinFillPa);
        Lock = new LabChamber("lock", lab.LockVolumeM3, LabAir.CabinFillPa);
        Forward = new LabChamber("forward", lab.ForwardVolumeM3, LabAir.CabinFillPa);
        Bottle = new LabChamber("bottle", lab.ChargeBottleVolumeM3, chargeBottle ? LabAir.ChargeFillPa : LabAir.CabinFillPa);
        Supply = new LabChamber("supply", lab.CabinSupplyVolumeM3, LabAir.CabinFillPa);
        PumpInletPa = LabAir.CabinFillPa;
    }

    public LabMeasurements Lab { get; }

    public LabChamber Aft { get; }

    public LabChamber Cabin { get; }

    public LabChamber Lock { get; }

    public LabChamber Forward { get; }

    public LabChamber Bottle { get; }

    public LabChamber Supply { get; }

    public double PumpInletPa { get; private set; }

    public double TotalMassKg => Aft.MassKg + Cabin.MassKg + Lock.MassKg + Forward.MassKg + Bottle.MassKg + Supply.MassKg;

    public void StepDecompression(double dt, double slamOpen)
    {
        Transfer(Aft, Cabin, Lab.SlamOpeningAreaM2 * Math.Clamp(slamOpen, 0.0, 1.0), dt);
        Transfer(Cabin, Lock, 0.0, dt);
        Transfer(Lock, Forward, 0.0, dt);
        if (slamOpen < 0.05)
            Transfer(Supply, Cabin, Lab.RegulatorAreaM2, dt);

        var pumpSpeed = Lab.PumpDisplacementM3 * LabAir.PumpRevPerS;
        var pumpFlow = pumpSpeed * LabAir.Density(Aft.PressurePa);
        var lineFlow = LabAir.OrificeMassFlow(Aft.PressurePa, 200.0, Lab.VacuumLineAreaM2);
        var drawn = Math.Min(pumpFlow, lineFlow) * dt;
        drawn = Math.Min(drawn, Aft.MassKg * 0.05);
        Aft.AddMass(-drawn);
        PumpInletPa = Math.Max(200.0, Aft.PressurePa);
    }

    public void StepHold(double dt, double slamOpen)
    {
        Transfer(Aft, Cabin, Lab.SlamOpeningAreaM2 * Math.Clamp(slamOpen, 0.0, 1.0), dt);
        Transfer(Cabin, Lock, 0.0, dt);
        Transfer(Lock, Forward, 0.0, dt);
        if (slamOpen < 0.05)
            Transfer(Supply, Cabin, Lab.RegulatorAreaM2, dt);
    }

    public void StepOverpressure(double dt)
    {
        Transfer(Bottle, Cabin, Lab.ChargeLineAreaM2, dt);
        Transfer(Aft, Cabin, 0.0, dt);
        Transfer(Cabin, Lock, 0.0, dt);
        Transfer(Lock, Forward, 0.0, dt);
    }

    private static void Transfer(LabChamber a, LabChamber b, double areaM2, double dt)
    {
        if (areaM2 <= 0.0)
            return;
        var from = a.PressurePa >= b.PressurePa ? a : b;
        var to = ReferenceEquals(from, a) ? b : a;
        var mass = LabAir.OrificeMassFlow(from.PressurePa, to.PressurePa, areaM2) * dt;
        mass = Math.Min(mass, from.MassKg * 0.2);
        from.AddMass(-mass);
        to.AddMass(mass);
    }
}
