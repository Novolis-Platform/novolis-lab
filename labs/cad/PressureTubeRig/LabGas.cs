namespace PressureTubeRig;

internal sealed class LabGas
{
    public LabGas(TubePlant plant)
    {
        Plant = plant;
        Fault = new LabChamber(plant.Id + "-fault", plant.FaultVolumeM3, LabAir.CabinFillPa);
        Protected = new LabChamber(plant.Id + "-protected", plant.ProtectedVolumeM3, LabAir.CabinFillPa);
        Bottle = new LabChamber(plant.Id + "-bottle", plant.ChargeBottleVolumeM3, LabAir.CabinFillPa);
        Supply = new LabChamber(plant.Id + "-supply", plant.SupplyVolumeM3, LabAir.CabinFillPa);
        Compressor = new LabChamber(plant.Id + "-compressor", plant.ChargeBottleVolumeM3 * 2.0, LabAir.ChargeFillPa);
        PumpInletPa = LabAir.CabinFillPa;
    }

    public TubePlant Plant { get; }

    public LabChamber Fault { get; }

    public LabChamber Protected { get; }

    public LabChamber Aft => Fault;

    public LabChamber Cabin => Protected;

    public LabChamber Bottle { get; }

    public LabChamber Supply { get; }

    public LabChamber Compressor { get; }

    public double PumpInletPa { get; private set; }

    public double LastLeakKgS { get; private set; }

    public double LastOpeningKgS { get; private set; }

    public double LastMakeupKgS { get; private set; }

    public double LastBreachKgS { get; private set; }

    public double TotalMassKg => Fault.MassKg + Protected.MassKg + Bottle.MassKg + Supply.MassKg + Compressor.MassKg;

    public void ChargeBottle(double dt) =>
        Transfer(Compressor, Bottle, Plant.ChargeLineAreaM2, dt);

    public void Step(double dt, double doorOpen, bool pumpOutside, double? insideSetpointPa, bool feedFromBottle, bool chargeBottle = false, double breachAreaM2 = 0.0)
    {
        Exchange(dt, doorOpen);
        LastMakeupKgS = 0.0;
        LastBreachKgS = 0.0;
        if (breachAreaM2 > 0.0)
            Breach(dt, breachAreaM2);
        if (chargeBottle)
            ChargeBottle(dt);
        if (insideSetpointPa is double setpoint && doorOpen < 0.05)
        {
            var source = feedFromBottle ? Bottle : Supply;
            var area = feedFromBottle ? Plant.ChargeLineAreaM2 : Plant.RegulatorAreaM2;
            var before = Protected.MassKg;
            Regulate(Protected, source, setpoint, area, dt);
            LastMakeupKgS = (Protected.MassKg - before) / Math.Max(dt, 1e-12);
        }

        if (pumpOutside)
            PumpOutside(dt);

        Supply.AddMass(LabAir.Mass(LabAir.CabinFillPa, Supply.VolumeM3) - Supply.MassKg);
    }

    private void Breach(double dt, double areaM2)
    {
        var flow = LabAir.OrificeMassFlow(Fault.PressurePa, 200.0, areaM2);
        var drawn = Math.Min(flow * dt, Fault.MassKg * 0.2);
        Fault.AddMass(-drawn);
        LastBreachKgS = drawn / Math.Max(dt, 1e-12);
    }

    private void PumpOutside(double dt)
    {
        var pumpSpeed = Plant.PumpDisplacementM3 * LabAir.PumpRevPerS;
        var pumpFlow = pumpSpeed * LabAir.Density(Fault.PressurePa);
        var lineFlow = LabAir.OrificeMassFlow(Fault.PressurePa, 200.0, Plant.VacuumLineAreaM2);
        var drawn = Math.Min(pumpFlow, lineFlow) * dt;
        drawn = Math.Min(drawn, Fault.MassKg * 0.05);
        Fault.AddMass(-drawn);
        PumpInletPa = Math.Max(200.0, Fault.PressurePa);
    }

    private void Exchange(double dt, double doorOpen)
    {
        var opening = Plant.OpeningAreaM2 * Math.Clamp(doorOpen, 0.0, 1.0);
        LastOpeningKgS = Flow(Protected, Fault, opening);
        LastLeakKgS = Flow(Protected, Fault, Plant.LeakAreaM2);
        Transfer(Protected, Fault, opening + Plant.LeakAreaM2, dt);
    }

    private static void Regulate(LabChamber chamber, LabChamber source, double setpointPa, double areaM2, double dt)
    {
        if (chamber.PressurePa >= setpointPa - 20.0 || source.PressurePa <= chamber.PressurePa)
            return;
        Transfer(source, chamber, areaM2, dt);
        if (chamber.PressurePa > setpointPa)
        {
            var excess = LabAir.Mass(chamber.PressurePa, chamber.VolumeM3) - LabAir.Mass(setpointPa, chamber.VolumeM3);
            var returned = Math.Min(excess, chamber.MassKg * 0.2);
            chamber.AddMass(-returned);
            source.AddMass(returned);
        }
    }

    private static double Flow(LabChamber a, LabChamber b, double areaM2)
    {
        if (areaM2 <= 0.0)
            return 0.0;
        var from = a.PressurePa >= b.PressurePa ? a : b;
        var to = ReferenceEquals(from, a) ? b : a;
        return LabAir.OrificeMassFlow(from.PressurePa, to.PressurePa, areaM2);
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
