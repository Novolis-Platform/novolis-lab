using CalypsoCad.Session;
using System.Numerics;
using System.Text.Json;

static class RampChecks
{
    public static void Verify(string root,JsonElement[] entities,Box[] boxes,Box[] walls,
        (string Name,Vector3[] Vertices,int[] Indices)[] meshes,RampAssembly motion,float loa,Action<bool,string,string> check)
    {
        using var phys=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"calypso.cadphys.json")));
        var shapes=phys.RootElement.GetProperty("colliders").EnumerateArray().ToDictionary(c=>c.GetProperty("entityId").GetGuid());
        var soup=phys.RootElement.GetProperty("meshes").EnumerateArray().ToDictionary(c=>c.GetProperty("id").GetGuid());
        var solids=entities.Where(e=>e.GetProperty("kind").GetString() is "box" or "wall" or "mesh" or "cylinder").ToArray();
        check(shapes.Count==solids.Length && solids.All(e=>{
            if(!shapes.TryGetValue(e.GetProperty("id").GetGuid(),out var c))return false;
            static Vector3 Read(JsonElement p)=>new(p[0].GetSingle(),p[1].GetSingle(),p[2].GetSingle());
            static bool Same(Vector3 a,Vector3 b)=>Vector3.Distance(a,b)<.00001f;
            var kind=e.GetProperty("kind").GetString();
            var name=e.GetProperty("name").GetString()!;
            if(name.StartsWith("pallet-lift-"))
            {
                bool driven=name=="pallet-lift-platform" || e.GetProperty("properties").GetProperty("kinematic").GetBoolean();
                if(driven!=(c.TryGetProperty("body",out var body)&&body.GetProperty("kinematic").GetBoolean()))return false;
            }
            if(c.GetProperty("kind").GetString()!=(kind=="wall"?"box":kind))return false;
            switch(kind)
            {
                case "wall":
                    var a=Read(e.GetProperty("a"));var b=Read(e.GetProperty("b"));
                    float height=e.GetProperty("height").GetSingle(),gauge=e.GetProperty("thickness").GetSingle();
                    if(a.X!=b.X && a.Z!=b.Z)return false;
                    return Same(Read(c.GetProperty("center")),(a+b+Vector3.UnitY*height)/2) &&
                        Same(Read(c.GetProperty("halfExtents")),new Vector3(a.X==b.X?gauge:Math.Abs(a.X-b.X),height,
                            a.Z==b.Z?gauge:Math.Abs(a.Z-b.Z))/2);
                case "box":
                    bool pair=e.TryGetProperty("points",out var pts);
                    return c.GetProperty("halfExtents").EnumerateArray().All(x=>x.GetSingle()>0) &&
                        Same(Read(c.GetProperty("center")),Read(pair?pts[0]:e.GetProperty("center"))) &&
                        Same(Read(c.GetProperty("halfExtents")),Read(pair?pts[1]:e.GetProperty("halfExtents")));
                case "cylinder":
                    var center=Read(e.GetProperty("center"));
                    var offset=Vector3.UnitY*e.GetProperty("height").GetSingle()/2;
                    return c.GetProperty("radius").GetSingle()==e.GetProperty("radius").GetSingle() &&
                        Same(Read(c.GetProperty("a")),center-offset) && Same(Read(c.GetProperty("b")),center+offset);

                case "mesh":return soup.TryGetValue(c.GetProperty("meshId").GetGuid(),out var mesh) &&
                    JsonElement.DeepEquals(mesh.GetProperty("vertices"),e.GetProperty("meshVertices")) &&
                    JsonElement.DeepEquals(mesh.GetProperty("indices"),e.GetProperty("meshIndices"));

                default:return false;
            }
        }),"Solid-to-collider coverage and exact triangle references",$"{shapes.Count} colliders");
        var sheets=boxes.Where(b=>b.Name.StartsWith("passage-sheet-")).ToArray();
        check(sheets.Length==12 && sheets.All(b=>Math.Abs(b.H.Y-.015)<.00001 && !boxes.Any(o=>o.Name.StartsWith("deck-sandwich-") && o.Intersects(b))),
            "Four single sheet passage spans per deck, no overlapping sandwich skins",$"{sheets.Length} sheets");
        var assembly=entities.Where(e=>e.TryGetProperty("properties",out var p)&&p.TryGetProperty("rampPart",out _))
            .ToDictionary(e=>e.GetProperty("properties").GetProperty("rampPart").GetString()!,e=>e.GetProperty("name").GetString()!);
        var states=motion.States;
        var posed=motion.Pose(states[0]).ToArray();
        var moving=posed.Select(m=>assembly[m.Id]).ToHashSet();
        var installed=motion.Fixed().Concat(posed).ToArray();
        check(installed.Length==assembly.Count && installed.All(p=>assembly.ContainsKey(p.Id)),
            "Every drive and moving part installed",$"{installed.Length} parts");
        var deployed=motion.Pose(states[^1]).ToDictionary(p=>p.Id);
        var strip=deployed["sill-cassette"];var core=deployed["leaf-core"];
        check(Math.Abs(core.Fore-strip.Aft-.26f)<.0001f && Math.Abs(core.Top-.5f)<.0001f &&
            Math.Abs(strip.Top-.5f)<.0001f && deployed.Values.Count(p=>p.Id.StartsWith("foot-") && Math.Abs(p.Bottom+.5f)<.0001f)==3,
            "Supported horizontal transfer, three feet, level rollers",$"{core.Fore-strip.Aft:F3} m roller gap");
        var other=boxes.Concat(walls).Where(b=>!moving.Contains(b.Name) && b.Min.Z<loa/2-64).ToArray();
        var tris=new List<(string name,Vector3 a,Vector3 b,Vector3 c,Vector3 lo,Vector3 hi)>();
        foreach(var (name,v,index) in meshes.Where(m=>!moving.Contains(m.Name)))
        for(int i=0;i<index.Length;i+=3)
        {
            var a=v[index[i]];var b=v[index[i+1]];var c=v[index[i+2]];
            var lo=Vector3.Min(a,Vector3.Min(b,c));var hi=Vector3.Max(a,Vector3.Max(b,c));
            if(lo.Z<loa/2-64)tris.Add((name,a,b,c,lo,hi));
        }
        // Travelling nut, rod eye and guide shoes share their own shaft and track.
        static bool SlidingPair(string id,string name)
        {
            var side=id.EndsWith("--1")?"--1":"-1";
            if(id.StartsWith("slider-") && (name=="ramp-rail-in"+side || name=="ramp-rail-out"+side)) return true;
            return (id.StartsWith("slider-") || id.StartsWith("eye-bottom-") || id.StartsWith("link-")) && name=="ramp-screw"+side;
        }
        static bool ShaftPair(string a,string b)=>a=="ramp-shaft" && (b.StartsWith("ramp-input-") || b.StartsWith("ramp-gear-"));
        var clashes=new HashSet<string>();
        var poses=0;
        // Joint envelopes share material at pins and bearings. The core and
        // flange form one leaf with blind pockets for the three support sets.
        static bool Joined(string a,string b)
        {
            static string Family(string id) => id switch
            {
                "leaf-core" or "ext-access-leaf-CARGO-AFT" => "leaf",
                _ when id.StartsWith("foot-") || id.StartsWith("jack-") => "support",
                _ when id.Contains("-fork-") => "fork",
                _ => id.Replace("--1","").Replace("-1","")
            };
            static bool Contact(string x,string y)=>x switch
            {
                "leaf" => y is "leaf" or "heel" or "support",
                "fork" => y is "pin" or "heel" or "lug" or "eye-top",
                "pin" => y is "lug" or "heel",
                "lug" => y is "heel",
                "link" => y is "eye-top" or "eye-bottom" or "slider",
                "slider" => y is "eye-bottom",
                _ => false
            };
            var x=Family(a);var y=Family(b);
            return Contact(x,y)||Contact(y,x);
        }
        var lower=states.Single(q=>q[2]==90 && q[1]<0 && q[5]==0);
        var inclined=(float[])lower.Clone();
        inclined[2]+=5;
        var toe=motion.Pose(inclined).Min(p=>p.Bottom);
        check(toe<-.5f && inclined[7]==0,"Terminal-only incline with stowed supports requires clearance below landing",$"{-.5f-toe:F3} m");
        var paths=states.Zip(states.Skip(1)).Append((lower,inclined));
        foreach(var (prev,next) in paths)
        {

            int steps=(int)Math.Ceiling(prev.Select((x,j)=>Math.Abs(x-next[j])/(j==2?.25f:.0025f)).Max());
            for(int k=0;k<=steps;k++)
            {
                var q=prev.Select((x,j)=>float.Lerp(x,next[j],(float)k/steps)).ToArray();
                poses++;
                var active=motion.Pose(q).ToArray();
                for(int a=0;a<active.Length;a++)
                for(int b=a+1;b<active.Length;b++)
                {
                    var first=active[a];var second=active[b];
                    if(first.Right<=second.Left+.0001f || second.Right<=first.Left+.0001f ||
                        Joined(first.Id,second.Id))continue;
                    if(Overlaps(first,second.Profile))clashes.Add(first.Id+"/"+second.Id);
                }
                foreach(var p in active)
                {
                    var lo=new Vector3(p.Left,p.Bottom,loa/2-p.Aft);var hi=new Vector3(p.Right,p.Top,loa/2-p.Fore);
                    var box=new Box(p.Id,(lo+hi)/2,(hi-lo)/2);
                    foreach(var b in other)
                        if(box.Intersects(b)&&!SlidingPair(p.Id,b.Name)&&Overlaps(p,[new(loa/2-b.Max.Z,b.Min.Y),new(loa/2-b.Min.Z,b.Min.Y),new(loa/2-b.Min.Z,b.Max.Y),new(loa/2-b.Max.Z,b.Max.Y)]))
                            clashes.Add(p.Id+"/"+b.Name);
                    foreach(var f in tris)
                    {
                        if(f.hi.X<=lo.X+.0001f||f.lo.X>=hi.X-.0001f||f.hi.Y<=lo.Y+.0001f||f.lo.Y>=hi.Y-.0001f||f.hi.Z<=lo.Z+.0001f||f.lo.Z>=hi.Z-.0001f)continue;
                        if(box.IntersectsTriangle(f.a,f.b,f.c) && Overlaps(p,Clip(f.a,f.b,f.c,p,loa)))
                            clashes.Add(p.Id+"/"+f.name);
                    }
                }
            }
        }
        check(clashes.Count==0 && poses>=1650,"Guided ramp sweep against installed hull, deck and fitout",$"{poses} poses "+string.Join(", ",clashes));
        var extra=boxes.Where(b=>b.Name.StartsWith("hold-rigging-") || b.Name.StartsWith("ramp-") || b.Name.StartsWith("pallet-lift-") || b.Name.StartsWith("passage-sheet-")).ToArray();
        var staticHits=new HashSet<string>();
        foreach(var a in extra.Where(b=>!moving.Contains(b.Name)))
        {
            foreach(var b in boxes.Concat(walls).Where(b=>a!=b && !moving.Contains(b.Name)))
                if(!ShaftPair(a.Name,b.Name) && !ShaftPair(b.Name,a.Name) && a.Intersects(b))staticHits.Add(a.Name+"/"+b.Name);
            foreach(var (name,v,idx) in meshes.Where(m=>!moving.Contains(m.Name)))
            for(int n=0;n<idx.Length;n+=3)
                if(a.IntersectsTriangle(v[idx[n]],v[idx[n+1]],v[idx[n+2]])){staticHits.Add(a.Name+"/"+name);break;}
        }
        check(staticHits.Count==0,"Fixed rigging, drive and passage sheet interference",string.Join(", ",staticHits));
    }

    static Vector2[] Clip(Vector3 a,Vector3 b,Vector3 c,RampPrism p,float loa)
    {
        List<Vector3> ring=[a,b,c];
        foreach(float edge in new[]{p.Left,p.Right})
        {
            var output=new List<Vector3>();
            for(int i=0;i<ring.Count;i++)
            {
                var v=ring[i];var w=ring[(i+1)%ring.Count];
                if(edge==p.Left?v.X>=edge:v.X<=edge)output.Add(v);
                if((v.X-edge)*(w.X-edge)<0)output.Add(Vector3.Lerp(v,w,(edge-v.X)/(w.X-v.X)));
            }
            ring=output;
        }
        return ring.Select(v=>new Vector2(loa/2-v.Z,v.Y)).ToArray();
    }

    static bool Overlaps(RampPrism p,Vector2[] other)
    {
        if(other.Length==0)return false;
        foreach(var ring in new[]{p.Profile,other})
        for(int i=0;i<ring.Length;i++)
        {
            var d=ring[(i+1)%ring.Length]-ring[i];
            if(d.LengthSquared()<1e-12f)continue;
            var n=Vector2.Normalize(new Vector2(d.Y,-d.X));
            float Project(Vector2 q)=>Vector2.Dot(n,q);
            if(p.Profile.Max(Project)<=other.Min(Project)+.0001f || other.Max(Project)<=p.Profile.Min(Project)+.0001f)return false;
        }
        return true;
    }
}