#!/usr/bin/env dotnet
// Render selected installed assemblies from the released solids, with adjacent
// shell and enclosure panels removed. No second copy of the vessel dimensions.
#:property TargetFramework=net11.0
#:property PublishAot=false
#:package SkiaSharp
#:package SkiaSharp.NativeAssets.Linux
#:include ../Session/CalypsoInputs.cs
#:include ../Session/GoodsMotion.cs
using System.Numerics;
using System.Text.Json;
using CalypsoCad.Session;
using SkiaSharp;

if(args.Contains("--help"))
{
    Console.WriteLine("dotnet run --file scripts/render-installed.cs after --generate-only. Uses the current Calypso bundle.");
    return;
}
var root=CalypsoInputs.Output;
var target=Path.Combine(root,"installed");
Directory.CreateDirectory(target);
using var source=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"calypso.cadjson")));
var entities=source.RootElement.GetProperty("entities").EnumerateArray().ToArray();
Vector3 V(JsonElement a)=>new(a[0].GetSingle(),a[1].GetSingle(),a[2].GetSingle());
var faces=new List<(Vector3 A,Vector3 B,Vector3 C,Vector3 Color,string Name)>();
int[] boxFaces=[0,1,3,0,3,2,4,5,7,4,7,6,0,1,5,0,5,4,2,3,7,2,7,6,0,2,6,0,6,4,1,3,7,1,7,5];
foreach(var e in entities)
{
    string name=e.GetProperty("name").GetString()!;
    Vector3[] v;
    int[] ids;
    switch(e.GetProperty("kind").GetString())
    {
        case "box":
            var p=e.GetProperty("points");
            var c=V(p[0]);var h=V(p[1]);
            v=Enumerable.Range(0,8).Select(i=>c+h*new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)).ToArray();
            ids=boxFaces;
            break;
        case "mesh":
            v=e.GetProperty("meshVertices").EnumerateArray().Select(V).ToArray();
            ids=e.GetProperty("meshIndices").EnumerateArray().Select(a=>a.GetInt32()).ToArray();
            break;
        default:continue;
    }
    var color=e.TryGetProperty("color",out var rgb)?V(rgb):new Vector3(.5f);
    if(name.Contains("landing-")||name.Contains("tread")||name.Contains("leaf")||name.Contains("crank"))
        color=new(.97f,.64f,.19f);
    else if(name.Contains("guide")||name.Contains("rail")||name.Contains("post")||name.Contains("grate"))
        color=new(.13f,.48f,.49f);
    else if(name.StartsWith("EAC-"))color=new(.86f,.37f,.17f);
    for(int i=0;i<ids.Length;i+=3)faces.Add((v[ids[i]],v[ids[i+1]],v[ids[i+2]],color,name));
}

Draw("stairs","Forward stairs","Four flights   /   40 treads   /   Five landings",new(1,.62f,.43f),
    n=>n.StartsWith("outfit-STAIRS_P-"));
Draw("elevator","Forward lift","Car at Deck 0   /   Three landings   /   Four continuous guides",new(-1,.45f,.65f),
    n=>n.StartsWith("outfit-ELEV_S-"));
Draw("car","Forward lift car","Deck 0   /   Roof and near side removed   /   Doors closed",new(-.52f,1,1),
    n=>n.StartsWith("outfit-ELEV_S-")&&!n.Contains("ceiling")&&!n.Contains("side-port") &&
        (n.Contains("-car-") || n.EndsWith("-d0")&&!n.Contains("guide")));
foreach(var side in new[]{"port","stbd"})
{
    var suffix=side=="port"?"P":"S";
    Draw("lock-"+side,(side=="port"?"Port":"Starboard")+" airlock","Suit preparation and cycling chamber   /   Roof and liners removed",
        new(side=="port"?1:-1,1.1f,-.58f),n=>n=="sys-eva-locker-"+side||n.StartsWith("outfit-AIRLOCK_")&&n.Contains("_"+side+"-")&&!n.Contains("light") ||
            n.StartsWith("EAC-"+side)||Enumerable.Range(1,3).Any(i=>n.StartsWith($"D{i}-{suffix}-")));
}
Draw("platform","Goods lift","Hold floor   /   Wide loading edge   /   Mast cut above the carriage",new(1,.69f,.47f),
    n=>n.StartsWith("pallet-lift-")&&!n.Contains("grate")&&!n.Contains("drive"),1.8f);
Draw("grating","Mezzanine grating","Deck 0   /   Two independent screw drives   /   Closed position",new(-1,.84f,.38f),
    n=>n.StartsWith("pallet-lift-grate-0-")||n.StartsWith("pallet-lift-drive-0-"));
Draw("drive","Grating drive","End pocket   /   Motor, barrel, exposed screw and crank",new(.31f,.32f,1),
    n=>n.StartsWith("pallet-lift-drive-0--1-")&&!n.Contains("ledge"));

// Pose the actual parked CAD vertices. The barrel pivots at its base,
// the exposed screw extends along the barrel and the crank rotates with
// the grating. Leave the hinged ledge and each shaft fixed.

var origin=faces.Where(f=>f.Name=="pallet-lift-platform").Select(f=>f.A.X).ToArray();
float pivotX=origin.Min()-GoodsMotion.Pivot;
var route=GoodsMotion.Route(0,2).ToArray();
foreach(var pose in new[]{route.First(q=>q.Upper==.5f),route[^1]})
{
    bool docked=pose.Bed==8;
    bool Include(string name)=>name.StartsWith("pallet-lift-grate-1-") || name.StartsWith("pallet-lift-drive-1-") ||
        name is "pallet-lift-mast" or "pallet-lift-track" || docked && name is "pallet-lift-platform" or "pallet-lift-yoke" or "pallet-lift-carriage";
    Vector3 Placed(Vector3 p,string name)
    {
        if(name is "pallet-lift-platform" or "pallet-lift-carriage" or "pallet-lift-yoke")
            return p+(pose.Bed-.5f)*Vector3.UnitY;
        if(name is "pallet-lift-mast" or "pallet-lift-track") return p with {Y=Math.Clamp(p.Y,7.35f,9.32f)};
        if(name.EndsWith("-shaft")||name.EndsWith("-ledge"))return p;

        float angle=pose.Upper*MathF.PI/2;
        var h=new Vector3(pivotX,8,0);
        if(name.Contains("grate")||name.EndsWith("crank"))
            return h+Vector3.Transform(p-h,Matrix4x4.CreateRotationZ(angle));
        var (a,b)=GoodsMotion.Drive(0);
        var (_,tip)=GoodsMotion.Drive(angle);
        Vector2 axis=Vector2.Normalize(b-a),turned=Vector2.Normalize(tip-a);
        Vector2 local=new Vector2(p.X-h.X,p.Y-h.Y)-a;
        var along=Vector2.Dot(local,axis);
        if(name.EndsWith("screw"))
            along=.2f+(along-.2f)*(Vector2.Distance(a,tip)-.2f)/(Vector2.Distance(a,b)-.2f);
        var adjusted=a+along*turned+Vector2.Dot(local,new(-axis.Y,axis.X))*new Vector2(-turned.Y,turned.X);
        return h+new Vector3(adjusted.X,adjusted.Y,p.Z);
    }
    Draw(docked?"upper-stop":"opening",docked?"Deck +1 landing":"Opening the upper grating",
        docked?"Bed flush at 8.00 m   /   Both ends clear   /   Centered post":"Bed waiting at 5.97 m   /   Both cranks at mid-stroke",
        docked?new(1,.77f,.42f):new(1,.74f,.43f),Include,pose:Placed);
}

// Chapter 61. The two doors share a vertical hinge line and lock at
// ninety degrees. Read the hinge and rotation from each installed leaf.
var doors=entities.Where(e=>e.GetProperty("name").GetString()!.StartsWith("armory-") &&
    e.GetProperty("name").GetString()!.EndsWith("-door")).ToDictionary(
    e=>e.GetProperty("name").GetString()!,e=>e.GetProperty("properties"));
Vector3 LockOpen(Vector3 p,string name)
{
    if(!doors.TryGetValue(name,out var properties))return p;
    var hinge=V(properties.GetProperty("hingeWorld"));
    var angle=properties.GetProperty("rotationYDegrees").GetSingle()*MathF.PI/180;
    return hinge+Vector3.Transform(p-hinge,Matrix4x4.CreateRotationY(angle));
}
Draw("armoury-p1","P1   /   First locker to port","Deck 0   /   Both doors locked at 90 degrees   /   Kit envelopes   /   Looking forward",
    new(.56f,.29f,-1),n=>n.StartsWith("armory-P1-"),pose:LockOpen);
Draw("armoury-crossing","Armoury   /   Crossing passage","Deck 0   /   Looking forward   /   Starboard at left   /   S2 and S1     -     bridge access     -     P1 and P2",
    new(0,.10f,-1),n=>n.StartsWith("armory-")||n=="bh-CROSS-FORE-plate",
    pose:(p,n)=>n.StartsWith("armory-P1-")?LockOpen(p,n):
        p with {Y=Math.Clamp(p.Y,4.4f,7.42f), X=Math.Clamp(p.X,-6.66f,6.66f)});

void Draw(string file,string title,string note,Vector3 eye,Func<string,bool> use,float ceiling=float.MaxValue,Func<Vector3,string,Vector3>? pose=null)
{
    const int w=2400,h=1600;
    var selected=faces.Where(t=>use(t.Name)).ToArray();
    if(pose!=null)
        selected=selected.Select(t=>(pose(t.A,t.Name),pose(t.B,t.Name),pose(t.C,t.Name),t.Color,t.Name)).ToArray();
    var z=Vector3.Normalize(eye);
    var x=Vector3.Normalize(Vector3.Cross(Vector3.UnitY,z));
    var y=Vector3.Cross(z,x);
    Vector3 Project(Vector3 p)
    {
        p.Y=Math.Min(p.Y,ceiling);
        return new(Vector3.Dot(p,x),-Vector3.Dot(p,y),Vector3.Dot(p,z));
    }
    var projected=selected.SelectMany(t=>new[]{Project(t.A),Project(t.B),Project(t.C)}).ToArray();
    var lo=projected.Aggregate(Vector3.Min);var hi=projected.Aggregate(Vector3.Max);
    float scale=Math.Min((w-230)/(hi.X-lo.X),(h-340)/(hi.Y-lo.Y));
    Vector3 Screen(Vector3 p)=>(Project(p)-(lo+hi)/2)*scale+new Vector3(w/2,h/2+55,0);
    float[] depth=new float[w*h];
    Array.Fill(depth,float.NegativeInfinity);
    var pixels=new SKColor[w*h];
    Array.Fill(pixels,new SKColor(243,244,240));
    static float Cross(Vector3 a,Vector3 b)=>a.X*b.Y-a.Y*b.X;
    foreach(var face in selected)
    {
        var a=Screen(face.A);var b=Screen(face.B);var c=Screen(face.C);
        var r=b-a;var s=c-a;float area=Cross(r,s);
        if(Math.Abs(area)<.01f)continue;
        var normal=Vector3.Normalize(Vector3.Cross(r,s))*Math.Sign(area);
        float light=.66f+.48f*Math.Max(0,Vector3.Dot(normal,new Vector3(-.46f,-.77f,.44f)));
        var color=Vector3.Clamp((face.Color*light+new Vector3(.035f))*255,Vector3.Zero,new(255));
        var paint=new SKColor((byte)color.X,(byte)color.Y,(byte)color.Z);
        var first=Vector3.Min(a,Vector3.Min(b,c));var last=Vector3.Max(a,Vector3.Max(b,c));
        for(int j=(int)first.Y;j<=last.Y;j++)
        for(int i=(int)first.X;i<=last.X;i++)
        {
            var d=new Vector3(i,j,0)-a;
            float u=Cross(d,s)/area,v=Cross(r,d)/area;
            if(u<-.00001f||v<-.00001f||u+v>1.00001f)continue;
            float front=a.Z+r.Z*u+s.Z*v;
            int index=j*w+i;
            if(front<=depth[index])continue;
            pixels[index]=paint;
            depth[index]=front;
        }
    }
    int visible=0;
    for(int k=w+1;k<depth.Length-w-1;k++)
    {
        if(!float.IsFinite(depth[k]))continue;
        visible++;
        if(depth[k]-Math.Min(Math.Min(depth[k-1],depth[k+1]),Math.Min(depth[k-w],depth[k+w]))>9)
            pixels[k]=new SKColor(30,55,67);
    }
    if(visible<5000)throw new InvalidDataException("Empty projection "+file);
    using var bitmap=new SKBitmap(w,h);
    bitmap.Pixels=pixels;
    using var canvas=new SKCanvas(bitmap);
    using var font=new SKFont(SKTypeface.Default,55);
    using var paintText=new SKPaint{IsAntialias=true,Color=new SKColor(17,49,67)};
    canvas.DrawText(title,76,90,SKTextAlign.Left,font,paintText);
    font.Size=32;
    canvas.DrawText(note,78,148,SKTextAlign.Left,font,paintText);
    paintText.Color=new SKColor(17,111,104);
    canvas.DrawText("CALYPSO   /   REV K",w-76,90,SKTextAlign.Right,font,paintText);
    canvas.DrawText("CAD CUTAWAY    /    PART COLORS FOR IDENTIFICATION",78,h-46,SKTextAlign.Left,font,paintText);
    using var png=bitmap.Encode(SKEncodedImageFormat.Png,100);
    using var stream=File.Create(Path.Combine(target,file+".png"));
    png.SaveTo(stream);
    Console.WriteLine($"{file} {selected.Length} triangles, {visible} visible pixels");
}
