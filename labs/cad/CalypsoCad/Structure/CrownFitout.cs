using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;
using CalypsoCad.Session;

namespace CalypsoCad.Structure;

internal static partial class CalypsoLockGenerator
{
    // Corresponding, convex sections in CAD XY, ordered CCW looking aft.
    // The fore cap faces +Z. Shared indices also permit a manifold edge audit.
    private static void LoftSolid(CadEntity entity, List<Vector3[]> profiles)
    {
        int n = profiles[0].Length;
        if (profiles.Count < 2 || n < 3 || profiles.Any(p => p.Length != n))
            throw new InvalidDataException("Mismatched loft sections");
        entity.MeshVertices = profiles.SelectMany(p => p).Select(p=>new[]{p.X,p.Y,p.Z}).ToList();
        var faces = new List<int>();
        for(int s=0;s<profiles.Count-1;s++)
            for(int i=0;i<n;i++)
            {
                int a=s*n+i, b=s*n+(i+1)%n;
                faces.AddRange([a,a+n,b+n,a,b+n,b]);
            }
        int last=(profiles.Count-1)*n;
        for(int i=1;i<n-1;i++) faces.AddRange([0,i,i+1,last,last+i+1,last+i]);
        entity.MeshIndices=faces;
    }

    private static void AddCrownFitout(List<CadEntity> parts,CalypsoLockDocument doc,float loa)
    {
        foreach(var leaf in parts.Where(p=>p.Kind=="box" &&
            (p.Name!.EndsWith("-swing-leaf") || p.Name.Contains("-pressure-leaf-"))))
            ProfilePressureLeaf(leaf);
        using var source=JsonDocument.Parse(File.ReadAllBytes(CalypsoInputs.Arrangement));
        var input=source.RootElement.GetProperty("hold");
        bool riggingReview=input.TryGetProperty("RIGGING",out var rigging);
        using var hull=JsonDocument.Parse(File.ReadAllBytes(CalypsoInputs.Hull));
        var root=hull.RootElement;
        float pad=root.GetProperty("envelope").GetProperty("PAD").GetSingle();
        float axis=pad+source.RootElement.GetProperty("envelope").GetProperty("BEAM").GetSingle()/2;
        var points=root.GetProperty("points").EnumerateArray().ToDictionary(p=>p.GetProperty("id").GetString()!,
            p=>new Vector3(p.GetProperty("y").GetSingle()-axis,p.GetProperty("z").GetSingle()-pad,
                loa+pad-p.GetProperty("x").GetSingle()));
        var rings=root.GetProperty("rings").GetProperty("IML").EnumerateArray().Select(r=>r.GetProperty("vertIds")
            .EnumerateArray().Select(id=>points[id.GetString()!]).ToArray()).OrderBy(r=>r[0].Z).ToArray();
        var room=RequiredCompartment(doc,"HOLD");
        float fore=(float)room.Z0, aft=Math.Min((float)room.Z1,rings[^1][0].Z), half=(float)room.Y1, floor=(float)room.Up0;
        var spec=doc.Arrangement!;
        float port=-half+WallThickness/2, star=-port, start=spec.WcFore, end=start+spec.WcLength;
        float[] Stations(float a,float b)=>[a,..rings.Select(r=>r[0].Z).Where(z=>z>a+.0001f && z<b-.0001f),b];
        Vector3[] Section(float station)
        {
            int k=Array.FindIndex(rings,r=>r[0].Z>=station-.00001f);
            var a=rings[k-1]; var b=rings[k];
            float t=(station-a[0].Z)/(b[0].Z-a[0].Z);
            return a.Zip(b,(p,q)=>Vector3.Lerp(p,q,t)).ToArray();
        }
        // Clip the crown at both liner planes, preserving the two upper chines.
        // In this bay all rings have the same topology. Reject a changed section
        // if a lower chine intrudes through the floor.
        Vector3[] Profile(float station,float left,float right,float bottom,bool chines)
        {
            var ring=Section(station);
            float z=loa/2-station;
            Vector3 Top(float x)
            {
                var hits=new List<float>();
                for(int i=0;i<ring.Length;i++)
                {
                    var a=ring[i];var b=ring[(i+1)%ring.Length];
                    if (x<Math.Min(a.X,b.X) || x>Math.Max(a.X,b.X) || Math.Abs(a.X-b.X)<1e-6f) continue;
                    hits.Add(a.Y+(x-a.X)*(b.Y-a.Y)/(b.X-a.X));
                }
                if(hits.Count<2 || bottom<hits.Min()-.0001f || bottom>=hits.Max())
                    throw new InvalidDataException($"Liner outside IML at {station}, {x}");
                return new(x,hits.Max(),z);
            }
            List<Vector3> profile=[new(left,bottom,z),new(right,bottom,z),Top(right)];
            if(chines)
                profile.AddRange(ring.Where(p=>p.X>left && p.X<right && p.Y>bottom && p.Y>ring.Max(q=>q.Y)-.001f)
                    .OrderByDescending(p=>p.X).Select(p=>new Vector3(p.X,p.Y,z)));
            profile.Add(Top(left));
            return profile.ToArray();
        }
        var hold=parts.Single(e=>e.Kind=="space" && e.Name=="HOLD");
        var sections=Stations(fore,aft).Select(s=>Profile(s,-half,half,floor,true)).ToList();
        LoftSolid(hold,sections);
        hold.Height=sections.SelectMany(p=>p).Max(p=>p.Y)-floor;
        hold.Properties!["volumeBoundary"]=JsonSerializer.SerializeToElement("IML-clipped closed mesh, no overhead plate");
        var stern=hold.Points!.Min(q=>q[2]);
        foreach(var p in hold.Points!) if(p[2]==stern) p[2]=loa/2-aft;

        CadEntity Mesh(string name,int deck=-1)
        {
            var obj=new CadEntity{Kind="mesh",Name=name,Level=deck,LayerId=LayerUtil,ShapeId=ShapeUtil,
                Color=[.46f,.53f,.57f],Properties=new(){["interiorOnly"]=JsonSerializer.SerializeToElement(true)}};
            parts.Add(obj);
            return obj;
        }
        void Liner(string name,float left,float right,float a,float b,float baseY)
        {
            void Segment(string id,float from,float to,float bottom)
            {
                if(to>from) LoftSolid(Mesh(id),Stations(from,to).Select(s=>Profile(s,left,right,bottom,false)).ToList());
            }
            // The guarded winch outlet crosses the non-pressure liner, not a hull penetration.
            if(riggingReview && (name=="liner-port" || name=="liner-starboard-fore"))
            {
                var slots=new List<float[]> { rigging.GetProperty("riser").GetProperty("linerSlot").EnumerateArray().Select(x=>x.GetSingle()).ToArray() };
                // A second opening returns the low wire from its protected bypass
                // behind the liner, aft of the pallet lift.
                if(rigging.TryGetProperty("lowCargoRun",out var lowRun))
                    slots.Add(lowRun.GetProperty("returnSlot").EnumerateArray().Select(x=>x.GetSingle()).ToArray());
                float startOfSegment=a;
                int index=0;
                foreach(var slot in slots.OrderBy(s=>s[0]))
                {
                    if(slot.Length!=4 || slot[0]<=startOfSegment || slot[1]>=b || slot[1]<=slot[0] || slot[2]<=baseY || slot[3]<=slot[2])
                        throw new InvalidDataException("Invalid winch outlet slot");
                    Segment(name+"-forward-"+index,startOfSegment,slot[0],baseY);
                    Segment(name+"-upper-"+index,slot[0],slot[1],slot[3]);
                    Box(name+"-lower-"+index,left,right,slot[0],slot[1],baseY,slot[2]);
                    startOfSegment=slot[1];
                    index++;
                }
                Segment(name+"-aft",startOfSegment,b,baseY);
            }
            else Segment(name,a,b,baseY);
        }
        // Replace the long, rectangular wall runs. The fitted jamb insert
        // owns the full thickness below its local ceiling.
        parts.RemoveAll(e=>e.Kind=="wall" && e.Name!.StartsWith("w-HOLD-") && char.IsDigit(e.Name[7]));
        float linerEnd=CalypsoInputs.Ramp?68.94f:aft;
        Liner("liner-port",port-WallThickness,port,fore,linerEnd,floor);
        Liner("liner-starboard-fore",star,star+WallThickness,fore,start,floor);
        Liner("liner-starboard-wc",star,star+WallThickness,start,end,floor+2.45f);
        Liner("liner-starboard-aft",star,star+WallThickness,end,linerEnd,floor);
        foreach(var wall in parts.Where(p=>p.Kind=="wall" && p.Name!.StartsWith("w-HOLD-")).ToArray())
        {
            var a=wall.A!;var b=wall.B!;
            float left=Math.Max(port,Math.Min(a[0],b[0])),right=Math.Min(star,Math.Max(a[0],b[0]));
            if(right<=left)continue;
            a[0]=Math.Clamp(a[0],port,star);b[0]=Math.Clamp(b[0],port,star);
            if(a[1]+wall.Height<floor+hold.Height-.01f)continue;
            var z=loa/2-a[2];
            // Keep opening hosts below the sloping haunch. Only their solid
            // upper infill is lofted. The centre needs no extra ceiling.
            float join=Math.Max(a[1]+.01f,11);
            if(join>=floor+hold.Height)continue;
            float near=Math.Max(fore,z-wall.Thickness/2),far=Math.Min(aft,z+wall.Thickness/2);
            if(far<=near)continue;
            var cap=new[]{near,far}.Select(s=>Profile(s,left,right,join,true)).ToList();
            LoftSolid(Mesh("liner-cap-"+wall.Name),cap);
            wall.Height=join-a[1];
        }
        void Box(string name,float x0,float x1,float s0,float s1,float y0,float y1,int deck=-1)
        {
            if(x1<=x0 || y1<=y0 || s1<=s0)throw new InvalidDataException(name);
            var obj=MakeSolid(name,LayerUtil,ShapeUtil,LockToWorld((x0+x1)/2,(y0+y1)/2,(s0+s1)/2,loa),
                new((x1-x0)/2,(y1-y0)/2,(s1-s0)/2),[.38f,.56f,.58f],"arrangement-fitout","P-"+SanitizePartId(name));
            obj.Level=deck;
            parts.Add(obj);
        }
        var rec=input.GetProperty("RECREATION").EnumerateArray().Select(n=>n.GetSingle()).ToArray();
        float deck=DeckStructureElevations(doc)[2];
        // Mira's removable kenjutsu tiles, not a regulation badminton court.
        float matX0=-4.4f,matX1=-0.4f,matS0=fore+1.35f,matS1=fore+4.95f;
        Box("recreation-interlocking-mats",matX0,matX1,matS0,matS1,deck,deck+rec[5],1);
        Box("recreation-net-deployed",rec[4]-.008f,rec[4]+.008f,matS0+.02f,matS1-.02f,deck+rec[5]+.76f,deck+rec[5]+rec[6],1);
        Box("recreation-post-2",rec[4]-.02f,rec[4]+.02f,matS0-.02f,matS0+.02f,deck+rec[5],deck+rec[5]+rec[6],1);
        Box("recreation-post-3",rec[4]-.02f,rec[4]+.02f,matS1-.02f,matS1+.02f,deck+rec[5],deck+rec[5]+rec[6],1);

        // The privacy insert is a set of disjoint boxes after subtracting
        // the opening, pocket, grip and both boot recesses.
        var wc=input.GetProperty("UTILITY");
        float Value(string key)=>wc.GetProperty(key).GetSingle();
        float fl=floor+Value("rise"),door=Value("doorFore"),width=Value("width"),jamb=door+width,
            head=fl+Value("height"),x=star,back=x+WallThickness,step=Value("step");
        var cells=new List<(Vector3 Lo,Vector3 Hi)>{(new(x,start,floor),new(back,end,head+.2f))};
        void Cut(Vector3 min,Vector3 max)
        {
            foreach(var cell in cells.ToArray())
            {
                var lo=cell.Lo;var hi=cell.Hi;
                var p=Vector3.Max(lo,min);var q=Vector3.Min(hi,max);
                if(p.X>=q.X || p.Y>=q.Y || p.Z>=q.Z)continue;
                cells.Remove(cell);
                for(int i=0;i<3;i++)
                {
                    if(p[i]>lo[i]+.00001f){var upper=hi;upper[i]=p[i];cells.Add((lo,upper));lo[i]=p[i];}
                    if(q[i]<hi[i]-.00001f){var lower=lo;lower[i]=q[i];cells.Add((lower,hi));hi[i]=q[i];}
                }
            }
        }
        Cut(new(x,door,fl),new(back,jamb,head));
        Cut(new(x+.025f,door-width,fl),new(x+Value("recess"),door,head));
        foreach(int i in new[]{-1,1})
        {
            float mid=door+width/2+i*.125f;
            Cut(new(x,mid-step/2,floor+.21f),new(x+.12f,mid+step/2,floor+.35f));
            Box("wc-foot-"+i,x+.005f,x+.115f,mid-step/2,mid+step/2,floor+.21f,floor+step);
        }
        Cut(new(x,jamb+.04f,fl+.85f),new(x+.105f,jamb+.14f,fl+1.15f));
        Cut(new(7.86f,66.45f,floor),new(back,66.51f,fl-.045f));
        int number=0;
        foreach(var (a,b) in cells)Box("wc-insert-"+number++,a.X,b.X,a.Y,b.Y,a.Z,b.Z);
        Box("wc-handhold",x+.038f,x+.065f,jamb+.075f,jamb+.10f,fl+.88f,fl+1.12f);
        Box("wc-sliding-leaf",x,x+Value("leaf"),door,jamb,fl,head);
        Box("wc-raised-floor",back,8.46f,start+.04f,66.45f,fl-.045f,fl);
        Box("wc-floor-aft",back,8.46f,66.51f,end-.04f,fl-.045f,fl);
        Box("wc-floor-left",back,8.24f,66.45f,66.51f,fl-.045f,fl);
        Box("wc-floor-right",8.30f,8.46f,66.45f,66.51f,fl-.045f,fl);
        void Prism(string name,float s0,float s1,params (float X,float Y)[] profile)
        {
            LoftSolid(Mesh("wc-"+name),new[]{s0,s1}.Select(s=>profile.Select(p=>LockToWorld(p.X,p.Y,s,loa)).ToArray()).ToList());
        }
        foreach(bool front in new[]{true,false})
            Prism(front?"fore":"aft",front?start:end-.04f,front?start+.04f:end,
                (back,fl),(8.46f,fl),(8.46f,1.2f),(8.725f,1.45f),(8.725f,head+.05f),(back,head+.05f));
        Box("wc-lower-liner",8.42f,8.46f,start+.04f,end-.04f,fl,1.2f);
        Prism("taper",start+.04f,end-.04f,(8.42f,1.2f),(8.46f,1.2f),(8.725f,1.45f),(8.685f,1.45f));
        Box("wc-upper-liner",8.685f,8.725f,start+.04f,end-.04f,1.45f,head+.05f);
        Box("wc-ceiling",back,8.725f,start,end,head+.05f,head+.09f);
        Box("wc-pan-base",8.05f,8.42f,66.34f,66.64f,fl,fl+.30f);
        Box("wc-pan",8.19f,8.47f,66.16f,66.64f,fl+.30f,fl+.44f);
        Prism("bowl-flare",66.16f,66.64f,(8.47f,fl+.30f),(8.615f,fl+.44f),(8.47f,fl+.44f));
        Box("wc-basin",8.45f,8.66f,65.18f,65.44f,fl+.83f,fl+.98f);
        float tank=spec.WcInboard+spec.WcWidth/2-.18f;
        Box("brown-water-tank",tank-.21f,tank+.21f,start,end,floor-.44f,floor-.20f);
        Box("wc-waste-upper",8.24f,8.30f,66.45f,66.51f,fl-.045f,fl);
        Box("wc-waste-high",7.92f,8.30f,66.45f,66.51f,fl-.095f,fl-.045f);
        Box("wc-waste-drop",7.86f,7.92f,66.45f,66.51f,floor-.12f,fl-.045f);
        Box("wc-waste-low",tank+.03f,7.92f,66.45f,66.51f,floor-.17f,floor-.12f);
        Box("wc-tank-inlet",tank-.03f,tank+.03f,66.45f,66.51f,floor-.20f,floor-.12f);
        Box("wc-vent",8.10f,8.22f,start+.04f,end-.04f,head+.09f,head+.21f);
        if(riggingReview) AddCargoRiggingFitout(parts,rigging,loa);
    }
}
