namespace PressureTubeRig;

/// <summary>
/// Dry-air properties and isentropic orifice flow used by the laboratory plant.
/// </summary>
internal static class LabAir
{
    public const double TemperatureK = 293.15;
    public const double GasConstant = 287.05;
    public const double Gamma = 1.4;
    public const double DischargeCoefficient = 0.62;
    public const double SteelShearPa = 79.3e9;
    public const double SteelYoungPa = 200e9;
    public const double SearFriction = 0.10;
    public const double TriggerReturnN = 0.35;
    public const double MagnetHoldPa = 0.082e6;
    public const double BallBearingMu = 0.0015;
    public const double BearingPreloadN = 80.0;
    public const double HingePreloadRad = 0.35;
    public const double PumpRevPerS = 24.0;
    public const double IrisSteelContactM = 0.002;
    public const double IrisSpindleMu = 0.15;
    public const double IrisMotorAirGapShearPa = 15000.0;
    public const double DogPinWorkingFactor = 0.40;
    public const double SlideGuideMu = 0.12;
    public const double SlideMotorAirGapShearPa = 18000.0;
    public const double ChargeFillPa = 15.0e6;
    public const double CabinFillPa = 101325.0;
    public const double DesignFillPa = 202650.0;
    public const double ReceiverFillPa = 1000.0;

    public static double Density(double pressurePa) =>
        pressurePa / (GasConstant * TemperatureK);

    public static double Pressure(double massKg, double volumeM3) =>
        massKg * GasConstant * TemperatureK / volumeM3;

    public static double Mass(double pressurePa, double volumeM3) =>
        Density(pressurePa) * volumeM3;

    public static double OrificeMassFlow(double upPa, double downPa, double areaM2)
    {
        if (areaM2 <= 0.0 || upPa <= downPa + 1e-6)
            return 0.0;

        var ratio = Math.Max(downPa, 1.0) / upPa;
        var critical = Math.Pow(2.0 / (Gamma + 1.0), Gamma / (Gamma - 1.0));
        double flow;
        if (ratio <= critical)
        {
            flow = areaM2 * upPa * Math.Sqrt(Gamma / (GasConstant * TemperatureK))
                   * Math.Pow(2.0 / (Gamma + 1.0), (Gamma + 1.0) / (2.0 * (Gamma - 1.0)));
        }
        else
        {
            var term = Math.Pow(ratio, 2.0 / Gamma) - Math.Pow(ratio, (Gamma + 1.0) / Gamma);
            flow = areaM2 * upPa * Math.Sqrt(2.0 * Gamma / ((Gamma - 1.0) * GasConstant * TemperatureK) * Math.Max(term, 0.0));
        }

        return DischargeCoefficient * flow;
    }

    public static double HelicalRateNPerM(double wireM, double meanDiameterM, int coils)
    {
        if (wireM <= 0.0 || meanDiameterM <= 0.0 || coils <= 0)
            throw new ArgumentOutOfRangeException(nameof(wireM), "Spring wire, mean diameter, and coil count must be positive.");
        return SteelShearPa * Math.Pow(wireM, 4.0) / (8.0 * Math.Pow(meanDiameterM, 3.0) * coils);
    }

    public static double TorsionRateNmPerRad(double wireM, double meanDiameterM, int coils)
    {
        if (wireM <= 0.0 || meanDiameterM <= 0.0 || coils <= 0)
            throw new ArgumentOutOfRangeException(nameof(wireM), "Torsion-spring wire, mean diameter, and coil count must be positive.");
        return SteelYoungPa * Math.Pow(wireM, 4.0) / (64.0 * meanDiameterM * coils);
    }
}
