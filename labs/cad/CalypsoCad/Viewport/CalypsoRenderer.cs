using CalypsoCad.Export;
using CalypsoCad.Blueprints;
using CalypsoCad.Session;
using System.Drawing;
using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge.Tessellation;
using Novolis.Math.Geometry;
using Novolis.Ship.Primitives;
using Novolis.Ship.Topology;
using Novolis.Silk;
using Novolis.Simulation.View;
using CalypsoCad.Structure;

namespace CalypsoCad.Viewport;

internal sealed class CalypsoRenderer
{
    private static readonly Color Background = Color.FromArgb(255, 8, 10, 14);
    private static readonly Color GridMajor = Color.FromArgb(255, 40, 46, 54);
    private static readonly Color GridMinor = Color.FromArgb(255, 28, 32, 38);
    private static readonly Color Hud = Color.FromArgb(255, 180, 196, 210);
    private static readonly Color WallFallback = Color.FromArgb(255, 110, 120, 130);
    private static readonly Color DeckPlate = Color.FromArgb(255, 52, 56, 60);
    private static readonly Color Lining = Color.FromArgb(255, 168, 172, 176);
    private static readonly Color Bulkhead = Color.FromArgb(255, 90, 96, 104);
    /// <summary>Heavy BH plate — distinguishable from ordinary frame steel gray.</summary>
    private static readonly Color HeavyBulkhead = Color.FromArgb(255, 168, 92, 58);
    private static readonly Color Steel = Color.FromArgb(255, 78, 86, 96);
    private static readonly Color AccentLight = Color.FromArgb(255, 210, 170, 90);
    private static readonly Color AccentCyan = Color.FromArgb(255, 90, 170, 190);
    private static readonly Color OpeningFrame = Color.FromArgb(255, 140, 120, 70);
    private static readonly Color DrawingClear = Color.FromArgb(255, 82, 204, 142);
    private static readonly Color DrawingModule = Color.FromArgb(255, 242, 184, 74);
    private static readonly Vector3 LightDir = Vector3.Normalize(new Vector3(-0.25f, 0.85f, 0.35f));
    private static readonly Guid LayerStruct = Guid.Parse("d1000000-0000-4000-8000-00000000000a");

    private readonly CalypsoSession _session;
    private readonly OrbitCameraRig _orbit = new()
    {
        Target = new Vector3(0f, 4f, 0f),
        Distance = 90f,
        MinDistance = 3f,
        MaxDistance = 250f,
        Yaw = 0.85f,
        Pitch = 0.4f,
    };

    private Vector3 _interiorEye = new(0, 5.6f, 5f);
    private Vector3 _interiorTarget = new(0, 5.4f, 0f);
    private bool _airlockReviewPose;
    private Dictionary<int, List<CadEntity>> _openingsByDeck = new();
    /// <summary>When set, interior draws an ensemble of spaces (e.g. DK0 catwalk + hold + corridors).</summary>
    private string? _interiorEnsemble;
    private readonly SilkCadWorld _world = new();

    public CalypsoRenderer(CalypsoSession session) => _session = session;

    public OrbitCameraRig Orbit => _orbit;

    public void Fit()
    {
        ApplyOrbitPreset("bow-quarter");
    }

    /// <summary>Warship / fan-render exterior camera presets.</summary>
    public void ApplyOrbitPreset(string id)
    {
        _interiorEnsemble = null;
        _session.ViewMode = CalypsoViewMode.Orbit;
        switch (id)
        {
            case "broadside":
                SetOrbitPose(new Vector3(0f, 4f, 0f), 100f, MathF.PI * 0.5f, 0.22f);
                _session.CutPlaneLongitudinal = true;
                break;
            case "stern-quarter":
                SetOrbitPose(new Vector3(0f, 3.5f, -8f), 90f, 2.4f, 0.35f);
                _session.CutPlaneLongitudinal = true;
                break;
            case "cutaway-long":
                SetOrbitPose(new Vector3(0f, 4f, 0f), 85f, MathF.PI * 0.5f, 0.30f);
                _session.CutPlaneLongitudinal = true;
                _session.WireMeshMode = CalypsoWireMeshMode.CutawayPartial;
                break;
            case "cutaway-beam":
                SetOrbitPose(new Vector3(0f, 5f, 0f), 88f, 0.15f, 0.28f);
                _session.CutPlaneLongitudinal = false;
                _session.WireMeshMode = CalypsoWireMeshMode.CutawayPartial;
                break;
            case "bow-on":
                SetOrbitPose(new Vector3(0f, 4f, 8f), 88f, 0f, 0.18f);
                _session.CutPlaneLongitudinal = true;
                break;
            case "stern-on":
                SetOrbitPose(new Vector3(0f, 4f, -8f), 88f, MathF.PI, 0.18f);
                _session.CutPlaneLongitudinal = true;
                break;
            case "top-down":
                SetOrbitPose(new Vector3(0f, 0f, 0f), 110f, 0.4f, 1.35f);
                _session.CutPlaneLongitudinal = true;
                break;
            case "low-pass":
                SetOrbitPose(new Vector3(0f, 2f, 0f), 78f, 1.1f, 0.08f);
                _session.CutPlaneLongitudinal = true;
                break;
            case "ramp-close":
                // Stern hatch-ramp face-on, slightly elevated.
                SetOrbitPose(new Vector3(0f, 2.2f, -28f), 38f, MathF.PI, 0.12f);
                _session.CutPlaneLongitudinal = true;
                break;
            case "three-quarter-high":
                SetOrbitPose(new Vector3(0f, 6f, 4f), 105f, 0.95f, 0.55f);
                _session.CutPlaneLongitudinal = true;
                break;
            case "bow-quarter":
            default:
                SetOrbitPose(new Vector3(0f, 4f, 6f), 95f, 0.9f, 0.45f);
                _session.CutPlaneLongitudinal = true;
                break;
        }
    }

    public void SetOrbitPose(Vector3 target, float distance, float yaw, float pitch)
    {
        _orbit.Target = target;
        _orbit.Distance = Math.Clamp(distance, _orbit.MinDistance, _orbit.MaxDistance);
        _orbit.Yaw = yaw;
        _orbit.Pitch = Math.Clamp(pitch, -0.1f, MathF.PI * 0.49f);
    }

    /// <summary>Optical zoom: 1.5 = 150% (pulls the orbit camera closer by that factor).</summary>
    public void ZoomOrbit(float magnification)
    {
        if (magnification < 0.15f)
            return;
        _orbit.Distance = Math.Clamp(_orbit.Distance / magnification, _orbit.MinDistance, _orbit.MaxDistance);
    }

    public void SetInteriorPose(Vector3 eye, Vector3 target)
    {
        _airlockReviewPose = false;
        _interiorEnsemble = null;
        _interiorEye = eye;
        _interiorTarget = target;
        SanitizeInteriorCamera(_session.SelectedSpace);
    }

    /// <summary>
    /// Places a presentation-only inspection camera without clamping it into
    /// the selected pressure volume.  Dedicated stills use this for a
    /// controlled cutaway: the live viewer remains a shirtsleeves walkable
    /// view, while the render can show the complete room from just outside its
    /// open review side.
    /// </summary>
    public void SetInteriorCutawayPose(Vector3 eye, Vector3 target)
    {
        _airlockReviewPose = false;
        _interiorEye = eye;
        _interiorTarget = target;
    }

    /// <summary>
    /// Select a presentation-only review style for a deliberately tight
    /// interior. This never changes CAD geometry, hierarchy visibility, or
    /// the walkable volume; it only de-clutters a dedicated still view.
    /// </summary>
    public void SetInteriorReviewStyle(string? style)
    {
        _interiorEnsemble = string.IsNullOrWhiteSpace(style) ? null : style;
    }

    /// <summary>
    /// Place a review eye at the access side of an airlock.  This is a
    /// presentation pose only: the CAD space and hatch states remain
    /// authoritative, but the near leaf is not allowed to hide the chamber
    /// that is being inspected.
    /// </summary>
    public void SetAirlockReviewPose(Vector3 eye, Vector3 target)
    {
        _airlockReviewPose = true;
        _interiorEye = eye;
        _interiorTarget = target;
        SanitizeInteriorCamera(_session.SelectedSpace);
    }

    /// <summary>
    /// Walking-camera pose: clamp eye into the active space (or union of walk ensemble spaces)
    /// so the camera never passes through walls. Open hatch leaves are not drawn.
    /// </summary>
    public void SetInteriorWalkPose(
        Vector3 eye,
        Vector3 target,
        CadEntity? space,
        bool cleanPresentation = false)
    {
        _airlockReviewPose = false;
        _interiorEnsemble = cleanPresentation ? "walk-clean" : "walk";
        if (space is not null)
        {
            _session.SelectedSpaceId = space.Id;
            _session.DeckFilter = space.Level;
            _interiorEye = ShipWalk.ClampToSpace(space, eye, ShipWalk.DefaultInset);
        }
        else
        {
            _interiorEye = eye;
        }

        _interiorTarget = target;
        if (Vector3.DistanceSquared(_interiorEye, _interiorTarget) < 0.25f)
            _interiorTarget = _interiorEye + new Vector3(0f, 0f, 3f);
    }

    public (Vector3 Eye, Vector3 Target) GetInteriorPose() => (_interiorEye, _interiorTarget);

    /// <summary>
    /// Mid-deck catwalk / hold POV presets (DK0 standing height over the hold).
    /// Draws cargo void + C40 stack + twin corridors as an ensemble.
    /// </summary>
    public void ApplyInteriorPreset(string id)
    {
        _session.ViewMode = CalypsoViewMode.Interior;
        _session.WireMeshMode = CalypsoWireMeshMode.None;
        _session.SelectedHookId = null;
        _session.DeckFilter = null;

        var cargoVoid = _session.Spaces.FirstOrDefault(s =>
            string.Equals(s.Name, "HOLD", StringComparison.OrdinalIgnoreCase));
        var catwalk = _session.Spaces.FirstOrDefault(s =>
            string.Equals(s.Name, "HOLD", StringComparison.OrdinalIgnoreCase) && s.Level == 0);
        var portCorr = _session.Spaces.FirstOrDefault(s =>
            string.Equals(s.Name, "CORR_P", StringComparison.OrdinalIgnoreCase) && s.Level == 0);
        var stbdCorr = _session.Spaces.FirstOrDefault(s =>
            string.Equals(s.Name, "CORR_S", StringComparison.OrdinalIgnoreCase) && s.Level == 0);

        if (cargoVoid is null)
        {
            SyncInteriorFromSelection();
            return;
        }

        BoundsOf(cargoVoid.Points!.Select(SvgCoords.FromArray).ToArray(), out var vmin, out var vmax);
        var vcenter = (vmin + vmax) * 0.5f;
        var vsize = vmax - vmin;

        Vector3 cmin = vmin, cmax = vmax;
        if (catwalk?.Points is { Count: >= 3 })
            BoundsOf(catwalk.Points.Select(SvgCoords.FromArray).ToArray(), out cmin, out cmax);
        else
        {
            // Fallback: 2 m band at fore of hold at DK0 elevation.
            cmin = new Vector3(vmin.X, 0f, vmax.Z - 3.2f);
            cmax = new Vector3(vmax.X, 0.3f, vmax.Z);
        }

        var standY = vmin.Y + 8.25f;
        var catZFore = Math.Min(cmax.Z - 0.35f, vmax.Z - 0.85f);
        var catZMid = (cmin.Z + cmax.Z) * 0.5f;
        // C40 pack sits aft of catwalk; aim at mid-stack below eye so tops + columns read.
        var stackLook = new Vector3(vcenter.X, vmin.Y + 4.2f, vcenter.Z);

        var cleanPassage = string.Equals(id, "catwalk-passage-port-clean", StringComparison.OrdinalIgnoreCase);
        _interiorEnsemble = cleanPassage ? "catwalk-clean" : "catwalk-dk0";
        _session.SelectedSpaceId = cargoVoid.Id;

        switch (id)
        {
            case "catwalk-containers-quarter":
            case "catwalk-containers":
            default:
            {
                var aisleX = vmin.X + 1.25f;
                _interiorEye = new Vector3(aisleX, standY, Math.Min(catZFore, vmax.Z - 0.7f));
                _interiorTarget = new Vector3(aisleX, vmin.Y + 1.4f, vmin.Z + 1.8f);
                break;
            }
            case "catwalk-passage-port":
            case "catwalk-passage-port-clean":
                // Aft end of port corridor (DK0), looking forward down the passageway.
                _session.SelectedSpaceId = portCorr?.Id ?? cargoVoid.Id;
                if (portCorr?.Points is { Count: >= 3 })
                {
                    BoundsOf(portCorr.Points.Select(SvgCoords.FromArray).ToArray(), out var pmin, out var pmax);
                    var px = (pmin.X + pmax.X) * 0.5f;
                    var py = pmin.Y + 1.55f;
                    _interiorEye = new Vector3(px, py, pmin.Z + 1.2f);
                    _interiorTarget = new Vector3(px, py, pmax.Z - 2.0f);
                }
                else
                {
                    _interiorEye = new Vector3(vmin.X + 1.6f, standY, catZFore);
                    _interiorTarget = new Vector3(vmin.X + 1.6f, standY, catZFore + 16f);
                }
                break;
            case "catwalk-passage-stbd":
                _session.SelectedSpaceId = stbdCorr?.Id ?? cargoVoid.Id;
                if (stbdCorr?.Points is { Count: >= 3 })
                {
                    BoundsOf(stbdCorr.Points.Select(SvgCoords.FromArray).ToArray(), out var smin, out var smax);
                    var sx = (smin.X + smax.X) * 0.5f;
                    var sy = smin.Y + 1.55f;
                    _interiorEye = new Vector3(sx, sy, smin.Z + 1.2f);
                    _interiorTarget = new Vector3(sx, sy, smax.Z - 2.0f);
                }
                else
                {
                    _interiorEye = new Vector3(vmax.X - 1.6f, standY, catZFore);
                    _interiorTarget = new Vector3(vmax.X - 1.6f, standY, catZFore + 16f);
                }
                break;
            case "catwalk-span":
                _interiorEye = new Vector3(vmin.X + 1.8f, standY - 0.3f, catZFore);
                _interiorTarget = new Vector3(vmax.X - 2.0f, vmin.Y + 3.5f, catZMid);
                break;
        }

        SanitizeInteriorCamera(_session.SelectedSpace);
    }

    private float InteriorFovDegrees()
    {
        var space = _session.SelectedSpace;
        if (space?.Points is not { Count: >= 3 } pts)
            return 55f;
        if (space.Name?.StartsWith("AIRLOCK_", StringComparison.OrdinalIgnoreCase) == true)
            return 60f;
        if (space.Name?.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase) == true
            || space.Name?.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase) == true)
            return 62f; // 1.92 m clear cabin: show the complete berth/worktop envelope
        if (string.Equals(space.Name, "LOUNGE", StringComparison.OrdinalIgnoreCase))
            return 66f; // broad athwartship room; avoid a near side wall dominating
        if (space.Name is "UTILITY_M1" or "FUEL" or "STORE_P1")
            return 60f;
        BoundsOf(pts.Select(SvgCoords.FromArray).ToArray(), out var min, out var max);
        var shortSide = Math.Min(max.X - min.X, max.Z - min.Z);
        if (IsCargoVoidHollow(space))
            return 46f;
        if (string.Equals(space.Name, "BRIDGE", StringComparison.OrdinalIgnoreCase))
            return 74f; // beam-wide watch seats sit near the flanks
        if (shortSide < 2.5f)
            return 42f;
        if (shortSide < 4f)
            return 50f;
        return 55f;
    }

    public void OrbitDrag(float dx, float dy)
    {
        if (_session.ViewMode == CalypsoViewMode.Interior)
        {
            var forward = Vector3.Normalize(_interiorTarget - _interiorEye);
            var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
            var yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -dx * 0.01f);
            var pitched = Vector3.Transform(forward, yaw);
            pitched = Vector3.Transform(pitched, Quaternion.CreateFromAxisAngle(right, -dy * 0.008f));
            if (pitched.LengthSquared() > 0.01f)
                _interiorTarget = _interiorEye + Vector3.Normalize(pitched) * 10f;
            return;
        }

        _orbit.AddLookDelta(dx * 0.01f, dy * 0.01f);
    }

    public void Zoom(float delta)
    {
        if (_session.ViewMode == CalypsoViewMode.Interior)
            return;
        _orbit.AdjustDistance(delta > 0 ? -2.5f : 2.5f);
    }

    public void SyncInteriorFromSelection()
    {
        _interiorEnsemble = null;
        var hook = _session.SelectedHook;
        if (hook is { Position: { } posArr } && posArr.Length >= 3)
        {
            var hookPos = SvgCoords.FromArray(posArr);
            PlaceInteriorAlongAxis(hookPos, hintLook: new Vector3(0f, hookPos.Y + 1.55f, 0f));
            return;
        }

        var space = _session.SelectedSpace;
        if (space is null || space.Points is not { Count: >= 3 } pts)
            return;

        // Some drawing-derived spaces are sampled along curved or shared
        // boundaries at 250 mm intervals.  Those samples describe one edge,
        // not a row of structural panels.  Collapse collinear runs before
        // drawing the pressure lining; otherwise a narrow airlock becomes a
        // cage of false vertical slabs in every interior review.
        var ring = SimplifyBoundaryRing(pts.Select(SvgCoords.FromArray).ToArray());
        BoundsOf(ring, out var min, out var max);
        var center = (min + max) * 0.5f;
        var size = max - min;

        // Look along the long axis of the compartment (corridor feel). Prefer +Z (bow).
        Vector3 along;
        float halfLen;
        if (size.Z >= size.X)
        {
            along = new Vector3(0f, 0f, 1f);
            halfLen = Math.Max(1.2f, size.Z * 0.42f);
        }
        else
        {
            along = new Vector3(1f, 0f, 0f);
            halfLen = Math.Max(1.2f, size.X * 0.42f);
        }

        // Prefer looking toward ship center / bow when near periphery.
        if (Vector3.Dot(center, along) < 0f)
            along = -along;

        // Crossing is a wide, shallow junction — look along the hall (+X), stay mid-span.
        var name = space.Name ?? "";
        if (space.Level == -1)
        {
            // Deck -1 contains several non-standard volumes.  Give each a
            // deliberate inspection pose so the live viewer reads the
            // equipment and circulation instead of staring at a near wall.
            if (string.Equals(name, "FUEL", StringComparison.OrdinalIgnoreCase))
            {
                _interiorEye = new Vector3(center.X, min.Y + 0.52f, min.Z + 1.15f);
                _interiorTarget = new Vector3(center.X, min.Y + 0.60f, max.Z - 1.0f);
                SanitizeInteriorCamera(space);
                return;
            }

            if (string.Equals(name, "UTILITY_M1", StringComparison.OrdinalIgnoreCase))
            {
                _interiorEye = new Vector3(center.X, min.Y + 1.55f, min.Z + 1.35f);
                _interiorTarget = new Vector3(center.X, min.Y + 1.62f, max.Z - 1.35f);
                SanitizeInteriorCamera(space);
                return;
            }

            if (string.Equals(name, "CROSSING", StringComparison.OrdinalIgnoreCase))
            {
                _interiorEye = new Vector3(min.X + 1.0f, min.Y + 1.55f, center.Z);
                _interiorTarget = new Vector3(max.X - 1.0f, min.Y + 1.55f, center.Z);
                SanitizeInteriorCamera(space);
                return;
            }

            if (string.Equals(name, "ACCESS", StringComparison.OrdinalIgnoreCase))
            {
                _interiorEye = new Vector3(center.X, min.Y + 1.45f, min.Z + 0.75f);
                _interiorTarget = new Vector3(center.X, min.Y + 1.45f, max.Z - 0.75f);
                SanitizeInteriorCamera(space);
                return;
            }

            if (string.Equals(name, "STAIRS_P", StringComparison.OrdinalIgnoreCase))
            {
                // Enter from the DK-1 landing and look up the flight toward
                // DK0.  Looking the other way leaves the camera below the
                // treads and presents only their undersides as flat plates.
                _interiorEye = new Vector3(center.X, min.Y + 1.18f, max.Z - 0.78f);
                _interiorTarget = new Vector3(center.X, min.Y + 3.15f, min.Z + 1.15f);
                SanitizeInteriorCamera(space);
                return;
            }

            if (string.Equals(name, "ELEV_S", StringComparison.OrdinalIgnoreCase))
            {
                _interiorEye = new Vector3(center.X, min.Y + 1.45f, min.Z + 0.85f);
                _interiorTarget = new Vector3(center.X, min.Y + 1.45f, max.Z - 0.85f);
                SanitizeInteriorCamera(space);
                return;
            }
        }

        if (name.Contains("Crossing", StringComparison.OrdinalIgnoreCase))
        {
            along = Vector3.UnitX;
            halfLen = 0.2f;
        }
        else if (name.Contains("Engineering", StringComparison.OrdinalIgnoreCase))
        {
            // Enter from the forward bulkhead looking aft at the plant — avoid sitting inside tanks.
            along = -Vector3.UnitZ;
            halfLen = Math.Max(1.0f, size.Z * 0.32f);
        }

        // C0n cabins have one fore/bow hatch. The generic room pose entered
        // from the aft end and looked toward that hatch, leaving the aft berth
        // against the camera and the side bulkhead filling the review frame.
        if (name.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase))
        {
            along = -Vector3.UnitZ;
            halfLen = Math.Max(1.2f, size.Z * 0.42f);
        }

        var shortSide = Math.Min(size.X, size.Z);
        var eyeY = min.Y + Math.Clamp(space.Height * 0.42f, 1.45f, 1.75f);
        // Clearance from bulkheads (walls draw ~0.15 m into the room).
        var inset = shortSide < 2.8f ? Math.Min(0.95f, shortSide * 0.42f) : 0.55f;
        if (shortSide < 2.8f)
        {
            // Stay near mid-span so end walls / door leaves don't fill the FOV.
            halfLen = Math.Min(halfLen, Math.Max(0.35f, Math.Max(size.X, size.Z) * 0.18f));
            eyeY = min.Y + Math.Min(1.55f, space.Height * 0.4f);
        }

        var eye = new Vector3(center.X, eyeY, center.Z) - along * halfLen;
        // Lock to centerline of the short axis (avoids drifting into side bulkheads).
        if (Math.Abs(along.X) > 0.5f)
            eye.Z = center.Z;
        else
            eye.X = center.X;
        eye.X = Math.Clamp(eye.X, min.X + inset, max.X - inset);
        eye.Z = Math.Clamp(eye.Z, min.Z + inset, max.Z - inset);
        var isCabin = name.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase)
                      || name.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase);
        var look = isCabin
            ? eye + along * Math.Min(3.0f, Math.Max(1.8f, size.Z * 0.32f))
            : eye + along * Math.Max(6f, halfLen * 2.2f);
        look.Y = eyeY;
        if (Math.Abs(along.X) > 0.5f)
            look.Z = center.Z;
        else
            look.X = center.X;

        // Cargo hold only — Engineering is also Flags.Hollow but is a room, not a C40 shaft.
        if (IsCargoVoidHollow(space))
            PlaceCargoHoldCamera(min, max, center, size, out eye, out look);
        else if (string.Equals(name, "BRIDGE", StringComparison.OrdinalIgnoreCase))
            PlaceBridgeCamera(min, max, center, out eye, out look);
        else if (IsStairwell(space))
            PlaceStairwellCamera(min, max, out eye, out look);

        _interiorEye = eye;
        _interiorTarget = look;
        SanitizeInteriorCamera(space);
    }

    private static bool IsCargoVoidHollow(CadEntity? space) =>
        space is not null
        && string.Equals(space.Name, "HOLD", StringComparison.OrdinalIgnoreCase);

    private static bool IsStairwell(CadEntity? space) =>
        space is not null
        && string.Equals(space.Name, "STAIRS_P", StringComparison.OrdinalIgnoreCase);

    /// <summary>DK-001 airtight passageway track (not sealed by OML).</summary>
    private static bool IsAirtightPassage(CadEntity? space)
    {
        var n = space?.Name ?? "";
        return n is "CORR_P" or "CORR_S" or "CROSSING" or "ACCESS" or "STAIRS_P" or "ELEV_S"
               || n.StartsWith("AIRLOCK", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// DK-001 plan legend: <b>blue</b> = shirt-sleeves passageway (CORR/CROSS/ACCESS);
    /// rooms muted; HOLD open bay (not a cube).
    /// </summary>
    private static Color PlanSpaceFill(CadEntity space)
    {
        if (IsAirtightPassage(space))
            return Color.FromArgb(240, 70, 140, 210); // blue shirt-sleeves tube
        if (IsCargoVoidHollow(space))
            return Color.FromArgb(210, 92, 78, 62); // HOLD — warm umber cargo bay (≠ ENG grey)
        // ENG atrium — cool steel-blue so red BH land on ENG|HOLD / ENG|cabin edges, not mid-grey soup.
        if (string.Equals(space.Name, "ENG", StringComparison.OrdinalIgnoreCase))
            return Color.FromArgb(220, 148, 168, 188);
        if (string.Equals(space.Name, "BRIDGE", StringComparison.OrdinalIgnoreCase))
            return Color.FromArgb(230, 210, 214, 200);
        return Color.FromArgb(210, 232, 228, 218); // compartment field
    }

    private static readonly Color PlanPassageBlue = Color.FromArgb(255, 40, 120, 200);
    private static readonly Color PlanBulkheadRed = Color.FromArgb(255, 200, 40, 40);

    /// <summary>High port-fore corner looking aft down the side aisle (look ray stays in-aisle, not into the pack).</summary>
    private static void PlaceCargoHoldCamera(
        Vector3 min, Vector3 max, Vector3 center, Vector3 size, out Vector3 eye, out Vector3 look)
    {
        var aisleX = min.X + 1.25f;
        eye = new Vector3(aisleX, min.Y + 8.25f, max.Z - 0.7f);
        // Keep look.X == eye.X so the ray runs parallel to the container flank.
        look = new Vector3(aisleX, min.Y + 1.4f, min.Z + 1.8f);
    }

    /// <summary>Aft-port corner looking bow-stbd so captains, pilots, console, and watch seats all read.</summary>
    private static void PlaceBridgeCamera(
        Vector3 min, Vector3 max, Vector3 center, out Vector3 eye, out Vector3 look)
    {
        var sizeZ = max.Z - min.Z;
        var sizeX = max.X - min.X;
        // Look down the aisle from just forward of the aft lockers.
        eye = new Vector3(center.X - sizeX * 0.08f, min.Y + 1.82f, min.Z + sizeZ * 0.23f);
        // Aim through captain band toward the pilot consoles (not the forward bulkhead).
        look = new Vector3(center.X + sizeX * 0.08f, min.Y + 1.12f, min.Z + sizeZ * 0.72f);
    }

    /// <summary>
    /// Lower landing looking up the forward-to-aft flight.  The stair core is
    /// narrow, so a centreline camera with a deliberate upward target is more
    /// useful than the generic corridor pose, which stares into a deck plate.
    /// </summary>
    private static void PlaceStairwellCamera(
        Vector3 min, Vector3 max, out Vector3 eye, out Vector3 look)
    {
        var cx = (min.X + max.X) * 0.5f;
        eye = new Vector3(cx, min.Y + 1.18f, max.Z - 0.78f);
        look = new Vector3(cx, min.Y + 3.15f, min.Z + 1.15f);
    }

    /// <summary>Keep the eye outside walls, deck, ceiling, and solid C40 boxes.</summary>
    private void SanitizeInteriorCamera(CadEntity? space)
    {
        if (space?.Points is not { Count: >= 3 } pts)
            return;

        BoundsOf(pts.Select(SvgCoords.FromArray).ToArray(), out var min, out var max);
        var size = max - min;
        var shortSide = Math.Min(size.X, size.Z);
        var isCabin = space.Name?.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase) == true
                      || space.Name?.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase) == true;
        var isAirlock = space.Name?.StartsWith("AIRLOCK_", StringComparison.OrdinalIgnoreCase) == true;
        var airlockReview = isAirlock && _airlockReviewPose;
        var airlockPort = space.Name?.EndsWith("_port", StringComparison.OrdinalIgnoreCase) == true;
        var airlockStageA = space.Name?.StartsWith("AIRLOCK_A_", StringComparison.OrdinalIgnoreCase) == true;
        // A stair camera is allowed to stand on the landing near the end of
        // the shaft.  The generic narrow-room margin would put it inside or
        // immediately behind the first tread and make the flight look like a
        // stack of plates.
        var wallClear = IsStairwell(space)
            ? 0.22f
            // Airlocks are intentionally narrow, but the inspection eye must
            // sit on the centreline.  The generic narrow-room margin put the
            // camera 640 mm off-centre in a 1.6 m chamber, turning the still
            // into a featureless side bulkhead.
            : isAirlock ? 0.20f
            // The C0n drawing gives each cabin a 1.92 m clear athwartship
            // envelope.  The generic compact-room margin (0.4 × short side)
            // would leave only 0.38 m of usable camera span and put the eye
            // against a side bulkhead, making the room render as one giant
            // grey wall.  A centered cabin review eye needs only the actual
            // wall/furnishing clearance.
            : isCabin ? 0.22f
            : shortSide < 2.8f ? Math.Min(0.95f, shortSide * 0.4f) : 0.55f;
        var floorClear = 0.35f;
        var ceilClear = 0.45f;
        var h = Math.Max(2.2f, space.Height);

        var eye = _interiorEye;
        if (airlockReview && airlockStageA)
        {
            // A is entered through D1 on the inboard side.  Allow the review
            // eye to stand in the adjacent passage, aligned with that real
            // aperture, so the outboard service wall is visible at a useful
            // scale instead of becoming a full-frame grey card.
            const float reviewStandOff = 1.75f;
            eye.X = airlockPort ? max.X + reviewStandOff : min.X - reviewStandOff;
            eye.Z = Math.Clamp(eye.Z, min.Z + 0.24f, max.Z - 0.24f);
        }
        else if (airlockReview)
        {
            // B is entered through D2 at the interstage end.  Keep the eye
            // outside that threshold in Z, with a slight lateral offset to
            // reveal the suit rack and service wall.
            eye.X = Math.Clamp(eye.X, min.X + wallClear, max.X - wallClear);
            eye.Z = max.Z + 1.75f;
        }
        else
        {
            eye.X = Math.Clamp(eye.X, min.X + wallClear, max.X - wallClear);
            // Cabin review cameras remain inside the pressure volume. The
            // previous fore-hatch exception placed the eye in the passageway,
            // where the closed boundary became a giant grey card instead of
            // showing the cabin fit-out.
            eye.Z = Math.Clamp(eye.Z, min.Z + wallClear, max.Z - wallClear);
        }
        eye.Y = Math.Clamp(eye.Y, min.Y + floorClear, min.Y + h - ceilClear);

        // Push out of any C40 AABB with a generous margin (cargo / catwalk views).
        if (IsCargoVoidHollow(space) || _interiorEnsemble == "catwalk-dk0"
            || (space.Name?.Contains("Cargo", StringComparison.OrdinalIgnoreCase) ?? false))
        {
            for (var iter = 0; iter < 4; iter++)
            {
                var moved = false;
                foreach (var box in _session.Document.Entities)
                {
                    if (box.Kind != "box" || box.Name?.StartsWith("C40", StringComparison.OrdinalIgnoreCase) != true)
                        continue;
                    if (box.Points is not { Count: >= 2 })
                        continue;
                    var c = SvgCoords.FromArray(box.Points[0]);
                    var he = SvgCoords.FromArray(box.Points[1]);
                    // A shirtsleeves walk uses the designed side aisle beside the
                    // cargo pack.  The inspection presets keep a larger presentation
                    // buffer, but the route itself must not be pushed into the hold wall.
                    var margin = _interiorEnsemble is "walk" or "walk-clean"
                        ? 0.35f
                        : 1.1f;
                    var bmin = c - new Vector3(Math.Abs(he.X) + margin, Math.Abs(he.Y) + margin, Math.Abs(he.Z) + margin);
                    var bmax = c + new Vector3(Math.Abs(he.X) + margin, Math.Abs(he.Y) + margin, Math.Abs(he.Z) + margin);
                    if (eye.X < bmin.X || eye.X > bmax.X || eye.Y < bmin.Y || eye.Y > bmax.Y || eye.Z < bmin.Z || eye.Z > bmax.Z)
                        continue;

                    // Prefer escaping upward / forward (fore of stack) / outboard into the aisle.
                    var up = bmax.Y + 0.2f - eye.Y;
                    var fore = bmax.Z + 0.2f - eye.Z; // toward bow (+Z)
                    var port = bmin.X - 0.2f - eye.X; // toward port (−X)
                    if (up >= fore && up >= Math.Abs(port))
                        eye.Y = bmax.Y + 0.25f;
                    else if (fore >= Math.Abs(port))
                        eye.Z = bmax.Z + 0.25f;
                    else
                        eye.X = port < 0 ? bmin.X - 0.25f : bmax.X + 0.25f;
                    moved = true;
                }

                eye.X = Math.Clamp(eye.X, min.X + wallClear, max.X - wallClear);
                eye.Z = Math.Clamp(eye.Z, min.Z + wallClear, max.Z - wallClear);
                eye.Y = Math.Clamp(eye.Y, min.Y + floorClear, min.Y + h - ceilClear);
                if (!moved)
                    break;
            }
        }

        // A review camera must never start inside a room-owned furnishing or
        // service box.  This matters most in compact rooms: the lounge storage
        // and media console occupy the centreline, while the upper-deck store
        // has a large spares module on the port/stbd review axes.  The old
        // wall-only clamp could legally place the eye inside those solids and
        // turn a room still into a flat colour card.  Move to the nearest valid
        // face of the offending box, then let the normal bounds clamp keep the
        // eye inside the pressure volume.
        if (!airlockReview)
            KeepInteriorCameraOutsideRoomBoxes(space, min, max, wallClear, floorClear, ceilClear, h, ref eye);

        _interiorEye = eye;

        var look = _interiorTarget;
        if (Vector3.DistanceSquared(eye, look) < 0.25f)
            look = eye + new Vector3(0f, 0f, 6f);
        // Keep look at standing height for corridors so we don't stare into ceiling wedges.
        if (shortSide < 3.5f && !IsCargoVoidHollow(space) && !IsStairwell(space) && !isCabin)
            look.Y = eye.Y;
        _interiorTarget = look;
    }

    private void KeepInteriorCameraOutsideRoomBoxes(
        CadEntity space,
        Vector3 min,
        Vector3 max,
        float wallClear,
        float floorClear,
        float ceilClear,
        float h,
        ref Vector3 eye)
    {
        var lower = new Vector3(
            min.X + wallClear,
            min.Y + floorClear,
            min.Z + wallClear);
        var upper = new Vector3(
            max.X - wallClear,
            min.Y + h - ceilClear,
            max.Z - wallClear);
        if (lower.X > upper.X || lower.Y > upper.Y || lower.Z > upper.Z)
            return;

        var boxes = _session.Document.Entities
            .Where(entity => entity.Kind == "box"
                             && entity.Name is { } name
                             && !name.StartsWith("outfit-hatch-", StringComparison.OrdinalIgnoreCase)
                             && (name.StartsWith("outfit-", StringComparison.OrdinalIgnoreCase)
                                 || name.StartsWith("sys-", StringComparison.OrdinalIgnoreCase)))
            .Where(entity => entity.Name!.StartsWith("outfit-", StringComparison.OrdinalIgnoreCase)
                ? IsInteriorBoxInScope(entity)
                : IsInteriorSystemInScope(entity))
            .Where(entity => entity.Points is { Count: >= 2 })
            .Select(entity =>
            {
                var center = SvgCoords.FromArray(entity.Points![0]);
                var half = SvgCoords.FromArray(entity.Points[1]);
                return (Min: center - new Vector3(MathF.Abs(half.X), MathF.Abs(half.Y), MathF.Abs(half.Z)),
                    Max: center + new Vector3(MathF.Abs(half.X), MathF.Abs(half.Y), MathF.Abs(half.Z)));
            })
            // Ignore marker-sized details; they cannot contain a standing eye
            // and should not perturb a useful inspection pose.
            .Where(box => box.Max.X - box.Min.X > 0.12f
                          && box.Max.Y - box.Min.Y > 0.12f
                          && box.Max.Z - box.Min.Z > 0.12f)
            .ToList();

        const float clearance = 0.08f;
        var currentEye = eye;
        for (var iteration = 0; iteration < 8; iteration++)
        {
            var hit = boxes.FirstOrDefault(box =>
                currentEye.X > box.Min.X - clearance && currentEye.X < box.Max.X + clearance
                && currentEye.Y > box.Min.Y - clearance && currentEye.Y < box.Max.Y + clearance
                && currentEye.Z > box.Min.Z - clearance && currentEye.Z < box.Max.Z + clearance);
            if (hit == default)
                break;

            var candidates = new[]
            {
                new Vector3(hit.Min.X - clearance, currentEye.Y, currentEye.Z),
                new Vector3(hit.Max.X + clearance, currentEye.Y, currentEye.Z),
                new Vector3(currentEye.X, currentEye.Y, hit.Min.Z - clearance),
                new Vector3(currentEye.X, currentEye.Y, hit.Max.Z + clearance),
                new Vector3(currentEye.X, hit.Min.Y - clearance, currentEye.Z),
                new Vector3(currentEye.X, hit.Max.Y + clearance, currentEye.Z),
            };

            var best = currentEye;
            var bestDistance = float.PositiveInfinity;
            foreach (var candidate in candidates)
            {
                var bounded = new Vector3(
                    Math.Clamp(candidate.X, lower.X, upper.X),
                    Math.Clamp(candidate.Y, lower.Y, upper.Y),
                    Math.Clamp(candidate.Z, lower.Z, upper.Z));
                if (PointInsideBox(bounded, hit.Min, hit.Max, clearance))
                    continue;

                var distance = Vector3.DistanceSquared(currentEye, bounded);
                if (distance < bestDistance)
                {
                    best = bounded;
                    bestDistance = distance;
                }
            }

            if (!float.IsFinite(bestDistance))
                break;
            currentEye = best;
        }

        eye = currentEye;
        eye.X = Math.Clamp(eye.X, lower.X, upper.X);
        eye.Y = Math.Clamp(eye.Y, lower.Y, upper.Y);
        eye.Z = Math.Clamp(eye.Z, lower.Z, upper.Z);
    }

    private static bool PointInsideBox(Vector3 point, Vector3 min, Vector3 max, float margin) =>
        point.X > min.X - margin && point.X < max.X + margin
        && point.Y > min.Y - margin && point.Y < max.Y + margin
        && point.Z > min.Z - margin && point.Z < max.Z + margin;

    private void PlaceInteriorAlongAxis(Vector3 eyeBase, Vector3 hintLook)
    {
        var eyeY = eyeBase.Y + 1.55f;
        _interiorEye = new Vector3(eyeBase.X, eyeY, eyeBase.Z);
        var look = new Vector3(hintLook.X, eyeY, hintLook.Z);
        if (Vector3.DistanceSquared(_interiorEye, look) < 0.4f)
            look = _interiorEye + new Vector3(0f, 0f, 8f);
        _interiorTarget = look;
        SanitizeInteriorCamera(_session.SelectedSpace);
    }

    public void DrawFrame(SilkFrame frame, float deltaSeconds)
    {
        _ = deltaSeconds;
        var screenWidth = Math.Max(1, frame.Width);
        var screenHeight = Math.Max(1, frame.Height);
        var aspect = screenWidth / (float)screenHeight;

        Vector3 eye;
        Vector3 target;
        Vector3 up;
        float fovDeg;
        if (_session.ViewMode == CalypsoViewMode.Plan)
        {
            // Deck plans use the drawing orientation: stern is left, bow is
            // right, and the port-side corridor/cabins sit at the bottom of
            // the sheet.  World +Z is bow and world -X is port, so looking
            // down from +Y with +X as screen-up gives the same orientation
            // as CAL-INT-DK0-001 / CAL-INT-DKP1-001.
            var focus = _session.PlanFocusSpaceId is { } focusId
                ? _session.Document.Entities.FirstOrDefault(e => e.Id == focusId)
                : null;
            var focusCenter = focus is { Points: { Count: >= 3 } }
                ? CalypsoSession.SpaceCentroid(focus)
                : Vector3.Zero;
            eye = new Vector3(focusCenter.X, 120f, focusCenter.Z);
            target = new Vector3(focusCenter.X, 0f, focusCenter.Z);
            up = Vector3.UnitX;
            fovDeg = 42f; // unused by the orthographic plan projection
        }
        else if (_session.ViewMode == CalypsoViewMode.Interior)
        {
            eye = _interiorEye;
            target = _interiorTarget;
            // A vertical inspection (engineering / inter-deck access) looks
            // along the world-up axis.  Using UnitY as the camera-up vector in
            // that case makes CreateLookAt degenerate and produces a black
            // frame.  Keep a stable ship-axis roll for those views.
            var interiorForward = target - eye;
            up = interiorForward.LengthSquared() > 0.0001f
                && MathF.Abs(Vector3.Dot(Vector3.Normalize(interiorForward), Vector3.UnitY)) > 0.92f
                ? Vector3.UnitZ
                : Vector3.UnitY;
            fovDeg = InteriorFovDegrees();
        }
        else
        {
            eye = _orbit.BuildEyePosition();
            target = _orbit.Target;
            up = Vector3.UnitY;
            fovDeg = _orbit.FieldOfViewDegrees;
        }

        var view = Matrix4x4.CreateLookAt(eye, target, up);
        var proj = _session.ViewMode == CalypsoViewMode.Plan
            ? CreatePlanProjection(aspect)
            : Matrix4x4.CreatePerspectiveFieldOfView(
                fovDeg * (MathF.PI / 180f), aspect, 0.2f, 800f);
        var mvp = view * proj;

        frame.Clear(SilkCadWorld.ToRgba(Background));
        _world.Begin();

        _openingsByDeck = _session.Document.Entities
            .Where(e => e.Kind == "opening")
            .GroupBy(e => e.Level)
            .ToDictionary(g => g.Key, g => g.ToList());

        var deckForSpaces = _session.DeckFilter;
        if (_session.ViewMode == CalypsoViewMode.Interior && _session.SelectedSpace is { } selected)
            deckForSpaces = selected.Level;

        HashSet<int>? deckForWalls = null;
        if (deckForSpaces is { } d)
        {
            deckForWalls = new HashSet<int> { d };
            if (_session.ViewMode == CalypsoViewMode.Interior && IsCargoVoidHollow(_session.SelectedSpace))
            {
                deckForWalls.Add(d - 1);
                deckForWalls.Add(d + 1);
            }
        }

        if (_session.ViewMode != CalypsoViewMode.Interior)
            DrawGrid();

        var cutaway = _session.WireMeshMode == CalypsoWireMeshMode.CutawayPartial;
        var solidOrbit = _session.ViewMode == CalypsoViewMode.Orbit &&
                         _session.WireMeshMode == CalypsoWireMeshMode.None;
        SyncCutPlane(cutaway);
        GetCutPlane(cutaway, out var frameCutPt, out var frameCutN);
        if (cutaway)
            DrawCutFaceCue();

        // Hull shell: semantic PressureHullShell / OML ownership — not a parallel layer flag.
        // Functional exterior systems share the exterior draw path, but must remain visible
        // when the OML shell is hidden for structure/fitout inspection.
        var pressureHullVisible = _session.Visibility.IsEffectivelyVisible(Model.ShipHierarchyIds.PressureHullShell)
                                   && (_session.VisualLayers & CalypsoVisualLayers.HullShell) != 0;
        if ((_session.ViewMode == CalypsoViewMode.Orbit || cutaway)
            && pressureHullVisible
            && !IsDedicatedInteriorReviewStyle())
        {
            if (_session.WireMeshMode == CalypsoWireMeshMode.Wire)
                DrawExteriorShellWire(cutaway && !solidOrbit, frameCutPt, frameCutN);
            else
                DrawExteriorShell(cutaway && !solidOrbit, frameCutPt, frameCutN);
        }

        // Hierarchy visibility is the sole physical-object gate.
        foreach (var entity in _session.Document.Entities)
        {
            if (!_session.Visibility.IsEntityEffectivelyVisible(entity.Id))
                continue;

            // DeckFilter is a physical scope, not just a HUD selection.  Keep
            // plan/interior views from drawing another deck's compartment
            // envelope over the active one.  ENG/HOLD are the deliberate
            // exception: they are single deck-independent pressure volumes.
            if (!IsEntityInDeckScope(entity, deckForSpaces, deckForWalls))
                continue;

            // A focused cabin plan is a drawing-comparison sheet, not a
            // whole-ship visibility preset.  The normal deck plan still shows
            // every compartment; the focused sheet intentionally contains
            // only the cabin row, its two longitudinal passage references,
            // the fore crossing, and the associated hatch symbols.  This is
            // what keeps the 1.92 x 7.20 clear cells legible at inspection
            // scale instead of burying them under ENG/HOLD and deck systems.
            if (_session.ViewMode == CalypsoViewMode.Plan
                && _session.PlanFocusSpaceId is not null
                && !IsPlanDrawingReviewEntityVisible(entity))
                continue;

            // The hierarchy answers whether an object is available; the
            // visual-layer preset answers whether it belongs in this view.
            // Interior presets intentionally omit ship steel and exterior
            // systems, otherwise a valid room camera is immediately filled by
            // a distant frame/BH or an OML-mounted system box.
            if (!IsVisualLayerVisible(entity))
                continue;

            // Exterior solids/meshes already drawn above — skip duplicate when the shell path
            // is active. If the shell is hidden, let functional system boxes fall through so
            // engine/radiator/collar inspection views do not lose the hardware.
            if ((_session.ViewMode == CalypsoViewMode.Orbit || cutaway)
                && pressureHullVisible
                && CalypsoExterior.IsExteriorDrawable(entity))
                continue;

            switch (entity.Kind)
            {
                    case "space":
                        DrawSpace(entity);
                        break;
                    case "wall":
                        // Dedicated room stills already draw the selected
                        // compartment boundary as a thin inspection cue.  A
                        // second full wall entity would turn that cutaway into
                        // an opaque slab (especially in ENG and the cabins).
                        // Keep physical walls in the live viewer, orbit, wire,
                        // and ordinary interior modes.
                        if (IsDedicatedInteriorReviewStyle())
                            break;
                        DrawWall(entity);
                        break;
                    case "opening":
                        // Interior: only doors that touch the active / ensemble spaces (not every deck door).
                        if (_session.ViewMode == CalypsoViewMode.Interior)
                        {
                            // External closures are mounted at the OML.  The
                            // interior hold/bridge view must not invent a
                            // second door slab or a bar across the clear.
                            if (IsExternalAccessOpening(entity))
                                break;
                            // Ramp geometry is owned by the hold solid pass — skip here (reads as floating planks).
                            if (string.Equals(entity.OpeningType, "ramp", StringComparison.OrdinalIgnoreCase))
                                break;
                            // A stairwell opening is horizontal deck geometry;
                            // its guard/coaming and stair assembly carry the
                            // visible edge.  A door-frame primitive here would
                            // stand upright across the shaft.
                            if (string.Equals(entity.OpeningType, "vertical-stairwell", StringComparison.OrdinalIgnoreCase))
                                break;
                            if (OpeningTouchesVisibleInterior(entity))
                            {
                                // Narrow halls: open doorways stay clean so a
                                // jamb/lintel cannot read as a floating bar in
                                // the walking path.  A closed airlock barrier
                                // is different: it is the pressure boundary
                                // and must remain visible in an airlock review.
                                var airlockBarrier = entity.Name is "D1-P" or "D1-S"
                                    or "D2-P" or "D2-S" or "D3-P" or "D3-S";
                                var closedAirlockBarrier = airlockBarrier
                                    && ShipCad.GetLeafState(entity) == ShipLeafState.Closed;
                                if (IsNarrowInteriorSpace() && !closedAirlockBarrier)
                                    break;
                                if (!OpeningOccludesInteriorCamera(entity))
                                    DrawOpeningFrame(entity);
                            }
                        }
                        else if (_session.ViewMode == CalypsoViewMode.Plan)
                        {
                            if (deckForSpaces is null || entity.Level == deckForSpaces)
                                DrawOpeningPlanSymbol(entity);
                        }
                        else if (IsExternalAccessOpening(entity))
                            DrawExternalAccessFrame(entity);
                        else if (string.Equals(entity.OpeningType, "ramp", StringComparison.OrdinalIgnoreCase)
                                 || (entity.Name?.Contains("Armored", StringComparison.OrdinalIgnoreCase) ?? false))
                            DrawOpeningFrame(entity);
                        break;
                    case "box":
                        // Portal jambs and headers are valid CAD structure,
                        // but they are not furnishings and must not appear as
                        // free-standing bars in a shirtsleeves interior view.
                        // Keep them available in orbit, wire, and structural
                        // inspection presets where their load path is the
                        // subject of the render.
                        if (_session.ViewMode == CalypsoViewMode.Interior
                            && _session.WireMeshMode == CalypsoWireMeshMode.None
                            && IsInteriorPortalFrameDetail(entity))
                            break;
                        if (cutaway
                            && _session.ViewMode == CalypsoViewMode.Orbit
                            && entity.Name is { } hatchBox
                            && hatchBox.StartsWith("outfit-hatch-", StringComparison.OrdinalIgnoreCase))
                            break;
                        // The clean passage closing shot is intended to validate the
                        // walkable envelope.  Keep fit-out/primary-structure boxes out
                        // of this presentation view; they remain available in orbit,
                        // cutaway, and the ordinary interior inspection modes.
                        if (_session.ViewMode == CalypsoViewMode.Interior
                            && _interiorEnsemble is "catwalk-clean" or "walk-clean"
                            && IsStructureBox(entity))
                            break;
                        // Dedicated room stills are inspection cutaways.  The
                        // live interior viewer keeps these structural members,
                        // but a full-span BH/deck-seat box has no place in a
                        // shirtsleeves room image and can cover the actual
                        // fit-out from a perfectly valid camera pose.
                        if (IsDedicatedInteriorReviewStyle()
                            && IsReviewStructuralClutter(entity))
                            break;
                        // Dedicated stills are single-compartment reviews.
                        // Do not let a legacy Deck=0 box, a neighboring
                        // catwalk, or an unrelated utility record leak into
                        // the selected room just because its physical deck
                        // field is broad or stale.
                        if (IsDedicatedInteriorReviewStyle()
                            && !IsDedicatedReviewFitoutBox(entity))
                            break;
                        // The elevator-car shell is a generated fit-out
                        // assembly, not a room wall.  The dedicated car still
                        // keeps its floor and redraws the shell as an outline
                        // below; drawing the side/rear/ceiling boxes here
                        // would put the camera inside opaque plates.
                        if (_interiorEnsemble == "elevator-review"
                            && IsElevatorReviewBlockingPart(entity))
                            break;
                        // Engines are external components.  Their mounting
                        // blocks belong in orbit/structure inspection, not in
                        // the shirtsleeves engineering-volume still.
                        if (_interiorEnsemble == "engineering-review"
                            && IsEngineeringExternalMount(entity))
                            break;
                        // Interior corridors: distant frame webs read as floating orange bars — keep local structure only.
                        if (_session.ViewMode == CalypsoViewMode.Interior
                            && IsStructureBox(entity)
                            && !StructureTouchesSelectedInterior(entity))
                            break;
                        // Narrow halls: full web plates read as floating pillars in the walk path.
                        if (_session.ViewMode == CalypsoViewMode.Interior
                            && IsNarrowInteriorSpace()
                            && IsStructureWebPlate(entity))
                            break;
                        if (_session.ViewMode == CalypsoViewMode.Interior
                            && entity.Name?.StartsWith("outfit-AIRLOCK_", StringComparison.OrdinalIgnoreCase) == true
                            && entity.Name.EndsWith("-leaf", StringComparison.OrdinalIgnoreCase))
                        {
                            // Hatch leaves are already drawn from the live
                            // D1/D2/D3 opening records.  The outfit marker is
                            // retained in CAD for installation/acceptance, but
                            // drawing it a second time makes the leaf appear
                            // detached from the pressure boundary.
                            break;
                        }
                        DrawSolidBox(entity);
                        break;
                    case "sphere":
                    case "cylinder":
                    case "cone":
                    case "wedge":
                        // Dedicated room stills are scoped to the selected
                        // compartment's named fit-out. Primitive exterior
                        // records do not carry the same ownership metadata as
                        // boxes and would otherwise leak a distant dais or
                        // service component into a cabin/engineering review.
                        if (IsDedicatedInteriorReviewStyle())
                            break;
                        if (_session.WireMeshMode == CalypsoWireMeshMode.Wire)
                            CalypsoExterior.DrawWireOne(_world, entity);
                        else if (cutaway)
                            CalypsoExterior.DrawOne(_world, entity, frameCutPt, frameCutN);
                        else
                            CalypsoExterior.DrawOne(_world, entity);
                        break;
                    case "mesh":
                        // Hull shell meshes OR polygonal structure plates (heavy bulkheads).
                        // The closing walkthrough shot is a shirtsleeves presentation of
                        // the corridor, not a structural inspection view.  Bulkhead solids
                        // remain available in orbit/cutaway and in the ordinary interior
                        // presets; suppress them here so their lintels do not dominate the
                        // camera while the already-validated portal remains readable.
                        if (_interiorEnsemble is "catwalk-clean" or "walk-clean"
                            && StructureInspectionPalette.IsHeavyBulkhead(entity))
                            break;
                        if (IsDedicatedInteriorReviewStyle()
                            && IsReviewStructuralClutter(entity))
                            break;
                        if (IsStructureMesh(entity))
                        {
                            if (_session.ViewMode == CalypsoViewMode.Interior
                                && !StructureTouchesSelectedInterior(entity))
                                break;
                            DrawStructureMesh(entity, cutaway, frameCutPt, frameCutN);
                        }
                        else if (_session.ViewMode == CalypsoViewMode.Interior
                                 && (CalypsoExterior.IsExteriorDrawable(entity)
                                     || string.Equals(entity.Name, "int-iml-hull", StringComparison.OrdinalIgnoreCase)))
                        {
                            // Interior review cameras live inside the pressure
                            // volume.  Do not draw either hull skin into the
                            // room shot: the room perimeter and hatch boundaries
                            // are the review geometry here, while OML/IML remain
                            // available in orbit and cutaway views.
                            break;
                        }
                        else if (_session.Visibility.IsEffectivelyVisible(Model.ShipHierarchyIds.PressureHullShell))
                        {
                            if (_session.WireMeshMode == CalypsoWireMeshMode.Wire)
                                CalypsoExterior.DrawWireOne(_world, entity);
                            else if (cutaway)
                                CalypsoExterior.DrawOne(_world, entity, frameCutPt, frameCutN);
                            else
                                CalypsoExterior.DrawOne(_world, entity);
                        }

                        break;
            }
        }

        if (_interiorEnsemble == "elevator-review")
            DrawElevatorReviewCar();

        // Highlight shirt-sleeves cutouts in frame/BH webs (wire + cutaway structure reads).
        if (_session.Visibility.IsEffectivelyVisible(Model.ShipHierarchyIds.ClearanceVolumes)
            && (_session.WireMeshMode is CalypsoWireMeshMode.CutawayPartial or CalypsoWireMeshMode.Wire)
            && (_session.ViewMode == CalypsoViewMode.Orbit
                || _session.ViewMode == CalypsoViewMode.Interior))
            DrawPassagewayCutoutHighlights();

        // OML edge guide is hierarchy reference `ref-oml-edge-guide` (not a parallel toggle).
        if (_session.ViewMode == CalypsoViewMode.Orbit
            && _session.Visibility.IsEffectivelyVisible("ref-oml-edge-guide")
            && !_session.Visibility.IsEffectivelyVisible(Model.ShipHierarchyIds.PressureHullShell))
            CalypsoExterior.DrawOmlWireGuide(_world, _session.Document);

        if (_session.ViewMode == CalypsoViewMode.Plan)
        {
            if (_session.PlanFocusSpaceId is null)
                DrawPlanBulkheadStations();
            DrawPlanCabinDrawingReferences();
        }

        if (_session.ViewMode == CalypsoViewMode.Interior && _session.SelectedHook is { Position: { } hp } && hp.Length >= 3)
            DrawHookMarker(SvgCoords.FromArray(hp));

        _world.Flush(frame, mvp);

        if (_session.ShowWalkthroughHud)
            CalypsoWalkthroughHud.Draw(frame, _session, eye, target);

        var spaceName = _session.SelectedSpace?.Name ?? "(none)";
        var hookTag = _session.SelectedHook?.Tag ?? "(no-hook)";
        var wire = _session.WireMeshMode.ToString();
        var cutHint = _session.WireMeshMode == CalypsoWireMeshMode.CutawayPartial
            ? $" | cut={(_session.CutPlaneLongitudinal ? "long" : "beam")}@{_session.CutPlaneOffset:0.0}m"
            : "";
        frame.SetTitle(
            $"Calypso CAD — {_session.ViewMode} | {wire}{cutHint} | {_session.StatusText} | {spaceName}/{hookTag}");
    }

    private Matrix4x4 CreatePlanProjection(float aspect)
    {
        // In drawing orientation the vertical screen axis is beam (world X)
        // and the horizontal screen axis is length (world Z).  Fit the full
        // 69 m ship length on a measured sheet without wasting most of the
        // frame on the old bow-up portrait window.
        var halfSheetHeight = _session.PlanFocusSpaceId is not null
            ? 6.75f
            : MathF.Max(18.5f, 36.5f / Math.Max(0.1f, aspect));
        var halfSheetWidth = halfSheetHeight * Math.Max(0.1f, aspect);
        return Matrix4x4.CreateOrthographicOffCenter(
            -halfSheetWidth,
            halfSheetWidth,
            -halfSheetHeight,
            halfSheetHeight,
            0.1f,
            400f);
    }

    private void DrawPlanCabinDrawingReferences()
    {
        if (_session.DeckFilter is not (0 or 1))
            return;

        var prefix = _session.DeckFilter == 0 ? "CREW_" : "PAX_";
        foreach (var cabin in _session.Spaces
                     .Where(s => s.Level == _session.DeckFilter
                                 && s.Name?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) == true)
                     .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (cabin.Points is not { Count: >= 3 })
                continue;

            var ring = cabin.Points.Select(SvgCoords.FromArray).ToArray();
            BoundsOf(ring, out var min, out var max);
            var floor = min.Y + 0.10f;
            var selected = cabin.Id == _session.PlanFocusSpaceId;

            // The emitted space ring is the 1.92 m × 7.2 m finished-clear
            // cell.  The module line is the drawing's 2.0 m envelope (walls
            // included), so the two witness rectangles cannot be confused.
            DrawPlanRect(min.X, min.Z, max.X, max.Z, floor, DrawingClear, selected);
            const float wallHalf = 0.04f;
            DrawPlanRect(
                min.X - wallHalf,
                min.Z - wallHalf,
                max.X + wallHalf,
                max.Z + wallHalf,
                floor + 0.01f,
                DrawingModule,
                selected);

            // Fore/bow is +Z in the CAD model.  Use the emitted opening
            // footprint for the witness, rather than a proportional shortcut:
            // the C0n drawing calls out a 1.00 m clear hatch on each cell.
            var hatch = _session.Document.Entities.FirstOrDefault(e =>
                e.Kind == "opening"
                && e.Properties is not null
                && e.Properties.TryGetValue("connects", out var connects)
                && connects.ValueKind == System.Text.Json.JsonValueKind.Array
                && connects.EnumerateArray().Any(item =>
                    string.Equals(item.GetString(), cabin.Name, StringComparison.OrdinalIgnoreCase)));
            if (hatch?.Footprint is { Count: >= 3 } hatchFootprint)
            {
                var hatchRing = hatchFootprint.Select(SvgCoords.FromArray).ToArray();
                BoundsOf(hatchRing, out var hatchMin, out var hatchMax);
                DrawPlanRect(
                    hatchMin.X,
                    hatchMin.Z,
                    hatchMax.X,
                    hatchMax.Z,
                    floor + 0.02f,
                    AccentCyan,
                    selected);
            }
        }
    }

    private static Vector3[] SimplifyBoundaryRing(Vector3[] ring)
    {
        if (ring.Length < 4)
            return ring;

        var kept = new List<Vector3>(ring.Length);
        const float crossTolerance = 1e-4f;
        const float duplicateTolerance = 1e-4f;
        for (var i = 0; i < ring.Length; i++)
        {
            var previous = ring[(i + ring.Length - 1) % ring.Length];
            var current = ring[i];
            var next = ring[(i + 1) % ring.Length];
            var incoming = new Vector2(current.X - previous.X, current.Z - previous.Z);
            var outgoing = new Vector2(next.X - current.X, next.Z - current.Z);
            var incomingLength = incoming.Length();
            var outgoingLength = outgoing.Length();

            if (incomingLength < duplicateTolerance)
                continue;

            var cross = incoming.X * outgoing.Y - incoming.Y * outgoing.X;
            var dot = incoming.X * outgoing.X + incoming.Y * outgoing.Y;
            var collinear = outgoingLength >= duplicateTolerance
                            && MathF.Abs(cross) <= crossTolerance * incomingLength * outgoingLength
                            && dot > 0f;
            if (!collinear)
                kept.Add(current);
        }

        return kept.Count >= 3 ? kept.ToArray() : ring;
    }

    private void DrawPlanRect(float x0, float z0, float x1, float z1, float y, Color color, bool selected)
    {
        var a = new Vector3(x0, y, z0);
        var b = new Vector3(x1, y, z0);
        var c = new Vector3(x1, y, z1);
        var d = new Vector3(x0, y, z1);
        _ = selected;
        _world.DrawLine(a, b, color);
        _world.DrawLine(b, c, color);
        _world.DrawLine(c, d, color);
        _world.DrawLine(d, a, color);
    }

    private bool IsPlanDrawingReviewEntityVisible(CadEntity entity)
    {
        if (_session.PlanFocusSpaceId is null)
            return true;

        var deck = _session.DeckFilter;
        if (deck is not (0 or 1))
            return false;

        var cabinPrefix = deck == 0 ? "CREW_" : "PAX_";
        var name = entity.Name ?? string.Empty;

        if (string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
        {
            return name.StartsWith(cabinPrefix, StringComparison.OrdinalIgnoreCase)
                   || name is "CORR_P" or "CORR_S" or "CROSSING";
        }

        if (string.Equals(entity.Kind, "wall", StringComparison.OrdinalIgnoreCase))
        {
            if (name.StartsWith($"w-{cabinPrefix}", StringComparison.OrdinalIgnoreCase))
                return true;

            // Shared wall records carry the adjacent compartment names rather
            // than a single room owner.  Keep only the cabin-row boundaries.
            return name.StartsWith("shared-compartment-wall", StringComparison.OrdinalIgnoreCase)
                   && name.Contains(cabinPrefix, StringComparison.OrdinalIgnoreCase);
        }

        if (string.Equals(entity.Kind, "opening", StringComparison.OrdinalIgnoreCase))
        {
            if (entity.Level != deck)
                return false;

            if (entity.Properties is not null
                && entity.Properties.TryGetValue("connects", out var connects)
                && connects.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                foreach (var item in connects.EnumerateArray())
                {
                    var connected = item.GetString();
                    if (connected is not null
                        && (connected.StartsWith(cabinPrefix, StringComparison.OrdinalIgnoreCase)
                            || connected is "CORR_P" or "CORR_S" or "CROSSING"))
                        return true;
                }
            }

            return name.StartsWith(deck == 0 ? "CREW" : "PAX", StringComparison.OrdinalIgnoreCase);
        }

        // Furniture, cargo, structure and hull surfaces are deliberately
        // absent from a measured compartment plan.  They have their own
        // inspection renders and would only obscure the drawing footprint.
        return false;
    }

    private void DrawGrid()
    {
        const float extent = 40f;
        const float step = 2f;
        for (float o = -extent; o <= extent; o += step)
        {
            var major = Math.Abs(o) < 0.01f || Math.Abs(o % 10f) < 0.01f;
            var c = major ? GridMajor : GridMinor;
            _world.DrawLine(new Vector3(-extent, 0.01f, o), new Vector3(extent, 0.01f, o), c);
            _world.DrawLine(new Vector3(o, 0.01f, -extent), new Vector3(o, 0.01f, extent), c);
        }
    }

    private void DrawExteriorShell(bool cutaway, Vector3 frameCutPt, Vector3 frameCutN)
    {
        if (cutaway)
            CalypsoExterior.Draw(_world, _session.Document, frameCutPt, frameCutN);
        else
            CalypsoExterior.Draw(_world, _session.Document);
    }

    private void DrawExteriorShellWire(bool cutaway, Vector3 frameCutPt, Vector3 frameCutN)
    {
        if (cutaway)
            CalypsoExterior.DrawWire(_world, _session.Document, frameCutPt, frameCutN);
        else
            CalypsoExterior.DrawWire(_world, _session.Document);
    }

    private void DrawSpace(CadEntity space)
    {
        if (space.Points is not { Count: >= 3 } pts)
            return;
        // Hierarchy already gated the entity; draw finish + perimeter from space data.
        var showFinish = true;
        var showSpacePartitions = true;

        var selected = space.Id == _session.SelectedSpaceId;
        var interior = _session.ViewMode == CalypsoViewMode.Interior;
        var wire = _session.WireMeshMode == CalypsoWireMeshMode.Wire;
        var cutaway = _session.WireMeshMode == CalypsoWireMeshMode.CutawayPartial;
        GetCutPlane(cutaway, out var cutPt, out var cutN);

        var floorMat = _session.ResolveShapeMaterial(space.FloorShapeId ?? space.ShapeId, DeckPlate);
        // Interior: force industrial deck/lining so zone CAD colors don't paint Mondrian fields.
        var floorColor = interior
            ? ShadeColor(DeckPlate, 0.75f, 0.15f, Vector3.UnitY, LightDir)
            : ShadeColor(floorMat.color, floorMat.roughness, floorMat.metalness, Vector3.UnitY, LightDir);
        if (selected && !interior)
            floorColor = Color.FromArgb(255, Math.Min(255, floorColor.R + 30), Math.Min(255, floorColor.G + 30), Math.Min(255, floorColor.B + 18));

        var ring = SimplifyBoundaryRing(pts.Select(SvgCoords.FromArray).ToArray());
        BoundsOf(ring, out var min, out var max);
        var center = (min + max) * 0.5f;
        var size = max - min;
        var h = Math.Max(0.5f, space.Height);
        var vaulted = IsVaultedSpace(space);
        // HOLD and ENG are continuous multi-deck volumes.  Their boundary is
        // the full declared height; do not turn either one into a stack of
        // per-deck room caps in the interior renderer.
        var fullHeightVolume = IsCargoVoidHollow(space)
                               || string.Equals(space.Name, "ENG", StringComparison.OrdinalIgnoreCase);
        var encloseH = fullHeightVolume ? h : Math.Min(h, 3.6f);

        _openingsByDeck.TryGetValue(space.Level, out var deckOpenings);
        // Only openings that connect to THIS space — otherwise one long hallway wall is carved away by every nearby door.
        List<CadEntity>? openings = null;
        if (deckOpenings is { Count: > 0 })
        {
            openings = deckOpenings.Where(o => OpeningConnectsToSpace(o, space.Name)).ToList();
            if (openings.Count == 0)
                openings = null;
        }

        // HOLD is one continuous pressure volume, so its perimeter must account
        // for the hatch interfaces on all three deck levels, not just DK0.
        // Keep the deck-scoped list above for ordinary room outlines, but pass
        // the complete HOLD hatch set to the full-height cargo renderer.
        List<CadEntity>? hollowOpenings = openings;
        if (IsCargoVoidHollow(space))
        {
            hollowOpenings = _session.Document.Entities
                .Where(e => e.Kind == "opening" && OpeningConnectsToSpace(e, space.Name))
                .ToList();
            if (hollowOpenings.Count == 0)
                hollowOpenings = null;
        }

        var showOutline = interior
            ? (wire || cutaway)
            : (_session.ViewMode == CalypsoViewMode.Plan || wire || cutaway);
        if (showOutline)
        {
            for (var i = 0; i < ring.Length; i++)
            {
                var a = ring[i];
                var b = ring[(i + 1) % ring.Length];
                if (openings is { Count: > 0 } && SegmentIntersectsOpening(a, b, openings))
                    continue;
                var mid = (a + b) * 0.5f;
                if (cutaway && CulledByCutPlane(mid, cutPt, cutN))
                    continue;
                var edge = interior ? Bulkhead : floorMat.color;
                _world.DrawLine(a + new Vector3(0, 0.04f, 0), b + new Vector3(0, 0.04f, 0), edge);
                if (interior && selected)
                    _world.DrawLine(a + new Vector3(0, h, 0), b + new Vector3(0, h, 0), Bulkhead);
            }
        }

        // STAIRS_P is an open vertical shaft.  Do not put the generic room
        // floor or ceiling back into it; the generated landing/tread solids,
        // full-height boundary walls, and deck-plate structural cuts are the
        // authoritative enclosure.
        if (IsStairwell(space))
        {
            if (interior && !InteriorSpaceVisible(space, selected))
                return;
            return;
        }

        // HOLD: open cargo bay — never a solid yellow cube (Orbit solid used to fall through to fill).
        if (IsCargoVoidHollow(space))
        {
            if (!showFinish && !showSpacePartitions)
                return;
            if (interior && !InteriorSpaceVisible(space, selected))
                return;
            if (wire)
            {
                // The space outline above is the wireframe reference.  Do not
                // put a floor slab back into the cargo void just because HOLD
                // is a continuous volume.
                DrawHollowShaft(ring, min, max, center, size, h, hollowOpenings, cutaway, cutPt, cutN);
                return;
            }
            if (_session.ViewMode == CalypsoViewMode.Plan)
            {
                if (showFinish)
                    DrawPolygonFloor(ring, min, max, min.Y + 0.03f, PlanSpaceFill(space), tile: 1.2f);
                return;
            }

            // Orbit: floor footprint only — C40/Outfit carry the cargo; no wall slab “amber brick”.
            if (!interior)
            {
                if (showFinish)
                {
                    var holdDeck = ShadeColor(Color.FromArgb(255, 52, 56, 62), 0.65f, 0.2f, Vector3.UnitY, LightDir);
                    DrawPolygonFloor(ring, min, max, min.Y + 0.04f, holdDeck, tile: 1.4f);
                }

                return;
            }

            if (showFinish || showSpacePartitions)
                DrawHollowShaft(ring, min, max, center, size, h, hollowOpenings, cutaway, cutPt, cutN);
            return;
        }

        if (wire)
            return;

        if (!showFinish)
            goto skipFinish;

        if (interior && !InteriorSpaceVisible(space, selected))
            return;

        if (!cutaway || !CulledByCutPlane(center, cutPt, cutN) || IsAirtightPassage(space))
        {
            if (_session.ViewMode == CalypsoViewMode.Plan)
            {
                DrawPolygonFloor(ring, min, max, min.Y + 0.03f, PlanSpaceFill(space), tile: 0.85f);
            }
            else if (cutaway && !interior)
            {
                // Cutaway orbit: footprint polygon only — AABB slabs poke through bow chamfer.
                var muted = IsAirtightPassage(space)
                    ? Color.FromArgb(140, 160, 185, 205)
                    : Color.FromArgb(88, DeckPlate.R, DeckPlate.G, DeckPlate.B);
                DrawPolygonFloor(ring, min, max, min.Y + 0.03f, muted, tile: 1.1f);
            }
            else if (interior)
            {
                var deck = ShadeColor(Color.FromArgb(255, 72, 76, 82), 0.65f, 0.12f, Vector3.UnitY, LightDir);
                DrawPolygonFloor(ring, min, max, min.Y + 0.04f, deck, tile: 1.05f);
            }
            // Solid orbit: no open room floors — closed shell carries the silhouette.
        }

        skipFinish:
        // Orbit cutaway: shirt-sleeves passageway as a HOLLOW tube (walls only).
        // Cut-plane cull opens the near face so it reads as a corridor, not a solid gray bar.
        // Seal is the partition walls — never OML. No ceiling slab (that made CORR look like a brick).
        if (!interior && cutaway && showSpacePartitions && IsAirtightPassage(space))
        {
            var tubeH = Math.Min(h, 3.2f);
            DrawPerimeterBulkheads(ring, tubeH, openings, cutaway: true, cutPt, cutN);
        }

        if (interior && showSpacePartitions && !(space.Name=="HOLD" && space.MeshVertices is {Count:>0}))
        {
            if (showFinish)
            {
                if (IsDedicatedInteriorReviewStyle())
                    DrawInteriorReviewOverhead(ring, h, cutaway, cutPt, cutN);
                else if (vaulted)
                    DrawVaultedLoungeCeiling(space, ring, min, max, cutaway, cutPt, cutN);
                else
                    DrawCeilingAndLightStrip(center, size, encloseH, cutaway, cutPt, cutN);
            }

            if (IsDedicatedInteriorReviewStyle())
                DrawInteriorReviewBoundary(ring, encloseH, cutaway, cutPt, cutN);
            else if (vaulted)
                DrawVaultedPerimeterBulkheads(space, ring, openings, cutaway, cutPt, cutN);
            else
                DrawPerimeterBulkheads(ring, encloseH, openings, cutaway, cutPt, cutN);
            if (showFinish && InteriorSpaceVisible(space, selected))
                DrawCompartmentProps(space, center, size, min, max, encloseH);
        }
    }

    private bool IsNarrowInteriorSpace()
    {
        var space = _session.SelectedSpace;
        if (space?.Points is not { Count: >= 3 } pts)
            return false;
        BoundsOf(pts.Select(SvgCoords.FromArray).ToArray(), out var min, out var max);
        return Math.Min(max.X - min.X, max.Z - min.Z) < 2.8f;
    }

    private bool IsDedicatedInteriorReviewStyle() =>
        _session.ViewMode == CalypsoViewMode.Interior
        && (_interiorEnsemble is "cabin-review"
            or "engineering-review"
            or "elevator-review"
            or "stairs-review");

    private static bool IsReviewStructuralClutter(CadEntity entity)
    {
        // Do not use size heuristics here.  A large real stair landing or
        // elevator car part is still useful; semantic structure ownership is
        // the stable boundary for these presentation-only cutaways.
        return IsStructureBox(entity) || IsStructureMesh(entity);
    }

    private bool IsDedicatedReviewFitoutBox(CadEntity entity)
    {
        var name = entity.Name ?? string.Empty;
        if (_interiorEnsemble == "cabin-review")
        {
            var room = _session.SelectedSpace?.Name;
            return room is not null
                   && name.StartsWith($"outfit-{room}-", StringComparison.OrdinalIgnoreCase);
        }

        if (_interiorEnsemble == "engineering-review")
        {
            if (name.StartsWith("outfit-ENG-", StringComparison.OrdinalIgnoreCase))
                return true;
            return name.StartsWith("sys-", StringComparison.OrdinalIgnoreCase)
                   && _session.SelectedSpace is { } eng
                   && BoxOccupiesSpace(entity, eng);
        }

        if (_interiorEnsemble == "elevator-review")
            return name.StartsWith("outfit-ELEV_S-", StringComparison.OrdinalIgnoreCase);

        // Stairs are intentionally a structural assembly review, so their
        // named fit-out gate is not applied here.
        return _interiorEnsemble == "stairs-review";
    }

    private static bool IsElevatorReviewCarPart(CadEntity entity)
    {
        var name = entity.Name ?? string.Empty;
        return name.StartsWith("outfit-ELEV_S-car-", StringComparison.OrdinalIgnoreCase)
               && !string.Equals(name, "outfit-ELEV_S-car-floor", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsElevatorReviewBlockingPart(CadEntity entity)
    {
        var name = entity.Name ?? string.Empty;
        return IsElevatorReviewCarPart(entity)
               || string.Equals(name, "outfit-ELEV_S-door-leaf-d0", StringComparison.OrdinalIgnoreCase)
               || string.Equals(name, "outfit-ELEV_S-door-leaf-port-d0", StringComparison.OrdinalIgnoreCase)
               || string.Equals(name, "outfit-ELEV_S-door-leaf-stbd-d0", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsEngineeringExternalMount(CadEntity entity)
    {
        var name = entity.Name ?? string.Empty;
        return name.StartsWith("sys-engine-mount-", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("sys-main-engine-", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("sys-ftl-", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("ftl-", StringComparison.OrdinalIgnoreCase)
               || name.Contains("nacelle", StringComparison.OrdinalIgnoreCase);
    }

    private bool OpeningOccludesInteriorCamera(CadEntity opening)
    {
        if (_session.ViewMode != CalypsoViewMode.Interior)
            return false;
        if (_airlockReviewPose
            && _session.SelectedSpace?.Name is { } selected
            && selected.StartsWith("AIRLOCK_", StringComparison.OrdinalIgnoreCase))
        {
            var port = selected.EndsWith("_port", StringComparison.OrdinalIgnoreCase);
            var entry = selected.StartsWith("AIRLOCK_A_", StringComparison.OrdinalIgnoreCase) ? "D1" : "D2";
            var suffix = port ? "-P" : "-S";
            if (string.Equals(opening.Name, entry + suffix, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        if (opening.Footprint is not { Count: >= 3 } fp)
            return false;
        BoundsOf(fp.Select(SvgCoords.FromArray).ToArray(), out var omin, out var omax);
        var oc = (omin + omax) * 0.5f;
        oc.Y = _interiorEye.Y;
        var toDoor = oc - _interiorEye;
        var dist = toDoor.Length();
        if (dist < 0.85f)
            return true;
        if (dist > 4.5f)
            return false;
        var look = _interiorTarget - _interiorEye;
        if (look.LengthSquared() < 1e-4f)
            return false;
        look = Vector3.Normalize(look);
        toDoor = Vector3.Normalize(toDoor);
        // Door dead ahead and close — hide leaf so we look through the opening.
        return Vector3.Dot(look, toDoor) > 0.82f && dist < 2.4f;
    }

    private static bool OpeningConnectsToSpace(CadEntity opening, string? spaceName)
    {
        if (string.IsNullOrEmpty(spaceName))
            return false;
        if (opening.Properties is not null &&
            opening.Properties.TryGetValue("connects", out var connectsEl) &&
            connectsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            foreach (var item in connectsEl.EnumerateArray())
            {
                if (string.Equals(item.GetString(), spaceName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return opening.Name?.Contains(spaceName, StringComparison.OrdinalIgnoreCase) == true;
    }

    private bool OpeningTouchesVisibleInterior(CadEntity opening)
    {
        if (opening.Level != (_session.SelectedSpace?.Level ?? opening.Level) &&
            _interiorEnsemble != "catwalk-dk0")
        {
            // Still allow if deck matches any visible ensemble space.
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (_session.SelectedSpace?.Name is { } sel)
            names.Add(sel);
        foreach (var space in _session.Spaces)
        {
            if (InteriorSpaceVisible(space, space.Id == _session.SelectedSpaceId))
                names.Add(space.Name ?? "");
        }

        if (opening.Properties is not null &&
            opening.Properties.TryGetValue("connects", out var connectsEl) &&
            connectsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            foreach (var item in connectsEl.EnumerateArray())
            {
                var n = item.GetString();
                if (n is not null && names.Contains(n))
                    return true;
            }
        }

        // Fallback: opening footprint near selected space bounds.
        if (_session.SelectedSpace?.Points is { Count: >= 3 } pts && opening.Footprint is { Count: >= 3 } fp)
        {
            BoundsOf(pts.Select(SvgCoords.FromArray).ToArray(), out var smin, out var smax);
            BoundsOf(fp.Select(SvgCoords.FromArray).ToArray(), out var omin, out var omax);
            var oc = (omin + omax) * 0.5f;
            const float pad = 0.6f;
            if (oc.X >= smin.X - pad && oc.X <= smax.X + pad &&
                oc.Z >= smin.Z - pad && oc.Z <= smax.Z + pad)
                return true;
        }

        return false;
    }

    private bool ShowC40InInterior()
    {
        if (_interiorEnsemble == "catwalk-dk0")
            return true;
        var sel = _session.SelectedSpace?.Name ?? "";
        return sel.Contains("HOLD", StringComparison.OrdinalIgnoreCase)
               || sel.Contains("Cargo", StringComparison.OrdinalIgnoreCase);
    }

    private bool InteriorSpaceVisible(CadEntity space, bool selected)
    {
        if (selected)
            return true;

        // The clean closing shot is a passage review, not a cargo-bay ensemble.
        // Keep the adjacent hold and twin corridor volumes out of the draw set;
        // their perimeter walls can project across the selected corridor and make
        // a real open passage read as a blocked gray slab.
        if (_interiorEnsemble is "catwalk-clean" or "walk-clean")
            return false;

        if (_interiorEnsemble == "walk")
        {
            var selDeck = _session.SelectedSpace?.Level ?? space.Level;
            var name = space.Name ?? "";
            // Adjacent walkable volumes on the same deck + continuous voids (hold / eng atrium).
            if (space.Level == selDeck)
                return true;
            return name is "HOLD" or "ENG";
        }

        if (_interiorEnsemble is not ("catwalk-dk0" or "catwalk-clean"))
            return false;

        var nm = space.Name ?? "";
        if (string.Equals(nm, "HOLD", StringComparison.OrdinalIgnoreCase))
            return true;
        if (space.Level != 0)
            return false;
        return nm is "CORR_P" or "CORR_S" or "CROSSING" or "ENG";
    }

    private void DrawCompartmentProps(CadEntity space, Vector3 center, Vector3 size, Vector3 min, Vector3 max, float h)
    {
        if (!_session.Visibility.IsEffectivelyVisible(Model.ShipHierarchyIds.Furniture))
            return;

        var name = space.Name ?? "";
        // Generator outfit solids are authoritative — skip renderer-only duplicates that can poke past the shell.
        if (_session.Document.Entities.Any(e =>
                e.Name?.StartsWith($"outfit-{name}", StringComparison.OrdinalIgnoreCase) == true))
            return;
        if (name.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase)
            || name is "BRIDGE" or "GALLEY" or "ENG" or "LOUNGE" or "INFIRMARY" or "HOLD"
            || name.StartsWith("CORR_", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("STAIRS", StringComparison.OrdinalIgnoreCase))
            return;

        var console = ShadeColor(Color.FromArgb(255, 48, 52, 58), 0.5f, 0.35f, Vector3.UnitY, LightDir);
        var glow = ShadeColor(AccentCyan, 0.3f, 0.5f, Vector3.UnitY, LightDir);
        var steel = ShadeColor(Steel, 0.45f, 0.55f, Vector3.UnitY, LightDir);
        var woodish = ShadeColor(Color.FromArgb(255, 90, 78, 62), 0.7f, 0.05f, Vector3.UnitY, LightDir);
        var appliance = ShadeColor(Color.FromArgb(255, 95, 100, 108), 0.55f, 0.25f, Vector3.UnitY, LightDir);

        if (name.Contains("Catwalk", StringComparison.OrdinalIgnoreCase))
        {
            // Walking plate + handrails so DK0 catwalk POVs read as a balcony over the hold.
            _world.DrawCube(new Vector3(center.X, min.Y + 0.06f, center.Z), Math.Max(0.5f, size.X * 0.98f), 0.1f, Math.Max(0.5f, size.Z * 0.98f), steel);
            _world.DrawCube(new Vector3(min.X + 0.12f, min.Y + 0.55f, center.Z), 0.06f, 1.0f, Math.Max(0.4f, size.Z * 0.9f), steel);
            _world.DrawCube(new Vector3(max.X - 0.12f, min.Y + 0.55f, center.Z), 0.06f, 1.0f, Math.Max(0.4f, size.Z * 0.9f), steel);
            _world.DrawLine(new Vector3(min.X + 0.12f, min.Y + 1.05f, min.Z + 0.2f), new Vector3(min.X + 0.12f, min.Y + 1.05f, max.Z - 0.2f), AccentLight);
            _world.DrawLine(new Vector3(max.X - 0.12f, min.Y + 1.05f, min.Z + 0.2f), new Vector3(max.X - 0.12f, min.Y + 1.05f, max.Z - 0.2f), AccentLight);
            return;
        }

        if (name.Contains("Bridge", StringComparison.OrdinalIgnoreCase) && !name.Contains("Access", StringComparison.OrdinalIgnoreCase))
        {
            var viewW = Math.Min(size.X * 0.78f, 10f);
            var viewH = Math.Min(h * 0.52f, 1.9f);
            var viewY = min.Y + h * 0.58f;
            var glass = Color.FromArgb(255, 18, 28, 40);
            var frame = ShadeColor(Steel, 0.4f, 0.5f, new Vector3(0, 0, -1), LightDir);
            _world.DrawCube(new Vector3(center.X, viewY, max.Z - 0.08f), viewW, viewH, 0.12f, glass);
            // Heavy mullions (3) — not a cage / floating HUD bar
            _world.DrawCube(new Vector3(center.X, viewY + viewH * 0.5f, max.Z - 0.04f), viewW + 0.2f, 0.14f, 0.16f, frame);
            _world.DrawCube(new Vector3(center.X, viewY - viewH * 0.5f, max.Z - 0.04f), viewW + 0.2f, 0.14f, 0.16f, frame);
            _world.DrawCube(new Vector3(center.X - viewW * 0.33f, viewY, max.Z - 0.05f), 0.16f, viewH, 0.16f, frame);
            _world.DrawCube(new Vector3(center.X + viewW * 0.33f, viewY, max.Z - 0.05f), 0.16f, viewH, 0.16f, frame);
            _world.DrawCube(new Vector3(center.X, viewY, max.Z - 0.05f), 0.16f, viewH, 0.16f, frame);

            var consoleZ0 = min.Z + size.Z * 0.28f;
            var consoleZ1 = min.Z + size.Z * 0.62f;
            foreach (var x in new[] { min.X + 0.55f, max.X - 0.55f })
            {
                _world.DrawCube(new Vector3(x, min.Y + 0.55f, (consoleZ0 + consoleZ1) * 0.5f), 0.7f, 1.0f, Math.Abs(consoleZ1 - consoleZ0), console);
                _world.DrawCube(new Vector3(x, min.Y + 1.08f, (consoleZ0 + consoleZ1) * 0.5f), 0.55f, 0.08f, Math.Abs(consoleZ1 - consoleZ0) * 0.85f, glow);
                // Pilot seat
                _world.DrawCube(new Vector3(x + (x < center.X ? 0.55f : -0.55f), min.Y + 0.35f, (consoleZ0 + consoleZ1) * 0.5f), 0.4f, 0.45f, 0.4f, steel);
                _world.DrawCube(new Vector3(x + (x < center.X ? 0.55f : -0.55f), min.Y + 0.62f, (consoleZ0 + consoleZ1) * 0.5f), 0.38f, 0.08f, 0.38f, woodish);
            }

            _world.DrawCube(new Vector3(center.X, min.Y + 0.5f, center.Z + size.Z * 0.08f), 1.5f, 0.95f, 1.0f, console);
            _world.DrawCube(new Vector3(center.X, min.Y + 1.02f, center.Z + size.Z * 0.08f), 1.15f, 0.06f, 0.65f, glow);
            _world.DrawCube(new Vector3(center.X - 0.35f, min.Y + 1.12f, center.Z + size.Z * 0.08f), 0.12f, 0.08f, 0.2f, AccentCyan);
            _world.DrawCube(new Vector3(center.X + 0.35f, min.Y + 1.12f, center.Z + size.Z * 0.08f), 0.12f, 0.08f, 0.2f, AccentLight);
            _world.DrawCube(new Vector3(center.X, min.Y + 0.35f, center.Z - 0.35f), 0.45f, 0.5f, 0.45f, steel);
            _world.DrawCube(new Vector3(center.X, min.Y + 0.35f, center.Z - 0.45f), 0.42f, 0.35f, 0.12f, woodish);
            _world.DrawCube(new Vector3(center.X, min.Y + 0.04f, center.Z), Math.Min(1.0f, size.X * 0.22f), 0.04f, size.Z * 0.65f,
                ShadeColor(Color.FromArgb(255, 90, 94, 100), 0.6f, 0.15f, Vector3.UnitY, LightDir));
            // Aft bulkhead display — keep clear of ceiling so tour cameras don't clip a wedge.
            _world.DrawCube(new Vector3(center.X, min.Y + 1.15f, min.Z + 0.2f), Math.Min(3.2f, size.X * 0.35f), 0.7f, 0.08f, woodish);
            return;
        }

        if (name.Contains("Galley", StringComparison.OrdinalIgnoreCase))
        {
            var runZ = Math.Max(1.6f, size.Z * 0.75f);
            _world.DrawCube(new Vector3(min.X + 0.55f, min.Y + 0.5f, center.Z), 0.65f, 0.95f, runZ, console);
            _world.DrawCube(new Vector3(min.X + 0.55f, min.Y + 1.0f, center.Z), 0.55f, 0.06f, runZ * 0.95f, steel);
            // Appliances sit proud of the counter face so they read in tour cameras
            _world.DrawCube(new Vector3(min.X + 0.95f, min.Y + 0.7f, center.Z - runZ * 0.28f), 0.45f, 0.55f, 0.5f, appliance);
            _world.DrawCube(new Vector3(min.X + 0.95f, min.Y + 0.7f, center.Z), 0.45f, 0.55f, 0.5f, Color.FromArgb(255, 70, 90, 110));
            _world.DrawCube(new Vector3(min.X + 0.95f, min.Y + 0.65f, center.Z + runZ * 0.28f), 0.4f, 0.4f, 0.4f, steel);
            _world.DrawCube(new Vector3(min.X + 0.95f, min.Y + 0.9f, center.Z + runZ * 0.28f), 0.28f, 0.08f, 0.28f, AccentCyan);
            _world.DrawCube(new Vector3(max.X - 0.45f, min.Y + 0.9f, min.Z + 0.35f), 0.08f, 1.4f, 0.08f, AccentLight);
            return;
        }

        if (name.Contains("Infirmary", StringComparison.OrdinalIgnoreCase))
        {
            _world.DrawCube(new Vector3(center.X, min.Y + 0.45f, center.Z), Math.Min(2.2f, size.X * 0.7f), 0.55f, Math.Min(1.0f, size.Z * 0.55f), Color.FromArgb(255, 200, 205, 210));
            _world.DrawCube(new Vector3(center.X, min.Y + 0.75f, center.Z), Math.Min(2.0f, size.X * 0.65f), 0.06f, Math.Min(0.9f, size.Z * 0.5f), Color.FromArgb(255, 230, 235, 240));
            _world.DrawCube(new Vector3(max.X - 0.45f, min.Y + 0.85f, center.Z), 0.55f, 1.5f, 0.55f, console);
            _world.DrawCube(new Vector3(max.X - 0.45f, min.Y + 1.4f, center.Z), 0.35f, 0.08f, 0.35f, glow);
            return;
        }

        if (name.Contains("Cabin", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Berth", StringComparison.OrdinalIgnoreCase))
        {
            var bunkLen = Math.Max(1.5f, size.Z * 0.58f);
            _world.DrawCube(new Vector3(min.X + 0.55f, min.Y + 0.35f, center.Z), 0.95f, 0.35f, bunkLen, console);
            _world.DrawCube(new Vector3(min.X + 0.55f, min.Y + 1.15f, center.Z), 0.95f, 0.35f, bunkLen, console);
            _world.DrawCube(new Vector3(min.X + 0.55f, min.Y + 0.12f, center.Z), 0.9f, 0.18f, bunkLen * 0.9f, steel);
            _world.DrawCube(new Vector3(max.X - 0.35f, min.Y + 1.0f, min.Z + 0.4f), 0.45f, 1.9f, 0.5f, steel);
            _world.DrawCube(new Vector3(max.X - 0.4f, min.Y + 0.9f, max.Z - 0.45f), 0.55f, 1.7f, 0.55f, Color.FromArgb(255, 70, 78, 88));
            _world.DrawCube(new Vector3(max.X - 0.55f, min.Y + 0.4f, center.Z), 0.7f, 0.08f, 0.45f, woodish);
            _world.DrawCube(new Vector3(max.X - 0.55f, min.Y + 0.22f, center.Z), 0.08f, 0.35f, 0.08f, steel);
            _world.DrawCube(new Vector3(max.X - 0.85f, min.Y + 0.28f, center.Z), 0.35f, 0.08f, 0.35f, console);
            _world.DrawCube(new Vector3(min.X + 0.2f, min.Y + h - 0.35f, center.Z), 0.25f, 0.2f, 0.45f, appliance);
            _world.DrawCube(new Vector3(min.X + 0.15f, min.Y + 1.0f, min.Z + 0.35f), 0.08f, 0.12f, 0.12f, glow);
            for (var i = 0; i < 4; i++)
            {
                var z = center.Z - bunkLen * 0.35f + i * (bunkLen * 0.22f);
                _world.DrawLine(new Vector3(min.X + 0.15f, min.Y + 0.55f, z), new Vector3(min.X + 1.0f, min.Y + 0.55f, z), AccentLight);
                _world.DrawLine(new Vector3(min.X + 0.15f, min.Y + 1.35f, z), new Vector3(min.X + 1.0f, min.Y + 1.35f, z), AccentLight);
            }
            return;
        }

        if (name.Contains("Lounge", StringComparison.OrdinalIgnoreCase))
        {
            _world.DrawCube(new Vector3(center.X, min.Y + 0.55f, min.Z + 1.2f), Math.Min(4f, size.X * 0.55f), 1.0f, 0.7f, woodish);
            _world.DrawCube(new Vector3(center.X, min.Y + h - 0.25f, center.Z), Math.Min(6f, size.X * 0.7f), 0.08f, Math.Min(4f, size.Z * 0.5f), glow);
            for (var i = -1; i <= 1; i++)
            {
                var x = center.X + i * 0.85f;
                _world.DrawCylinder(new Vector3(x, min.Y + 0.35f, min.Z + 1.85f), 0.18f, 0.18f, 0.45f, 8, console);
                _world.DrawCube(new Vector3(x, min.Y + 0.58f, min.Z + 1.85f), 0.35f, 0.06f, 0.35f, woodish);
            }
            return;
        }

        if (name.Contains("Engineering", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Reactor", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Power", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Life", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Water", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Ballast", StringComparison.OrdinalIgnoreCase))
        {
            for (var i = 0; i < 3; i++)
            {
                var z = min.Z + size.Z * (0.25f + i * 0.25f);
                _world.DrawCube(new Vector3(min.X + 0.5f, min.Y + 1.0f, z), 0.6f, 1.8f, 0.7f, steel);
                _world.DrawCube(new Vector3(max.X - 0.5f, min.Y + 1.0f, z), 0.6f, 1.8f, 0.7f, steel);
                _world.DrawCube(new Vector3(min.X + 0.5f, min.Y + 1.6f, z), 0.35f, 0.08f, 0.35f, glow);
            }
            _world.DrawCylinder(new Vector3(center.X - size.X * 0.15f, min.Y + 0.9f, center.Z), 0.45f, 0.45f, 1.6f, 12, appliance);
            _world.DrawCylinder(new Vector3(center.X + size.X * 0.15f, min.Y + 0.9f, center.Z), 0.45f, 0.45f, 1.6f, 12, appliance);
            _world.DrawCube(new Vector3(center.X, min.Y + h - 0.4f, center.Z), Math.Max(0.8f, size.X * 0.5f), 0.1f, 0.1f, steel);
            _world.DrawCube(new Vector3(center.X, min.Y + h - 0.55f, center.Z), 0.1f, 0.1f, Math.Max(0.8f, size.Z * 0.4f), steel);
            return;
        }

        if (name.Contains("Airlock", StringComparison.OrdinalIgnoreCase))
        {
            _world.DrawCube(new Vector3(center.X, min.Y + 0.35f, center.Z), Math.Min(1.4f, size.X * 0.7f), 0.45f, 0.45f, console);
            foreach (var (dx, dz) in new[] { (-0.35f, -0.35f), (0.35f, -0.35f), (-0.35f, 0.35f), (0.35f, 0.35f) })
            {
                _world.DrawCube(new Vector3(center.X + dx * size.X * 0.35f, min.Y + 1.2f, center.Z + dz * size.Z * 0.35f), 0.07f, 1.5f, 0.07f, steel);
                _world.DrawSphere(new Vector3(center.X + dx * size.X * 0.35f, min.Y + 1.85f, center.Z + dz * size.Z * 0.35f), 0.06f, AccentLight);
            }
            var hatch = ShadeColor(Steel, 0.4f, 0.55f, Vector3.UnitZ, LightDir);
            _world.DrawCube(new Vector3(center.X, min.Y + 1.1f, min.Z + 0.12f), Math.Max(0.8f, size.X * 0.85f), 2.0f, 0.1f, hatch);
            _world.DrawCube(new Vector3(center.X, min.Y + 1.1f, max.Z - 0.12f), Math.Max(0.8f, size.X * 0.85f), 2.0f, 0.1f, hatch);
            return;
        }

        if (name.Contains("Corridor", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Hallway", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Access", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("VEST-", StringComparison.OrdinalIgnoreCase))
        {
            var span = Math.Max(0.5f, Math.Max(size.Z, size.X) * 0.9f);
            var alongZ = size.Z >= size.X;
            // Overhead raceway flush into ceiling slab (avoid a second floating beam layer).
            if (alongZ)
                _world.DrawCube(new Vector3(center.X, min.Y + h - 0.16f, center.Z), 0.22f, 0.08f, span * 0.85f, glow);
            else
                _world.DrawCube(new Vector3(center.X, min.Y + h - 0.16f, center.Z), span * 0.85f, 0.08f, 0.22f, glow);
            // Deck centerline (muted)
            if (alongZ)
                _world.DrawCube(new Vector3(center.X, min.Y + 0.05f, center.Z), 0.2f, 0.03f, span, ShadeColor(AccentLight, 0.55f, 0.15f, Vector3.UnitY, LightDir));
            else
                _world.DrawCube(new Vector3(center.X, min.Y + 0.05f, center.Z), span, 0.03f, 0.2f, ShadeColor(AccentLight, 0.55f, 0.15f, Vector3.UnitY, LightDir));
            return;
        }

        if (name.Contains("Stairs", StringComparison.OrdinalIgnoreCase))
        {
            for (var i = 0; i < 6; i++)
                _world.DrawCube(new Vector3(center.X, min.Y + 0.15f + i * 0.28f, min.Z + 0.4f + i * 0.35f), Math.Max(0.8f, size.X * 0.6f), 0.1f, 0.35f, steel);
            var railX = center.X + size.X * 0.35f;
            _world.DrawLine(new Vector3(railX, min.Y + 0.9f, min.Z + 0.3f), new Vector3(railX, min.Y + 2.4f, max.Z - 0.3f), AccentLight);
            _world.DrawLine(new Vector3(center.X - size.X * 0.35f, min.Y + 0.9f, min.Z + 0.3f), new Vector3(center.X - size.X * 0.35f, min.Y + 2.4f, max.Z - 0.3f), AccentLight);
            return;
        }

        if (name.Contains("Elev", StringComparison.OrdinalIgnoreCase))
        {
            var car = center + new Vector3(0, h * 0.4f, 0);
            var carSx = Math.Max(0.8f, size.X * 0.7f);
            var carSz = Math.Max(0.8f, size.Z * 0.7f);
            _world.DrawCube(car, carSx, h * 0.75f, carSz, console);
            _world.DrawCube(car + new Vector3(0, 0, carSz * 0.5f), carSx * 0.7f, h * 0.55f, 0.06f, steel);
            _world.DrawCube(car + new Vector3(-carSx * 0.32f, 0, carSz * 0.5f), 0.06f, h * 0.55f, 0.08f, AccentLight);
            _world.DrawCube(car + new Vector3(carSx * 0.32f, 0, carSz * 0.5f), 0.06f, h * 0.55f, 0.08f, AccentLight);
            return;
        }

        if (name.Contains("Cargo", StringComparison.OrdinalIgnoreCase) && space.Flags?.Hollow != true)
        {
            for (var z = min.Z + 1.5f; z < max.Z - 1f; z += 3f)
                _world.DrawCube(new Vector3(center.X, min.Y + 0.12f, z), Math.Max(0.5f, size.X * 0.7f), 0.08f, 0.25f, steel);
        }
    }

    private static bool IsStructureMesh(CadEntity entity)
    {
        if (!string.Equals(entity.Kind, "mesh", StringComparison.OrdinalIgnoreCase))
            return false;
        var n = entity.Name ?? "";
        if (n.StartsWith("bh-", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("frame-", StringComparison.OrdinalIgnoreCase)
            || n.Contains("-plate", StringComparison.OrdinalIgnoreCase))
            return true;
        return entity.Properties is not null
               && entity.Properties.TryGetValue("structuralRole", out var role)
               && role.ValueKind == System.Text.Json.JsonValueKind.String
               && !string.IsNullOrEmpty(role.GetString());
    }

    private void DrawStructureMesh(CadEntity entity, bool cutaway, Vector3 cutPt, Vector3 cutN)
    {
        if (_session.ViewMode == CalypsoViewMode.Plan
            && entity.Name?.StartsWith("bh-", StringComparison.OrdinalIgnoreCase) == true)
            return;
        if (!IsBoxLayerVisible(entity))
            return;

        var mesh = CadSolidTessellator.TryTessellate(entity);
        if (mesh is null)
            return;

        // Semantic inspection color — CadPartKind/System, not mesh vs box or baked entity.Color.
        var color = StructureInspectionPalette.Resolve(entity);
        var isBh = StructureInspectionPalette.IsHeavyBulkhead(entity);

        var wireOnly = _session.WireMeshMode == CalypsoWireMeshMode.Wire;
        var boundaryOnly = _session.StatusText?.Contains("bh-edges", StringComparison.OrdinalIgnoreCase) == true;
        var body = ShadeColor(color, 0.4f, isBh ? 0.75f : 0.65f, Vector3.UnitY, LightDir);
        var edge = Color.FromArgb(255,
            Math.Clamp(color.R - 36, 0, 255),
            Math.Clamp(color.G - 36, 0, 255),
            Math.Clamp(color.B - 36, 0, 255));

        if (wireOnly)
        {
            // A closed tessellated solid has no boundary edges.  Wire mode is
            // therefore the complete triangle-edge presentation, deduplicated
            // by index so shared edges are emitted once and no face is filled.
            var edges = new HashSet<(int A, int B)>();
            for (var i = 0; i + 2 < mesh.Indices.Count; i += 3)
            {
                AddEdge(mesh.Indices[i], mesh.Indices[i + 1]);
                AddEdge(mesh.Indices[i + 1], mesh.Indices[i + 2]);
                AddEdge(mesh.Indices[i + 2], mesh.Indices[i]);
            }

            foreach (var (i0, i1) in edges)
            {
                var a = mesh.Vertices[i0];
                var b = mesh.Vertices[i1];
                if (cutaway && CulledByCutPlane(a, cutPt, cutN) && CulledByCutPlane(b, cutPt, cutN))
                    continue;
                _world.DrawLine(a, b, edge);
            }

            return;

            void AddEdge(int a, int b)
            {
                edges.Add(a < b ? (a, b) : (b, a));
            }
        }

        if (!boundaryOnly)
        {
            var showTriIds = _session.StatusText?.Contains("bh-tri-ids", StringComparison.OrdinalIgnoreCase) == true;
            var capEdges = cutaway ? new List<(Vector3 A, Vector3 B)>() : null;
            for (var i = 0; i < mesh.Indices.Count; i += 3)
            {
                var a = mesh.Vertices[mesh.Indices[i]];
                var b = mesh.Vertices[mesh.Indices[i + 1]];
                var c = mesh.Vertices[mesh.Indices[i + 2]];
                if (cutaway)
                {
                    ClipTriangleToCutPlane(a, b, c, cutPt, cutN, body, capEdges!);
                }
                else
                {
                    _world.DrawTriangle(a, b, c, body);
                }

                if (showTriIds && !cutaway)
                {
                    var mid = (a + b + c) / 3f;
                    // Tiny cross at triangle centroid — diagnostic triangulation IDs via status index.
                    var tip = mid + Vector3.UnitY * 0.04f;
                    _world.DrawLine(mid, tip, edge);
                }
            }

            if (cutaway && capEdges is { Count: > 0 })
            {
                var capColor = ShadeColor(color, 0.55f, 0.85f, cutN.LengthSquared() > 1e-8f ? Vector3.Normalize(cutN) : Vector3.UnitX, LightDir);
                EmitSectionCaps(capEdges, cutPt, cutN, capColor);
            }
        }

        // Physical boundaries only: after weld, FindBoundaryEdges is empty on a closed solid.
        // Diagnostic wire mode still draws true open boundaries (should be none) plus optional
        // perimeter loops derived from outer/opening topology — never every triangulation edge.
        if (boundaryOnly || _session.StatusText?.Contains("bh-edges", StringComparison.OrdinalIgnoreCase) == true)
        {
            foreach (var (i0, i1) in mesh.FindBoundaryEdges())
            {
                var a = mesh.Vertices[i0];
                var b = mesh.Vertices[i1];
                if (cutaway && CulledByCutPlane(a, cutPt, cutN) && CulledByCutPlane(b, cutPt, cutN))
                    continue;
                _world.DrawLine(a, b, edge);
            }
        }
        else if (!cutaway)
        {
            // Shaded mode: outline only true mesh boundary edges (none when watertight).
            foreach (var (i0, i1) in mesh.FindBoundaryEdges())
            {
                var a = mesh.Vertices[i0];
                var b = mesh.Vertices[i1];
                _world.DrawLine(a, b, edge);
            }
        }
    }

    /// <summary>
    /// Geometric cut-plane clip: retain only the permitted portion of a triangle.
    /// Crossing edges produce intersection points; retained polygon is re-triangulated.
    /// Cap edges (on the plane) are collected for section-face generation.
    /// Does not mutate the CAD mesh.
    /// </summary>
    private void ClipTriangleToCutPlane(
        Vector3 a, Vector3 b, Vector3 c,
        Vector3 cutPt, Vector3 cutN,
        Color body,
        List<(Vector3 A, Vector3 B)> capEdges)
    {
        Span<float> d = stackalloc float[3];
        Span<Vector3> p = stackalloc Vector3[3];
        p[0] = a; p[1] = b; p[2] = c;
        d[0] = Vector3.Dot(a - cutPt, cutN);
        d[1] = Vector3.Dot(b - cutPt, cutN);
        d[2] = Vector3.Dot(c - cutPt, cutN);

        const float eps = 1e-5f;
        var keep = 0;
        for (var i = 0; i < 3; i++)
        {
            if (d[i] <= eps)
                keep++;
        }

        if (keep == 0)
            return;
        if (keep == 3)
        {
            _world.DrawTriangle(a, b, c, body);
            return;
        }

        // Build retained polygon (3 or 4 verts).
        Span<Vector3> poly = stackalloc Vector3[4];
        var n = 0;
        Vector3? capA = null;
        Vector3? capB = null;

        for (var i = 0; i < 3; i++)
        {
            var j = (i + 1) % 3;
            var di = d[i];
            var dj = d[j];
            var insideI = di <= eps;
            var insideJ = dj <= eps;

            if (insideI)
                poly[n++] = p[i];

            if (insideI == insideJ)
                continue;

            // Edge crosses the plane.
            var t = di / (di - dj);
            t = Math.Clamp(t, 0f, 1f);
            var hit = p[i] + (p[j] - p[i]) * t;
            poly[n++] = hit;
            if (capA is null)
                capA = hit;
            else
                capB = hit;
        }

        if (capA is { } ca && capB is { } cb)
            capEdges.Add((ca, cb));

        if (n == 3)
        {
            _world.DrawTriangle(poly[0], poly[1], poly[2], body);
        }
        else if (n == 4)
        {
            _world.DrawTriangle(poly[0], poly[1], poly[2], body);
            _world.DrawTriangle(poly[0], poly[2], poly[3], body);
        }
    }

    /// <summary>Fan-fill closed section loops produced by cut-plane intersections.</summary>
    private void EmitSectionCaps(
        List<(Vector3 A, Vector3 B)> edges,
        Vector3 cutPt,
        Vector3 cutN,
        Color capColor)
    {
        if (edges.Count < 3)
            return;

        // Greedy loop stitch in the cut plane.
        var unused = new List<(Vector3 A, Vector3 B)>(edges);
        const float snap = 1e-3f;
        while (unused.Count >= 3)
        {
            var loop = new List<Vector3> { unused[0].A, unused[0].B };
            unused.RemoveAt(0);
            var progressed = true;
            while (progressed)
            {
                progressed = false;
                var tip = loop[^1];
                for (var i = 0; i < unused.Count; i++)
                {
                    var (ea, eb) = unused[i];
                    if (Vector3.DistanceSquared(tip, ea) <= snap * snap)
                    {
                        loop.Add(eb);
                        unused.RemoveAt(i);
                        progressed = true;
                        break;
                    }

                    if (Vector3.DistanceSquared(tip, eb) <= snap * snap)
                    {
                        loop.Add(ea);
                        unused.RemoveAt(i);
                        progressed = true;
                        break;
                    }
                }

                if (loop.Count > 2
                    && Vector3.DistanceSquared(loop[0], loop[^1]) <= snap * snap)
                    break;
            }

            if (loop.Count >= 3
                && Vector3.DistanceSquared(loop[0], loop[^1]) <= snap * snap)
            {
                loop.RemoveAt(loop.Count - 1);
                // Project onto plane basis and fan from centroid.
                var nrm = cutN.LengthSquared() > 1e-12f ? Vector3.Normalize(cutN) : Vector3.UnitX;
                var centroid = Vector3.Zero;
                foreach (var v in loop)
                    centroid += v;
                centroid /= loop.Count;
                // Nudge slightly onto kept side so caps are visible and don't z-fight.
                centroid -= nrm * 0.002f;
                for (var i = 0; i < loop.Count; i++)
                {
                    var a = loop[i] - nrm * 0.002f;
                    var b = loop[(i + 1) % loop.Count] - nrm * 0.002f;
                    _world.DrawTriangle(centroid, a, b, capColor);
                }
            }
            else if (unused.Count == edges.Count - 1)
            {
                // Could not close any loop from this seed — drop seed remnants.
                break;
            }
        }
    }

    private void DrawSolidBox(CadEntity box)
    {
        // Points[0]=center, Points[1]=halfExtents (or Thickness/Height fallback).
        if (box.Points is not { Count: >= 2 })
            return;

        var exterior = box.Properties is not null
                       && box.Properties.TryGetValue("exterior", out var exteriorEl)
                       && exteriorEl.ValueKind == System.Text.Json.JsonValueKind.True;
        var interiorOnly = box.Properties is null
                           || !box.Properties.TryGetValue("interiorOnly", out var interiorOnlyEl)
                           || interiorOnlyEl.ValueKind != System.Text.Json.JsonValueKind.False;
        if (exterior && !interiorOnly && _session.ViewMode == CalypsoViewMode.Interior)
            return;

        // Plan: skip dense bh-* voxel soup — full-beam red lines come from DrawPlanBulkheadStations.
        if (_session.ViewMode == CalypsoViewMode.Plan
            && box.Name?.StartsWith("bh-", StringComparison.OrdinalIgnoreCase) == true)
            return;

        if (!IsBoxLayerVisible(box))
            return;
        var c = SvgCoords.FromArray(box.Points[0]);
        var he = SvgCoords.FromArray(box.Points[1]);

        var isC40 = box.Name?.StartsWith("C40", StringComparison.OrdinalIgnoreCase) == true;
        var isNacelle = box.Name?.Contains("nacelle", StringComparison.OrdinalIgnoreCase) == true;
        // Nacelles: exterior-only.
        if (isNacelle && _session.ViewMode == CalypsoViewMode.Interior)
            return;
        if (isC40)
        {
            if (_session.ViewMode == CalypsoViewMode.Interior && !ShowC40InInterior())
                return;
            if (_session.ViewMode == CalypsoViewMode.Interior)
            {
                var near = Math.Max(Math.Abs(he.X), Math.Max(Math.Abs(he.Y), Math.Abs(he.Z))) + 6.5f;
                if (Vector3.Distance(c, _interiorEye) < near)
                    return;
            }
        }

        Color color;
        if (isC40 && box.Name is { } c40Name)
        {
            // Tier tint so the one-deep, five-abreast, three-high stack reads as distinct boxes.
            var tier = 0;
            var ti = c40Name.LastIndexOf("-t", StringComparison.OrdinalIgnoreCase);
            if (ti >= 0 && int.TryParse(c40Name[(ti + 2)..], out var tParsed))
                tier = tParsed;
            color = tier switch
            {
                1 => Color.FromArgb(255, 158, 118, 52),
                2 => Color.FromArgb(255, 148, 108, 44),
                _ => Color.FromArgb(255, 172, 132, 58),
            };
        }
        else if (IsStructureBox(box))
        {
            color = StructureInspectionPalette.Resolve(box);
        }
        else
        {
            color = box.Color is { Length: >= 3 } rgb
                ? Color.FromArgb(255,
                    (int)(Math.Clamp(rgb[0], 0, 1) * 255),
                    (int)(Math.Clamp(rgb[1], 0, 1) * 255),
                    (int)(Math.Clamp(rgb[2], 0, 1) * 255))
                : _session.ResolveShapeColor(box.ShapeId, Steel);
        }

        var cutaway = _session.WireMeshMode == CalypsoWireMeshMode.CutawayPartial;
        GetCutPlane(cutaway, out var cutPt, out var cutN);
        if (cutaway && CulledByCutPlane(c, cutPt, cutN))
            return;
        // Shrink C40 slightly so the one-deep, five-abreast, three-high gaps read at orbit distance.
        var gap = isC40 ? 0.92f : 1f;
        var sx = Math.Abs(he.X) * 2f * gap;
        var sy = Math.Abs(he.Y) * 2f * gap;
        var sz = Math.Abs(he.Z) * 2f * gap;
        var isBh = StructureInspectionPalette.IsHeavyBulkhead(box);

        var body = ShadeColor(color, isC40 ? 0.55f : 0.4f, isC40 ? 0.25f : (isBh ? 0.75f : 0.65f), Vector3.UnitY, LightDir);
        var wireMode = _session.WireMeshMode == CalypsoWireMeshMode.Wire;
        // Oriented structural members (polygonal ring edges): rotate around world +Z (bow).
        if (box.Properties is not null
            && box.Properties.TryGetValue("orientZ", out var orientEl)
            && orientEl.ValueKind == System.Text.Json.JsonValueKind.Number)
        {
            var angle = (float)orientEl.GetDouble();
            var rot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle);
            // Local half-extents: X along edge, Y flange, Z web depth (from Points[1]).
            var localHalf = new Vector3(MathF.Abs(he.X), MathF.Abs(he.Y), MathF.Abs(he.Z));
            if (wireMode)
            {
                _world.DrawOrientedBoxWires(c, localHalf, rot, isBh ? HeavyBulkhead : Bulkhead);
                return;
            }

            _world.DrawOrientedBox(c, localHalf, rot, body);
            return;
        }

        // Wire mode is presentation-wide: no pressure plate, frame, outfit, or
        // cargo box is allowed to reintroduce an opaque face.
        if (wireMode)
        {
            _world.DrawCubeWiresV(c, new Vector3(sx, sy, sz), isBh ? HeavyBulkhead : (isC40 ? color : Bulkhead));
            return;
        }

        _world.DrawCube(c, sx, sy, sz, body);
        if (isC40)
            _world.DrawCubeWiresV(c, new Vector3(sx, sy, sz), Color.FromArgb(255, 40, 36, 28));

        if (isC40)
        {
            if (_session.ViewMode == CalypsoViewMode.Interior && !cutaway)
                DrawC40Detail(c, sx, sy, sz, color);
            return;
        }

        // Outfit / furniture / structure webs: solid cube only (no nacelle end-caps).
        if (!isNacelle
            && (box.Name?.StartsWith("outfit-", StringComparison.OrdinalIgnoreCase) == true
                || IsStructureBox(box)
                || box.Name?.StartsWith("girder-", StringComparison.OrdinalIgnoreCase) == true
                || box.Name?.StartsWith("stringer-", StringComparison.OrdinalIgnoreCase) == true))
            return;

        // End-cap disks + panel seams (nacelles / exterior propulsor boxes).
        var cap = ShadeColor(Steel, 0.4f, 0.55f, Vector3.UnitZ, LightDir);
        var r = Math.Min(sx, sy) * 0.42f;
        _world.DrawCylinder(c + new Vector3(0, 0, sz * 0.52f), r, r * 0.85f, 0.22f, 12, cap);
        _world.DrawCylinder(c + new Vector3(0, 0, -sz * 0.52f), r * 0.85f, r, 0.22f, 12, cap);
        _world.DrawCube(c + new Vector3(0, 0, sz * 0.5f), sx * 0.95f, sy * 0.95f, 0.08f, cap);
        _world.DrawCube(c + new Vector3(0, 0, -sz * 0.5f), sx * 0.95f, sy * 0.95f, 0.08f, cap);
        for (var i = -1; i <= 1; i++)
        {
            var y = c.Y + i * sy * 0.28f;
            _world.DrawLine(new Vector3(c.X - sx * 0.45f, y, c.Z - sz * 0.48f), new Vector3(c.X - sx * 0.45f, y, c.Z + sz * 0.48f), Bulkhead);
            _world.DrawLine(new Vector3(c.X + sx * 0.45f, y, c.Z - sz * 0.48f), new Vector3(c.X + sx * 0.45f, y, c.Z + sz * 0.48f), Bulkhead);
        }
    }

    private void DrawC40Detail(Vector3 c, float sx, float sy, float sz, Color baseColor)
    {
        // Keep detail sparse and clearly proud of the body to avoid z-fight hash on close POVs.
        var steel = ShadeColor(Steel, 0.4f, 0.5f, Vector3.UnitY, LightDir);
        var door = ShadeColor(Color.FromArgb(255, 48, 52, 56), 0.5f, 0.35f, Vector3.UnitZ, LightDir);
        var rib = ShadeColor(Color.FromArgb(255,
            Math.Max(0, baseColor.R - 35), Math.Max(0, baseColor.G - 28), Math.Max(0, baseColor.B - 18)), 0.5f, 0.25f, Vector3.UnitX, LightDir);

        // Only end-door + three side ribs (not a corrugation forest).
        for (var i = -1; i <= 1; i++)
        {
            var zOff = i * (sz * 0.28f);
            _world.DrawCube(c + new Vector3(-sx * 0.54f, 0, zOff), 0.12f, sy * 0.78f, 0.1f, rib);
            _world.DrawCube(c + new Vector3(sx * 0.54f, 0, zOff), 0.12f, sy * 0.78f, 0.1f, rib);
        }
        _world.DrawCube(c + new Vector3(0, 0, -sz * 0.54f), sx * 0.72f, sy * 0.78f, 0.14f, door);
        _world.DrawCube(c + new Vector3(0, 0, -sz * 0.56f), 0.1f, sy * 0.7f, 0.1f, steel);
    }

    private void DrawPolygonFloor(Vector3[] ring, Vector3 min, Vector3 max, float y, Color color, float tile)
    {
        var sizeX = Math.Max(0.2f, max.X - min.X);
        var sizeZ = Math.Max(0.2f, max.Z - min.Z);
        // Small compartments: single AABB slab (grid sampling underfills).
        if (sizeX < 2.2f || sizeZ < 2.2f)
        {
            _world.DrawCube(new Vector3((min.X + max.X) * 0.5f, y, (min.Z + max.Z) * 0.5f), sizeX, 0.05f, sizeZ, color);
            return;
        }

        var drawn = 0;
        for (var x = min.X + tile * 0.5f; x <= max.X; x += tile)
        for (var z = min.Z + tile * 0.5f; z <= max.Z; z += tile)
        {
            if (!PointInPolygonXZ(new Vector3(x, 0, z), ring))
                continue;
            _world.DrawCube(new Vector3(x, y, z), tile * 0.95f, 0.05f, tile * 0.95f, color);
            drawn++;
        }

        if (drawn == 0)
            _world.DrawCube(new Vector3((min.X + max.X) * 0.5f, y, (min.Z + max.Z) * 0.5f), sizeX, 0.05f, sizeZ, color);
    }

    private static bool PointInPolygonXZ(Vector3 p, Vector3[] ring)
    {
        var inside = false;
        for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
        {
            var xi = ring[i].X;
            var zi = ring[i].Z;
            var xj = ring[j].X;
            var zj = ring[j].Z;
            var intersect = ((zi > p.Z) != (zj > p.Z)) &&
                            (p.X < (xj - xi) * (p.Z - zi) / ((zj - zi) + 1e-8f) + xi);
            if (intersect)
                inside = !inside;
        }
        return inside;
    }

    private void DrawHollowShaft(
        Vector3[] ring, Vector3 min, Vector3 max, Vector3 center, Vector3 size, float h,
        List<CadEntity>? openings, bool cutaway, Vector3 cutPt, Vector3 cutN)
    {
        // Hold: open cargo bay — deck always; near-side walls culled so the bay reads hollow (not a cube).
        // The hold is a single full-height cargo volume.  Keep the walls at
        // the space height so the hatch/aisle review cannot acquire a false
        // intermediate ceiling or deck-specific wall break.
        var wallH = h;
        var cargoDoorWalls = _session.Document.Entities
            .Where(e => e.Kind == "wall"
                        && e.Properties is not null
                        && e.Properties.TryGetValue("boundaryVolume", out var volumeEl)
                        && volumeEl.ValueKind == System.Text.Json.JsonValueKind.String
                        && string.Equals(volumeEl.GetString(), "HOLD", StringComparison.OrdinalIgnoreCase)
                        && e.Properties.TryGetValue("cargoDoorBoundary", out var doorEl)
                        && doorEl.ValueKind == System.Text.Json.JsonValueKind.True)
            .ToList();
        var cargoDoorBoundaryDrawn = false;

        if (_session.WireMeshMode == CalypsoWireMeshMode.Wire)
        {
            DrawHoldWireBoundary(ring, min.Y, min.Y + wallH, openings, cutaway, cutPt, cutN);
            return;
        }

        for (var i = 0; i < ring.Length; i++)
        {
            var a = ring[i];
            var b = ring[(i + 1) % ring.Length];
            var mid = (a + b) * 0.5f;
            if (cutaway && CulledByCutPlane(mid, cutPt, cutN))
                continue;

            // The stern cargo hatch is a lock-defined opening rather than a
            // normal opening entity.  The HOLD ring contains the aft edge for
            // footprint purposes, but that edge must not become a solid wall.
            // Draw only the generated port/stbd jambs and head around the real
            // cargo-door clear opening.
            var isCargoDoorEdge = MathF.Abs(a.Z - min.Z) < 0.08f
                                  && MathF.Abs(b.Z - min.Z) < 0.08f;
            if (isCargoDoorEdge)
            {
                if (!cargoDoorBoundaryDrawn)
                {
                    DrawHoldCargoDoorBoundary(cargoDoorWalls, cutaway, cutPt, cutN);
                    cargoDoorBoundaryDrawn = true;
                }
                continue;
            }

            // Preserve real hatch apertures in the continuous wall.  The side
            // runs are full height; only the opening interval is removed, with
            // the wall retained below the sill and above the hatch head.
            var openingCuts = GetOpeningCuts(a, b, openings);
            if (openingCuts.Count == 0)
            {
                DrawInteriorWallPanel(a, b, wallH, ribs: false, fullHeight: true);
                continue;
            }

            foreach (var (sa, sb) in SplitSegmentAroundOpenings(a, b, openings))
                DrawInteriorWallPanel(sa, sb, wallH, ribs: false, fullHeight: true);

            // Several hatch levels share the same port/starboard wall interval.
            // Group those horizontal cuts first, then merge their vertical clear
            // intervals so a band for DK-1 cannot refill the DK0/DK+1 hatch.
            var horizontalGroups = new List<List<(float t0, float t1, CadEntity Opening)>>();
            foreach (var cut in openingCuts.OrderBy(c => c.t0))
            {
                if (horizontalGroups.Count == 0
                    || cut.t0 > horizontalGroups[^1].Max(c => c.t1) + 0.01f)
                {
                    horizontalGroups.Add(new List<(float t0, float t1, CadEntity Opening)> { cut });
                }
                else
                {
                    horizontalGroups[^1].Add(cut);
                }
            }

            var wallBase = a.Y;
            var wallTop = wallBase + wallH;
            foreach (var group in horizontalGroups)
            {
                var t0 = group.Min(c => c.t0);
                var t1 = group.Max(c => c.t1);
                var verticalCuts = new List<(float y0, float y1)>();

                foreach (var cut in group)
                {
                    if (cut.Opening.Footprint is not { Count: >= 3 } footprint)
                        continue;

                    BoundsOf(footprint.Select(SvgCoords.FromArray).ToArray(), out var openingMin, out _);
                    var openingBase = Math.Clamp(openingMin.Y, wallBase, wallTop);
                    var openingHeight = Math.Max(0.05f, cut.Opening.Height > 0 ? cut.Opening.Height : 2.1f);
                    var openingTop = Math.Clamp(openingBase + openingHeight, wallBase, wallTop);
                    if (openingTop - openingBase > 0.05f)
                        verticalCuts.Add((openingBase, openingTop));
                }

                verticalCuts.Sort((x, y) => x.y0.CompareTo(y.y0));
                var mergedVerticalCuts = new List<(float y0, float y1)>();
                foreach (var interval in verticalCuts)
                {
                    if (mergedVerticalCuts.Count == 0
                        || interval.y0 > mergedVerticalCuts[^1].y1 + 0.01f)
                    {
                        mergedVerticalCuts.Add(interval);
                    }
                    else
                    {
                        var last = mergedVerticalCuts[^1];
                        mergedVerticalCuts[^1] = (last.y0, Math.Max(last.y1, interval.y1));
                    }
                }

                var bandBase = wallBase;
                foreach (var interval in mergedVerticalCuts)
                {
                    if (interval.y0 - bandBase > 0.05f)
                    {
                        var bandA = Vector3.Lerp(a, b, t0);
                        var bandB = Vector3.Lerp(a, b, t1);
                        bandA.Y = bandBase;
                        bandB.Y = bandBase;
                        DrawInteriorWallPanel(bandA, bandB, interval.y0 - bandBase, ribs: false, fullHeight: true);
                    }
                    bandBase = Math.Max(bandBase, interval.y1);
                }

                if (wallTop - bandBase > 0.05f)
                {
                    var bandA = Vector3.Lerp(a, b, t0);
                    var bandB = Vector3.Lerp(a, b, t1);
                    bandA.Y = bandBase;
                    bandB.Y = bandBase;
                    DrawInteriorWallPanel(bandA, bandB, wallTop - bandBase, ribs: false, fullHeight: true);
                }
            }
        }

        // The cargo bay is open internally, but it is still a pressure volume:
        // close the top with a footprint-following inner overhead rather than
        // leaving the renderer looking out through the hull.  This is a ceiling
        // surface only; it does not fill the C40 bay or any hatch interface.
        DrawHoldOverhead(ring, min, max, center, size, wallH, cutaway, cutPt, cutN);

        // Hold deck plate only — never fill the volume (cargo bay is a hole with walls, not a cube).
        var holdDeck = ShadeColor(Color.FromArgb(255, 52, 56, 62), 0.65f, 0.2f, Vector3.UnitY, LightDir);
        _world.DrawCube(new Vector3(center.X, min.Y + 0.04f, center.Z), Math.Max(1f, size.X * 0.98f), 0.1f, Math.Max(1f, size.Z * 0.98f), holdDeck);

        var amber = ShadeColor(Color.FromArgb(255, 120, 100, 55), 0.55f, 0.25f, Vector3.UnitY, LightDir);

        // Tie-downs only in the side aisles (not under the container footprint).
        if (!cutaway)
        {
            for (var z = min.Z + 1.5f; z < max.Z - 2.5f; z += 3.2f)
            {
                _world.DrawCube(new Vector3(min.X + 0.55f, min.Y + 0.1f, z), 0.3f, 0.1f, 0.3f, amber);
                _world.DrawCube(new Vector3(max.X - 0.55f, min.Y + 0.1f, z), 0.3f, 0.1f, 0.3f, amber);
            }
        }

        // Aft ramp cue — solid interior only (cutaway makes the steps read as floating planks).
        if (!cutaway)
        {
            for (var i = 0; i < 4; i++)
            {
                _world.DrawCube(
                    new Vector3(center.X, min.Y + 0.1f + i * 0.35f, min.Z + 0.6f + i * 0.55f),
                    Math.Max(2.5f, size.X * 0.35f),
                    0.12f,
                    0.5f,
                    amber);
            }
        }
    }

    private void DrawHoldCargoDoorBoundary(
        IReadOnlyList<CadEntity> cargoDoorWalls, bool cutaway, Vector3 cutPt, Vector3 cutN)
    {
        // The generator emits three wall records around the stern cargo door:
        // lower port jamb, lower starboard jamb, and the head above the clear
        // 14 m x 8.5 m door.  Reuse those records so the renderer cannot invent
        // a solid aft bulkhead or accidentally cap the hatch.
        foreach (var wall in cargoDoorWalls)
        {
            var segments = GetBaseline(wall);
            foreach (var (a, b) in segments)
            {
                var mid = (a + b) * 0.5f;
                mid.Y += Math.Max(0.1f, wall.Height) * 0.5f;
                if (cutaway && CulledByCutPlane(mid, cutPt, cutN))
                    continue;
                DrawInteriorWallPanel(a, b, Math.Max(0.2f, wall.Height), ribs: false, fullHeight: true);
            }
        }
    }

    private void DrawHoldWireBoundary(
        Vector3[] ring,
        float floorY,
        float overheadY,
        List<CadEntity>? openings,
        bool cutaway,
        Vector3 cutPt,
        Vector3 cutN)
    {
        var edge = Color.FromArgb(255, 150, 164, 176);
        for (var i = 0; i < ring.Length; i++)
        {
            var a = ring[i];
            var b = ring[(i + 1) % ring.Length];
            foreach (var (sa, sb) in SplitSegmentAroundOpenings(a, b, openings))
            {
                if (cutaway && CulledByCutPlane((sa + sb) * 0.5f, cutPt, cutN))
                    continue;
                _world.DrawLine(new Vector3(sa.X, floorY, sa.Z), new Vector3(sb.X, floorY, sb.Z), edge);
                _world.DrawLine(new Vector3(sa.X, overheadY, sa.Z), new Vector3(sb.X, overheadY, sb.Z), edge);
            }

            if (!cutaway || !CulledByCutPlane(a, cutPt, cutN))
                _world.DrawLine(new Vector3(a.X, floorY, a.Z), new Vector3(a.X, overheadY, a.Z), edge);
        }
    }

    private void DrawHoldOverhead(
        Vector3[] ring, Vector3 min, Vector3 max, Vector3 center, Vector3 size, float wallH,
        bool cutaway, Vector3 cutPt, Vector3 cutN)
    {
        var overheadY = min.Y + wallH - 0.12f;
        var overheadCenter = new Vector3(center.X, overheadY, center.Z);
        if (cutaway && CulledByCutPlane(overheadCenter, cutPt, cutN))
            return;

        var overhead = ShadeColor(Color.FromArgb(255, 60, 65, 72), 0.78f, 0.12f, -Vector3.UnitY, LightDir);
        // Use the actual HOLD ring so the overhead follows the pressure-volume
        // footprint at the chamfered ends instead of becoming an AABB roof.
        DrawPolygonFloor(ring, min, max, overheadY, overhead, tile: 1.1f);

        var steel = ShadeColor(Steel, 0.5f, 0.4f, Vector3.UnitY, LightDir);
        var light = ShadeColor(AccentCyan, 0.45f, 0.3f, -Vector3.UnitY, LightDir);
        var railZ = Math.Max(2f, size.Z * 0.82f);
        var railX = Math.Min(size.X * 0.43f, Math.Max(0.9f, size.X * 0.5f - 0.8f));
        var serviceY = overheadY - 0.12f;

        // Longitudinal overhead service rails stay in the side aisles, outside
        // the C40 footprint, so the bay remains clear above the cargo stack.
        _world.DrawCube(new Vector3(center.X - railX, serviceY, center.Z), 0.08f, 0.10f, railZ, steel);
        _world.DrawCube(new Vector3(center.X + railX, serviceY, center.Z), 0.08f, 0.10f, railZ, steel);

        // Recessed light strips give the hold an interior overhead instead of a
        // featureless black cutaway, without adding low beams through containers.
        var lightZ = center.Z + size.Z * 0.18f;
        _world.DrawCube(new Vector3(center.X - railX * 0.5f, serviceY - 0.04f, lightZ), 0.16f, 0.05f, size.Z * 0.34f, light);
        _world.DrawCube(new Vector3(center.X + railX * 0.5f, serviceY - 0.04f, lightZ), 0.16f, 0.05f, size.Z * 0.34f, light);
    }

    private void DrawCeilingAndLightStrip(Vector3 center, Vector3 size, float h, bool cutaway, Vector3 cutPt, Vector3 cutN)
    {
        var ceilingCenter = center + new Vector3(0, h - 0.04f, 0);
        if (cutaway && CulledByCutPlane(ceilingCenter, cutPt, cutN))
            return;

        // Continuous ceiling slab that actually encloses the room (inset so it doesn't z-fight walls).
        var ceiling = ShadeColor(Color.FromArgb(255, 64, 68, 74), 0.8f, 0.08f, -Vector3.UnitY, LightDir);
        _world.DrawCube(ceilingCenter, Math.Max(0.4f, size.X - 0.08f), 0.18f, Math.Max(0.4f, size.Z - 0.08f), ceiling);

        var alongZ = size.Z >= size.X;
        var cove = ShadeColor(AccentCyan, 0.45f, 0.3f, -Vector3.UnitY, LightDir);
        var coveY = ceilingCenter.Y - 0.14f;
        // Long fore-aft bars read as a hanging cyan pillar when the camera looks +Z (bridge).
        if (alongZ && size.Z > 6f)
        {
            // Keep the nearest luminaire out of the eye position.  A light
            // directly overhead in a narrow cabin reads as a cyan wall in a
            // perspective still, obscuring the actual compartment envelope.
            for (var t = 0.42f; t <= 0.86f; t += 0.22f)
            {
                var z = center.Z - size.Z * 0.5f + size.Z * t;
                _world.DrawCube(new Vector3(center.X, coveY, z), size.X * 0.52f, 0.05f, 0.2f, cove);
            }
        }
        else if (alongZ)
            _world.DrawCube(new Vector3(center.X, coveY, center.Z), Math.Min(0.28f, size.X * 0.18f), 0.05f, size.Z * 0.75f, cove);
        else
            _world.DrawCube(new Vector3(center.X, coveY, center.Z), size.X * 0.75f, 0.05f, Math.Min(0.28f, size.Z * 0.18f), cove);
    }

    private void DrawInteriorReviewOverhead(
        Vector3[] ring,
        float h,
        bool cutaway,
        Vector3 cutPt,
        Vector3 cutN)
    {
        // The inspection still is intentionally open at the camera side. A
        // thin overhead outline communicates the real ceiling datum without
        // turning a 2.1 m cabin or a tall engineering volume into a blank
        // near-field slab. The live viewer still receives the full ceiling.
        var cue = Color.FromArgb(190, 92, 124, 142);
        for (var i = 0; i < ring.Length; i++)
        {
            var a = ring[i] + new Vector3(0f, h * 0.98f, 0f);
            var b = ring[(i + 1) % ring.Length] + new Vector3(0f, h * 0.98f, 0f);
            var mid = (a + b) * 0.5f;
            if (cutaway && CulledByCutPlane(mid, cutPt, cutN))
                continue;
            _world.DrawLine(a, b, cue);
        }
    }

    private void DrawElevatorReviewCar()
    {
        var floor = _session.Document.Entities.FirstOrDefault(e =>
            e.Kind == "box"
            && string.Equals(e.Name, "outfit-ELEV_S-car-floor", StringComparison.OrdinalIgnoreCase));
        if (floor?.Points is not { Count: >= 2 })
            return;

        var center = SvgCoords.FromArray(floor.Points[0]);
        var half = SvgCoords.FromArray(floor.Points[1]);
        var min = center - new Vector3(MathF.Abs(half.X), MathF.Abs(half.Y), MathF.Abs(half.Z));
        var max = center + new Vector3(MathF.Abs(half.X), MathF.Abs(half.Y), MathF.Abs(half.Z));

        var ceiling = _session.Document.Entities.FirstOrDefault(e =>
            e.Kind == "box"
            && string.Equals(e.Name, "outfit-ELEV_S-car-ceiling", StringComparison.OrdinalIgnoreCase));
        var ceilingY = ceiling?.Points is { Count: >= 2 }
            ? SvgCoords.FromArray(ceiling.Points[0]).Y - MathF.Abs(SvgCoords.FromArray(ceiling.Points[1]).Y)
            : min.Y + 2.02f;
        var floorY = max.Y + 0.015f;
        var cue = Color.FromArgb(235, 104, 164, 184);
        var floorA = new Vector3(min.X, floorY, min.Z);
        var floorB = new Vector3(max.X, floorY, min.Z);
        var floorC = new Vector3(max.X, floorY, max.Z);
        var floorD = new Vector3(min.X, floorY, max.Z);
        _world.DrawLine(floorA, floorB, cue);
        _world.DrawLine(floorB, floorC, cue);
        _world.DrawLine(floorC, floorD, cue);
        _world.DrawLine(floorD, floorA, cue);

        // A light car outline gives the still a physical datum without
        // recreating the shell as four opaque solids.
        foreach (var p in new[] { floorA, floorB, floorC, floorD })
            _world.DrawLine(p, new Vector3(p.X, ceilingY, p.Z), cue);
        var roofA = new Vector3(min.X, ceilingY, min.Z);
        var roofB = new Vector3(max.X, ceilingY, min.Z);
        var roofC = new Vector3(max.X, ceilingY, max.Z);
        var roofD = new Vector3(min.X, ceilingY, max.Z);
        _world.DrawLine(roofA, roofB, cue);
        _world.DrawLine(roofB, roofC, cue);
        _world.DrawLine(roofC, roofD, cue);
        _world.DrawLine(roofD, roofA, cue);

        // The review camera faces the bow/fore car door at min.Z.  Show the
        // split-door clear opening, rather than a solid leaf across it.
        var doorZ = min.Z + 0.02f;
        var doorLow = floorY + 0.05f;
        var doorHigh = MathF.Min(ceilingY - 0.08f, floorY + 1.98f);
        var doorLeft = min.X + 0.10f;
        var doorRight = max.X - 0.10f;
        var doorColor = Color.FromArgb(255, 150, 194, 204);
        _world.DrawLine(new Vector3(doorLeft, doorLow, doorZ), new Vector3(doorLeft, doorHigh, doorZ), doorColor);
        _world.DrawLine(new Vector3(doorRight, doorLow, doorZ), new Vector3(doorRight, doorHigh, doorZ), doorColor);
        _world.DrawLine(new Vector3(doorLeft, doorHigh, doorZ), new Vector3(doorRight, doorHigh, doorZ), doorColor);
        _world.DrawLine(new Vector3((doorLeft + doorRight) * 0.5f, doorLow, doorZ),
            new Vector3((doorLeft + doorRight) * 0.5f, doorHigh, doorZ), doorColor);
    }

    private void DrawDeckPanelGrid(Vector3 min, Vector3 max, float h)
    {
        const float step = 1.2f;
        var line = Color.FromArgb(180, 70, 74, 78);
        for (var x = min.X; x <= max.X + 0.01f; x += step)
            _world.DrawLine(new Vector3(x, h, min.Z), new Vector3(x, h, max.Z), line);
        for (var z = min.Z; z <= max.Z + 0.01f; z += step)
            _world.DrawLine(new Vector3(min.X, h, z), new Vector3(max.X, h, z), line);
    }

    private static bool IsVaultedSpace(CadEntity space) =>
        space.Properties is not null
        && space.Properties.TryGetValue("vaulted", out var vaulted)
        && vaulted.ValueKind == System.Text.Json.JsonValueKind.True;

    private float VaultedCeilingAt(CadEntity space, Vector3 point, float floorY)
    {
        var loa = ShipDocumentMetrics.GetLoaMeters(_session.Document);
        var nominal = floorY + Math.Max(0.5f, space.Height);
        var crown = CalypsoLockGenerator.MaxUpInsidePublic(
            loa * 0.5f - point.Z,
            point.X,
            0.16f);
        return Math.Min(nominal, crown);
    }

    private void DrawVaultedLoungeCeiling(
        CadEntity space,
        Vector3[] ring,
        Vector3 min,
        Vector3 max,
        bool cutaway,
        Vector3 cutPt,
        Vector3 cutN)
    {
        var floorY = min.Y;
        var loa = ShipDocumentMetrics.GetLoaMeters(_session.Document);
        var roof = ShadeColor(Color.FromArgb(255, 64, 68, 74), 0.8f, 0.08f, -Vector3.UnitY, LightDir);
        var rib = ShadeColor(Steel, 0.45f, 0.45f, Vector3.UnitY, LightDir);
        var span = Math.Max(0.5f, max.Z - min.Z);
        const int samples = 18;
        var previousSections = Array.Empty<Vector3>();
        for (var i = 0; i <= samples; i++)
        {
            var t = i / (float)samples;
            var z = min.Z + span * t;
            var zStem = loa * 0.5f - z;
            var halfWidth = Math.Min(
                Math.Max(0.8f, (max.X - min.X) * 0.5f),
                Math.Max(0.8f, CalypsoLockGenerator.HalfBeamInsidePublic(zStem, floorY + 0.4f, 0.16f)));
            var xSections = new[]
            {
                -halfWidth,
                -halfWidth * 0.46f,
                halfWidth * 0.46f,
                halfWidth,
            };
            var currentSections = xSections
                .Select(x =>
                {
                    var p = new Vector3(x, floorY, z);
                    // The manufacturer hull crown is the hard upper limit.
                    // Do not lift a flat ceiling through the tapered bow just
                    // to preserve a nominal passenger-room height.
                    p.Y = VaultedCeilingAt(space, p, floorY);
                    return p;
                })
                .ToArray();

            if (previousSections.Length == currentSections.Length
                && (!cutaway || !CulledByCutPlane((previousSections[0] + currentSections[^1]) * 0.5f, cutPt, cutN)))
            {
                for (var section = 0; section < currentSections.Length - 1; section++)
                {
                    _world.DrawTriangle(previousSections[section], currentSections[section], currentSections[section + 1], roof);
                    _world.DrawTriangle(previousSections[section], currentSections[section + 1], previousSections[section + 1], roof);
                }
            }

            if (i > 0 && (!cutaway || !CulledByCutPlane(currentSections[1], cutPt, cutN)))
            {
                for (var section = 0; section < currentSections.Length; section++)
                    _world.DrawLine(previousSections[section], currentSections[section], rib);
            }

            previousSections = currentSections;
        }

        // Recessed longitudinal light strips follow the center of the vault;
        // they make the changing headroom legible without introducing a flat
        // rectangular ceiling into the bow taper.
        for (var i = 2; i < samples; i += 3)
        {
            var t = i / (float)samples;
            var z = min.Z + span * t;
            var p = new Vector3(0f, floorY, z);
            var top = VaultedCeilingAt(space, p, floorY);
            if (!cutaway || !CulledByCutPlane(new Vector3(0f, top, z), cutPt, cutN))
                _world.DrawCube(new Vector3(0f, top - 0.08f, z), 0.10f, 0.04f, Math.Max(0.35f, span / samples * 1.2f), AccentCyan);
        }
    }

    private void DrawVaultedPerimeterBulkheads(
        CadEntity space,
        Vector3[] ring,
        List<CadEntity>? openings,
        bool cutaway,
        Vector3 cutPt,
        Vector3 cutN)
    {
        var floorY = ring.Length > 0 ? ring[0].Y : 0f;
        foreach (var (a, b) in ring.Select((p, i) => (p, ring[(i + 1) % ring.Length])))
        {
            var mid = (a + b) * 0.5f;
            if (cutaway && CulledByCutPlane(mid, cutPt, cutN))
                continue;
            foreach (var (sa, sb) in SplitSegmentAroundOpenings(a, b, openings))
            {
                var panelFloor = Math.Max(floorY, Math.Min(sa.Y, sb.Y));
                var topA = VaultedCeilingAt(space, sa, panelFloor);
                var topB = VaultedCeilingAt(space, sb, panelFloor);
                var panelH = Math.Min(topA, topB) - panelFloor;
                if (panelH > 0.45f)
                {
                    var panelMid = (sa + sb) * 0.5f + new Vector3(0f, panelH * 0.5f, 0f);
                    if (!cutaway || !CulledByCutPlane(panelMid, cutPt, cutN))
                        DrawInteriorWallPanel(
                            new Vector3(sa.X, panelFloor, sa.Z),
                            new Vector3(sb.X, panelFloor, sb.Z),
                            panelH,
                            ribs: false,
                            fullHeight: true);
                }
            }
        }
    }

    private void DrawPerimeterBulkheads(
        Vector3[] ring, float h, List<CadEntity>? openings, bool cutaway, Vector3 cutPt, Vector3 cutN)
    {
        var airlockReview = _airlockReviewPose
                            && _session.SelectedSpace?.Name?.StartsWith("AIRLOCK_", StringComparison.OrdinalIgnoreCase) == true;
        var airlockPort = _session.SelectedSpace?.Name?.EndsWith("_port", StringComparison.OrdinalIgnoreCase) == true;
        var reviewStyle = _interiorEnsemble;
        var roomReview = reviewStyle is "cabin-review" or "engineering-review" or "elevator-review";
        BoundsOf(ring, out var reviewMin, out var reviewMax);

        // The physical walls remain authoritative in CAD and in the normal
        // live interior viewer. These named stills are inspection cutaways:
        // keep a thin boundary cue, but do not put the near pressure lining
        // between the camera and the room fit-out. Elevator car views omit
        // the shaft lining entirely because the car shell is the subject.
        if (reviewStyle == "elevator-review")
        {
            DrawInteriorReviewBoundary(ring, h, cutaway, cutPt, cutN);
            return;
        }

        for (var i = 0; i < ring.Length; i++)
        {
            var a = ring[i];
            var b = ring[(i + 1) % ring.Length];
            var mid = (a + b) * 0.5f;
            if (cutaway && CulledByCutPlane(mid, cutPt, cutN))
                continue;

            if (roomReview
                && IsReviewSideWall(a, b, reviewMin, reviewMax))
            {
                DrawInteriorReviewBoundaryEdge(a, b, h);
                continue;
            }

            // The dedicated airlock still is a controlled maintenance
            // cutaway.  Remove only the outboard service lining from the
            // presentation so the rack, controls, handhold, floor route, and
            // far pressure leaf can be inspected together.  This does not
            // change the CAD boundary or the normal live interior view.
            if (airlockReview && IsAirlockServiceWallEdge(a, b, airlockPort))
            {
                DrawAirlockReviewBackplane(a, b, h);
                continue;
            }

            // Carve door clearances so leaves sit in gaps (avoids z-fight pillars in hallways).
            foreach (var (sa, sb) in SplitSegmentAroundOpenings(a, b, openings))
                DrawInteriorWallPanel(sa, sb, h);
        }
    }

    private bool IsReviewSideWall(Vector3 a, Vector3 b, Vector3 min, Vector3 max)
    {
        var longitudinal = MathF.Abs(a.Z - b.Z) > MathF.Abs(a.X - b.X) * 1.5f;
        if (!longitudinal)
            return false;

        // For a centred cabin still, open the port side by convention. For
        // engineering, open whichever side the diagonal service-bay camera
        // is nearest to.
        var mid = (a + b) * 0.5f;
        var nearSide = _interiorEnsemble == "cabin-review"
            ? min.X
            : MathF.Abs(_interiorEye.X - min.X) <= MathF.Abs(_interiorEye.X - max.X)
                ? min.X
                : max.X;
        return MathF.Abs(mid.X - nearSide) < 0.22f;
    }

    private void DrawInteriorReviewBoundary(Vector3[] ring, float h, bool cutaway, Vector3 cutPt, Vector3 cutN)
    {
        for (var i = 0; i < ring.Length; i++)
        {
            var a = ring[i];
            var b = ring[(i + 1) % ring.Length];
            var mid = (a + b) * 0.5f;
            if (cutaway && CulledByCutPlane(mid, cutPt, cutN))
                continue;
            DrawInteriorReviewBoundaryEdge(a, b, h);
        }
    }

    private void DrawInteriorReviewBoundaryEdge(Vector3 a, Vector3 b, float h)
    {
        var cue = Color.FromArgb(220, 92, 124, 142);
        var lowA = a + new Vector3(0f, 0.04f, 0f);
        var lowB = b + new Vector3(0f, 0.04f, 0f);
        var highA = a + new Vector3(0f, h * 0.98f, 0f);
        var highB = b + new Vector3(0f, h * 0.98f, 0f);
        _world.DrawLine(lowA, lowB, cue);
        _world.DrawLine(highA, highB, cue);
        _world.DrawLine(lowA, highA, cue);
        _world.DrawLine(lowB, highB, cue);
    }

    private static bool IsAirlockServiceWallEdge(Vector3 a, Vector3 b, bool port)
    {
        var outboardX = port ? MathF.Min(a.X, b.X) : MathF.Max(a.X, b.X);
        var sameOutboardWall = MathF.Abs(a.X - outboardX) < 0.02f
                               && MathF.Abs(b.X - outboardX) < 0.02f;
        return sameOutboardWall && MathF.Abs(a.Z - b.Z) > 1.0f;
    }

    private void DrawAirlockReviewBackplane(Vector3 a, Vector3 b, float h)
    {
        var dir = b - a;
        dir.Y = 0f;
        var length = dir.Length();
        if (length < 0.05f)
            return;
        dir /= length;
        var cue = Color.FromArgb(210, 92, 108, 120);
        var lowA = a + new Vector3(0f, 0.05f, 0f);
        var lowB = b + new Vector3(0f, 0.05f, 0f);
        var highA = a + new Vector3(0f, h * 0.98f, 0f);
        var highB = b + new Vector3(0f, h * 0.98f, 0f);
        // Outline only: a solid review backplane can win the depth test over
        // the wall-mounted fit-out in the compact airlock projection.
        _world.DrawLine(lowA, lowB, cue);
        _world.DrawLine(highA, highB, cue);
        _world.DrawLine(lowA, highA, cue);
        _world.DrawLine(lowB, highB, cue);
    }

    /// <summary>Split wall edge into solid runs, carving out opening footprints that touch the edge.</summary>
    private static List<(float t0, float t1, CadEntity Opening)> GetOpeningCuts(
        Vector3 a, Vector3 b, List<CadEntity>? openings)
    {
        var result = new List<(float t0, float t1, CadEntity Opening)>();
        var dir = b - a;
        dir.Y = 0;
        var len = dir.Length();
        if (len < 0.05f || openings is not { Count: > 0 })
            return result;
        dir /= len;

        foreach (var opening in openings)
        {
            if (opening.Footprint is not { Count: >= 3 } fp)
                continue;
            BoundsOf(fp.Select(SvgCoords.FromArray).ToArray(), out var omin, out var omax);
            var oc = (omin + omax) * 0.5f;
            if (!ClosestPointOnSegmentXZ(a, b, oc, out var onEdge, out var t))
                continue;
            var dist = Vector2.Distance(new Vector2(onEdge.X, onEdge.Z), new Vector2(oc.X, oc.Z));
            var halfW = Math.Max(omax.X - omin.X, omax.Z - omin.Z) * 0.55f;
            if (dist > halfW + 0.35f)
                continue;
            var ht = Math.Clamp(halfW / len, 0.02f, 0.45f);
            result.Add((Math.Clamp(t - ht, 0f, 1f), Math.Clamp(t + ht, 0f, 1f), opening));
        }

        return result;
    }

    private static List<(Vector3 A, Vector3 B)> SplitSegmentAroundOpenings(Vector3 a, Vector3 b, List<CadEntity>? openings)
    {
        var result = new List<(Vector3, Vector3)>();
        var dir = b - a;
        dir.Y = 0;
        var len = dir.Length();
        if (len < 0.05f)
            return result;
        dir /= len;

        var cuts = GetOpeningCuts(a, b, openings)
            .Select(c => (c.t0, c.t1))
            .ToList();

        if (cuts.Count == 0)
        {
            result.Add((a, b));
            return result;
        }

        cuts.Sort((x, y) => x.t0.CompareTo(y.t0));
        // Merge overlapping cut intervals
        var merged = new List<(float t0, float t1)> { cuts[0] };
        for (var i = 1; i < cuts.Count; i++)
        {
            var last = merged[^1];
            if (cuts[i].t0 <= last.t1 + 0.01f)
                merged[^1] = (last.t0, Math.Max(last.t1, cuts[i].t1));
            else
                merged.Add(cuts[i]);
        }

        float cursor = 0f;
        foreach (var (t0, t1) in merged)
        {
            if (t0 - cursor > 0.02f)
                result.Add((a + dir * (cursor * len), a + dir * (t0 * len)));
            cursor = t1;
        }
        if (1f - cursor > 0.02f)
            result.Add((a + dir * (cursor * len), b));
        return result;
    }

    private static bool ClosestPointOnSegmentXZ(Vector3 a, Vector3 b, Vector3 p, out Vector3 onEdge) =>
        ClosestPointOnSegmentXZ(a, b, p, out onEdge, out _);

    private static bool ClosestPointOnSegmentXZ(Vector3 a, Vector3 b, Vector3 p, out Vector3 onEdge, out float t)
    {
        var ab = new Vector2(b.X - a.X, b.Z - a.Z);
        var len2 = ab.LengthSquared();
        if (len2 < 1e-8f)
        {
            onEdge = a;
            t = 0f;
            return false;
        }
        t = Math.Clamp(((p.X - a.X) * ab.X + (p.Z - a.Z) * ab.Y) / len2, 0f, 1f);
        onEdge = new Vector3(a.X + ab.X * t, a.Y, a.Z + ab.Y * t);
        return true;
    }

    private void DrawInteriorWallPanel(Vector3 a, Vector3 b, float h, bool ribs = true, bool fullHeight = false)
    {
        var dir = b - a;
        dir.Y = 0;
        var len = dir.Length();
        if (len < 0.05f)
            return;
        dir /= len;
        // Space rings are stored on the finished clear face.  The rendered
        // lining therefore belongs on the *outside* of that boundary.  The
        // canonical X/Z rings are clockwise when viewed from +Y; for that
        // winding, edge × Up points out of the clear volume.  Reversing this
        // cross product puts the lining into the room and makes every compact
        // cabin render smaller than the drawing authority.
        var normal = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY));
        var lining = ShadeColor(Lining, 0.8f, 0.05f, normal, LightDir);
        var steel = ShadeColor(Steel, 0.45f, 0.55f, normal, LightDir);
        // The space ring is the *inside face* of the finished boundary.  Put the
        // rendered lining outward on the structural wall centreline; moving it
        // inward would silently steal the 0.08 m wall stack from every cabin and
        // make the rendered clear envelope smaller than the CAD authority.
        var mid = Vector3.Lerp(a, b, 0.5f) + normal * 0.04f;
        // Normal compartments stay human-scale; the HOLD/ENG volume path opts
        // into its declared height so multi-deck pressure boundaries stay whole.
        var panelH = fullHeight ? Math.Max(0.05f, h) : Math.Min(h, 3.55f);

        // One continuous slab — dual bands z-fought and read as floating caps.
        DrawWallSlab(mid + new Vector3(0, panelH * 0.5f, 0), dir, len, panelH * 0.98f, 0.08f, lining);

        // Structural ribs only on long runs (skip narrow corridor clutter / cargo shaft).
        if (!ribs || len < 4.5f)
            return;
        const float spacing = 3.0f;
        for (var d = 1.0f; d < len - 0.5f; d += spacing)
        {
            var p = a + dir * d - normal * 0.02f;
            _world.DrawCube(p + new Vector3(0, panelH * 0.5f, 0), 0.06f, panelH * 0.88f, 0.06f, steel);
        }
    }

    private void DrawWallRibs(Vector3 a, Vector3 b, float h, Color color, bool wire = false)
    {
        var dir = b - a;
        dir.Y = 0;
        var len = dir.Length();
        if (len < 0.1f)
            return;
        dir /= len;
        const float spacing = 1.5f;
        for (var d = 0f; d <= len + 0.01f; d += spacing)
        {
            var p = a + dir * d;
            var center = p + new Vector3(0, h * 0.5f, 0);
            if (wire)
                _world.DrawCubeWiresV(center, new Vector3(0.07f, h, 0.07f), color);
            else
                _world.DrawCube(center, 0.07f, h, 0.07f, color);
        }
    }

    private void DrawDoorJamb(Vector3 a, Vector3 b, float h)
    {
        var jambH = Math.Min(h, 2.2f);
        var frame = ShadeColor(Steel, 0.4f, 0.45f, Vector3.UnitY, LightDir);
        _world.DrawCube(a + new Vector3(0, jambH * 0.5f, 0), 0.14f, jambH, 0.14f, frame);
        _world.DrawCube(b + new Vector3(0, jambH * 0.5f, 0), 0.14f, jambH, 0.14f, frame);
        var lintel = (a + b) * 0.5f + new Vector3(0, jambH, 0);
        var span = Vector3.Distance(new Vector3(a.X, 0, a.Z), new Vector3(b.X, 0, b.Z));
        _world.DrawCube(lintel, Math.Max(0.2f, span), 0.12f, 0.14f, frame);
    }

    private void DrawOpeningPlanSymbol(CadEntity opening)
    {
        if (opening.Footprint is not { Count: >= 3 } fp)
            return;
        var ring = fp.Select(SvgCoords.FromArray).ToArray();
        BoundsOf(ring, out var min, out var max);
        var c = (min + max) * 0.5f;
        c.Y = min.Y + 0.06f;
        var sx = Math.Max(0.35f, max.X - min.X);
        var sz = Math.Max(0.35f, max.Z - min.Z);
        var gap = Color.FromArgb(220, 28, 32, 38);
        var leaf = ShipCad.GetLeafState(opening) == ShipLeafState.Open
            ? Color.FromArgb(200, 72, 118, 88)
            : Color.FromArgb(200, 110, 92, 58);
        _world.DrawCube(c, sx * 1.02f, 0.05f, sz * 1.02f, gap);
        _world.DrawCube(c + new Vector3(0, 0.04f, 0), sx * 0.35f, 0.02f, sz * 0.12f, leaf);
    }

    private static bool IsExternalAccessOpening(CadEntity opening) =>
        opening.Properties is not null
        && opening.Properties.TryGetValue("externalAccess", out var external)
        && external.ValueKind == System.Text.Json.JsonValueKind.True;

    private void DrawExternalAccessFrame(CadEntity opening)
    {
        if (opening.Footprint is not { Count: >= 3 } fp)
            return;
        var ring = fp.Select(SvgCoords.FromArray).ToArray();
        var h = Math.Max(0.2f, opening.Height);
        var frame = ShadeColor(Steel, 0.45f, 0.4f, Vector3.UnitY, LightDir);
        for (var i = 0; i < ring.Length; i++)
        {
            var a = ring[i];
            var b = ring[(i + 1) % ring.Length];
            _world.DrawLine(a, b, frame);
            _world.DrawLine(a + new Vector3(0f, h, 0f), b + new Vector3(0f, h, 0f), frame);
            _world.DrawLine(a, a + new Vector3(0f, h, 0f), frame);
        }
    }

    private void DrawOpeningFrame(CadEntity opening)
    {
        // Entity already hierarchy-gated in the draw loop.
        if (opening.Footprint is not { Count: >= 3 } fp)
            return;
        var ring = fp.Select(SvgCoords.FromArray).ToArray();
        BoundsOf(ring, out var min, out var max);
        var c = (min + max) * 0.5f;
        var size = max - min;
        var h = Math.Max(1.8f, opening.Height > 0 ? opening.Height : 2.1f);
        var cutaway = _session.WireMeshMode == CalypsoWireMeshMode.CutawayPartial;
        GetCutPlane(cutaway, out var cutPt, out var cutN);
        if (cutaway && CulledByCutPlane(c + new Vector3(0, h * 0.5f, 0), cutPt, cutN))
            return;
        var frame = ShadeColor(Steel, 0.45f, 0.4f, Vector3.UnitY, LightDir);
        var sx = Math.Max(0.4f, size.X);
        var sz = Math.Max(0.2f, size.Z);
        var isAirlockPressureDoor = opening.Name is "D1-P" or "D1-S"
            or "D2-P" or "D2-S" or "D3-P" or "D3-S";
        if (_session.WireMeshMode == CalypsoWireMeshMode.Wire)
            _world.DrawCubeWiresV(c + new Vector3(0, h * 0.5f, 0), new Vector3(sx, h, sz), frame);
        // Airlock pressure doors already have their pressure boundary and
        // closed leaf.  The generic lintel is a presentation-only bar that
        // sits across the clear opening in an interior review, especially
        // when the near leaf is intentionally hidden to show the chamber.
        // Keep the perimeter outline in wire mode and keep generic lintels in
        // orbit, but do not put a bar across a D1/D2/D3 interior opening.
        if (!isAirlockPressureDoor || _session.ViewMode != CalypsoViewMode.Interior)
        {
            // Lintel flush to leaf top (steel — OpeningFrame amber reads as floating candy)
            _world.DrawCube(c + new Vector3(0, h * 0.95f, 0), sx * 1.02f, 0.1f, Math.Max(sx, sz) * 0.15f, frame);
        }

        var kind = opening.OpeningType ?? "door";
        var tag = opening.Properties is not null &&
                  opening.Properties.TryGetValue("tag", out var tagEl) &&
                  tagEl.ValueKind == System.Text.Json.JsonValueKind.String
            ? tagEl.GetString() ?? ""
            : "";
        var armored = opening.Name?.Contains("Armored", StringComparison.OrdinalIgnoreCase) == true
                      || tag.StartsWith("CD-", StringComparison.OrdinalIgnoreCase)
                      || (opening.Name?.Contains("Cargo Hatch", StringComparison.OrdinalIgnoreCase) ?? false);
        if (string.Equals(kind, "ramp", StringComparison.OrdinalIgnoreCase))
        {
            // Stepped wedge sloping aft (stern = +Z / max.Z side of footprint).
            var stepCount = 4;
            var rampW = Math.Max(2.5f, sx * 0.95f);
            var rampDepth = Math.Max(2.2f, sz);
            var amber = ShadeColor(Color.FromArgb(255, 140, 110, 55), 0.55f, 0.25f, Vector3.UnitY, LightDir);
            for (var i = 0; i < stepCount; i++)
            {
                var t = (i + 0.5f) / stepCount;
                var y = min.Y + 0.08f + i * (h * 0.22f);
                var z = max.Z - t * rampDepth;
                var thick = Math.Max(0.35f, rampDepth / stepCount);
                _world.DrawCube(new Vector3(c.X, y, z), rampW, 0.14f, thick, amber);
            }
            return;
        }

        // Open leaves: frame/lintel only — walkable clear opening (no slab through the hatch).
        if (ShipCad.GetLeafState(opening) == ShipLeafState.Open)
            return;

        // Door / hatch leaf: thickness always on the short footprint axis so mis-oriented
        // schedules can't fill a 2 m corridor with a face-on slab.
        var leafH = Math.Min(h, 2.05f);
        var leafThick = string.Equals(kind, "hatch", StringComparison.OrdinalIgnoreCase) ? 0.1f : 0.06f;
        var leafColor = armored
            ? ShadeColor(Color.FromArgb(255, 120, 105, 70), 0.45f, 0.4f, Vector3.UnitZ, LightDir)
            : ShadeColor(Color.FromArgb(255, 58, 62, 68), 0.5f, 0.4f, Vector3.UnitZ, LightDir);
        var face = Math.Max(sx, sz) * 0.88f;
        var leafDepth = Math.Clamp(Math.Min(sx, sz) * 0.35f, 0.05f, leafThick);
        // Skip absurd leaves that would still fill a corridor after orientation fix.
        if (Math.Min(sx, sz) > 1.2f && Math.Max(sx, sz) > 2.5f)
            return;
        if (sx >= sz)
            _world.DrawCube(c + new Vector3(0, leafH * 0.5f, 0), face, leafH * 0.9f, leafDepth, leafColor);
        else
            _world.DrawCube(c + new Vector3(0, leafH * 0.5f, 0), leafDepth, leafH * 0.9f, face, leafColor);
        _world.DrawCube(c + new Vector3(0, leafH * 0.45f, 0) + (sx >= sz ? new Vector3(face * 0.28f, 0, 0) : new Vector3(0, 0, face * 0.28f)),
            0.04f, 0.12f, 0.05f, AccentCyan);
    }

    private void DrawHookMarker(Vector3 p)
    {
        _world.DrawSphere(p + new Vector3(0, 1.2f, 0), 0.12f, AccentCyan);
        _world.DrawLine(p, p + new Vector3(0, 1.2f, 0), AccentCyan);
    }

    private void DrawWall(CadEntity wall)
    {
        // Entity already hierarchy-gated in the draw loop.
        if (_session.ViewMode == CalypsoViewMode.Interior
            && _session.SelectedSpace?.Name is { } selectedName
            && selectedName.StartsWith("AIRLOCK_", StringComparison.OrdinalIgnoreCase)
            && (wall.Name?.StartsWith("w-AIRLOCK", StringComparison.OrdinalIgnoreCase) == true
                || wall.Name?.StartsWith("shared-compartment-wall-d0-AIRLOCK", StringComparison.OrdinalIgnoreCase) == true))
        {
            // The selected airlock's ring is the authoritative pressure
            // boundary in an interior review.  Drawing the split wall
            // entities as well duplicates the lining slab and can cover the
            // narrow chamber from an access-side camera.
            return;
        }
        var segments = GetBaseline(wall);
        if (segments.Count == 0)
            return;

        // DK-001 plan: blue = shirt-sleeves passageway walls; red = transverse bulkheads/partitions.
        if (_session.ViewMode == CalypsoViewMode.Plan)
        {
            if (wall.Name?.StartsWith("hull", StringComparison.OrdinalIgnoreCase) == true)
                return;
            DrawPlanWallSegments(wall, segments);
            return;
        }

        var wire = _session.WireMeshMode == CalypsoWireMeshMode.Wire;
        var cutaway = _session.WireMeshMode == CalypsoWireMeshMode.CutawayPartial;
        GetCutPlane(cutaway, out var cutPt, out var cutN);

        var interior = _session.ViewMode == CalypsoViewMode.Interior;
        var matA = _session.ResolveShapeMaterial(wall.Sides?.A?.ShapeId ?? wall.ShapeId, WallFallback);
        var matB = _session.ResolveShapeMaterial(wall.Sides?.B?.ShapeId ?? wall.ShapeId, WallFallback);
        // Interior: prefer lining/steel over CAD zone colors on partitions.
        var colorA = interior ? Lining : matA.color;
        var colorB = interior ? Steel : matB.color;
        var halfT = Math.Max(0.05f, wall.Thickness * 0.5f);
        var h = Math.Max(0.5f, wall.Height);

        foreach (var (a, b) in segments)
        {
            var dir = b - a;
            dir.Y = 0;
            if (dir.LengthSquared() < 1e-6f)
                continue;
            dir = Vector3.Normalize(dir);
            var normalA = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY));
            var mid = (a + b) * 0.5f;
            var length = Vector3.Distance(new Vector3(a.X, 0, a.Z), new Vector3(b.X, 0, b.Z));
            var center = mid + new Vector3(0, h * 0.5f, 0);

            if (cutaway && CulledByCutPlane(center, cutPt, cutN))
                continue;

            if (wall.Name?.StartsWith("hull", StringComparison.OrdinalIgnoreCase) == true
                && (interior || cutaway || wire))
                continue;

            // Wire mode is an actual line presentation, including airtight
            // partitions and full-height HOLD/ENG boundaries.  The previous
            // exception made those walls opaque and was the source of the
            // apparently unremovable cargo-bay slab.
            var airtightPartition = wall.Name is { } an
                && (an.StartsWith("w-CORR", StringComparison.OrdinalIgnoreCase)
                    || an.StartsWith("w-CROSS", StringComparison.OrdinalIgnoreCase)
                    || an.StartsWith("w-ACCESS", StringComparison.OrdinalIgnoreCase)
                    || an.StartsWith("w-STAIRS", StringComparison.OrdinalIgnoreCase)
                    || an.StartsWith("w-ELEV", StringComparison.OrdinalIgnoreCase)
                    || an.StartsWith("w-AIRLOCK", StringComparison.OrdinalIgnoreCase)
                    || an.StartsWith("w-HOLD", StringComparison.OrdinalIgnoreCase)
                    || an.StartsWith("w-ENG", StringComparison.OrdinalIgnoreCase));

            if (wire)
            {
                _world.DrawLine(a + new Vector3(0, 0.04f, 0), b + new Vector3(0, 0.04f, 0), Bulkhead);
                _world.DrawLine(a + new Vector3(0, h, 0), b + new Vector3(0, h, 0), Bulkhead);
                DrawWallRibs(a, b, h, Steel, wire: true);
                continue;
            }

            // Interior: partitions are drawn via space perimeter (avoid double walls).
            if (interior)
                continue;

            if (cutaway || wire || airtightPartition)
            {
                var nm = wall.Name ?? "";
                var panelH = airtightPartition
                             && (nm.StartsWith("w-HOLD", StringComparison.OrdinalIgnoreCase)
                                 || nm.StartsWith("w-ENG", StringComparison.OrdinalIgnoreCase)
                                 || nm.StartsWith("w-AIRLOCK", StringComparison.OrdinalIgnoreCase))
                    ? h
                    : Math.Min(h, 3.5f);
                // Orbit/cutaway: steel panels only — blue shirt-sleeves legend is Plan view.
                DrawInteriorWallPanel(a, b, panelH, ribs: false);
                continue;
            }

            var offset = normalA * (halfT * 0.55f);
            var shadedA = ShadeColor(colorA, matA.roughness, matA.metalness, normalA, LightDir);
            var shadedB = ShadeColor(colorB, matB.roughness, matB.metalness, -normalA, LightDir);
            DrawWallSlab(center + offset, dir, length, h, halfT * 0.9f, shadedA);
            DrawWallSlab(center - offset, dir, length, h, halfT * 0.9f, shadedB);
            // No CubeWires in solid orbit — wireframe edges make the ship look like CAD greybox.

            if (wall.Name?.StartsWith("hull", StringComparison.OrdinalIgnoreCase) == true)
                DrawHullSeamsAndRivets(a, b, h, normalA);
        }
    }

    private void DrawHullSeamsAndRivets(Vector3 a, Vector3 b, float h, Vector3 outward)
    {
        var dir = b - a;
        dir.Y = 0;
        var len = dir.Length();
        if (len < 0.4f)
            return;
        dir /= len;
        var seam = Color.FromArgb(200, 90, 96, 104);
        var rivet = Color.FromArgb(255, 120, 126, 134);
        // Panel seam chords along baseline + mid height
        _world.DrawLine(a + outward * 0.12f, b + outward * 0.12f, seam);
        _world.DrawLine(a + new Vector3(0, h * 0.5f, 0) + outward * 0.12f, b + new Vector3(0, h * 0.5f, 0) + outward * 0.12f, seam);
        _world.DrawLine(a + new Vector3(0, h, 0) + outward * 0.12f, b + new Vector3(0, h, 0) + outward * 0.12f, seam);
        // Sparse rivet dots every ~1.7 m
        const float spacing = 1.7f;
        for (var d = 0.35f; d < len - 0.2f; d += spacing)
        {
            var p = a + dir * d + outward * 0.15f;
            _world.DrawSphere(p + new Vector3(0, 0.25f, 0), 0.05f, rivet);
            _world.DrawSphere(p + new Vector3(0, h * 0.5f, 0), 0.05f, rivet);
            _world.DrawSphere(p + new Vector3(0, h - 0.25f, 0), 0.05f, rivet);
        }
    }

    private void DrawWallSlab(Vector3 center, Vector3 dir, float length, float height, float thickness, Color color)
    {
        if (MathF.Abs(dir.X) < 0.15f || MathF.Abs(dir.Z) < 0.15f)
        {
            var sx = MathF.Abs(dir.X) >= MathF.Abs(dir.Z) ? length : thickness;
            var sz = MathF.Abs(dir.Z) > MathF.Abs(dir.X) ? length : thickness;
            _world.DrawCube(center, sx, height, sz, color);
            return;
        }

        // Diagonal hull: continuous strip of thin posts + top/bottom chords (not a cube lattice).
        var a = center - dir * (length * 0.5f) - new Vector3(0, height * 0.5f, 0);
        var b = center + dir * (length * 0.5f) - new Vector3(0, height * 0.5f, 0);
        _world.DrawLine(a, b, color);
        _world.DrawLine(a + new Vector3(0, height, 0), b + new Vector3(0, height, 0), color);
        const float step = 0.7f;
        for (var t = 0f; t <= 1.001f; t += step / Math.Max(0.7f, length))
        {
            var p = Vector3.Lerp(a, b, t);
            _world.DrawCube(p + new Vector3(0, height * 0.5f, 0), thickness, height, thickness, color);
        }
    }

    private void SyncCutPlane(bool cutaway)
    {
        if (!cutaway)
            return;

        Vector3 eye;
        if (_session.ViewMode == CalypsoViewMode.Interior)
            eye = _interiorEye;
        else if (_session.ViewMode == CalypsoViewMode.Orbit)
            eye = _orbit.BuildEyePosition();
        else
            eye = new Vector3(0f, 120f, 0.01f);

        if (_session.ViewMode == CalypsoViewMode.Interior)
        {
            var space = _session.SelectedSpace;
            var origin = space is not null
                ? CalypsoSession.SpaceCentroid(space) + new Vector3(0f, Math.Max(1.5f, space.Height * 0.4f), 0f)
                : new Vector3(0f, 4f, 0f);
            var towardEye = eye - origin;
            towardEye.Y = 0f;
            if (towardEye.LengthSquared() < 1e-4f)
                towardEye = Vector3.UnitX;
            _session.CutPlaneOrigin = origin;
            _session.CutPlaneNormal = Vector3.Normalize(towardEye);
            return;
        }

        // Orbit / plan: world longitudinal (default) or beam cut; normal faces camera.
        // Offset slides the invisible plane; user keys mark CutPlaneUserDriven.
        var axis = _session.CutPlaneLongitudinal ? Vector3.UnitX : Vector3.UnitZ;
        if (Vector3.Dot(eye - new Vector3(0f, 4f, 0f), axis) < 0f)
            axis = -axis;
        var maxOff = _session.CutPlaneLongitudinal ? 10f : 34f;
        var offset = Math.Clamp(_session.CutPlaneOffset, -maxOff, maxOff);
        _session.CutPlaneOffset = offset;
        // Origin sits on the cut axis; normal points at the camera (culled half-space).
        var mid = new Vector3(0f, 4f, 0f) + (_session.CutPlaneLongitudinal
            ? new Vector3(offset, 0f, 0f)
            : new Vector3(0f, 0f, offset));
        _session.CutPlaneOrigin = mid;
        _session.CutPlaneNormal = axis;
    }

    private void GetCutPlane(bool cutaway, out Vector3 cutPt, out Vector3 cutN)
    {
        if (!cutaway)
        {
            cutPt = default;
            cutN = default;
            return;
        }

        cutPt = _session.CutPlaneOrigin;
        cutN = _session.CutPlaneNormal;
        if (cutN.LengthSquared() < 1e-6f)
            cutN = Vector3.UnitX;
        else
            cutN = Vector3.Normalize(cutN);
    }

    /// <summary>True when <paramref name="p"/> is on the camera side of the slicing plane (culled).</summary>
    private static bool CulledByCutPlane(Vector3 p, Vector3 cutPt, Vector3 cutN) =>
        Vector3.Dot(p - cutPt, cutN) > 0f;

    private void DrawCutFaceCue()
    {
        var o = _session.CutPlaneOrigin;
        var n = _session.CutPlaneNormal;
        if (n.LengthSquared() < 1e-6f)
            return;
        n = Vector3.Normalize(n);
        // Edge strip in the plane: span along LOA (Z) for longitudinal cut, along beam (X) for beam cut.
        var along = MathF.Abs(n.X) > MathF.Abs(n.Z)
            ? new Vector3(0f, 0f, 1f)
            : new Vector3(1f, 0f, 0f);
        var cue = Color.FromArgb(160, 140, 125, 55);
        const float halfSpan = 34f;
        for (var y = 0.5f; y <= 11.5f; y += 3.5f)
        {
            var a = o + along * (-halfSpan) + new Vector3(0f, y - o.Y, 0f);
            var b = o + along * halfSpan + new Vector3(0f, y - o.Y, 0f);
            a -= n * Vector3.Dot(a - o, n);
            b -= n * Vector3.Dot(b - o, n);
            _world.DrawLine(a, b, cue);
        }
    }

    private static bool SpaceVisibleOnDeck(CadEntity space, int deck)
    {
        if (space.Level == deck)
            return true;
        if (space.Properties is null)
            return false;
        if (space.Properties.TryGetValue("volumeScope", out var scope)
            && scope.ValueKind == System.Text.Json.JsonValueKind.String
            && string.Equals(scope.GetString(), "vertical", StringComparison.OrdinalIgnoreCase))
            return deck is >= -1 and <= 1;
        if (space.Properties.TryGetValue("deckIndependent", out var independent)
            && independent.ValueKind == System.Text.Json.JsonValueKind.True)
            return deck is >= -1 and <= 1;
        if (space.Properties.TryGetValue("continuousVoid", out var cv) && cv.ValueKind == System.Text.Json.JsonValueKind.True)
            return deck is >= -1 and <= 1;
        if (space.Properties.TryGetValue("fullOah", out var fo) && fo.ValueKind == System.Text.Json.JsonValueKind.True)
            return deck is >= -1 and <= 1;
        return false;
    }

    private bool IsEntityInDeckScope(
        CadEntity entity,
        int? activeDeck,
        HashSet<int>? wallDecks)
    {
        if (activeDeck is not { } deck)
            return true;

        if (string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
            return SpaceVisibleOnDeck(entity, deck);

        if (string.Equals(entity.Kind, "wall", StringComparison.OrdinalIgnoreCase))
            return wallDecks is null || WallVisibleOnDecks(entity, wallDecks);

        if (string.Equals(entity.Kind, "opening", StringComparison.OrdinalIgnoreCase))
        {
            if (entity.Level == deck)
                return true;

            // A selected vertical volume is one compartment across the three
            // deck levels.  Its D1/D2/D3 or ENG interfaces remain in scope even
            // when the selected deck is only the source boundary deck.
            if (_session.ViewMode == CalypsoViewMode.Interior
                && (_session.SelectedSpace?.Name is "ENG" or "HOLD"))
            {
                return OpeningConnectsToSpace(entity, _session.SelectedSpace.Name);
            }

            return false;
        }

        if (string.Equals(entity.Kind, "box", StringComparison.OrdinalIgnoreCase))
        {
            // Historical outfit records were emitted with Deck=0 even when
            // their world placement belongs to DK-1 or DK+1.  In an interior
            // view the owning compartment and the physical box placement are
            // authoritative; otherwise a lounge cabinet can appear in a
            // crew cabin simply because both records carry Deck=0.
            if (entity.Name?.StartsWith("outfit-", StringComparison.OrdinalIgnoreCase) == true
                || entity.Name?.StartsWith("C40", StringComparison.OrdinalIgnoreCase) == true)
            {
                if (_session.ViewMode == CalypsoViewMode.Interior)
                    return IsInteriorBoxInScope(entity);
                if (_session.ViewMode == CalypsoViewMode.Plan)
                    return entity.Name.StartsWith("C40", StringComparison.OrdinalIgnoreCase)
                        ? deck == 0
                        : entity.Level == deck;
            }

            // Functional system boxes are room-owned, despite not carrying an
            // outfit-* prefix.  Their old unconditional visibility made DK-1
            // utility hardware and DK+1 stores appear in unrelated deck views,
            // and made an ENG system appear inside HOLD.  Scope them by the
            // active plan deck or by the selected compartment footprint.
            if (entity.Name?.StartsWith("sys-", StringComparison.OrdinalIgnoreCase) == true
                && entity.Properties is not null
                && entity.Properties.TryGetValue("interiorOnly", out var systemInterior)
                && systemInterior.ValueKind == System.Text.Json.JsonValueKind.True)
            {
                if (_session.ViewMode == CalypsoViewMode.Interior)
                    return IsInteriorSystemInScope(entity);
                if (_session.ViewMode == CalypsoViewMode.Plan)
                    return entity.Level == deck;
            }

            // Deck sandwich entities use a canonical name tag.  Their legacy
            // Deck field is likewise not reliable after the whole-ship deck
            // generator has emitted all three panels into one CAD document.
            if (_session.ViewMode != CalypsoViewMode.Interior
                && entity.Name is { } deckBox
                && deckBox.StartsWith("deck-sandwich-", StringComparison.OrdinalIgnoreCase))
                return DeckSandwichMatchesFilter(deckBox, deck);
        }

        // Most outfit records were emitted before the deck field became a
        // first-class property and therefore carry Deck=0.  Their world Y and
        // X/Z footprint are authoritative; do not use the stale field to hide
        // valid DK−1/DK+1 furnishing.
        return true;
    }

    private static bool WallVisibleOnDecks(CadEntity wall, HashSet<int> decks)
    {
        if (decks.Contains(wall.Level))
            return true;
        // ENG/HOLD are single full-height pressure volumes, anchored once in
        // the document.  Their boundary must remain present when DK-1, DK0,
        // or DK+1 is the active scope; they are not per-deck wall copies.
        if (wall.Height >= 8f
            && decks.Overlaps([-1, 0, 1])
            && wall.Properties is not null
            && wall.Properties.TryGetValue("volumeScope", out var scope)
            && scope.ValueKind == System.Text.Json.JsonValueKind.String
            && string.Equals(scope.GetString(), "vertical", StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    private bool IsInteriorBoxInScope(CadEntity box)
    {
        var name = box.Name ?? string.Empty;

        // Stair flights span more than the selected room's nominal 3.2 m
        // envelope.  Their explicit vertical-core tag is authoritative, so
        // do not reject an upper flight just because it lives above the
        // DK−1 source-space copy.
        if (box.Properties is not null
            && box.Properties.TryGetValue("verticalCore", out var core)
            && core.ValueKind == System.Text.Json.JsonValueKind.String
            && string.Equals(core.GetString(), "STAIRS_P", StringComparison.OrdinalIgnoreCase))
        {
            return _session.ViewMode == CalypsoViewMode.Interior
                   && string.Equals(_session.SelectedSpace?.Name, "STAIRS_P", StringComparison.OrdinalIgnoreCase);
        }

        if (name.StartsWith("C40", StringComparison.OrdinalIgnoreCase))
        {
            // ShowC40InInterior applies the final cargo-presentation rule;
            // this gate only keeps cargo from leaking into ordinary rooms.
            return _session.SelectedSpace?.Name is "HOLD"
                   || _interiorEnsemble is "catwalk-dk0" or "catwalk-clean";
        }

        if (!name.StartsWith("outfit-", StringComparison.OrdinalIgnoreCase))
            return true;

        var owner = _session.Spaces
            .Select(s => s.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(n => n!.Length)
            .FirstOrDefault(n => name.StartsWith($"outfit-{n}-", StringComparison.OrdinalIgnoreCase));

        // Cargo-door outfit markers have no compartment prefix.  They belong
        // to the opening/installation schedule; never let them decorate a
        // room shot.  The live opening and wall records provide the visible
        // hatch geometry.
        if (owner is null)
            return false;

        var ownerSpaces = _session.Spaces
            .Where(s => string.Equals(s.Name, owner, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (ownerSpaces.Count == 0)
            return false;

        var visible = ownerSpaces.Any(space =>
            InteriorSpaceVisible(space, space.Id == _session.SelectedSpaceId));
        if (!visible)
            return false;

        // The name identifies the intended room; confirm the emitted solid is
        // actually inside that room's plan ring and vertical envelope.  This
        // catches a future mis-placement even if a prefix is copied correctly.
        if (box.Points is not { Count: >= 2 })
            return false;
        var center = SvgCoords.FromArray(box.Points[0]);
        var half = SvgCoords.FromArray(box.Points[1]);
        foreach (var space in ownerSpaces)
        {
            if (space.Points is not { Count: >= 3 } points)
                continue;
            var ring = points.Select(SvgCoords.FromArray).ToArray();
            var floor = ring.Min(p => p.Y);
            var roof = floor + Math.Max(0.5f, space.Height);
            var bottom = center.Y - Math.Abs(half.Y);
            var top = center.Y + Math.Abs(half.Y);
            if (PointInPolygonXZ(center, ring)
                && bottom >= floor - 0.12f
                && top <= roof + 0.12f)
                return true;
        }

        return false;
    }

    private bool IsInteriorSystemInScope(CadEntity box)
    {
        var selected = _session.SelectedSpace;
        if (selected is null)
            return box.Level == (_session.DeckFilter ?? box.Level);

        return BoxOccupiesSpace(box, selected);
    }

    private static bool BoxOccupiesSpace(CadEntity box, CadEntity space)
    {
        if (box.Points is not { Count: >= 2 }
            || space.Points is not { Count: >= 3 })
            return false;

        var center = SvgCoords.FromArray(box.Points[0]);
        var half = SvgCoords.FromArray(box.Points[1]);
        var ring = space.Points.Select(SvgCoords.FromArray).ToArray();
        var floor = ring.Min(p => p.Y);
        var roof = floor + Math.Max(0.5f, space.Height);
        var bottom = center.Y - Math.Abs(half.Y);
        var top = center.Y + Math.Abs(half.Y);
        return PointInPolygonXZ(center, ring)
               && bottom >= floor - 0.12f
               && top <= roof + 0.12f;
    }

    private static void BoundsOf(Vector3[] ring, out Vector3 min, out Vector3 max)
    {
        min = ring[0];
        max = ring[0];
        foreach (var p in ring)
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
    }

    private static Color ShadeColor(Color albedo, float roughness, float metalness, Vector3 normal, Vector3 lightDir)
    {
        roughness = Math.Clamp(roughness, 0f, 1f);
        metalness = Math.Clamp(metalness, 0f, 1f);

        var n = Vector3.Normalize(normal);
        var l = Vector3.Normalize(lightDir);
        var diff = MathF.Max(0f, Vector3.Dot(n, l));

        var ambient = 0.22f;
        var diffuseTerm = 0.55f + diff * 0.55f * (1f - roughness * 0.35f);
        var specularTerm = metalness * (1f - roughness) * MathF.Pow(diff, 12f) * 0.45f;

        var ar = albedo.R / 255f;
        var ag = albedo.G / 255f;
        var ab = albedo.B / 255f;

        var r = Math.Clamp(ambient * ar + diffuseTerm * ar + specularTerm, 0f, 1f);
        var g = Math.Clamp(ambient * ag + diffuseTerm * ag + specularTerm, 0f, 1f);
        var b = Math.Clamp(ambient * ab + diffuseTerm * ab + specularTerm, 0f, 1f);

        return Color.FromArgb(255, (int)(r * 255f), (int)(g * 255f), (int)(b * 255f));
    }

    private bool SegmentIntersectsOpening(Vector3 a, Vector3 b, List<CadEntity> openings)
    {
        foreach (var opening in openings)
        {
            if (SegmentIntersectsOpening(a, b, opening))
                return true;
        }

        return false;
    }

    private static bool SegmentIntersectsOpening(Vector3 a, Vector3 b, CadEntity opening)
    {
        if (opening.Footprint is not { Count: >= 3 } fp)
            return false;

        var cx = 0f;
        var cz = 0f;
        foreach (var p in fp)
        {
            var v = SvgCoords.FromArray(p);
            cx += v.X;
            cz += v.Z;
        }
        cx /= fp.Count;
        cz /= fp.Count;

        var maxD2 = 0f;
        foreach (var p in fp)
        {
            var v = SvgCoords.FromArray(p);
            var dx = v.X - cx;
            var dz = v.Z - cz;
            maxD2 = MathF.Max(maxD2, dx * dx + dz * dz);
        }

        var radius = MathF.Sqrt(maxD2);
        var mid = (a + b) * 0.5f;
        var ddx = mid.X - cx;
        var ddz = mid.Z - cz;
        var dist = MathF.Sqrt(ddx * ddx + ddz * ddz);

        return dist <= radius * 1.15f + 0.03f;
    }

    private static bool IsStructureBox(CadEntity box)
    {
        if (IsStructureMesh(box))
            return true;
        if (box.LayerId == LayerStruct)
            return true;
        var n = box.Name ?? "";
        return n.StartsWith("frame-", StringComparison.OrdinalIgnoreCase)
               || n.StartsWith("bh-", StringComparison.OrdinalIgnoreCase)
               || n.StartsWith("girder-", StringComparison.OrdinalIgnoreCase)
               || n.StartsWith("primary-keel", StringComparison.OrdinalIgnoreCase)
               || n.StartsWith("thrust-spine", StringComparison.OrdinalIgnoreCase)
               || n.StartsWith("cargo-floor-", StringComparison.OrdinalIgnoreCase)
               || n.StartsWith("deck-edge-", StringComparison.OrdinalIgnoreCase)
               || n.Contains("-deckbeam-", StringComparison.OrdinalIgnoreCase)
               || n.StartsWith("deck-sandwich-", StringComparison.OrdinalIgnoreCase)
               || n.StartsWith("stringer-", StringComparison.OrdinalIgnoreCase)
               || n.StartsWith("coaming-", StringComparison.OrdinalIgnoreCase)
               || n.StartsWith("ramp-aft", StringComparison.OrdinalIgnoreCase)
               || n.StartsWith("shell-panel-", StringComparison.OrdinalIgnoreCase)
               || n.StartsWith("shell-stiffener-", StringComparison.OrdinalIgnoreCase);
    }

    private static CalypsoVisualLayers StructureFlagForBox(CadEntity box)
    {
        var n = box.Name ?? "";
        var outer = IsOuterHullMember(n) ? CalypsoVisualLayers.OuterHull : CalypsoVisualLayers.None;

        // Semantic stamps first (CadSystem / CadPartKind) — independent of Name prefixes.
        if (box.Properties is not null
            && box.Properties.TryGetValue("cadPartKind", out var kindEl)
            && kindEl.ValueKind == System.Text.Json.JsonValueKind.String
            && Enum.TryParse<Model.CadPartKind>(kindEl.GetString(), ignoreCase: true, out var kind))
        {
            var fromKind = kind switch
            {
                // Ring + chords only — transverse deckbeams belong under Longitudinals (UI: girders/deckbeams).
                Model.CadPartKind.RingFrame or Model.CadPartKind.WebFrame
                    or Model.CadPartKind.AnnularWebPlate or Model.CadPartKind.DeckChord
                    or Model.CadPartKind.RingFlange or Model.CadPartKind.WebStiffener =>
                    CalypsoVisualLayers.Frames | outer,
                Model.CadPartKind.DeckBeam =>
                    CalypsoVisualLayers.Longitudinals | outer,
                Model.CadPartKind.BulkheadPlate => CalypsoVisualLayers.Bulkheads,
                Model.CadPartKind.StructuralBracket
                    or Model.CadPartKind.PartitionTieBracket => CalypsoVisualLayers.Joinery,
                Model.CadPartKind.PartitionAttachmentPost or Model.CadPartKind.PartitionAttachmentRail
                    or Model.CadPartKind.PortalJamb or Model.CadPartKind.PortalHeader =>
                    CalypsoVisualLayers.Frames | CalypsoVisualLayers.Joinery,
                Model.CadPartKind.DeckPanel => DeckPlateFlags(box) | outer,
                Model.CadPartKind.LongitudinalGirder or Model.CadPartKind.ThrustMember
                    or Model.CadPartKind.DeckEdgeGirder =>
                    CalypsoVisualLayers.Longitudinals | outer,
                // Continuous knuckle paths: show with open-web frames AND girders (not shell-only).
                Model.CadPartKind.HullStringer or Model.CadPartKind.KnuckleStringer
                    or Model.CadPartKind.HullStiffener =>
                    CalypsoVisualLayers.Frames | CalypsoVisualLayers.Longitudinals
                    | CalypsoVisualLayers.OuterHull,
                Model.CadPartKind.ShellPanel => CalypsoVisualLayers.HullShell,
                _ => CalypsoVisualLayers.None,
            };
            if (fromKind != CalypsoVisualLayers.None)
                return fromKind;
        }

        return FallbackStructureFlags(box, n, outer);
    }

    private static CalypsoVisualLayers FallbackStructureFlags(CadEntity box, string n, CalypsoVisualLayers outer)
    {
        if (box.Properties is not null
            && box.Properties.TryGetValue("structuralRole", out var roleEl)
            && roleEl.ValueKind == System.Text.Json.JsonValueKind.String)
        {
            var role = roleEl.GetString() ?? "";
            if (string.Equals(role, "TransverseFrame", StringComparison.OrdinalIgnoreCase))
                return CalypsoVisualLayers.Frames | outer;
            if (string.Equals(role, "StructuralBracket", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "PartitionAttachment", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "PortalFrame", StringComparison.OrdinalIgnoreCase))
                return CalypsoVisualLayers.Frames | CalypsoVisualLayers.Joinery;
            if (string.Equals(role, "PressureBulkhead", StringComparison.OrdinalIgnoreCase))
                return CalypsoVisualLayers.Bulkheads;
            if (string.Equals(role, "StructuralDeck", StringComparison.OrdinalIgnoreCase))
            {
                // Deck-edge girders are longitudinal load paths, not sandwich face sheets.
                if (n.StartsWith("deck-edge-", StringComparison.OrdinalIgnoreCase))
                    return CalypsoVisualLayers.Longitudinals | outer;
                return DeckPlateFlags(box) | outer;
            }
            if (string.Equals(role, "LongitudinalGirder", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "ThrustStructure", StringComparison.OrdinalIgnoreCase))
                return CalypsoVisualLayers.Longitudinals | outer;
            if (string.Equals(role, "ShellStiffener", StringComparison.OrdinalIgnoreCase))
                return CalypsoVisualLayers.Frames | CalypsoVisualLayers.Longitudinals
                       | CalypsoVisualLayers.OuterHull;
            if (string.Equals(role, "ShellPanel", StringComparison.OrdinalIgnoreCase))
                return CalypsoVisualLayers.HullShell;
        }

        if (n.StartsWith("shell-panel-", StringComparison.OrdinalIgnoreCase))
            return CalypsoVisualLayers.HullShell;
        if (n.StartsWith("shell-stiffener-", StringComparison.OrdinalIgnoreCase))
            return CalypsoVisualLayers.Frames | CalypsoVisualLayers.Longitudinals
                   | CalypsoVisualLayers.OuterHull;
        // Knuckle / plating-join stringers before generic stringer- (same continuous outer cage).
        if (n.StartsWith("stringer-knuckle-", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("stringer-join-", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("stringer-", StringComparison.OrdinalIgnoreCase))
            return CalypsoVisualLayers.Frames | CalypsoVisualLayers.Longitudinals
                   | CalypsoVisualLayers.OuterHull;
        if (n.Contains("-int-post-", StringComparison.OrdinalIgnoreCase)
            || n.Contains("-int-jamb-", StringComparison.OrdinalIgnoreCase)
            || n.Contains("-int-hdr-", StringComparison.OrdinalIgnoreCase)
            || n.Contains("-int-rail-", StringComparison.OrdinalIgnoreCase))
            return CalypsoVisualLayers.Frames | CalypsoVisualLayers.Joinery;
        if (n.Contains("-join-", StringComparison.OrdinalIgnoreCase)
            || n.Contains("-deckseat-", StringComparison.OrdinalIgnoreCase))
            return CalypsoVisualLayers.Joinery;
        // frame-*-deckbeam-* before generic frame- (deckbeams are Longitudinals, not open webs).
        if (n.Contains("-deckbeam-", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("girder-", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("primary-keel", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("thrust-spine", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("cargo-floor-", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("deck-edge-", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("coaming-", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("ramp-aft", StringComparison.OrdinalIgnoreCase))
            return CalypsoVisualLayers.Longitudinals | outer;
        if (n.StartsWith("frame-", StringComparison.OrdinalIgnoreCase))
            return CalypsoVisualLayers.Frames | outer;
        if (n.StartsWith("bh-", StringComparison.OrdinalIgnoreCase))
            return CalypsoVisualLayers.Bulkheads;
        if (n.StartsWith("deck-sandwich-", StringComparison.OrdinalIgnoreCase))
            return DeckPlateFlags(box) | outer;
        // Unclassified structure: do not flood every layer — Joinery as least-surprise inspect bucket.
        return CalypsoVisualLayers.Joinery;
    }

    private static bool DeckSandwichMatchesFilter(string name, int deckFilter)
    {
        var tag = deckFilter < 0 ? "dkm1" : $"dk{deckFilter}";
        return name.Contains($"-{tag}-", StringComparison.OrdinalIgnoreCase)
               || name.Contains($"-{tag}-corr", StringComparison.OrdinalIgnoreCase);
    }

    private static CalypsoVisualLayers DeckPlateFlags(CadEntity box)
    {
        var n = box.Name ?? "";
        var surface = box.Properties is not null
                      && box.Properties.TryGetValue("deckSurface", out var s)
                      && s.ValueKind == System.Text.Json.JsonValueKind.String
            ? s.GetString()
            : null;
        var inspectSample = box.Properties is not null
                            && box.Properties.TryGetValue("deckInspectSample", out var sample)
                            && sample.ValueKind is System.Text.Json.JsonValueKind.True;
        if (string.Equals(surface, "face", StringComparison.OrdinalIgnoreCase)
            || n.Contains("-face-", StringComparison.OrdinalIgnoreCase))
            return CalypsoVisualLayers.DeckFaces | CalypsoVisualLayers.DeckPlates;
        if (string.Equals(surface, "peri", StringComparison.OrdinalIgnoreCase)
            || n.Contains("-peri-", StringComparison.OrdinalIgnoreCase))
            return CalypsoVisualLayers.DeckPerimeters | CalypsoVisualLayers.DeckPlates;
        if (string.Equals(surface, "core", StringComparison.OrdinalIgnoreCase)
            || n.Contains("-rib-", StringComparison.OrdinalIgnoreCase))
        {
            var flags = CalypsoVisualLayers.DeckCores | CalypsoVisualLayers.DeckPlates;
            if (inspectSample)
                flags |= CalypsoVisualLayers.DeckCoresSparse;
            return flags;
        }

        return CalypsoVisualLayers.DeckPlates | CalypsoVisualLayers.DeckFaces
               | CalypsoVisualLayers.DeckCores | CalypsoVisualLayers.DeckPerimeters;
    }

    /// <summary>
    /// Members of the outer IML cage (HOLD-noshell language): rings, skin stringers/girders,
    /// holdfloor chords, DK−1 sandwich only — not BH plates or internal frame chords.
    /// </summary>
    private static bool IsOuterHullMember(string n)
    {
        if (n.StartsWith("stringer-join-", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("stringer-knuckle-", StringComparison.OrdinalIgnoreCase))
            return true;
        if (n.Contains("-ring-", StringComparison.OrdinalIgnoreCase))
            return true;
        if (n.Contains("-holdfloor", StringComparison.OrdinalIgnoreCase))
            return true;
        if (n.StartsWith("girder-", StringComparison.OrdinalIgnoreCase))
            return true;
        if (n.StartsWith("stringer-", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("shell-stiffener-", StringComparison.OrdinalIgnoreCase))
            return true;
        // HOLD floor chord only — full-LOA sandwich sole turns the cage into a slab (not HOLD-noshell).
        return false;
    }

    private bool IsBoxLayerVisible(CadEntity box) =>
        _session.Visibility.IsEntityEffectivelyVisible(box.Id)
        && IsVisualLayerVisible(box);

    private bool IsVisualLayerVisible(CadEntity entity)
    {
        var layers = _session.VisualLayers;
        var name = entity.Name ?? string.Empty;

        if (string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
            return layers.HasFlag(CalypsoVisualLayers.SpaceFinish);

        if (string.Equals(entity.Kind, "wall", StringComparison.OrdinalIgnoreCase))
        {
            if (name.StartsWith("hull", StringComparison.OrdinalIgnoreCase))
                return layers.HasFlag(CalypsoVisualLayers.HullShell);

            // Airlock walls are pressure-boundary partitions.  They remain
            // visible in ordinary interior shots through Partitions, while a
            // pressure/airlock inspection can request them explicitly.
            return layers.HasFlag(CalypsoVisualLayers.Partitions)
                   || (name.StartsWith("w-AIRLOCK", StringComparison.OrdinalIgnoreCase)
                       && layers.HasFlag(CalypsoVisualLayers.Airlocks));
        }

        if (string.Equals(entity.Kind, "opening", StringComparison.OrdinalIgnoreCase))
        {
            var airlockOpening = name is "D1-P" or "D1-S" or "D2-P" or "D2-S" or "D3-P" or "D3-S"
                                 || name.Contains("AIRLOCK", StringComparison.OrdinalIgnoreCase);
            return layers.HasFlag(CalypsoVisualLayers.Openings)
                   || (airlockOpening && layers.HasFlag(CalypsoVisualLayers.Airlocks));
        }

        if (string.Equals(entity.Kind, "mesh", StringComparison.OrdinalIgnoreCase))
        {
            if (CalypsoExterior.IsExteriorDrawable(entity)
                || string.Equals(name, "int-iml-hull", StringComparison.OrdinalIgnoreCase))
                return layers.HasFlag(CalypsoVisualLayers.HullShell);

            if (IsStructureMesh(entity))
                return HasAnyVisualFlag(StructureFlagForBox(entity), layers);

            return false;
        }

        if (string.Equals(entity.Kind, "box", StringComparison.OrdinalIgnoreCase))
        {
            if (name.StartsWith("C40", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("cargo-", StringComparison.OrdinalIgnoreCase))
                return layers.HasFlag(CalypsoVisualLayers.Cargo);

            if (IsStructureBox(entity))
                return HasAnyVisualFlag(StructureFlagForBox(entity), layers);

            if (name.StartsWith("outfit-", StringComparison.OrdinalIgnoreCase))
                return layers.HasFlag(CalypsoVisualLayers.Outfit);

            // Unclassified exterior boxes are system/exterior hardware.  They
            // are useful in orbit, but must not leak into a shirtsleeves room.
            if (IsExteriorEntity(entity))
                return layers.HasFlag(CalypsoVisualLayers.HullShell)
                       || layers.HasFlag(CalypsoVisualLayers.Ship);

            return true;
        }

        if (CalypsoExterior.IsExteriorDrawable(entity))
            return layers.HasFlag(CalypsoVisualLayers.HullShell)
                   || layers.HasFlag(CalypsoVisualLayers.Ship);

        return true;
    }

    private static bool HasAnyVisualFlag(CalypsoVisualLayers required, CalypsoVisualLayers active) =>
        required == CalypsoVisualLayers.None || (required & active) != 0;

    private static bool IsExteriorEntity(CadEntity entity) =>
        entity.Properties is not null
        && entity.Properties.TryGetValue("exterior", out var exterior)
        && exterior.ValueKind == System.Text.Json.JsonValueKind.True;

    private static bool IsInteriorPortalFrameDetail(CadEntity entity)
    {
        if (entity.Kind is not "box")
            return false;

        var name = entity.Name ?? string.Empty;
        if (name.Contains("-int-jamb-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-int-hdr-", StringComparison.OrdinalIgnoreCase))
            return true;

        return entity.Properties is not null
               && entity.Properties.TryGetValue("cadPartKind", out var kind)
               && kind.ValueKind == System.Text.Json.JsonValueKind.String
               && kind.GetString() is "PortalJamb" or "PortalHeader";
    }

    private SortedSet<float> BulkheadWorldStations()
    {
        var loa = ShipDocumentMetrics.GetLoaMeters(_session.Document);
        var halfLoa = loa * 0.5f;
        var stations = new SortedSet<float>();
        foreach (var bh in CalypsoBulkheads.BuildSchedule(loa, CadJsonStructureQuery.StationMap(_session.Document)))
            stations.Add(halfLoa - bh.ZStem);
        return stations;
    }

    /// <summary>
    /// Plan: full-beam red line per structural BH station (CAL-INT-GA-001 / user legend).
    /// Shirt-sleeves cuts are shown in blue passageway fill — not as a missing red center gap.
    /// Dense bh-* remnant boxes are skipped (noise).
    /// </summary>
    private void DrawPlanBulkheadStations()
    {
        if (_session.ViewMode != CalypsoViewMode.Plan)
            return;

        var stations = BulkheadWorldStations();
        if (stations.Count == 0)
        {
            foreach (var e in _session.Document.Entities)
            {
                if (e.Kind != "box" || e.Name?.StartsWith("bh-", StringComparison.OrdinalIgnoreCase) != true)
                    continue;
                if (e.Points is not { Count: >= 2 })
                    continue;
                var c = SvgCoords.FromArray(e.Points[0]);
                stations.Add(MathF.Round(c.Z * 2f) / 2f);
            }
        }

        foreach (var z in stations)
            _world.DrawCube(new Vector3(0f, 0.18f, z), 18.5f, 0.22f, 0.32f, PlanBulkheadRed);
    }

    /// <summary>
    /// Plan wall legend: blue = shirt-sleeves passageway; muted gray = room lining.
    /// Structural BH stations are drawn only by <see cref="DrawPlanBulkheadStations"/> (red).
    /// </summary>
    private void DrawPlanWallSegments(CadEntity wall, List<(Vector3 A, Vector3 B)> segments)
    {
        var nm = wall.Name ?? "";
        var passage = nm.StartsWith("w-CORR", StringComparison.OrdinalIgnoreCase)
                      || nm.StartsWith("w-CROSS", StringComparison.OrdinalIgnoreCase)
                      || nm.StartsWith("w-ACCESS", StringComparison.OrdinalIgnoreCase)
                      || nm.StartsWith("w-STAIRS", StringComparison.OrdinalIgnoreCase)
                      || nm.StartsWith("w-ELEV", StringComparison.OrdinalIgnoreCase)
                      || nm.StartsWith("w-AIRLOCK", StringComparison.OrdinalIgnoreCase);

        foreach (var (a, b) in segments)
        {
            var dx = MathF.Abs(b.X - a.X);
            var dz = MathF.Abs(b.Z - a.Z);
            var len = MathF.Sqrt(dx * dx + dz * dz);
            if (len < 0.05f)
                continue;
            var mid = (a + b) * 0.5f;
            mid.Y = 0.14f;
            Color color;
            float thick;
            if (passage)
            {
                color = PlanPassageBlue;
                thick = 0.22f;
            }
            else
            {
                // Room partitions stay muted — red is reserved for structural BH stations.
                color = Color.FromArgb(220, 90, 94, 100);
                thick = 0.1f;
            }

            var sx = dx >= dz ? len : thick;
            var sz = dz > dx ? len : thick;
            _world.DrawCube(mid, sx, 0.18f, sz, color);
        }
    }

    private static bool IsStructureWebPlate(CadEntity box)
    {
        var n = box.Name ?? "";
        return n.Contains("-web-", StringComparison.OrdinalIgnoreCase)
               || n.Contains("webplate", StringComparison.OrdinalIgnoreCase)
               || n.Contains("-web-solid-", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True when a structure box overlaps the selected interior space (or catwalk ensemble).</summary>
    private bool StructureTouchesSelectedInterior(CadEntity box)
    {
        if (box.Points is not { Count: >= 2 })
            return false;
        var c = SvgCoords.FromArray(box.Points[0]);
        var he = SvgCoords.FromArray(box.Points[1]);
        var bmin = c - new Vector3(Math.Abs(he.X), Math.Abs(he.Y), Math.Abs(he.Z));
        var bmax = c + new Vector3(Math.Abs(he.X), Math.Abs(he.Y), Math.Abs(he.Z));

        foreach (var space in InteriorSpacesForStructureFilter())
        {
            if (space.Points is not { Count: >= 3 } pts)
                continue;
            BoundsOf(pts.Select(SvgCoords.FromArray).ToArray(), out var smin, out var smax);
            // Pad so frames that form the space boundary still count.
            const float pad = 0.85f;
            smin -= new Vector3(pad, 0.4f, pad);
            smax += new Vector3(pad, 0.4f, pad);
            if (bmax.X >= smin.X && bmin.X <= smax.X
                && bmax.Y >= smin.Y && bmin.Y <= smax.Y
                && bmax.Z >= smin.Z && bmin.Z <= smax.Z)
                return true;
        }

        return false;
    }

    private IEnumerable<CadEntity> InteriorSpacesForStructureFilter()
    {
        if (_interiorEnsemble == "catwalk-dk0")
        {
            foreach (var s in _session.Spaces)
            {
                var nm = s.Name ?? "";
                if (nm is "HOLD" or "CORR_P" or "CORR_S" or "CROSSING" or "ENG")
                    yield return s;
            }

            yield break;
        }

        if (_session.SelectedSpace is { } sel)
            yield return sel;
    }

    private bool IsEntityVisibleForLayers(CadEntity entity) =>
        _session.Visibility.IsEntityEffectivelyVisible(entity.Id);

    private void DrawPassagewayCutoutHighlights()
    {
        GetCutPlane(true, out var cutPt, out var cutN);
        var voidColor = Color.FromArgb(56, 90, 170, 190);
        foreach (var opening in _session.Document.Entities.Where(e => e.Kind == "opening"))
        {
            if (opening.Footprint is not { Count: >= 3 } fp)
                continue;
            var ring = fp.Select(SvgCoords.FromArray).ToArray();
            BoundsOf(ring, out var min, out var max);
            var c = (min + max) * 0.5f;
            c.Y = min.Y + Math.Max(0.08f, (max.Y - min.Y) * 0.5f);
            if (CulledByCutPlane(c, cutPt, cutN))
                continue;
            _world.DrawCube(
                c,
                Math.Max(0.45f, max.X - min.X + 0.08f),
                Math.Max(0.45f, max.Y - min.Y + 0.08f),
                Math.Max(0.25f, max.Z - min.Z + 0.08f),
                voidColor);
        }

        foreach (var space in _session.Spaces.Where(s =>
                     s.Name is "CORR_P" or "CORR_S" or "CROSSING"))
        {
            if (space.Points is not { Count: >= 3 })
                continue;
            var ring = space.Points.Select(SvgCoords.FromArray).ToArray();
            BoundsOf(ring, out var min, out var max);
            var y = min.Y + 0.06f;
            var stripe = Color.FromArgb(72, 110, 180, 200);
            for (var i = 0; i < ring.Length; i++)
            {
                var a = ring[i];
                var b = ring[(i + 1) % ring.Length];
                var mid = (a + b) * 0.5f;
                mid.Y = y;
                if (CulledByCutPlane(mid, cutPt, cutN))
                    continue;
                var len = Vector3.Distance(new Vector3(a.X, 0, a.Z), new Vector3(b.X, 0, b.Z));
                if (len < 0.4f)
                    continue;
                _world.DrawCube(mid, Math.Max(0.35f, len * 0.92f), 0.04f, 0.35f, stripe);
            }
        }
    }

    private static List<(Vector3 A, Vector3 B)> GetBaseline(CadEntity wall)
    {
        var list = new List<(Vector3, Vector3)>();
        if (wall.Points is { Count: >= 2 } pts)
        {
            for (var i = 0; i < pts.Count - 1; i++)
                list.Add((SvgCoords.FromArray(pts[i]), SvgCoords.FromArray(pts[i + 1])));
            return list;
        }

        if (wall.A is { Length: >= 3 } && wall.B is { Length: >= 3 })
            list.Add((SvgCoords.FromArray(wall.A), SvgCoords.FromArray(wall.B)));
        return list;
    }
}
