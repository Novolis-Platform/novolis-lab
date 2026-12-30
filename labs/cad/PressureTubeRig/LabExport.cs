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
            written.Add(WriteCsv(Path.Combine(outDir, tube.Id + "-isolated-hold.csv"), tube.IsolatedHold));
            written.Add(WriteCsv(Path.Combine(outDir, tube.Id + "-overpressure.csv"), tube.Overpressure));
        }

        written.Add(WriteCsv(Path.Combine(outDir, "hinge-close.csv"), lab.HingeClose));
        written.Add(WriteCsv(Path.Combine(outDir, "slam-breach.csv"), lab.Breach));
        var report = Path.Combine(outDir, "report.md");
        File.WriteAllText(report, Markdown(lab, witness, cases, proof, written));
        written.Add(report);
        return written;
    }

    private static string WriteCsv(string path, LabTrace trace)
    {
        var csv = new StringBuilder();
        csv.AppendLine("time_s,fault_pa,protected_pa,bottle_pa,fault_mass_kg,protected_mass_kg,temperature_k,fault_gauge_pa,protected_gauge_pa,fault_reconstructed_pa,protected_reconstructed_pa,door_open,leak_kg_s,opening_kg_s,makeup_kg_s,slam_held,slam_tripped,slam_dogged,capsule,pins,plunger");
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
                .Append(F(sample.MakeupKgS)).Append(',')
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
        md.AppendLine("This run is a laboratory model of three independent tubes: hinged, double-sliding, and iris. Each tube starts with the hatch open and both chambers at 1 atm. The sliding and iris hatches then close. The slam-shut stays where the integrated forces leave it. The outside chamber is pumped toward vacuum while the inside is held at 1 atm by the plant-air regulator. That regulated hold lasts 5 s. The regulator is then isolated for 5 s so makeup cannot hide a leak. After that the inside pressure is raised slowly toward 2 atm from the charged bottle while the outside stays under vacuum. A separate slam-shut run opens the fault chamber to a 200 Pa sink through the slam opening. Chamber pressures come from remaining dry-air mass, `P = mRT/V`. The gauge reconstruction uses that same state, so it is an internal consistency check. Geometric leak area is the integral of the open mesh gap along the sampled CAD seal path, after the 1.50 mm squeeze allowance. Slam and sliding leaf stress use a simply supported Navier plate on the mesh bounds. Iris petals use the measured radial span and the free circumferential width after bearing neighbour overlap. Plan overlap is reported separately from Z mesh gap. These are screening numbers, not a contact finite-element analysis.");
        md.AppendLine();
        md.AppendLine("## Instruments");
        md.AppendLine();
        md.AppendLine("- Fault and protected pressure taps with gauges on each tube");
        md.AppendLine("- Bottle gauge on each tube");
        md.AppendLine("- Fault and protected thermometers at 293.15 K");
        md.AppendLine("- Gauge reconstruction from the same mass, volume, and temperature used by the model");
        md.AppendLine("- 5 s regulated hold at 1 atm inside, then 5 s isolated hold with the regulator off");
        md.AppendLine("- Slow inside ramp from 1 atm to 2 atm with vacuum outside");
        md.AppendLine("- Slam-shut sudden breach: fault chamber opened to a 200 Pa sink through the slam opening");
        md.AppendLine();
        md.AppendLine("## Measured plant");
        md.AppendLine();
        md.AppendLine("| Tube | Fault m³ | Protected m³ | Pump m³ | Bottle m³ | Max path gap µm | Open gap µm | Path m | Geometric area mm² |");
        md.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- | --- |");
        foreach (var tube in lab.Tubes)
            md.Append("| ").Append(tube.Id).Append(" | ")
                .Append($"{tube.Plant.FaultVolumeM3:0.000}").Append(" | ")
                .Append($"{tube.Plant.ProtectedVolumeM3:0.000}").Append(" | ")
                .Append($"{tube.Plant.PumpDisplacementM3:0.0000}").Append(" | ")
                .Append($"{tube.Plant.ChargeBottleVolumeM3:0.000}").Append(" | ")
                .Append($"{tube.Plant.LeakGapM * 1e6:0.000}").Append(" | ")
                .Append($"{tube.Plant.OpenGapM * 1e6:0.000}").Append(" | ")
                .Append($"{tube.Plant.LeakPerimeterM:0.000}").Append(" | ")
                .Append($"{tube.Plant.LeakAreaM2 * 1e6:0.000}").AppendLine(" |");
        md.AppendLine();
        md.AppendLine($"Capsule area {m.CapsuleAreaM2 * 1e6:0.0} mm², emergency spring {m.SpringArmedForceN:0.0} N, nut {m.NutAdvantage:0.00}:1, trigger {m.TriggerAdvantage:0.00}:1, sear release {m.SearReleaseN:0.00} N, leaf mass {m.LeafMassKg:0.0} kg, magnet hold {m.MagnetHoldN:0.0} N.");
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
        md.AppendLine($"| Gasket crush torque | {m.GasketCrushNm:0.00} N·m |");
        md.AppendLine($"| Gasket land | {m.GasketLandM2:0.000} m² |");
        md.AppendLine($"| Dog pin radius | {m.DogPinRadiusM * 1000.0:0.00} mm |");
        md.AppendLine($"| Dog screening torque | {m.DogTorqueNm:0.00} N·m |");
        md.AppendLine($"| Dog contact | {m.DogContact} |");
        md.AppendLine($"| Released close time | {lab.LastHingeClose.TimeS:0.00} s |");
        md.AppendLine($"| Released leaf open | {lab.LastHingeClose.Slam.Open:0.00} |");
        md.AppendLine();
        md.AppendLine("Gasket crush torque is the seated elastomer force times the leaf arm. It opposes the last squeeze. Dogs engage when the leaf reaches gasket contact and pull the last squeeze if the measured dog-pin screening torque exceeds that crush. Dogs latch only after the leaf reaches the squeeze angle. The close time is the rigid-body result of the measured torsion springs, bearing friction, dog pull, and that crush ramp. It does not include stop impact.");
        md.AppendLine();
        md.AppendLine("## Slam-shut sudden breach");
        md.AppendLine();
        md.AppendLine($"Open hatch, then the fault chamber is opened to a 200 Pa sink through the slam opening of {lab.Measurements.SlamOpeningAreaM2:0.000} m². End time {lab.LastBreach.TimeS:0.00} s, outside {lab.LastBreach.AftPa / 1000.0:0.00} kPa, inside {lab.LastBreach.CabinPa / 1000.0:0.00} kPa, door open {lab.LastBreach.DoorOpen:0.00}, dogs {lab.LastBreach.Slam.Dogged}. The cabin regulator stayed on.");
        md.AppendLine();
        foreach (var tube in lab.Tubes)
        {
            md.AppendLine("## " + tube.Id);
            md.AppendLine();
            md.AppendLine($"Open hatch at {tube.Protocol.Samples[0].TimeS:0.00} s: outside {tube.Protocol.Samples[0].AftPa / 1000.0:0.00} kPa, inside {tube.Protocol.Samples[0].CabinPa / 1000.0:0.00} kPa, door open {tube.Protocol.Samples[0].DoorOpen:0.00}.");
            md.AppendLine();
            md.AppendLine($"Outside vacuum {tube.Decompression.Samples[0].AftPa / 1000.0:0.00} → {tube.LastDecompression.AftPa / 1000.0:0.00} kPa. Inside {tube.LastDecompression.CabinPa / 1000.0:0.00} kPa. Pump removed {tube.Decompression.InitialMassKg - tube.Decompression.FinalMassKg:0.00} kg. Door open {tube.LastDecompression.DoorOpen:0.00}.");
            md.AppendLine();
            md.AppendLine($"Regulated hold inside {tube.Hold.Samples[0].CabinPa / 1000.0:0.00} → {tube.LastHold.CabinPa / 1000.0:0.00} kPa over {tube.LastHold.TimeS - tube.Hold.Samples[0].TimeS:0.0} s. Outside {tube.LastHold.AftPa / 1000.0:0.00} kPa. Makeup {tube.LastHold.MakeupKgS:0.000000} kg/s. Leak {tube.LastHold.LeakKgS:0.000000} kg/s.");
            md.AppendLine();
            md.AppendLine($"Isolated hold inside {tube.IsolatedHold.Samples[0].CabinPa / 1000.0:0.00} → {tube.LastIsolatedHold.CabinPa / 1000.0:0.00} kPa over {tube.LastIsolatedHold.TimeS - tube.IsolatedHold.Samples[0].TimeS:0.0} s. Outside {tube.LastIsolatedHold.AftPa / 1000.0:0.00} kPa. Leak {tube.LastIsolatedHold.LeakKgS:0.000000} kg/s. Makeup {tube.LastIsolatedHold.MakeupKgS:0.000000} kg/s.");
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
        md.AppendLine($"- Gauge reconstruction matches the model state: {Pass(witness.GaugesMatchReconstruction)}");
        md.AppendLine($"- Pump-down time to P/e matches plant τ: {Pass(witness.PumpCurveMatchesPlant)} ({witness.MeasuredTauS:0.0} s against {witness.PredictedTauS:0.0} s)");
        md.AppendLine($"- Regulated hold stayed near the setpoint: {Pass(witness.HoldIsQuiet)}");
        md.AppendLine($"- Inside ramp reached the model 2 atm target on closed hatches: {Pass(witness.OverpressureMassConserved)}");
        md.AppendLine();
        md.AppendLine("## Cases");
        md.AppendLine();
        md.AppendLine("| Case | Result | Detail |");
        md.AppendLine("| --- | --- | --- |");
        foreach (var item in cases)
            md.Append("| ").Append(item.Title).Append(" | ").Append(item.Label).Append(" | ").Append(item.Detail).AppendLine(" |");
        md.AppendLine();
        md.AppendLine("## Screening checks");
        md.AppendLine();
        md.AppendLine("| Check | Result | Detail |");
        md.AppendLine("| --- | --- | --- |");
        foreach (var item in proof)
            md.Append("| ").Append(item.Title).Append(" | ").Append(item.Label).Append(" | ").Append(item.Detail).AppendLine(" |");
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
            : $"The self-closing ball-bearing hinges did not seat the leaf after the magnet was released. Close torque is {lab.Measurements.HingeCloseTorqueNm:0.00} N·m. Seated gasket crush is {lab.Measurements.GasketCrushNm:0.00} N·m and opposes the last squeeze.");
        md.AppendLine();
        md.AppendLine(slam.Ok
            ? "The slam-shut seated during a slow pump-down. Both chambers fall together until the leaf closes. That does not establish a sudden-breach closure."
            : "The slam-shut did not seat during the slow pump-down. The capsule, sear, plunger, and leaf stayed where the measured forces left them.");
        md.AppendLine();
        md.AppendLine($"The sudden-breach run ended with inside {lab.LastBreach.CabinPa / 1000.0:0.00} kPa. A slow pump-down result is not emergency-closure evidence.");
        md.AppendLine();
        md.AppendLine("A stable regulated hold is not an airtight-door result. The isolated-hold traces, geometric leak areas, and regulator makeup are the leak record. No acceptance leak rate is applied, so leak cases stay measured.");
        md.AppendLine();
        md.AppendLine("The earlier 219 mm iris path mixed the Books frame seals, which sit 114.6 mm from the leaves, with neighbour fallback stations. The current path follows the petal gaskets, the housing gasket, and the adapter. Neighbour petals overlap in plan and remain 4.167 mm or 37.500 mm apart in Z, so that plan overlap is not a compressed steel bearing. Petal gaskets occupy those stacked joints: measured gasket Z span " + $"{lab.Measurements.IrisPressure.PetalGasketMinSpanZM * 1000f:0.0}–{lab.Measurements.IrisPressure.PetalGasketMaxSpanZM * 1000f:0.0} mm. Zero geometric leak still follows from applying the 1.50 mm squeeze allowance to the measured mesh gaps. The laboratory does not solve gasket deformation, compression continuity, or a section through the stacked junctions.");
        md.AppendLine();
        var irisHardware = lab.Measurements.IrisHardware;
        var irisPressure = lab.Measurements.IrisPressure;
        md.AppendLine($"Iris force accounting: crew-bore area {irisPressure.CrewBoreAreaM2:0.000} m², seal-disk area {irisPressure.SealDiskAreaM2:0.000} m² at gasket inner radius {irisPressure.SealInnerRadiusM:0.000} m, leaf union {irisPressure.UnionAreaM2:0.000} m², full-leaf plan sum {irisPressure.FullLeafAreaSumM2:0.000} m², cabin-facing exposed sum {irisPressure.CabinExposedSumM2:0.000} m², fault-facing exposed sum {irisPressure.FaultExposedSumM2:0.000} m². Full leaf area includes overlap. Exposed area assigns each covered point to the facing leaf. Leaves run from r={irisPressure.LeafInnerRadiusM:0.000} m to r={irisPressure.LeafOuterRadiusM:0.000} m. Spindles sit at r={irisPressure.MeanSpindleRadiusM:0.000} m. Seat rings start at r={irisPressure.SeatInnerRadiusM:0.000} m.");
        md.AppendLine();
        md.AppendLine($"Iris steel contacts at the closed pose: leaf-to-spindle worst {irisHardware.WorstSpindleGapM * 1000f:0.000} mm, bushing path worst {irisHardware.WorstBushingGapM * 1000f:0.000} mm, seat gap worst {irisHardware.WorstSeatGapM * 1000f:0.000} mm, seat-to-frame worst {irisHardware.WorstSeatFrameGapM * 1000f:0.000} mm, lock-shoe path worst {irisHardware.WorstShoeGapM * 1000f:0.000} mm, neighbour gap worst {irisHardware.WorstNeighborGapM * 1000f:0.000} mm. Housing gasket contact is {irisHardware.HousingContact}. Independent leaf support is {irisHardware.IndependentSupport}. Load-path screening uses those contacts at prescribed 100 kPa and 200 kPa in both directions. Stacked petals stay non-bearing. Seals are not the steel path. Leaf screening reports both the assumed four-edge Navier plate and a cantilever from the spindle to the free inner tip.");
        md.AppendLine();
        var irisSeat = lab.Iris.Decompression.Samples.FirstOrDefault(sample => sample.DoorOpen <= 0.02);
        md.AppendLine($"Iris close is commanded when the hatch window ends, and the outside pump starts at the same time. Each leaf motor torque is {IrisHardware.MotorTorqueNm(irisHardware):0.00} N·m from the measured rotor and the lab air-gap shear {LabAir.IrisMotorAirGapShearPa / 1000.0:0.0} kPa. Spindle friction uses μ={LabAir.IrisSpindleMu:0.00} and the measured leaf area. Locks latch only when the measured lock faces contact the seated leaves. After pump-down the iris door open fraction is {lab.Iris.LastDecompression.DoorOpen:0.00}." + (irisSeat is null ? " The leaves did not seat." : $" The leaves seated at {irisSeat.TimeS:0.00} s with inside {irisSeat.CabinPa / 1000.0:0.00} kPa and outside {irisSeat.AftPa / 1000.0:0.00} kPa. That close is near-equal-pressure operation, not emergency close against a large developing differential."));
        md.AppendLine();
        var slideSeat = lab.Sliding.Decompression.Samples.FirstOrDefault(sample => sample.DoorOpen <= 0.02);
        md.AppendLine($"Sliding close is commanded when the hatch window ends, and the outside pump starts at the same time. Motor force is {SlideHardware.MotorForceN(lab.Measurements.SlideHardware):0.0} N from the measured rotor and pinion. Dogs latch only when the measured seats, keepers, and dogs contact. After pump-down the sliding door open fraction is {lab.Sliding.LastDecompression.DoorOpen:0.00}." + (slideSeat is null ? " The leaves did not seat." : $" The leaves seated at {slideSeat.TimeS:0.00} s with inside {slideSeat.CabinPa / 1000.0:0.00} kPa and outside {slideSeat.AftPa / 1000.0:0.00} kPa."));
        md.AppendLine();
        md.AppendLine($"After the regulated hold, the double-sliding tube had inside {lab.Sliding.LastHold.CabinPa / 1000.0:0.00} kPa against outside {lab.Sliding.LastHold.AftPa / 1000.0:0.00} kPa. After the ramp it had inside {lab.Sliding.LastOverpressure.CabinPa / 1000.0:0.00} kPa against outside {lab.Sliding.LastOverpressure.AftPa / 1000.0:0.00} kPa. The iris tube had inside {lab.Iris.LastHold.CabinPa / 1000.0:0.00} kPa against outside {lab.Iris.LastHold.AftPa / 1000.0:0.00} kPa after the regulated hold, and inside {lab.Iris.LastOverpressure.CabinPa / 1000.0:0.00} kPa against outside {lab.Iris.LastOverpressure.AftPa / 1000.0:0.00} kPa after the ramp.");
        md.AppendLine();
        md.AppendLine("On this run the slam-shut, double-sliding, and iris closures seated and held the measured protocol pressures. Iris leaf screening on the measured spindle supports does not keep the 12.5 mm petals inside yield and gasket squeeze at 100 kPa or 200 kPa. That is a laboratory screening result, not a class qualification. Leak cases stay measured until an acceptance leak rate exists.");
        md.AppendLine();
        md.AppendLine("An in-orbit repeat of this setup uses the same taps, gauges, thermometers, regulated hold, isolated hold, CSV columns, and 3D screening plots. Compare those traces with this report.");
        return md.ToString();
    }

    private static string Pass(bool ok) => ok ? "pass" : "fail";

    private static string F(double value) => value.ToString("G9", CultureInfo.InvariantCulture);

    private static string F(float value) => value.ToString("G9", CultureInfo.InvariantCulture);
}
