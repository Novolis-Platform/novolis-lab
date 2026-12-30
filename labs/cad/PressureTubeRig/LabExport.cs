using System.Globalization;
using System.Text;

namespace PressureTubeRig;

internal static class LabExport
{
    public static IReadOnlyList<string> Write(
        string outDir,
        LabResult lab,
        LabWitness witness,
        IReadOnlyList<RigCaseResult> cases,
        IReadOnlyList<AirlockFinding> proof)
    {
        Directory.CreateDirectory(outDir);
        var written = new List<string>
        {
            WriteCsv(Path.Combine(outDir, "decompression.csv"), lab.Decompression),
            WriteCsv(Path.Combine(outDir, "hold.csv"), lab.Hold),
            WriteCsv(Path.Combine(outDir, "overpressure.csv"), lab.Overpressure),
            WriteCsv(Path.Combine(outDir, "hinge-close.csv"), lab.HingeClose),
        };
        var report = Path.Combine(outDir, "report.md");
        File.WriteAllText(report, Markdown(lab, witness, cases, proof, written));
        written.Add(report);
        return written;
    }

    private static string WriteCsv(string path, LabTrace trace)
    {
        var csv = new StringBuilder();
        csv.AppendLine("time_s,aft_pa,cabin_pa,lock_pa,forward_pa,bottle_pa,aft_mass_kg,cabin_mass_kg,temperature_k,aft_gauge_pa,cabin_gauge_pa,aft_reconstructed_pa,cabin_reconstructed_pa,slam_open,slam_held,slam_tripped,slam_dogged,capsule,pins,plunger");
        foreach (var sample in trace.Samples)
        {
            csv.Append(F(sample.TimeS)).Append(',')
                .Append(F(sample.AftPa)).Append(',')
                .Append(F(sample.CabinPa)).Append(',')
                .Append(F(sample.LockPa)).Append(',')
                .Append(F(sample.ForwardPa)).Append(',')
                .Append(F(sample.BottlePa)).Append(',')
                .Append(F(sample.AftMassKg)).Append(',')
                .Append(F(sample.CabinMassKg)).Append(',')
                .Append(F(sample.TemperatureK)).Append(',')
                .Append(F(sample.AftGaugePa)).Append(',')
                .Append(F(sample.CabinGaugePa)).Append(',')
                .Append(F(sample.AftReconstructedPa)).Append(',')
                .Append(F(sample.CabinReconstructedPa)).Append(',')
                .Append(F(sample.Slam.Open)).Append(',')
                .Append(sample.Slam.Held ? "1" : "0").Append(',')
                .Append(sample.Slam.Tripped ? "1" : "0").Append(',')
                .Append(sample.Slam.Dogged ? "1" : "0").Append(',')
                .Append(F(sample.Slam.Expand)).Append(',')
                .Append(F(sample.Slam.Pins)).Append(',')
                .Append(F(sample.Slam.Fire)).AppendLine();
        }

        File.WriteAllText(path, csv.ToString());
        return path;
    }

    private static string Markdown(
        LabResult lab,
        LabWitness witness,
        IReadOnlyList<RigCaseResult> cases,
        IReadOnlyList<AirlockFinding> proof,
        IReadOnlyList<string> csvFiles)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            return MarkdownBody(lab, witness, cases, proof, csvFiles);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static string MarkdownBody(
        LabResult lab,
        LabWitness witness,
        IReadOnlyList<RigCaseResult> cases,
        IReadOnlyList<AirlockFinding> proof,
        IReadOnlyList<string> csvFiles)
    {
        var m = lab.Measurements;
        var md = new StringBuilder();
        md.AppendLine("# Pressure tube laboratory report");
        md.AppendLine();
        md.AppendLine("This run is a physical laboratory of the pressure-tube rig. Chamber pressures come from remaining dry-air mass, `P = mRT/V`. The pump, charge bottle, capsule, pins, plunger, ball-bearing hinges, and leaf move only when the integrated forces move them.");
        md.AppendLine();
        md.AppendLine("## Instruments");
        md.AppendLine();
        md.AppendLine("- Aft and cabin pressure taps with gauges");
        md.AppendLine("- Bottle gauge");
        md.AppendLine("- Aft and cabin thermometers at 293.15 K");
        md.AppendLine("- Independent reconstruction of each gauge from recorded mass and measured volume");
        md.AppendLine("- 60 s hold with the pump isolated");
        md.AppendLine();
        md.AppendLine("## Measured plant");
        md.AppendLine();
        md.AppendLine($"| Quantity | Value |");
        md.AppendLine($"| --- | --- |");
        md.AppendLine($"| Aft volume | {m.AftVolumeM3:0.000} m³ |");
        md.AppendLine($"| Cabin volume | {m.CabinVolumeM3:0.000} m³ |");
        md.AppendLine($"| Pump chamber | {m.PumpDisplacementM3:0.0000} m³ |");
        md.AppendLine($"| Charge bottle | {m.ChargeBottleVolumeM3:0.000} m³ |");
        md.AppendLine($"| Vacuum line | {m.VacuumLineAreaM2 * 1e6:0.0} mm² |");
        md.AppendLine($"| Charge line | {m.ChargeLineAreaM2 * 1e6:0.0} mm² |");
        md.AppendLine($"| Capsule area | {m.CapsuleAreaM2 * 1e6:0.0} mm² |");
        md.AppendLine($"| Accelerator spring | {m.SpringArmedForceN:0.0} N |");
        md.AppendLine($"| Leaf mass | {m.LeafMassKg:0.0} kg |");
        md.AppendLine($"| Magnet hold | {m.MagnetHoldN:0.0} N |");
        md.AppendLine();
        md.AppendLine("## Self-closing ball-bearing hinges");
        md.AppendLine();
        md.AppendLine($"The slam leaf hangs on {m.HingeCount} self-closing ball-bearing hinges. Each hinge has a pin, inner and outer races, balls, and a torsion spring.");
        md.AppendLine();
        md.AppendLine($"| Quantity | Value |");
        md.AppendLine($"| --- | --- |");
        md.AppendLine($"| Pin radius | {m.HingePinRadiusM * 1000.0:0.00} mm |");
        md.AppendLine($"| Ball diameter | {m.HingeBallDiameterM * 1000.0:0.00} mm |");
        md.AppendLine($"| Spring wire | {m.HingeSpringWireM * 1000.0:0.00} mm |");
        md.AppendLine($"| Spring mean diameter | {m.HingeSpringMeanDiameterM * 1000.0:0.00} mm |");
        md.AppendLine($"| Rate per hinge | {m.HingeRateNmPerRad:0.00} N·m/rad |");
        md.AppendLine($"| Close torque at 90° | {m.HingeCloseTorqueNm:0.00} N·m |");
        md.AppendLine($"| Ball-bearing friction | {m.HingeFrictionNm:0.000} N·m |");
        md.AppendLine($"| Released close time | {lab.LastHingeClose.TimeS:0.00} s |");
        md.AppendLine($"| Released leaf open | {lab.LastHingeClose.Slam.Open:0.00} |");
        md.AppendLine();
        md.AppendLine("## Decompression");
        md.AppendLine();
        md.AppendLine($"Aft gauge {lab.Decompression.Samples[0].AftPa / 1000.0:0.00} → {lab.LastDecompression.AftPa / 1000.0:0.00} kPa. Cabin gauge {lab.LastDecompression.CabinPa / 1000.0:0.00} kPa. Pump removed {lab.Decompression.InitialMassKg - lab.Decompression.FinalMassKg:0.00} kg. Leaf open {lab.LastDecompression.Slam.Open:0.00}, capsule {lab.LastDecompression.Slam.Expand:0.00}, pins {lab.LastDecompression.Slam.Pins:0.00}, plunger {lab.LastDecompression.Slam.Fire:0.00}.");
        md.AppendLine();
        md.AppendLine("## Hold");
        md.AppendLine();
        md.AppendLine($"After pump isolation the aft gauge moved from {lab.Hold.Samples[0].AftPa / 1000.0:0.00} kPa to {lab.LastHold.AftPa / 1000.0:0.00} kPa over {lab.LastHold.TimeS:0} s. Hold leak {witness.HoldLeakPaPerS:0.00} Pa/s.");
        md.AppendLine();
        md.AppendLine("## Over-pressure");
        md.AppendLine();
        md.AppendLine($"Bottle {lab.Overpressure.Samples[0].BottlePa / 1000.0:0.00} → {lab.LastOverpressure.BottlePa / 1000.0:0.00} kPa. Cabin {lab.LastOverpressure.CabinPa / 1000.0:0.00} kPa, aft {lab.LastOverpressure.AftPa / 1000.0:0.00} kPa, ΔP {(lab.LastOverpressure.CabinPa - lab.LastOverpressure.AftPa) / 1000.0:0.00} kPa. Mass error {Math.Abs(lab.Overpressure.FinalMassKg - lab.Overpressure.InitialMassKg):G3} kg.");
        md.AppendLine();
        md.AppendLine("## Witness checks");
        md.AppendLine();
        md.AppendLine(witness.Detail);
        md.AppendLine();
        md.AppendLine($"- Gauges match `mRT/V`: {Pass(witness.GaugesMatchReconstruction)}");
        md.AppendLine($"- Pump-down time to P/e matches plant τ: {Pass(witness.PumpCurveMatchesPlant)} ({witness.MeasuredTauS:0.0} s against {witness.PredictedTauS:0.0} s)");
        md.AppendLine($"- Hold is quiet: {Pass(witness.HoldIsQuiet)}");
        md.AppendLine($"- Over-pressure mass is conserved: {Pass(witness.OverpressureMassConserved)}");
        md.AppendLine();
        md.AppendLine("## Cases");
        md.AppendLine();
        md.AppendLine("| Case | Result | Detail |");
        md.AppendLine("| --- | --- | --- |");
        foreach (var item in cases)
            md.Append("| ").Append(item.Title).Append(" | ").Append(Pass(item.Ok)).Append(" | ").Append(item.Detail).AppendLine(" |");
        md.AppendLine();
        md.AppendLine("## Airlock proof");
        md.AppendLine();
        md.AppendLine("| Check | Result | Detail |");
        md.AppendLine("| --- | --- | --- |");
        foreach (var item in proof)
            md.Append("| ").Append(item.Title).Append(" | ").Append(Pass(item.Ok)).Append(" | ").Append(item.Detail).AppendLine(" |");
        md.AppendLine();
        md.AppendLine("## CSV traces");
        md.AppendLine();
        foreach (var file in csvFiles)
            md.AppendLine("- `" + Path.GetFileName(file) + "`");
        md.AppendLine();
        md.AppendLine("## Conclusion");
        md.AppendLine();
        var slam = cases.First(item => item.Id == "slam-shut");
        var hinges = cases.First(item => item.Id == "hinge-close");
        md.AppendLine(hinges.Ok
            ? "The self-closing ball-bearing hinges close the leaf when the magnet is released. That ordinary close is a measured hinge-spring result."
            : "The self-closing ball-bearing hinges did not seat the leaf after the magnet was released.");
        md.AppendLine();
        md.AppendLine(slam.Ok
            ? "The slam-shut isolated the cabin under measured pump-down."
            : "The slam-shut did not isolate the cabin under measured pump-down. The capsule, pins, plunger, and leaf stayed where the measured forces left them.");
        md.AppendLine();
        md.AppendLine("An in-orbit repeat of this setup uses the same taps, gauges, thermometers, hold, and CSV columns. Compare those traces with this report.");
        return md.ToString();
    }

    private static string Pass(bool ok) => ok ? "pass" : "fail";

    private static string F(double value) => value.ToString("G9", CultureInfo.InvariantCulture);

    private static string F(float value) => value.ToString("G9", CultureInfo.InvariantCulture);
}
