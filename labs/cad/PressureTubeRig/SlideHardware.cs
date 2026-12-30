using Novolis.Cad.Query;

namespace PressureTubeRig;

/// <summary>
/// Closed-pose sliding contacts, travel, and drive sizes measured from the CAD.
/// </summary>
internal static class SlideHardware
{
    public static SlideHardwareFrame Measure(IReadOnlyList<CadTourSolid> solids)
    {
        var port = Require(solids, "slide-leaf-port");
        var starboard = Require(solids, "slide-leaf-starboard");
        var guide = Require(solids, "slide-guide");
        var guideBottom = Require(solids, "slide-guide-bottom");
        var seatPort = Require(solids, "slide-seat-steel-port");
        var seatStarboard = Require(solids, "slide-seat-steel-starboard");
        var keeperPort = Require(solids, "slide-keeper-steel-port");
        var keeperStarboard = Require(solids, "slide-keeper-steel-starboard");
        var dogs = new[]
        {
            "slide-dog-port", "slide-dog-starboard", "slide-dog-port-lower", "slide-dog-starboard-lower",
        }.Select(name => Require(solids, name)).ToArray();
        var pinion = Require(solids, "slide-pinion-port");
        var motor = Require(solids, "slide-motor-port");
        var portBox = SealProbe.Bounds(port);
        var starBox = SealProbe.Bounds(starboard);
        var pinionBox = SealProbe.Bounds(pinion);
        var motorBox = SealProbe.Bounds(motor);
        var pinionSize = pinionBox.Max - pinionBox.Min;
        var motorSize = motorBox.Max - motorBox.Min;
        var portHealth = MeshHealth.Measure(port);
        var starHealth = MeshHealth.Measure(starboard);
        var guideGap = Math.Max(SealProbe.MeshGap(port, guide), Math.Max(SealProbe.MeshGap(starboard, guide),
            Math.Max(SealProbe.MeshGap(port, guideBottom), SealProbe.MeshGap(starboard, guideBottom))));
        var seatGap = Math.Max(SealProbe.MeshGap(port, seatPort), SealProbe.MeshGap(starboard, seatStarboard));
        var keeperGap = Math.Max(SealProbe.MeshGap(port, keeperPort), SealProbe.MeshGap(starboard, keeperStarboard));
        var dogGap = dogs.Max(dog => Math.Min(SealProbe.MeshGap(port, dog), SealProbe.MeshGap(starboard, dog)));
        var travel = Math.Max(portBox.Max.X - portBox.Min.X, starBox.Max.X - starBox.Min.X);
        var area = RigSpec.SlidingClearW * RigSpec.SlidingClearH;
        return new SlideHardwareFrame(
            (float)(portHealth.VolumeM3 * RigSpec.SteelDensity),
            (float)(starHealth.VolumeM3 * RigSpec.SteelDensity),
            travel,
            area,
            Math.Max(pinionSize.X, pinionSize.Y) * 0.5f,
            Math.Max(motorSize.X, motorSize.Y),
            motorSize.Z,
            guideGap,
            seatGap,
            keeperGap,
            dogGap,
            guideGap <= LabAir.IrisSteelContactM,
            seatGap <= LabAir.IrisSteelContactM,
            keeperGap <= LabAir.IrisSteelContactM,
            dogGap <= LabAir.IrisSteelContactM);
    }

    public static double MotorTorqueNm(SlideHardwareFrame hardware)
    {
        var radius = Math.Max(1e-4, hardware.MotorDiameterM * 0.5);
        var length = Math.Max(1e-4, hardware.MotorLengthM);
        return LabAir.SlideMotorAirGapShearPa * 2.0 * Math.PI * radius * radius * length;
    }

    public static double MotorForceN(SlideHardwareFrame hardware) =>
        MotorTorqueNm(hardware) / Math.Max(1e-4, hardware.PinionRadiusM);

    private static CadTourSolid Require(IReadOnlyList<CadTourSolid> solids, string name) =>
        SealProbe.Find(solids, name) ?? throw new InvalidOperationException("Sliding hardware is missing " + name + ".");
}
