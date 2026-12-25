using System.Numerics;
using System.Text.Json;
using CalypsoCad.Session;
using Novolis.Cad.Primitives;
using Novolis.Ship.Primitives;

namespace CalypsoCad.Structure;

internal static partial class CalypsoLockGenerator
{
    private static void InstallRamp(List<CadEntity> parts,CalypsoLockDocument doc,float loa,IReadOnlyList<float> floors)
    {
        using var source=JsonDocument.Parse(File.ReadAllBytes(CalypsoInputs.Arrangement));
        var assembly=new RampAssembly(source.RootElement.GetProperty("hold"));
        var leaf=parts.Single(p=>p.Name=="ext-access-leaf-CARGO-AFT");
        parts.RemoveAll(p=>p.Name=="outfit-CROSSING-deck-plate" || p.Name?.StartsWith("w-HOLD-aft-")==true ||
            p.Name=="liner-cap-w-HOLD-aft-head" || p.Name?.StartsWith("aft-")==true || p.Name?.StartsWith("coaming-aft-")==true);
        void Add(RampPrism shape,bool moving)
        {
            bool flange=shape.Id==leaf.Name;
            string name=flange || shape.Id.StartsWith("coaming-")?shape.Id:"ramp-"+shape.Id;
            var c=LockToWorld((shape.Left+shape.Right)/2,(shape.Top+shape.Bottom)/2,(shape.Fore+shape.Aft)/2,loa);
            var h=new Vector3(shape.Right-shape.Left,shape.Top-shape.Bottom,shape.Aft-shape.Fore)/2;
            var item=flange?leaf:MakeSolid(name,LayerDoor,ShapeUtil,c,h,moving?[.77f,.49f,.20f]:[.37f,.46f,.5f],"arrangement-fitout","P-"+SanitizePartId(name));
            item.Level=-1;
            item.Points=[[c.X,c.Y,c.Z],[h.X,h.Y,h.Z]];
            item.Height=h.Y*2;item.Thickness=h.X*2;
            var props=item.Properties!;
            props["rampPart"]=JsonSerializer.SerializeToElement(shape.Id);
            props["kinematic"]=JsonSerializer.SerializeToElement(moving);
            if(flange)
            {
                props["fallback"]=JsonSerializer.SerializeToElement("twin local cargo winches with independent mechanical retention");
                props["pressureSeating"]=JsonSerializer.SerializeToElement("fixed sill, two continuous sliding side keys and retractable header");
                props["releaseInhibit"]=JsonSerializer.SerializeToElement("mechanical differential interlock and independent retainers");
            }
            if(shape.Aft>=loa-.001f)
            {
                props["exterior"]=JsonSerializer.SerializeToElement(true);
                props["interiorOnly"]=JsonSerializer.SerializeToElement(false);
            }
            if(shape.Profile.Length!=4 || shape.Profile.Any(p=>p.X!=shape.Fore && p.X!=shape.Aft || p.Y!=shape.Bottom && p.Y!=shape.Top))
            {
                // Station/up plane maps to -Z/Y. Reverse the end cap at -X.
                item.Kind="mesh";
                var n=shape.Profile.Length;
                item.MeshVertices=[..new[]{shape.Left,shape.Right}.SelectMany(x=>shape.Profile.Select(p=>new[]{x,p.Y,loa/2-p.X}))];
                var faces=new List<int>();
                for(int i=0;i<n;i++)
                {
                    int j=(i+1)%n;
                    faces.AddRange([i,j,j+n,i,j+n,i+n]);
                }
                for(int i=1;i<n-1;i++)faces.AddRange([0,i+1,i,n,n+i,n+i+1]);
                item.MeshIndices=faces;
            }
            if(!flange)parts.Add(item);
        }
        foreach(var p in assembly.Fixed())Add(p,false);
        foreach(var p in assembly.Pose(assembly.States[0]))Add(p,true);
        // Remove cellular panels under the passage footprint before laying
        // the continuous walking sheet. Retain the surrounding deck structure.
        void Trim(float x0,float x1,float s0,float s1,float up)
        {
            foreach(var part in parts.Where(e=>e.Kind=="box" && e.Name!.StartsWith("deck-sandwich-")).ToArray())
            {
                var a=part.Points![0]; var b=part.Points[1];
                if(a[1]>up+.001f || a[1]<up-.101f)continue;
                float l=a[0]-b[0],r=a[0]+b[0],f=loa/2-a[2]-b[2],t=loa/2-a[2]+b[2];
                float left=Math.Max(l,x0),right=Math.Min(r,x1),fore=Math.Max(f,s0),aft=Math.Min(t,s1);
                if(right-left<.0001f || aft-fore<.0001f)continue;
                parts.Remove(part);
                void Keep(float x,float y,float start,float end,string label)
                {
                    if(y-x<.0001f || end-start<.0001f)return;
                    var copy=CloneEntity(part);
                    copy.Id=Guid.NewGuid();copy.Name=part.Name+"-"+label;
                    copy.Points=[[(x+y)/2,a[1],loa/2-(start+end)/2],[(y-x)/2,b[1],(end-start)/2]];
                    copy.Thickness=y-x;
                    copy.Properties![ShipPropertyKeys.FabPartId]=JsonSerializer.SerializeToElement("P-"+SanitizePartId(copy.Name));
                    parts.Add(copy);
                }
                Keep(l,r,f,fore,"fore");Keep(l,r,aft,t,"aft");
                Keep(l,left,fore,aft,"port");Keep(right,r,fore,aft,"stbd");
            }
        }
        // The 240 mm bow bulkhead closes the forward end of the stair core.
        // Its aft face leaves 5 mm beyond the first and last landings.
        parts.RemoveAll(e=>e.Kind=="wall" && e.Name!.StartsWith("w-STAIRS_P-") &&
            Math.Abs(e.A![2]-(loa/2-15.095f))<.001f && e.A[2]==e.B![2]);
        foreach(var e in parts.Where(e=>e.Name!.StartsWith("outfit-ELEV_S-") && e.Kind=="box"))
        {
            var c=e.Points![0];var h=e.Points[1];
            string name=e.Name!;
            if(name.Contains("-car-side-") || name.EndsWith("-car-rear"))
            {
                c[1]=floors[1]+1.0825f;h[1]=1.0825f;
                if(name.EndsWith("-car-rear"))h[2]=.81f;
            }
            if(name.Contains("-guide-"))
            {
                int level=e.Level+1;
                float top=level==2 ? floors[2]+3.2f : floors[level+1];
                c[1]=(floors[level]+top)/2;h[1]=(top-floors[level])/2;
            }
            if(name.Contains("-lintel-")){c[0]=1.246f;h[0]=.03f;}
            if(name.Contains("-door-sill-")){c[0]=1.247f;h[0]=.032f;}
            e.Height=2*h[1];e.Thickness=2*h[0];
        }
        // Airlock sill strips abut the 15 mm integral wall thresholds.
        // Place controls on the finished liner faces. Keep the separate
        // service locker forward of the turning circle and below the lights.
        foreach(string side in new[]{"port","stbd"})
        {
            int sign=side=="port"?-1:1;
            void Fit(string id,float? x=null,float? up=null,float? z=null)
            {
                var item=parts.Single(e=>e.Name==id);
                var c=item.Points![0];
                if(x!=null)c[0]=sign*x.Value;
                if(up!=null)c[1]=up.Value;
                if(z!=null)c[2]=z.Value;
            }
            var a="outfit-AIRLOCK_A_"+side+"-";
            var b="outfit-AIRLOCK_B_"+side+"-";
            Fit("sys-eva-locker-"+side,9.31f,z:14.40f);
            Fit(a+"handhold-outboard",9.945f,6.35f);
            Fit(b+"handhold-outboard",7.355f);
            parts.Single(e=>e.Name==b+"handhold-outboard").Points![1][2]=.76f;
            foreach(var position in new[]{"outer","interstage"})
            {
                Fit(b+"control-"+position,7.365f,z:position=="outer"?10.99f:8.94f);
                Fit(b+"status-lamp-"+position,7.355f,6.18f,position=="outer"?10.99f:8.94f);
            }
            Fit(a+"threshold-inner",7.39f);
            Fit(a+"threshold-interstage",z:11.735f);
            Fit(b+"threshold-interstage",z:11.07f);
            Fit(b+"threshold-outer",9.82f);
            // Inset the walking plate and split it at the crossing bulkhead.
            foreach(var label in new[]{a,b})
            {
                var plate=parts.Single(e=>e.Name==label+"deck");
                void Panel(CadEntity panel,float fore,float aft,float outside)
                {
                    float inside=label==a?7.17f:7.32f;
                    Trim(Math.Min(sign*inside,sign*outside),Math.Max(sign*inside,sign*outside),fore,aft,floors[1]);
                    panel.Points=[[sign*(inside+outside)/2,floors[1]-.015f,loa/2-(fore+aft)/2],
                        [(outside-inside)/2,.015f,(aft-fore)/2]];
                    panel.Height=.03f;
                    panel.Thickness=outside-inside;
                }
                if(label==a)
                {
                    var fore=CloneEntity(plate);
                    fore.Id=Guid.NewGuid();fore.Name=plate.Name+"-fore";
                    fore.Properties![ShipPropertyKeys.FabPartId]=JsonSerializer.SerializeToElement("P-"+SanitizePartId(fore.Name));
                    Panel(fore,19.17f,20.745f,9.98f);
                    parts.Add(fore);
                    Panel(plate,20.955f,22.83f,9.98f);
                }
                else Panel(plate,23.17f,25.73f,9.99f);
            }
        }
        // Recess the three deck landings to the walking datum. The two
        // switchback landings already terminate at their flight elevations.
        foreach(var landing in parts.Where(e=>e.Name!.StartsWith("outfit-STAIRS_P-landing-d")).ToArray())
        {
            var c=landing.Points![0];var h=landing.Points[1];
            float up=floors[landing.Level+1];
            Trim(c[0]-h[0],c[0]+h[0],loa/2-c[2]-h[2],loa/2-c[2]+h[2],up);
            h[1]=.015f;
            c[1]=up-h[1];
            landing.Height=.03f;
        }
        var platform=parts.Single(e=>e.Name=="pallet-lift-platform").Points!;
        float lx=platform[0][0],lz=loa/2-platform[0][2],hx=platform[1][0],hz=platform[1][2];
        Trim(lx-hx-.11f,lx+hx,lz-hz,lz+hz,floors[0]);
        // Keep cross members continuous beneath the shallow platform recess.
        foreach(var seat in parts.Where(e=>e.Kind=="box" &&
            (e.Name!.Contains("-deckseat-")||e.Name.Contains("-chord-"))))
        {
            var c=seat.Points![0];var h=seat.Points[1];
            if(Math.Abs(c[2]-platform[0][2])<hz+h[2] && c[0]-h[0]<lx+hx && c[0]+h[0]>lx-hx-.11f &&
                c[1]<floors[0] && c[1]+h[1]>floors[0]-.1f)
            {
                c[1]=floors[0]-.1f-h[1];
                h[0]=Math.Min(h[0],HalfBeamInside(loa/2-c[2],c[1]-h[1],.025f)-Math.Abs(c[0]));
                seat.Thickness=2*h[0];
            }
        }
        Trim(-7.5f,7.5f,68,loa,floors[0]);
        Trim(7,7.5f,67.65f,68,floors[0]);
        Trim(-7.5f,-7,67.65f,68,floors[0]);
        var beam=parts.Single(b=>b.Name=="cargo-floor-stbd-s4");
        beam.Points![0][0]=7.055f;
        var foreWeb=parts.Single(p=>p.Name=="bh-CROSS-FORE-plate").Points!;
        var aftWeb=parts.Single(p=>p.Name=="bh-CROSS-AFT-plate").Points!;
        float start=loa/2-foreWeb[0][2]+foreWeb[1][2],end=loa/2-aftWeb[0][2]-aftWeb[1][2];
        foreach(var space in doc.Compartments!.Where(p=>p.Id is "ACCESS" or "CROSSING" or "CORR_P" or "CORR_S"))
        for(int i=0;i<floors.Count;i++)
        {
            var floor=floors[i];
            float l=(float)space.Y0,r=(float)space.Y1,a=(float)space.Z0,b=(float)space.Z1;
            Trim(l,r,a,b,floor);
            if(space.Id=="ACCESS")b=start;
            else if(space.Id=="CROSSING"){a=start;b=end;}
            else a=end;
            string label=$"passage-sheet-{space.Id}-{i}";
            const float gauge=.03f;
            var item=MakeSolid(label,LayerCorr,ShapeCorridor,LockToWorld((l+r)/2,floor-gauge/2,(a+b)/2,loa),
                new((r-l)/2,gauge/2,(b-a)/2),[.42f,.45f,.49f],"arrangement-fitout","P-"+SanitizePartId(label));
            item.Level=i-1;
            parts.Add(item);
        }
    }

    private static void WriteColliders(CadDocument cad,string dir)
    {
        var phys=new CadPhysDocument{Name=cad.Name,BaseDocument="calypso.cadjson",Generator=cad.Generator};
        foreach(var e in cad.Entities)
        {
            var c=new CadCollider{EntityId=e.Id};
            switch(e.Kind)
            {
                case "box":c.Center=e.Points?[0]??e.Center;c.HalfExtents=e.Points?[1]??e.HalfExtents;break;
                case "mesh":
                    var mesh=new CadMesh{EntityId=e.Id,Name=e.Name,Space="world",Vertices=e.MeshVertices!,Indices=e.MeshIndices!};
                    phys.Meshes.Add(mesh);c.Kind="mesh";c.MeshId=mesh.Id;break;
                case "wall":
                    Vector3 Read(float[] p)=>new(p[0],p[1],p[2]);
                    var a=Read(e.A!);var b=Read(e.B!);
                    var mid=(a+b+Vector3.UnitY*e.Height)/2;
                    var normal=Vector3.Normalize(Vector3.Cross(b-a,Vector3.UnitY));
                    var half=(Vector3.Abs(b-a)+Vector3.Abs(normal)*e.Thickness+Vector3.UnitY*e.Height)/2;
                    c.Center=[mid.X,mid.Y,mid.Z];c.HalfExtents=[half.X,half.Y,half.Z];break;
                case "cylinder":
                    c.Kind="cylinder";c.Radius=e.Radius;
                    c.A=[e.Center![0],e.Center[1]-e.Height/2,e.Center[2]];
                    c.B=[e.Center[0],e.Center[1]+e.Height/2,e.Center[2]];break;
                default:continue; // Spaces, logical openings and pressure zones are not solids.
            }
            if(e.Properties?.TryGetValue("kinematic",out var k)==true && k.GetBoolean() ||
               e.Name?.Contains("sled-")==true || e.Name?.StartsWith("C40-")==true ||
               e.Name?.Contains("leaf")==true || e.Name=="pallet-lift-platform")
                c.Body=new CadColliderBody{Kinematic=true};
            phys.Colliders.Add(c);
        }
        File.WriteAllText(Path.Combine(dir,"calypso.cadphys.json"),JsonSerializer.Serialize(phys,CadJson.Options));
    }
}