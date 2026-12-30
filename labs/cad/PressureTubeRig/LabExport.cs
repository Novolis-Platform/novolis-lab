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
        var written = new List<string>();
        foreach (var tube in lab.Tubes)
        {
            written.Add(WriteCsv(Path.Combine(outDir, tube.Id + "-protocol.csv"), tube.Protocol));
            written.Add(WriteCsv(Path.Combine(outDir, tube.Id + "-decompression.csv"), tube.Decompression));
            written.Add(WriteCsv(Path.Combine(outDir, tube.Id + "-hold.csv"), tube.Hold));
            written.Add(WriteCsv(Path.Combine(outDir, tube.Id + "-overpressure.csv"), tube.Overpressure));
        }

        written.Add(WriteCsv(Path.Combine(outDir, "hinge-close.csv"), lab.HingeClose));
        var report = Path.Combine(outDir, "report.md");
        File.WriteAllText(report, Markdown(lab, witness, cases, proof, written));
        written.Add(report);
        return written;
    }

    private static string WriteCsv(string path, LabTrace trace)
    {
        var csv = new StringBuilder();
        csv.AppendLine("time_s,fault_pa,protected_pa,bottle_pa,fault_mass_kg,protected_mass_kg,temperature_k,fault_gauge_pa,protected_gauge_pa,fault_reconstructed_pa,protected_reconstructed_pa,door_open,leak_kg_s,opening_kg_s,slam_held,slam_tripped,slam_dogged,capsule,pins,plunger");
        foreach (var sample in trace.Samples)
        {
            csv.Append(F(sample.TimeS)).Append(',')
                .Append(F(sample.AftPa)).Append(',')
                .Append(F(sample.CabinPa)).Append(',')
                .Append(F(sample.BottlePa)).Append(',')
                .Append(F(sample.AftMassKg)).Append(',')
                .Append(F(sample.CabinMassKg)).Append(',')
                .Append(F(sample.TemperatureK)).Append(',')
                .Append(F(sample.AftGaugePa)).Append(',')
                .Append(F(sample.CabinGaugePa)).Append(',')
                .Append(F(sample.AftReconstructedPa)).Append(',')
                .Append(F(sample.CabinReconstructedPa)).Append(',')
                .Append(F(sample.DoorOpen)).Append(',')
                .Append(F(sample.LeakKgS)).Append(',')
                .Append(F(sample.OpeningKgS)).Append(',')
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
        md.AppendLine("This run is a physical laboratory of three independent tubes: hinged, double-sliding, and iris. Each tube starts with the hatch open and both chambers at 1 atm. The sliding and iris hatches then close. The slam-shut stays where the measured forces leave it. The outside chamber is pumped to vacuum while the inside is held at 1 atm from the plant-air header. The inside is then held at 1 atm for 5 s. After that the inside pressure is raised slowly and steadily to 2 atm while the outside stays at vacuum. Chamber pressures come from remaining dry-air mass, `P = mRT/V`. Leak flow uses the measured gasket gap. The pump, regulator, charge bottle, capsule, sear, plunger, ball-bearing hinges, and leaf move only when the integrated forces and the measured line areas move them.");
        md.AppendLine();
        md.AppendLine("## Instruments");
        md.AppendLine();
        md.AppendLine("- Fault and protected pressure taps with gauges on each tube");
        md.AppendLine("- Bottle gauge on each tube");
        md.AppendLine("- Fault and protected thermometers at 293.15 K");
        md.AppendLine("- Independent reconstruction of each gauge from recorded mass and measured volume");
        md.AppendLine("- 5 s hold at 1 atm inside with vacuum outside");
        md.AppendLine("- Slow inside ramp from 1 atm to 2 atm with vacuum outside");
        md.AppendLine();
        md.AppendLine("## Measured plant");
        md.AppendLine();
        md.AppendLine("| Tube | Fault m³ | Protected m³ | Pump m³ | Bottle m³ | Leak gap mm | Leak area mm² |");
        md.AppendLine("| --- | --- | --- | --- | --- | --- | --- |");
        foreach (var tube in lab.Tubes)
            md.Append("| ").Append(tube.Id).Append(" | ")
                .Append($"{tube.Plant.FaultVolumeM3:0.000}").Append(" | ")
                .Append($"{tube.Plant.ProtectedVolumeM3:0.000}").Append(" | ")
                .Append($"{tube.Plant.PumpDisplacementM3:0.0000}").Append(" | ")
                .Append($"{tube.Plant.ChargeBottleVolumeM3:0.000}").Append(" | ")
                .Append($"{tube.Plant.LeakGapM * 1000.0:0.000}").Append(" | ")
                .Append($"{tube.Plant.LeakAreaM2 * 1e6:0.00}").AppendLine(" |");
        md.AppendLine();
        md.AppendLine($"Capsule area {m.CapsuleAreaM2 * 1e6:0.0} mm², accelerator spring {m.SpringArmedForceN:0.0} N, nut {m.NutAdvantage:0.00}:1, trigger {m.TriggerAdvantage:0.00}:1, sear release {m.SearReleaseN:0.00} N, leaf mass {m.LeafMassKg:0.0} kg, magnet hold {m.MagnetHoldN:0.0} N.");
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
        foreach (var tube in lab.Tubes)
        {
            md.AppendLine("## " + tube.Id);
            md.AppendLine();
            md.AppendLine($"Open hatch at {tube.Protocol.Samples[0].TimeS:0.00} s: outside {tube.Protocol.Samples[0].AftPa / 1000.0:0.00} kPa, inside {tube.Protocol.Samples[0].CabinPa / 1000.0:0.00} kPa, door open {tube.Protocol.Samples[0].DoorOpen:0.00}.");
            md.AppendLine();
            md.AppendLine($"Outside vacuum {tube.Decompression.Samples[0].AftPa / 1000.0:0.00} → {tube.LastDecompression.AftPa / 1000.0:0.00} kPa. Inside {tube.LastDecompression.CabinPa / 1000.0:0.00} kPa. Pump removed {tube.Decompression.InitialMassKg - tube.Decompression.FinalMassKg:0.00} kg. Door open {tube.LastDecompression.DoorOpen:0.00}.");
            md.AppendLine();
            md.AppendLine($"Hold inside {tube.Hold.Samples[0].CabinPa / 1000.0:0.00} → {tube.LastHold.CabinPa / 1000.0:0.00} kPa over {tube.LastHold.TimeS - tube.Hold.Samples[0].TimeS:0.0} s. Outside {tube.LastHold.AftPa / 1000.0:0.00} kPa.");
            md.AppendLine();
            md.AppendLine($"Inside ramp {tube.Overpressure.Samples[0].CabinPa / 1000.0:0.00} → {tube.LastOverpressure.CabinPa / 1000.0:0.00} kPa. Outside {tube.LastOverpressure.AftPa / 1000.0:0.00} kPa, ΔP {(tube.LastOverpressure.CabinPa - tube.LastOverpressure.AftPa) / 1000.0:0.00} kPa. Bottle {tube.Overpressure.Samples[0].BottlePa / 1000.0:0.00} → {tube.LastOverpressure.BottlePa / 1000.0:0.00} kPa.");
            md.AppendLine();
            md.AppendLine($"3D stress plot: `stills/{tube.Id}-stress.png`. 3D gas plot: `stills/{tube.Id}-gas.png`. Deformed shape at {SimStudy.DeformScale:0}×: `stills/{tube.Id}-deformed.png`.");
            md.AppendLine();
        }

        md.AppendLine("## Witness checks");
        md.AppendLine();
        md.AppendLine(witness.Detail);
        md.AppendLine();
        md.AppendLine($"- Gauges match `mRT/V`: {Pass(witness.GaugesMatchReconstruction)}");
        md.AppendLine($"- Pump-down time to P/e matches plant τ: {Pass(witness.PumpCurveMatchesPlant)} ({witness.MeasuredTauS:0.0} s against {witness.PredictedTauS:0.0} s)");
        md.AppendLine($"- Hold is quiet: {Pass(witness.HoldIsQuiet)}");
        md.AppendLine($"- Inside ramp reached 2 atm on closed hatches: {Pass(witness.OverpressureMassConserved)}");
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
        md.AppendLine("## CSV traces and 3D simulation plots");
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
            ? "The slam-shut isolated the inside chamber under the measured outside vacuum."
            : "The slam-shut did not isolate the inside chamber under the measured outside vacuum. The capsule, sear, plunger, and leaf stayed where the measured forces left them.");
        md.AppendLine();
        md.AppendLine($"After the hold, the double-sliding tube had inside {lab.Sliding.LastHold.CabinPa / 1000.0:0.00} kPa against outside {lab.Sliding.LastHold.AftPa / 1000.0:0.00} kPa. After the ramp it had inside {lab.Sliding.LastOverpressure.CabinPa / 1000.0:0.00} kPa against outside {lab.Sliding.LastOverpressure.AftPa / 1000.0:0.00} kPa. The iris tube had inside {lab.Iris.LastHold.CabinPa / 1000.0:0.00} kPa against outside {lab.Iris.LastHold.AftPa / 1000.0:0.00} kPa after the hold, and inside {lab.Iris.LastOverpressure.CabinPa / 1000.0:0.00} kPa against outside {lab.Iris.LastOverpressure.AftPa / 1000.0:0.00} kPa after the ramp.");
        md.AppendLine();
        md.AppendLine("An in-orbit repeat of this setup uses the same taps, gauges, thermometers, hold, CSV columns, and 3D stress, flex, and gas plots. Compare those traces with this report.");
        return md.ToString();
    }

    private static string Pass(bool ok) => ok ? "pass" : "fail";

    private static string F(double value) => value.ToString("G9", CultureInfo.InvariantCulture);

    private static string F(float value) => value.ToString("G9", CultureInfo.InvariantCulture);
}
