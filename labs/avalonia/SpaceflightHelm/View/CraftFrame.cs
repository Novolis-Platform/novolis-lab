using System.Numerics;

namespace SpaceflightHelm.View;

/// <summary>
/// Maps the craft frame (+X forward, +Y port, +Z up) to the modeling frame
/// (+X forward, +Y up, +Z starboard).
/// </summary>
public static class CraftFrame
{
    public static Vector3 ToModeling(Vector3 craft) => new(craft.X, craft.Z, -craft.Y);

    public static Vector3 ToCraft(Vector3 modeling) => new(modeling.X, -modeling.Z, modeling.Y);

    public static Quaternion ToModeling(Quaternion craftOrientation)
    {
        var x = ToModeling(Vector3.Transform(Vector3.UnitX, craftOrientation));
        var y = ToModeling(Vector3.Transform(Vector3.UnitZ, craftOrientation));
        var z = ToModeling(Vector3.Transform(-Vector3.UnitY, craftOrientation));
        var matrix = new Matrix4x4(
            x.X, x.Y, x.Z, 0,
            y.X, y.Y, y.Z, 0,
            z.X, z.Y, z.Z, 0,
            0, 0, 0, 1);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(matrix));
    }

    public static Vector3 EulerDegFromQuaternion(Quaternion q)
    {
        q = Quaternion.Normalize(q);
        var matrix = Matrix4x4.CreateFromQuaternion(q);
        var sy = Math.Clamp(-matrix.M13, -1f, 1f);
        float rx, ry, rz;
        ry = MathF.Asin(sy);
        if (MathF.Abs(sy) < 0.9999f)
        {
            rx = MathF.Atan2(matrix.M23, matrix.M33);
            rz = MathF.Atan2(matrix.M12, matrix.M11);
        }
        else
        {
            rx = MathF.Atan2(-matrix.M32, matrix.M22);
            rz = 0;
        }

        const float radToDeg = 180f / MathF.PI;
        return new Vector3(rx * radToDeg, ry * radToDeg, rz * radToDeg);
    }
}
