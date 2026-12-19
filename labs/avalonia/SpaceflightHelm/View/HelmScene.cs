using System.Numerics;
using Novolis.Modeling;
using SpaceflightHelm.Simulation;

namespace SpaceflightHelm.View;

internal sealed class HelmScene
{
    public SceneDocument Document { get; }
    public GroupNode CraftRoot { get; }
    public MeshNode Hull { get; }
    public MeshNode Nose { get; }

    public HelmScene()
    {
        Document = new SceneDocument { Name = "Helm Dart" };
        var root = new GroupNode { Name = "Scene" };
        CraftRoot = new GroupNode { Name = "HelmDart", ParentId = root.Id };
        Hull = new MeshNode
        {
            Name = "Hull",
            ParentId = CraftRoot.Id,
            Primitive = MeshPrimitiveKind.Box,
            Size = [4.2f, 1.1f, 1.8f],
        };
        Nose = new MeshNode
        {
            Name = "Nose",
            ParentId = CraftRoot.Id,
            Primitive = MeshPrimitiveKind.Cone,
            Size = [0.9f, 1.4f, 0.9f],
            Transform = new SceneTransform
            {
                Position = [2.6f, 0, 0],
                RotationDeg = [0, 0, -90],
            },
        };
        var key = new LightNode
        {
            Name = "Key",
            ParentId = root.Id,
            Intensity = 2.2f,
            Transform = new SceneTransform { Position = [6, 8, 4] },
        };
        Document.Nodes.AddRange([root, CraftRoot, Hull, Nose, key]);

        for (var i = 0; i < 18; i++)
        {
            var angle = i * 0.7f;
            Document.Nodes.Add(new MeshNode
            {
                Name = $"Star{i}",
                ParentId = root.Id,
                Primitive = MeshPrimitiveKind.Sphere,
                Size = [0.18f, 0.18f, 0.18f],
                Segments = 8,
                Transform = new SceneTransform
                {
                    Position =
                    [
                        MathF.Cos(angle) * (28 + i),
                        6 + (i % 5),
                        MathF.Sin(angle * 1.3f) * (24 + i),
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
    }

    public static void CameraPose(HelmSnapshot snapshot, bool chase, out Vector3 eye, out Vector3 target)
    {
        var position = CraftFrame.ToModeling(snapshot.Position);
        var orientation = CraftFrame.ToModeling(snapshot.Orientation);
        var forward = Vector3.Transform(Vector3.UnitX, orientation);
        var up = Vector3.Transform(Vector3.UnitY, orientation);
        if (chase)
        {
            eye = position - (forward * 14f) + (up * 3.2f);
            target = position + (forward * 4f);
            return;
        }

        eye = position + (forward * 2.8f) + (up * 0.45f);
        target = eye + (forward * 18f);
    }
}
