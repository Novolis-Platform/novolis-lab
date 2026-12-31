using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;

namespace CalypsoCad.Structure;

internal static partial class CalypsoLockGenerator
{
    // Retain the nominal closed half-width or parked box as the motion datum.
    // Tessellation and OBJ export use the fitted surface, not that datum.
    private static void ProfilePressureLeaf(CadEntity part)
    {
        var c=part.Points![0];var h=part.Points[1];
        var pivot=new Vector3(c[0],c[1],c[2]);
        var swing=part.Name!.EndsWith("-swing-leaf");
        part.Kind="mesh";
        part.Properties!["motionEnvelope"]=JsonSerializer.SerializeToElement(true);
        if(swing)
        {
            const float radius=.10f;
            var thinX=h[0]<=h[2];
            var thick=thinX?h[0]:h[2];
            var length=(thinX?h[2]:h[0])-radius;
            var height=h[1]-radius;
            var leafAlong=thinX?Vector3.UnitZ:Vector3.UnitX;
            var thickDir=thinX?Vector3.UnitX:Vector3.UnitZ;
            var boundary=new List<Vector3>();
            for(int k=0;k<4;k++)
            for(int j=0;j<=6;j++)
            {
                var angle=(k+j/6f)*MathF.PI/2;
                var y=(k is 0 or 3 ? height : -height)+radius*MathF.Cos(angle);
                var a=(k<2 ? length : -length)+radius*MathF.Sin(angle);
                boundary.Add(pivot+Vector3.UnitY*y+leafAlong*a);
            }
            LoftSolid(part,[boundary.Select(p=>p+thickDir*thick).ToArray(),
                boundary.Select(p=>p-thickDir*thick).ToArray()]);
            if(!thinX && part.MeshIndices is { Count: > 0 } idx)
                for(int i=0;i<idx.Count;i+=3)
                    (idx[i+1],idx[i+2])=(idx[i+2],idx[i+1]);
            part.Properties["seal"]=JsonSerializer.SerializeToElement("rounded continuous perimeter, replaceable gasket");
            return;
        }

        // Each half has the same continuous meeting line. Triangulate
        // successive depth bands so the concave socket has no fan across it.
        bool cross=part.Name.StartsWith("D2-");
        var along=cross ? Vector3.UnitX : -Vector3.UnitZ;
        var normal=cross ? Vector3.UnitZ : Vector3.UnitX;
        var side=part.Name.EndsWith("--1") ? -1 : 1;
        var half=cross ? h[0] : h[2];
        var depth=cross ? h[2] : h[0];
        var origin=pivot-along*(side*half);
        float[] steps=[0,.007f,.014f,.007f,0];
        var pts=new List<float[]>();
        var ids=new List<int>();
        int Index(float x,int band,int face)
        {
            var p=origin+along*x+normal*(depth*(2f*band/steps.Length-1))+Vector3.UnitY*(face*h[1]);
            int id=pts.FindIndex(q=>q[0]==p.X && q[1]==p.Y && q[2]==p.Z);
            if(id>=0)return id;
            pts.Add([p.X,p.Y,p.Z]);return pts.Count-1;
        }
        void Quad(int a,int b,int d,int e)
        {
            // Local along x depth = -Y, so clockwise viewed from above.
            ids.AddRange([a,b,d,a,d,e]);
        }
        // Use a common reference strip on both sides to keep the
        // steps conforming at each shoulder. Build the exterior from cells.
        var xs=steps.Append(2*half*side).Distinct().Order().ToArray();
        bool Inside(int i,int j)=>i>=0 && i<xs.Length-1 && j>=0 && j<steps.Length &&
            side*((xs[i]+xs[i+1])/2-steps[j])>0;
        for(int i=0;i<xs.Length-1;i++)
        for(int j=0;j<steps.Length;j++)
        {
            if(!Inside(i,j))continue;
            int V(int x,int y,int z)=>Index(xs[i+x],j+y,z);
            int a=V(0,0,-1),b=V(1,0,-1),d=V(1,1,-1),e=V(0,1,-1);
            int A=V(0,0,1),B=V(1,0,1),D=V(1,1,1),E=V(0,1,1);
            Quad(a,b,d,e);Quad(A,E,D,B);
            if(!Inside(i,j-1))Quad(a,A,B,b);
            if(!Inside(i+1,j))Quad(b,B,D,d);
            if(!Inside(i,j+1))Quad(d,D,E,e);
            if(!Inside(i-1,j))Quad(e,E,A,a);
        }
        part.MeshVertices=pts;
        part.MeshIndices=ids;
        part.Properties["profile"]=JsonSerializer.SerializeToElement("stepped steel joint, replaceable seal shoulders and metered grease");
    }
}
