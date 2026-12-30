namespace PressureTubeRig;

internal static class RigCases
{
    public static IReadOnlyList<RigCaseResult> Run()
    {
        var results = new List<RigCaseResult>
        {
            SlamShutMechanism(),
            Vacuum(),
            Overpressure(),
            Materials(),
        };
        return results;
    }

    private static RigCaseResult SlamShutMechanism()
    {
        var held = BarrierCycle.Step(BarrierState.HeldOpen);
        var soft = BarrierCycle.Step(held, releaseCatch: true);
        var fired = BarrierCycle.Step(held, pressureFault: true);
        var blockedRearm = BarrierCycle.Step(fired, rearm: true, equalized: true);
        var inspected = BarrierCycle.Step(fired, equalized: true, inspect: true);
        var rearmed = BarrierCycle.Step(inspected, rearm: true, equalized: true);
        var ok = held == BarrierState.HeldOpen
                 && soft == BarrierState.SoftClosed
                 && fired == BarrierState.FiredAndDogged
                 && blockedRearm == BarrierState.FiredAndDogged
                 && inspected == BarrierState.Inspected
                 && rearmed == BarrierState.HeldOpen;
        return new RigCaseResult(
            "slam-shut",
            "Slam-shut mechanism",
            ok,
            ok
                ? "Held-open stays unless released. A pressure fault fires and dogs. Rearm requires equalize, inspect, then rearm."
                : "Slam-shut state machine missed a required transition.");
    }

    private static RigCaseResult Vacuum()
    {
        var delta = RigSpec.CabinPressureKPa - RigSpec.VacuumKPa;
        var hoop = HoopMPa(delta);
        var ok = delta >= RigSpec.DesignDeltaKPa - 0.05f && hoop < RigSpec.SteelYieldMPa;
        return new RigCaseResult(
            "vacuum",
            "Vacuum on one side of the closed tube",
            ok,
            $"ΔP={delta:0.0} kPa, shell hoop {hoop:0.00} MPa against lab screening yield {RigSpec.SteelYieldMPa:0} MPa.");
    }

    private static RigCaseResult Overpressure()
    {
        var hoop = HoopMPa(RigSpec.OverpressureKPa);
        var gasket = GasketMPa(RigSpec.OverpressureKPa);
        var ok = hoop < RigSpec.SteelYieldMPa && gasket > 0f;
        return new RigCaseResult(
            "overpressure",
            "Over-pressure at twice cabin differential",
            ok,
            $"ΔP={RigSpec.OverpressureKPa:0.0} kPa, hoop {hoop:0.00} MPa, gasket bearing {gasket:0.00} MPa.");
    }

    private static RigCaseResult Materials()
    {
        var vacuumHoop = HoopMPa(RigSpec.DesignDeltaKPa);
        var overHoop = HoopMPa(RigSpec.OverpressureKPa);
        var gasket = RigSpec.GasketModulusMPa * (RigSpec.GasketSqueezeM / 0.012f);
        var ok = overHoop > vacuumHoop && gasket > 0.5f;
        return new RigCaseResult(
            "materials",
            "Steel shell and elastomer gasket screening",
            ok,
            $"Steel density {RigSpec.SteelDensity:0} kg/m³, elastomer {RigSpec.ElastomerDensity:0} kg/m³. Hoop rises from {vacuumHoop:0.00} to {overHoop:0.00} MPa. Linearised gasket squeeze {RigSpec.GasketSqueezeM * 1000f:0.0} mm gives {gasket:0.00} MPa.");
    }

    public static float HoopMPa(float deltaKPa)
    {
        var pressurePa = deltaKPa * 1000f;
        return pressurePa * RigSpec.InnerRadius / RigSpec.Wall / 1_000_000f;
    }

    public static float GasketMPa(float deltaKPa)
    {
        var area = RigSpec.SlamClearW * RigSpec.SlamClearH;
        var gasketArea = 2f * (RigSpec.SlamClearW + RigSpec.SlamClearH) * 0.030f;
        return deltaKPa * 1000f * area / gasketArea / 1_000_000f;
    }
}
