using System.Numerics;
using Novolis.Modeling;
using SpaceflightHelm.Simulation;

namespace SpaceflightHelm.View;

internal sealed class HelmScene
{
    public SceneDocument Document { get; }
    public GroupNode CraftRoot { get; }
    public MeshNode Hull { get; }
    public GroupNode StationRoot { get; }
    public MeshNode StationHull { get; private set; } = null!;
    public MeshNode AirlockCollar { get; private set; } = null!;
    public GroupNode VelocityRoot { get; }
    public GroupNode InertialRoot { get; }
    public MeshNode VelocityArrow { get; }

    public HelmScene()
    {
        Document = new SceneDocument { Name = "Calypso Helm" };
        var root = new GroupNode { Name = "Scene" };
        CraftRoot = new GroupNode { Name = "Calypso", ParentId = root.Id };
        Hull = CreateHull(CraftRoot.Id);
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
        Document.Nodes.AddRange([root, CraftRoot, Hull, StationRoot, VelocityRoot, InertialRoot, VelocityArrow]);
        AddStation();
        AddInertialTriad();

        var key = new LightNode
        {
            Name = "Key",
            ParentId = root.Id,
            Intensity = 2.4f,
            Transform = new SceneTransform { Position = [40, 50, 30] },
        };
        Document.Nodes.Add(key);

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

        var dock = snapshot.Scenario == HelmScenarioKind.Dock;
        StationRoot.Visible = dock;
        StationHull.Visible = dock;
        AirlockCollar.Visible = dock;

        var speed = snapshot.WorldVelocity.Length();
        VelocityRoot.Visible = speed > 0.05f;
        if (VelocityRoot.Visible)
        {
            var direction = CraftFrame.ToModeling(Vector3.Normalize(snapshot.WorldVelocity));
            var length = Math.Clamp(speed * 6f, 6f, 36f);
            VelocityArrow.Size = [1.8f, length, 1.8f];
            var tip = position + (direction * (length * 0.5f + 8f));
            VelocityRoot.Transform.Position = [tip.X, tip.Y, tip.Z];
            VelocityRoot.Transform.RotationDeg = AlignYTo(direction);
        }

        InertialRoot.Transform.Position = [position.X, position.Y, position.Z];
        InertialRoot.Transform.RotationDeg = [0, 0, 0];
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
                eye = position + (forward * 36f) + (up * 4f);
                target = eye + (forward * 40f);
                return;
            case HelmCameraMode.Dock when snapshot.Target.HasTarget:
                // Port-side docking camera: sit off the approach corridor so the
                // collar and the incoming Calypso stay in the same picture.
                var bow = CraftFrame.ToModeling(
                    snapshot.Position + Vector3.Transform(new Vector3(HelmDockingTarget.BowOffsetM, 0f, 0f), snapshot.Orientation));
                var port = CraftFrame.ToModeling(snapshot.Target.PortPosition);
                var side = CraftFrame.ToModeling(Vector3.UnitY);
                var corridor = Vector3.Lerp(bow, port, 0.42f);
                var range = MathF.Max(Vector3.Distance(bow, port), 8f);
                var standOff = Math.Clamp(range * 1.05f, 32f, 110f);
                eye = corridor + (side * standOff) + (Vector3.UnitY * (standOff * 0.32f));
                target = corridor;
                fovDeg = 68f;
                return;
            default:
                eye = position - (forward * 96f) + (up * 22f);
                target = position + (forward * 18f);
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

    private void AddStation()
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
            Visible = false,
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
            Visible = false,
            Transform = new SceneTransform
            {
                Position = [protrusionCenter.X, protrusionCenter.Y, protrusionCenter.Z],
                RotationDeg = [0, 0, 90],
            },
        };
        Document.Nodes.Add(StationHull);
        Document.Nodes.Add(AirlockCollar);
        StationRoot.Visible = false;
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

    private static float[] AlignYTo(Vector3 direction)
    {
        var d = Vector3.Normalize(direction);
        var yaw = MathF.Atan2(d.X, d.Z) * (180f / MathF.PI);
        var pitch = MathF.Asin(Math.Clamp(d.Y, -1f, 1f)) * (180f / MathF.PI);
        return [90f - pitch, yaw, 0];
    }
}
