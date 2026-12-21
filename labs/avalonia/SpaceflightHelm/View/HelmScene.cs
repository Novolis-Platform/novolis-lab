using System.Numerics;
using Novolis.Modeling;
using SpaceflightHelm.Simulation;

namespace SpaceflightHelm.View;

internal sealed class HelmScene
{
    public SceneDocument Document { get; }
    public GroupNode CraftRoot { get; }
    public MeshNode Hull { get; }
    public MeshNode PortCollar { get; }
    public MeshNode PortHatch { get; }
    public MeshNode StarboardCollar { get; }
    public MeshNode StarboardHatch { get; }
    public MeshNode PortDockCamera { get; }
    public MeshNode StarboardDockCamera { get; }
    public MeshNode ForwardCamera { get; }
    public MaterialNode PortCollarMaterial { get; }
    public MaterialNode AirlockMaterial { get; }
    public GroupNode StationRoot { get; }
    public MeshNode StationHull { get; private set; } = null!;
    public MeshNode AirlockCollar { get; private set; } = null!;
    public GroupNode VelocityRoot { get; }
    public GroupNode InertialRoot { get; }
    public MeshNode VelocityArrow { get; }
    public MeshNode[] Plumes { get; }

    public HelmScene()
    {
        Document = new SceneDocument { Name = "Calypso Helm" };
        var root = new GroupNode { Name = "Scene" };
        CraftRoot = new GroupNode { Name = "Calypso", ParentId = root.Id };
        Hull = CreateHull(CraftRoot.Id);
        PortCollarMaterial = new MaterialNode
        {
            Name = "PortCollarSteel",
            ParentId = root.Id,
            Color = CollarOpen,
            Metallic = 0.35f,
        };
        AirlockMaterial = new MaterialNode
        {
            Name = "AirlockSteel",
            ParentId = root.Id,
            Color = CollarOpen,
            Metallic = 0.35f,
        };
        var starboardMaterial = new MaterialNode
        {
            Name = "StarboardCollarSteel",
            ParentId = root.Id,
            Color = CollarOpen,
            Metallic = 0.35f,
        };
        var hatchMaterial = new MaterialNode
        {
            Name = "HatchDark",
            ParentId = root.Id,
            Color = [0.18f, 0.22f, 0.28f],
        };
        var cameraMaterial = new MaterialNode
        {
            Name = "DockCameraHousing",
            ParentId = root.Id,
            Color = [0.92f, 0.74f, 0.28f],
            Metallic = 0.35f,
        };
        var hullMaterial = new MaterialNode
        {
            Name = "HullSteel",
            ParentId = root.Id,
            Color = [0.62f, 0.66f, 0.70f],
            Metallic = 0.28f,
        };
        var stationMaterial = new MaterialNode
        {
            Name = "StationSteel",
            ParentId = root.Id,
            Color = [0.62f, 0.68f, 0.74f],
            Metallic = 0.22f,
        };
        Hull.MaterialId = hullMaterial.Id;
        PortCollar = CreateSideCollar("PortCollar", CraftRoot.Id, PortCollarMaterial.Id, HelmDockingTarget.CollarCenterBody);
        PortHatch = CreateSideHatch("PortHatch", CraftRoot.Id, hatchMaterial.Id, HelmDockingTarget.CollarFaceBody, outward: 1f);
        StarboardCollar = CreateSideCollar("StarboardCollar", CraftRoot.Id, starboardMaterial.Id, HelmDockingTarget.StarboardCollarCenterBody);
        StarboardHatch = CreateSideHatch("StarboardHatch", CraftRoot.Id, hatchMaterial.Id, HelmDockingTarget.StarboardCollarFaceBody, outward: -1f);
        PortDockCamera = CreateDockCamera("PortDockCamera", CraftRoot.Id, cameraMaterial.Id, HelmDockingTarget.PortDockCameraBody);
        StarboardDockCamera = CreateDockCamera("StarboardDockCamera", CraftRoot.Id, cameraMaterial.Id, HelmDockingTarget.StarboardDockCameraBody);
        ForwardCamera = CreateDockCamera("ForwardCamera", CraftRoot.Id, cameraMaterial.Id, HelmDockingTarget.ForwardCameraBody);
        var plumeMaterial = new MaterialNode
        {
            Name = "ThrusterPlume",
            ParentId = root.Id,
            Color = [0.45f, 0.88f, 1f],
        };
        Plumes = CreatePlumes(CraftRoot.Id, plumeMaterial.Id);
        StationRoot = new GroupNode { Name = "Station", ParentId = root.Id };
        VelocityRoot = new GroupNode { Name = "Velocity", ParentId = root.Id };
        InertialRoot = new GroupNode { Name = "Inertial", ParentId = root.Id };
        VelocityArrow = new MeshNode
        {
            Name = "VelocityArrow",
            ParentId = VelocityRoot.Id,
            Primitive = MeshPrimitiveKind.Cone,
            Size = [1.6f, 8f, 1.6f],
        };
        Document.Nodes.AddRange(
        [
            root, CraftRoot, Hull, PortCollarMaterial, AirlockMaterial, starboardMaterial, hatchMaterial, cameraMaterial, hullMaterial, stationMaterial, plumeMaterial,
            PortCollar, PortHatch, StarboardCollar, StarboardHatch, PortDockCamera, StarboardDockCamera, ForwardCamera,
            StationRoot, VelocityRoot, InertialRoot, VelocityArrow,
        ]);
        Document.Nodes.AddRange(Plumes);
        AddStation(stationMaterial.Id);
        AddInertialTriad();
        InertialRoot.Visible = false;
        VelocityRoot.Visible = false;

        Document.Nodes.Add(new LightNode
        {
            Name = "Key",
            ParentId = root.Id,
            Intensity = 6f,
            Transform = new SceneTransform { Position = [80, 40, 50] },
        });
        Document.Nodes.Add(new LightNode
        {
            Name = "Fill",
            ParentId = root.Id,
            Intensity = 3.2f,
            Transform = new SceneTransform { Position = [-40, 20, 30] },
        });

        for (var i = 0; i < 22; i++)
        {
            var angle = i * 0.55f;
            Document.Nodes.Add(new MeshNode
            {
                Name = $"Star{i}",
                ParentId = root.Id,
                Primitive = MeshPrimitiveKind.Sphere,
                Size = [0.7f, 0.7f, 0.7f],
                Segments = 8,
                Transform = new SceneTransform
                {
                    Position =
                    [
                        MathF.Cos(angle) * (180 + i * 6),
                        30 + (i % 7) * 8,
                        MathF.Sin(angle * 1.3f) * (160 + i * 5),
                    ],
                },
            });
        }
    }

    public void Apply(HelmSnapshot snapshot)
    {
        var position = CraftFrame.ToModeling(snapshot.Position);
        var rotation = CraftFrame.EulerDegFromQuaternion(CraftFrame.ToModeling(snapshot.Orientation));
        CraftRoot.Transform.Position = [position.X, position.Y, position.Z];
        CraftRoot.Transform.RotationDeg = [rotation.X, rotation.Y, rotation.Z];

        StationRoot.Visible = true;
        StationHull.Visible = true;
        AirlockCollar.Visible = true;
        InertialRoot.Visible = false;
        VelocityRoot.Visible = false;
        var collarColor = snapshot.Target.Clamps == HelmClampStatus.Locked
            ? CollarLocked
            : snapshot.Target.CaptureReady ? CollarReady : CollarOpen;
        PortCollarMaterial.Color = collarColor;
        AirlockMaterial.Color = collarColor;

        InertialRoot.Transform.Position = [position.X, position.Y, position.Z];
        InertialRoot.Transform.RotationDeg = [0, 0, 0];
        ApplyPlumes(snapshot.Thrusters);
    }

    private void ApplyPlumes(HelmThrusterSample[] samples)
    {
        var craft = HelmDartDefinition.Instance.Thrusters;
        for (var i = 0; i < Plumes.Length; i++)
        {
            var plume = Plumes[i];
            var fraction = i < samples.Length ? samples[i].Fraction : 0;
            plume.Visible = fraction >= 0.02;
            if (!plume.Visible)
                continue;

            var def = craft[i];
            var exhaust = Vector3.Normalize(-def.ForceDirectionBody);
            var length = (float)(6.0 + 28.0 * Math.Clamp(fraction, 0, 1));
            var width = (float)(1.1 + 2.6 * Math.Clamp(fraction, 0, 1));
            var center = CraftFrame.ToModeling(def.PositionBody + exhaust * (length * 0.5f));
            var direction = CraftFrame.ToModeling(exhaust);
            plume.Size = [width, length, width];
            plume.Transform.Position = [center.X, center.Y, center.Z];
            plume.Transform.RotationDeg = AlignYTo(direction);
        }
    }

    private static MeshNode[] CreatePlumes(Guid parentId, Guid materialId)
    {
        var craft = HelmDartDefinition.Instance.Thrusters;
        var plumes = new MeshNode[craft.Count];
        for (var i = 0; i < craft.Count; i++)
        {
            plumes[i] = new MeshNode
            {
                Name = $"Plume-{craft[i].Id}",
                ParentId = parentId,
                Primitive = MeshPrimitiveKind.Cone,
                Size = [0.4f, 1.4f, 0.4f],
                Segments = 10,
                MaterialId = materialId,
                Visible = false,
            };
        }

        return plumes;
    }

    public static void CameraPose(
        HelmSnapshot snapshot,
        HelmCameraMode camera,
        out Vector3 eye,
        out Vector3 target,
        out float fovDeg)
    {
        var position = CraftFrame.ToModeling(snapshot.Position);
        var orientation = CraftFrame.ToModeling(snapshot.Orientation);
        var forward = Vector3.Transform(Vector3.UnitX, orientation);
        var up = Vector3.Transform(Vector3.UnitY, orientation);
        fovDeg = 60f;
        switch (camera)
        {
            case HelmCameraMode.Forward:
                var bowOrientation = Quaternion.Normalize(snapshot.Orientation);
                eye = CraftFrame.ToModeling(
                    snapshot.Position + Vector3.Transform(HelmDockingTarget.ForwardCameraBody, bowOrientation));
                target = CraftFrame.ToModeling(
                    snapshot.Position + Vector3.Transform(HelmDockingTarget.ForwardCameraLookBody, bowOrientation));
                return;
            case HelmCameraMode.Dock:
                // PORT CAM sits on top of the Deck 0 port collar and looks
                // down-outboard so the collar and station port stay in frame.
                var orientationCraft = Quaternion.Normalize(snapshot.Orientation);
                var eyeCraft = snapshot.Position + Vector3.Transform(HelmDockingTarget.PortDockCameraEyeBody, orientationCraft);
                var lookCraft = snapshot.Position + Vector3.Transform(HelmDockingTarget.PortDockCameraLookBody, orientationCraft);
                eye = CraftFrame.ToModeling(eyeCraft);
                target = CraftFrame.ToModeling(lookCraft);
                fovDeg = 110f;
                return;
            default:
                // Port-quarter chase: keep the collar housing and the station in frame.
                var collar = CraftFrame.ToModeling(
                    HelmDockingTarget.CollarFaceWorld(snapshot.Position, snapshot.Orientation));
                var port = CraftFrame.ToModeling(snapshot.Target.PortPosition);
                var portSide = -Vector3.Transform(Vector3.UnitZ, orientation);
                eye = collar - (forward * 28f) + (up * 14f) + (portSide * 22f);
                target = (collar + port) * 0.5f;
                fovDeg = 70f;
                return;
        }
    }

    private static MeshNode CreateHull(Guid parentId)
    {
        if (CalypsoHullMesh.TryLoad(out var vertices, out var indices))
        {
            return new MeshNode
            {
                Name = "Hull",
                ParentId = parentId,
                Vertices = vertices,
                Indices = indices,
            };
        }

        return new MeshNode
        {
            Name = "Hull",
            ParentId = parentId,
            Primitive = MeshPrimitiveKind.Box,
            Size = [69f, 12f, 20f],
        };
    }

    private static MeshNode CreateSideCollar(string name, Guid parentId, Guid materialId, Vector3 centerBody)
    {
        var center = CraftFrame.ToModeling(centerBody);
        return new MeshNode
        {
            Name = name,
            ParentId = parentId,
            Primitive = MeshPrimitiveKind.Cylinder,
            Size =
            [
                HelmDockingTarget.CollarHalfYM * 2f,
                HelmDockingTarget.CollarLengthM,
                HelmDockingTarget.CollarHalfUpM * 2f,
            ],
            Segments = 20,
            MaterialId = materialId,
            Transform = new SceneTransform
            {
                Position = [center.X, center.Y, center.Z],
                RotationDeg = [90, 0, 0],
            },
        };
    }

    private static MeshNode CreateDockCamera(string name, Guid parentId, Guid materialId, Vector3 mountBody)
    {
        var center = CraftFrame.ToModeling(mountBody);
        return new MeshNode
        {
            Name = name,
            ParentId = parentId,
            Primitive = MeshPrimitiveKind.Box,
            Size = [1.8f, 1.05f, 1.15f],
            MaterialId = materialId,
            Transform = new SceneTransform
            {
                Position = [center.X, center.Y, center.Z],
            },
        };
    }

    private static MeshNode CreateSideHatch(string name, Guid parentId, Guid materialId, Vector3 faceBody, float outward)
    {
        var face = faceBody - new Vector3(0f, 0.08f * outward, 0f);
        var center = CraftFrame.ToModeling(face);
        return new MeshNode
        {
            Name = name,
            ParentId = parentId,
            Primitive = MeshPrimitiveKind.Cylinder,
            Size =
            [
                HelmDockingTarget.CollarClearDiameterM,
                0.16f,
                HelmDockingTarget.CollarClearDiameterM,
            ],
            Segments = 16,
            MaterialId = materialId,
            Transform = new SceneTransform
            {
                Position = [center.X, center.Y, center.Z],
                RotationDeg = [90, 0, 0],
            },
        };
    }

    private void AddStation(Guid stationMaterialId)
    {
        var center = CraftFrame.ToModeling(HelmDockingTarget.StationCenter);
        var face = CraftFrame.ToModeling(HelmDockingTarget.StationFace);
        var port = CraftFrame.ToModeling(HelmDockingTarget.PortPosition);
        var protrusionCenter = (face + port) * 0.5f;
        StationHull = new MeshNode
        {
            Name = "StationHull",
            ParentId = StationRoot.Id,
            Primitive = MeshPrimitiveKind.Cylinder,
            Size = [HelmDockingTarget.StationRadiusM * 2f, HelmDockingTarget.StationLengthM, HelmDockingTarget.StationRadiusM * 2f],
            Segments = 24,
            MaterialId = stationMaterialId,
            Visible = true,
            Transform = new SceneTransform
            {
                Position = [center.X, center.Y, center.Z],
                RotationDeg = [0, 0, 90],
            },
        };
        AirlockCollar = new MeshNode
        {
            Name = "AirlockCollar",
            ParentId = StationRoot.Id,
            Primitive = MeshPrimitiveKind.Cylinder,
            Size =
            [
                HelmDockingTarget.ProtrusionRadiusM * 2f,
                HelmDockingTarget.ProtrusionLengthM,
                HelmDockingTarget.ProtrusionRadiusM * 2f,
            ],
            Segments = 16,
            MaterialId = AirlockMaterial.Id,
            Visible = true,
            Transform = new SceneTransform
            {
                Position = [protrusionCenter.X, protrusionCenter.Y, protrusionCenter.Z],
                RotationDeg = [90, 0, 0],
            },
        };
        Document.Nodes.Add(StationHull);
        Document.Nodes.Add(AirlockCollar);
        StationRoot.Visible = true;
    }

    private void AddInertialTriad()
    {
        AddAxis("InertialX", [18f, 0.35f, 0.35f], [9f, 0, 0]);
        AddAxis("InertialY", [0.35f, 18f, 0.35f], [0, 9f, 0]);
        AddAxis("InertialZ", [0.35f, 0.35f, 18f], [0, 0, 9f]);
    }

    private void AddAxis(string name, float[] size, float[] position)
    {
        Document.Nodes.Add(new MeshNode
        {
            Name = name,
            ParentId = InertialRoot.Id,
            Primitive = MeshPrimitiveKind.Box,
            Size = size,
            Transform = new SceneTransform { Position = position },
        });
    }

    private static readonly float[] CollarOpen = [0.72f, 0.78f, 0.86f];
    private static readonly float[] CollarReady = [0.35f, 0.78f, 0.92f];
    private static readonly float[] CollarLocked = [0.42f, 0.82f, 0.55f];

    private static float[] AlignYTo(Vector3 direction)
    {
        var d = Vector3.Normalize(direction);
        var yaw = MathF.Atan2(d.X, d.Z) * (180f / MathF.PI);
        var pitch = MathF.Asin(Math.Clamp(d.Y, -1f, 1f)) * (180f / MathF.PI);
        return [90f - pitch, yaw, 0];
    }
}
