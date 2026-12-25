using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;

namespace CalypsoCad.Structure;

internal static partial class CalypsoLockGenerator
{
    private sealed record ArrangementFitout(
        float LadderWidth, float LadderOpening, float LadderLanding,
        float PalletLiftWidth, float PalletLiftDepth,
        float[] ArmoryCenters, float LockerWidth, float LockerDepth,
        float WcFore, float WcInboard, float WcWidth, float WcLength,
        float UtilityFore, float UtilityAft, float UtilityInner, float EngineeringLadderX, float EngineeringLadderStation,
        float LiftDoorOffset, float EngineeringBridgeStation, float RackStation,
        float ChamberCeiling, float CanisterDiameter, float CanisterLength,
        float PalletMastWidth=0, float PalletMastDepth=0, float PalletMastHead=0);

    private static void AddMezzanines(List<CadEntity> entities, CalypsoLockDocument doc, float loa,
        float fore, float available)
    {
        var spec = doc.Arrangement ?? throw new InvalidDataException("Missing ARR-002 fitout.");
        var hold = RequiredCompartment(doc, "HOLD");
        var half = (float)hold.Y1 - WallThickness * 0.5f - 0.05f;
        var depth = (float)doc.Hold!.CatwalkD;
        var aft = fore + depth;
        var lift = -half + spec.PalletLiftWidth;
        var liftFore = aft - spec.PalletLiftDepth;
        var edge = half - spec.LadderWidth - 0.25f;
        var start = fore + spec.LadderLanding;
        var end = start + spec.LadderOpening;
        if (depth > available + 0.001f || end >= liftFore || lift >= 0 || spec.LadderWidth <= 0)
            throw new InvalidDataException("Mezzanine openings overlap or extend into cargo.");
        var decks = DeckStructureElevations(doc);
        foreach (var deck in new[] { 0, 1 })
        {
            var up = decks[deck + 1];
            var id = deck == 0 ? "cargo-catwalk-d0" : "cargo-catwalk-dp1";
            void Plate(string suffix, float x0, float x1, float z0, float z1)
            {
                var plate = MakeSolid(id + suffix, LayerCargo, ShapeCargo,
                    LockToWorld((x0 + x1) / 2, up - 0.06f, (z0 + z1) / 2, loa),
                    new((x1 - x0) / 2, 0.06f, (z1 - z0) / 2), [0.42f, 0.46f, 0.50f],
                    "cargo-catwalk", "P-" + SanitizePartId(id + suffix));
                plate.Level = deck;
                plate.Properties!["cargoCatwalk"] = JsonSerializer.SerializeToElement(true);
                plate.Properties["catwalkLevel"] = JsonSerializer.SerializeToElement(deck);
                plate.Properties["catwalkDepthM"] = JsonSerializer.SerializeToElement(depth);
                entities.Add(plate);
            }

            // Split the floor around all three shafts. No solid runs through a landing.
            Plate("-landing", -half, half, fore, start);
            Plate("-between-ladders", -edge, edge, start, end);
            Plate("", -half, half, end, liftFore);
            Plate("-aft", lift, half, liftFore, aft);
            void Guard(string name, float x, float z, float hx, float hz) =>
                AddCargoCatwalkBox(entities, id + "-" + name, deck, LockToWorld(x, up + 1.05f, z, loa),
                    new(hx, 0.035f, hz), [0.65f, 0.53f, 0.21f], name);

            Guard("rail-aft", (half + lift) / 2, aft, (half - lift) / 2, 0.035f);
            if (!Session.CalypsoInputs.Ramp) Guard("lift-gate", (lift - half) / 2, liftFore, spec.PalletLiftWidth / 2, 0.035f);
            if (!Session.CalypsoInputs.Ramp) Guard("lift-rail", lift, (liftFore + aft) / 2, 0.035f, spec.PalletLiftDepth / 2);
            foreach (var side in new[] { -1, 1 })
            {
                var label = side < 0 ? "port" : "stbd";
                var x = side * (half + edge) / 2;
                Guard("rail-" + label, side * half, (fore + aft) / 2, 0.035f, depth / 2);
                Guard("handhold-" + label, side * edge, (start + end) / 2, 0.035f, (end - start) / 2);
                Guard("ladder-gate-" + label, x, end, (half - edge) / 2, 0.035f);
                AddCargoCatwalkLadder(entities, id + "-ladder-" + label, deck, deck - 1, label,
                    x, end - 0.25f, decks[deck] + 0.08f, up + 0.02f, spec.LadderWidth, loa);
            }
        }

        var platform = MakeSolid("pallet-lift-platform", LayerCargo, ShapeCargo,
            LockToWorld(Session.CalypsoInputs.Ramp ? lift-.44f : (lift - half) / 2, decks[0] + (Session.CalypsoInputs.Ramp ? -.05f : .05f), (liftFore + aft) / 2, loa),
            Session.CalypsoInputs.Ramp ? new(.43f,.05f,.83f) : new(spec.PalletLiftWidth / 2 - 0.06f, 0.05f, spec.PalletLiftDepth / 2 - 0.06f),
            [0.2f, 0.58f, 0.34f], "goods-only", "P-PALLET-LIFT");
        platform.Level = -1;
        platform.Properties!["stops"] = JsonSerializer.SerializeToElement(decks);
        if(Session.CalypsoInputs.Ramp)
        {
            platform.Color=[.93f,.55f,.11f];
            platform.Properties["restraint"]=JsonSerializer.SerializeToElement("flush tie-downs");
            platform.Properties["riders"]=JsonSerializer.SerializeToElement(0);
            platform.Properties["loading"]=JsonSerializer.SerializeToElement("inboard edge, flat pallet and optional mover");
            platform.Properties["warningSystem"]=JsonSerializer.SerializeToElement(new {
                decks=new[]{-1,0,1}, amberRotating=true, audibleBeforeMotion=true,
                footprint="yellow and black", detection=new[]{"standing","swing","above","below"},
                fault="stop and hold", release="stationary and locks confirmed"
            });
            entities.Add(platform);
        }
        else
        {
        platform.Properties["restraint"] = JsonSerializer.SerializeToElement("locking-wheel-chocks");
        entities.Add(platform);
        AddCargoCatwalkBox(entities, "cargo-floor-lift-gate", -1,
            LockToWorld((lift-half)/2, decks[0]+1.05f, liftFore, loa),
            new(spec.PalletLiftWidth/2,.035f,.035f), [0.65f,0.53f,0.21f], "lift-gate");
        foreach (var endStop in new[] {-1,1})
            AddCargoCatwalkBox(entities, "pallet-chock-"+endStop, -1,
                LockToWorld((lift-half)/2, decks[0]+.14f, (liftFore+aft)/2+endStop*.88f, loa),
                new(.45f,.04f,.035f), [0.65f,0.53f,0.21f], "retractable-chock");
        }
        if(Session.CalypsoInputs.Ramp)
        {
            var center=(aft+liftFore)/2;
            var high=decks[2]+spec.PalletMastHead;
            var width=spec.PalletMastWidth;
            var edgeX=lift-.87f;
            var track=edgeX-.11f;
            var post=track-.035f;
            var baseY=decks[0];
            if(post-spec.PalletMastDepth < -half+.035f || width<=0 || spec.PalletMastHead<2.25f)
                throw new InvalidDataException("Insufficient mast clearance");
            float[] graphite=[.13f,.20f,.24f],amber=[.93f,.55f,.11f],steel=[.42f,.49f,.54f];
            void Member(string id,float left,float right,float station,float span,float bottom,float top,
                float[] color,bool moving=false,int deck=-1,int side=0)
            {
                string name="pallet-lift-"+id;
                var member=MakeSolid(name,LayerCargo,ShapeCargo,LockToWorld((left+right)/2,(bottom+top)/2,station,loa),
                    new((right-left)/2,(top-bottom)/2,span/2),color,"goods-only","P-"+SanitizePartId(name));
                member.Properties!["kinematic"]=JsonSerializer.SerializeToElement(moving);
                if(side!=0)
                {
                    member.Properties["hingeWorld"]=JsonSerializer.SerializeToElement(new[]{edgeX-Session.GoodsMotion.Pivot,top,loa/2-center});
                    member.Properties["rotationZDegrees"]=JsonSerializer.SerializeToElement(90);
                    member.Properties["waitBelowM"]=JsonSerializer.SerializeToElement(Session.GoodsMotion.Below);
                    member.Properties["waitAboveM"]=JsonSerializer.SerializeToElement(Session.GoodsMotion.Above);
                }
                member.Level=deck;
                entities.Add(member);
            }
            Member("mast",post-spec.PalletMastDepth,post,center,width,baseY,high,amber);
            Member("track",post,track,center,width*.55f,baseY,high,graphite);
            Member("drive",post-spec.PalletMastDepth,edgeX,center,width+.06f,high,high+.14f,graphite);
            // Keep the guide shoe behind the upright leaves. Only the
            // central web traverses the slot. The bed carries the spreader.
            Member("carriage",track,track+.02f,center,.28f,baseY-.10f,baseY+.23f,graphite,true);
            Member("yoke",track+.02f,edgeX,center,.04f,baseY-.10f,baseY,amber,true);
            float pivot=edgeX-Session.GoodsMotion.Pivot;
            for(int i=0;i<3;i++)
            {
                Member("beacon-"+i,post-.14f,post-.04f,center+.19f,.10f,decks[i]+1.76f,decks[i]+1.90f,amber,false,i-1);
                Member("sensor-"+i,post-.14f,post-.04f,center-.19f,.10f,decks[i]+1.76f,decks[i]+1.90f,graphite,false,i-1);
            }
            foreach(int side in new[]{-1,1})
            {
                for(int level=0;level<2;level++)
                {
                    float up=decks[level+1];
                    var id=$"grate-{level}-{side}-";
                    var drive=$"drive-{level}-{side}-";
                    float At(float offset)=>center+side*offset;
                    Member(drive+"shaft",pivot-.02f,pivot+.02f,At(.905f),.03f,up-.02f,up+.02f,graphite,false,level);
                    Member(drive+"ledge",pivot,lift,At(.865f),.05f,up-.085f,up-.045f,graphite,false,level);
                    float halfGap=Session.GoodsMotion.Slot/2;
                    float nose=pivot+Session.GoodsMotion.Leaf;
                    void Bar(string key,float left,float right,float near,float far) =>
                        Member(id+key,left,right,At((near+far)/2),far-near,up-.045f,up,steel,true,level,side);
                    Bar("hinge",pivot,pivot+.04f,halfGap,.89f);
                    Bar("nose",nose-.04f,nose,halfGap,.89f);
                    for(int i=0;i<15;i++)
                    {
                        float z=halfGap+i*(.89f-halfGap-.026f)/14;
                        Bar("bar-"+i,pivot+.04f,nose-.04f,z,z+.026f);
                    }
                    var (anchor,tip)=Session.GoodsMotion.Drive(0);
                    var axis=Vector2.Normalize(tip-anchor);
                    var split=anchor+axis*.20f;
                    void Link(string key,float z0,float z1,Vector2 a,Vector2 b,float radius,float[] color)
                    {
                        var n=Vector2.Normalize(new Vector2(a.Y-b.Y,b.X-a.X))*radius;
                        Vector2[] points=[a-n,b-n,b+n,a+n];
                        if(side>0)Array.Reverse(points);
                        string name="pallet-lift-"+drive+key;
                        var item=MakeSolid(name,LayerCargo,ShapeCargo,
                            LockToWorld(pivot+(a.X+b.X)/2,up+(a.Y+b.Y)/2,At((z0+z1)/2),loa),
                            new(Math.Abs(b.X-a.X)/2+Math.Abs(n.X),Math.Abs(b.Y-a.Y)/2+Math.Abs(n.Y),(z1-z0)/2),
                            color,"goods-only","P-"+SanitizePartId(name));
                        item.Kind="mesh";
                        item.Level=level;
                        item.MeshVertices=[..new[]{z0,z1}.SelectMany(z=>points.Select(p=>new[]{pivot+p.X,up+p.Y,loa/2-At(z)}))];
                        item.MeshIndices=[0,1,2,0,2,3,4,6,5,4,7,6,0,4,5,0,5,1,1,5,6,1,6,2,2,6,7,2,7,3,3,7,4,3,4,0];
                        item.Properties!["kinematic"]=JsonSerializer.SerializeToElement(true);
                        item.Properties["driveGroup"]=JsonSerializer.SerializeToElement(drive);
                        item.Properties["holdBedDuringStroke"]=JsonSerializer.SerializeToElement(true);
                        entities.Add(item);
                    }
                    Link("crank",.92f,.95f,Vector2.Zero,tip,.028f,amber);
                    Link("motor",.95f,.995f,anchor-axis*.12f,anchor,.058f,graphite);
                    Link("barrel",.95f,.995f,anchor,split,.05f,steel);
                    Link("screw",.95f,.995f,split,tip,.023f,amber);
                }
            }
        }
        else foreach (var side in new[] { -1, 1 })
        {
            var x = (lift - half + side * (spec.PalletLiftWidth - 0.05f)) / 2;
            var high = decks[2] + 1.1f;
            entities.Add(MakeSolid($"pallet-guide-{side}", LayerCargo, ShapeCargo,
                LockToWorld(x, (decks[0] + high) / 2, aft - 0.12f, loa),
                new(0.024f, (high - decks[0]) / 2, 0.06f), [0.38f, 0.48f, 0.56f],
                "pallet-lift-guide", $"P-PALLET-GUIDE-{side}"));
        }
        AddArrangementFixtures(entities, doc, spec, loa, decks);
    }

    private static void AddArrangementFixtures(List<CadEntity> entities, CalypsoLockDocument doc,
        ArrangementFitout spec, float loa, IReadOnlyList<float> decks)
    {
        void Part(string id, int deck, float x, float up, float z, float width, float height, float depth)
        {
            var part = MakeSolid(id, LayerUtil, ShapeUtil, LockToWorld(x, up, z, loa),
                new(width / 2, height / 2, depth / 2), [0.40f, 0.58f, 0.62f],
                "arrangement-fitout", "P-" + SanitizePartId(id));
            part.Level = deck;
            entities.Add(part);
        }

        foreach(var side in new[]{"port","stbd"})
        {
            var chamber=doc.Airlocks!.Single(a=>a.Id=="AIRLOCK_B_"+side);
            var ceiling=decks[1]+spec.ChamberCeiling;
            Part("B-pressure-ceiling-"+side,0,(float)(chamber.Y0+chamber.Y1)/2,ceiling+.025f,
                (float)(chamber.Z0+chamber.Z1)/2,(float)(chamber.Y1-chamber.Y0),.05f,(float)(chamber.Z1-chamber.Z0));
            var roomA=doc.Airlocks!.Single(a=>a.Id=="AIRLOCK_A_"+side);
            var x=side=="port" ? (float)roomA.Y0+.40f : (float)roomA.Y1-.40f;
            for(var i=0;i<2;i++)
            {
                var tankStation=(float)roomA.Z0+.825f+spec.CanisterLength/2+i*(spec.CanisterLength+.05f);
                Part($"EAC-{side}-{i+1}",0,x,decks[1]+.02f+spec.CanisterDiameter/2,tankStation,
                    spec.CanisterDiameter,spec.CanisterDiameter,spec.CanisterLength);
                entities[^1].Properties!["mount"]=JsonSerializer.SerializeToElement(
                    "independent deck cradle, guarded valve and manual regulated line to B");
            }
        }
        var engine = RequiredCompartment(doc, "ENG");
        foreach (var sign in new[] { -1, 1 })
        {
            var x = sign * spec.EngineeringLadderX;
            var ladderStation = spec.EngineeringLadderStation;
            var edge = (float)engine.Y1 - WallThickness / 2;
            var inside = spec.EngineeringLadderX - .46f;
            var side = sign < 0 ? "port" : "stbd";
            foreach (var level in new[] { 0, 1 })
            {
                var id = $"eng-{side}-{level}";
                var up = decks[level + 1];
                Part(id + "-landing", level, sign * (edge + inside) / 2, up - .06f, ladderStation + 1.12f,
                    edge - inside, .12f, 1.14f);
                Part(id + "-return", level, sign * (edge + spec.EngineeringLadderX + .43f)/2, up - .06f, ladderStation,
                    edge - spec.EngineeringLadderX - .43f, .12f, 1.1f);
                Part(id + "-guard", level, sign * inside, up + 1, ladderStation + 1.12f, .05f, .06f, 1.14f);
                Part(id + "-gate", level, x, up + 1, ladderStation + .55f, .86f, .06f, .05f);
                AddCargoCatwalkLadder(entities, id + "-ladder", level, level-1, side, x, ladderStation,
                    decks[level] + .08f, up + .02f, spec.LadderWidth, loa);
            }
        }

        foreach (var level in new[] { 0, 1 })
        {
            var up = decks[level + 1];
            var z = spec.EngineeringBridgeStation;
            var start = spec.EngineeringLadderStation + 1.69f;
            var end = z - .5f;
            var half = spec.EngineeringLadderX + .75f;
            Part($"eng-bridge-{level}", level, 0, up - .06f, z, half*2, .12f, 1);
            Part($"eng-bridge-{level}-aft-guard", level, 0, up+1, z+.5f, half*2, .06f, .05f);
            Part($"eng-bridge-{level}-fore-guard", level, 0, up+1, end, (half-1.2f)*2, .06f, .05f);
            foreach (var side in new[] {-1,1})
                Part($"eng-connection-{level}-{side}", level, side*(half-.6f), up-.06f, (start+end)/2, 1.2f, .12f, end-start);
        }
        var rackY = (float)RequiredCompartment(doc, "CORR_S").Y1;
        Part("service-rack", 0, rackY + .45f, decks[1]+1, spec.RackStation, .8f, 1.8f, 1);
        Part("service-rack-fire-shutter", 0, rackY + .9f, decks[1]+1, spec.RackStation, .06f, 1.9f, 1.1f);

        if (Session.CalypsoInputs.Ramp)
        {
            var web = CalypsoBulkheads.BuildSchedule(loa,BulkheadStationMap(doc)).Single(f=>f.Id=="CROSS-FORE");
            float gauge = doc.Structure?.TBh is > .05 ? (float)doc.Structure.TBh : .15f;
            float front = web.ZStem + Math.Clamp(gauge*web.ThicknessScale,.18f,.65f)/2;
            float width=spec.LockerWidth, depth=spec.LockerDepth, lockerFloor=decks[1];
            string[] labels=["P2","P1","S1","S2"];
            for(int i=0;i<labels.Length;i++)
            {
                float x=spec.ArmoryCenters[i];
                int sign=Math.Sign(x);
                string prefix="armory-"+labels[i]+"-";
                CadEntity Fixture(string name,float dx,float up,float inset,float w,float h,float d)
                {
                    Part(prefix+name,0,x+dx,lockerFloor+up,front-inset,w,h,d);
                    return entities[^1];
                }
                // Keep the case enclosed behind the web. The shelf stands
                // between the two leaves. Both lock open on one hinge line.
                Fixture("case",0,1.05f,depth-.01f,width,2.10f,.02f);
                foreach(int side in new[]{-1,1})
                    Fixture("side-"+side,side*(width/2-.01f),1.05f,(depth+.02f)/2,.02f,2.1f,depth-.06f);
                foreach(var (key,up) in new[]{("base",.01f),("shelf",1.30f),("top",2.09f)})
                    Fixture(key,0,up,(depth+.02f)/2,width-.04f,.02f,depth-.06f);
                foreach(var (key,up,height) in new[]{("armor",.65f,1.28f),("stunners",1.7f,.78f)})
                {
                    var leaf=Fixture(key+"-door",0,up,.02f,width-.04f,height,.04f);
                    float hinge=sign*(width/2-.01f);
                    Fixture(key+"-hinge",hinge,up,.02f,.02f,height,.04f).Color=[.18f,.23f,.27f];
                    leaf.Properties!["kinematic"]=JsonSerializer.SerializeToElement(true);
                    leaf.Properties["hingeWorld"]=JsonSerializer.SerializeToElement(new[]{x+hinge,lockerFloor+up,loa/2-front});
                    leaf.Properties["rotationYDegrees"]=JsonSerializer.SerializeToElement(-sign*90);
                    leaf.Properties["closure"]=JsonSerializer.SerializeToElement("biometric release, hull plate, locked open at 90 degrees");
                }
                Fixture("armor-kit",0,.60f,.30f,.51f,1.16f,.32f).Color=[.28f,.31f,.34f];
                foreach(int side in new[]{-1,1})
                    Fixture("stunner-mount-"+side,side*.16f,1.76f,depth-.10f,.095f,.46f,.16f).Color=[.81f,.15f,.10f];
                Fixture("spare-packs",0,1.39f,.33f,.48f,.16f,.20f).Color=[.19f,.24f,.30f];
            }
        }
        else
        {
            var face = (float)RequiredCompartment(doc, "CROSSING").Z0 - WallThickness / 2;
            var names = new[] { "P2", "P1", "S1", "S2" };
            for (var i = 0; i < names.Length; i++)
            {
                var x = spec.ArmoryCenters[i];
                var id = "armory-" + names[i];
                Part(id + "-case", 0, x, decks[1] + 1.05f, face - spec.LockerDepth / 2 - 0.04f,
                    spec.LockerWidth, 2.1f, spec.LockerDepth);
                foreach (var (name, offset, height) in new[] { ("armor", 0.65f, 1.28f), ("stunners", 1.7f, 0.78f) })
                {
                    Part(id + "-" + name + "-door", 0, x, decks[1] + offset, face - 0.02f, spec.LockerWidth - 0.04f, height, 0.04f);
                    Part(id + "-" + name + "-hinge", 0, x - spec.LockerWidth / 2 + 0.01f, decks[1] + offset, face - 0.02f, 0.02f, height, 0.04f);
                }
            }
        }
        foreach (var door in doc.Hatches!.Where(h => h.Id?.StartsWith("D3-", StringComparison.Ordinal) == true))
        {
            var x = (float)door.Y;
            var up = (float)door.Up;
            var z = (float)door.Z;
            var w = (float)door.ClearW;
            var h = (float)door.ClearH;
            var inner = x - Math.Sign(x) * 0.11f;
            Part(door.Id+"-manual-vent-crank",0,x-Math.Sign(x)*.06f,up,z+.78f,.08f,.22f,.14f);
            entities[^1].Properties!["function"]=JsonSerializer.SerializeToElement(
                "exterior recess, trapped mechanical vent key, differential indicator and captive manual drive");
            foreach (var sign in new[] { -1, 1 })
            {
                Part($"{door.Id}-jamb-{sign}", 0, inner, up, z + sign * (w + 0.10f) / 2, 0.204f, h, 0.10f);
                Part($"{door.Id}-rim-{sign}", 0, inner, up + sign * (h + 0.10f) / 2, z, 0.204f, 0.10f, w + 0.20f);
            }
        }

        // Opposed halves withdraw perpendicular to the gasket before sliding
        // across the chamber side of the liner. Guides stay outside the head.
        foreach (var door in doc.Hatches!.Where(h=>h.Id!.StartsWith("D1-") || h.Id.StartsWith("D2-") || h.Id.StartsWith("D3-")))
        {
            var dressing=door.Id!.StartsWith("D1-");
            var atShell=dressing || door.Id.StartsWith("D3-");
            var sign=Math.Sign(door.Y);
            var w=(float)door.ClearW;
            var h=(float)door.ClearH;
            var up=(float)door.Up;
            void Panel(string name,float along,float normal,float y,float width,float height,float depth)
            {
                var x=(float)door.Y+(atShell ? -sign*normal : along);
                var z=(float)door.Z+(atShell ? along : normal);
                Part(door.Id+"-"+name,0,x,y,z,atShell ? depth : width,height,atShell ? width : depth);
                entities[^1].Properties!["closureFor"]=JsonSerializer.SerializeToElement(door.Id);
            }
            var plane=dressing ? -.22f : atShell ? .40f : .22f;
            var travel=dressing ? -1 : 1;
            Panel("guide",0,plane+travel*.03f,up+h/2+.075f,2*w+.06f,.07f,.10f);
            foreach(var s in new[]{-1,1})
            {
                Panel("pressure-leaf-"+s,s*w/4,plane,up,w/2,h+.02f,dressing ? .04f : .06f);
                Panel("seat-"+s,s*(w/2+.025f),plane-travel*(dressing ? .035f : .06f),up,.05f,h,dressing ? .03f : .06f);
                Panel("dog-"+s,s*(w/2+.05f),plane+travel*.04f,up+h/2+.035f,.10f,.040f,.10f);
            }
        }

        var floor = decks[0];
        var room = RequiredCompartment(doc, "UTILITY_M1");
        var outer = (float)room.Y1;
        var span = outer - spec.UtilityInner;
        var mid = (spec.UtilityFore + spec.UtilityAft) / 2;
        foreach (var side in new[] { -1, 1 })
        {
            var id = side < 0 ? "laundry" : "workshop";
            var x = side * (outer - span / 2);
            Part(id + "-fore", -1, x, floor + 1.35f, spec.UtilityFore, span, 2.7f, 0.08f);
            Part(id + "-aft", -1, x, floor + 1.35f, spec.UtilityAft, span, 2.7f, 0.08f);
            Part(id + "-partition", -1, side * spec.UtilityInner, floor + 1.35f, mid, 0.08f, 2.7f, spec.UtilityAft - spec.UtilityFore);
            Part(id + (side < 0 ? "-washer" : "-bench"), -1, x, floor + 0.45f, spec.UtilityFore + 0.55f, 1.6f, 0.90f, 0.88f);
        }

        if (Session.CalypsoInputs.Crown) return;
        var wc = spec.WcInboard + spec.WcWidth / 2;
        var station = spec.WcFore + spec.WcLength / 2;
        Part("wc-fore", -1, wc, floor + 1.05f, spec.WcFore - 0.02f, spec.WcWidth, 2.1f, 0.04f);
        Part("wc-aft", -1, wc, floor + 1.05f, spec.WcFore + spec.WcLength + 0.02f, spec.WcWidth, 2.1f, 0.04f);
        Part("wc-sliding-leaf", -1, spec.WcInboard - 0.02f, floor + 1.05f, station - 0.4f, 0.04f, 2.1f, 0.8f);
        Part("wc-pocket", -1, spec.WcInboard - 0.02f, floor + 1.05f, station + 0.4f, 0.04f, 2.1f, 0.8f);
        Part("wc-pan", -1, wc, floor + 0.22f, station + 0.4f, 0.42f, 0.44f, 0.64f);
        Part("wc-vent", -1, wc, floor + 2.16f, station, 0.12f, 0.12f, spec.WcLength);
        Part("brown-water-tank", -1, wc - 0.18f, floor - 0.32f, station, 0.42f, 0.24f, spec.WcLength);
        Part("wc-drain", -1, wc, floor - 0.10f, station + 0.4f, 0.06f, 0.20f, 0.06f);
    }

    private static void RecessArrangementWalls(List<CadEntity> entities, CalypsoLockDocument doc, float loa)
    {
        var spec = doc.Arrangement!;
        // Move the liner outboard locally. Split at the recess ends rather than
        // narrowing the room or displacing the full wall into the aft taper.
        var z0 = loa / 2 - spec.WcFore + 0.12f;
        var z1 = z0 - spec.WcLength - 0.24f;
        var back = spec.WcInboard + spec.WcWidth + WallThickness / 2;
        foreach (var segment in entities.Where(e => e.Kind == "wall" && e.Name!.StartsWith("w-HOLD-", StringComparison.Ordinal)
                     && e.A![0] > 0 && e.B![0] > 0 && e.A[2] > z1 && e.B[2] < z0 && e.A[2] > e.B[2]).ToList())
        {
            var a = segment.A!;
            var b = segment.B!;
            var points = new List<float[]> { a };
            foreach (var z in new[] { z0 + 0.2f, z0, z1, z1 - 0.2f })
                if (z < a[2] && z > b[2])
                    points.Add([a[0], a[1], z]);
            points.Add(b);
            entities.Remove(segment);
            foreach (var p in points)
                if (p[2] <= z0 && p[2] >= z1)
                    p[0] = back;
            for (var i = 1; i < points.Count; i++)
            {
                var piece = CloneEntity(segment);
                piece.Id = Guid.NewGuid();
                piece.Name = segment.Name + "-recess-" + i;
                piece.A = points[i - 1];
                piece.B = points[i];
                entities.Add(piece);
            }
        }
    }

    // Generic wall projection snaps a hatch to the midpoint of a single segment.
    // These openings cross multiple liner segments or multiple deck elevations.
    private static void CutArrangementDoors(List<CadEntity> entities, CalypsoLockDocument doc,
        float loa, IReadOnlyList<float> floors)
    {
        var doors = entities.Where(e => e.Kind == "opening").ToDictionary(e => e.Name!);
        foreach (var hatch in doc.Hatches!.Where(h => h.Id is not null &&
            (h.Id is "INF-P" or "GAL-S" || h.Id.StartsWith("UTILITY-") || h.Id.StartsWith("ENG-") || h.Id.StartsWith("STAIR-ACCESS-") || h.Id.StartsWith("D1-") ||
             h.Id.StartsWith("D2-") || h.Id.StartsWith("D3-"))))
        {
            var door = doors[hatch.Id!];
            var up = hatch.Id!.StartsWith("D") ? (float)hatch.Up : floors[door.Level + 1] + (float)hatch.ClearH / 2;
            var center = LockToWorld((float)hatch.Y, up, (float)hatch.Z, loa);
            door.Footprint = BuildHatchFootprint(center, (float)hatch.ClearW, (float)hatch.ClearH, hatch.Normal);
        }

        void Cut(string prefix, bool transverse, float plane, CadEntity[] openings)
        {
            var along = transverse ? 0 : 2;
            var normal = 2 - along;
            var walls = entities.Where(e => e.Kind == "wall" && e.Name!.StartsWith(prefix, StringComparison.Ordinal)
                && Math.Abs(e.A![normal] - plane) < .21f && Math.Abs(e.B![normal] - plane) < .21f
                && Math.Abs(e.A[normal] - e.B[normal]) < .001f).ToArray();
            if (walls.Length == 0 || openings.Length == 0)
                throw new InvalidDataException($"Missing liner or door schedule for {prefix}");
            var ends = walls.SelectMany(w => new[] { w.A![along], w.B![along] }).ToArray();
            var bottom = walls.Min(w => w.A![1]);
            var top = walls.Max(w => w.A![1] + w.Height);
            // Leave the shaft side of the lining free for the two sliding tracks.
            var pocket = prefix.StartsWith("w-ELEV_S", StringComparison.Ordinal);
            var axis = walls[0].A![normal] - (pocket ? .055f : 0f);
            foreach (var wall in walls) entities.Remove(wall);
            var index = 0;
            float[] Point(float u, float y) => transverse ? [u, y, axis] : [axis, y, u];
            CadEntity? Piece(float a, float b, float low, float high)
            {
                if (b - a < .001f || high - low < .001f) return null;
                var piece = CloneEntity(walls[0]);
                piece.Id = Guid.NewGuid();
                piece.Name = walls[0].Name + "-cut-" + index++;
                piece.A = Point(a, low);
                piece.B = Point(b, low);
                piece.Height = high - low;
                if (pocket) piece.Thickness = .04f;
                entities.Add(piece);
                return piece;
            }
            var widthStart = openings[0].Footprint!.Min(p => p[along]);
            var widthEnd = openings[0].Footprint!.Max(p => p[along]);
            var left = Piece(ends.Min(), widthStart, bottom, top);
            var right = Piece(widthEnd, ends.Max(), bottom, top);
            foreach (var door in openings.OrderBy(d => d.Level))
            {
                var fp = door.Footprint!;
                var low = fp.Min(p => p[1]);
                var a = fp.Min(p => p[along]);
                var b = fp.Max(p => p[along]);
                var high = low + door.Height;
                if (a < ends.Min() - .001f || b > ends.Max() + .001f || low < bottom - .001f || high > top + .001f)
                    throw new InvalidDataException($"Door {door.Name} outside {prefix}");
                Piece(a, b, bottom, low);
                if (Math.Abs(a - widthStart) > .001f || Math.Abs(b - widthEnd) > .001f)
                    throw new InvalidDataException($"Misaligned openings in {prefix}");
                door.HostWallId = (left ?? right ?? throw new InvalidDataException(prefix)).Id;
                bottom = high;
            }
            Piece(widthStart, widthEnd, bottom, top);
        }

        foreach (var (id, schedule) in new[] { ("STAIRS_P", "STAIR-ACCESS-"), ("ELEV_S", "ELEV-S-DOOR-") })
        {
            var core = RequiredCompartment(doc, id);
            Cut("w-" + id + "-", false, (float)(id == "STAIRS_P" ? core.Y1 : core.Y0),
                doors.Values.Where(e => e.Name!.StartsWith(schedule)).ToArray());
        }
        foreach (var side in new[] { "P", "S" })
            Cut("w-ENG-", false, (side == "P" ? -1 : 1) * (float)RequiredCompartment(doc, "ENG").Y1,
                doors.Values.Where(e => e.Name!.StartsWith($"ENG-{side}-DK")).ToArray());
        foreach(var hatch in doc.Hatches!.Where(h=>h.Id!.StartsWith("CREW") || h.Id.StartsWith("PAX")))
        {
            var opening=doors[hatch.Id!];
            var c=OpeningFootprintCenter(opening);
            foreach(var point in opening.Footprint!) point[0]+=(float)hatch.Y-c.X;
            Cut("w-"+hatch.To+"-",true,c.Z,[opening]);
        }
        Cut("w-INFIRMARY-", false, -5, [doors["INF-P"]]);
        Cut("w-GALLEY-", false, 5, [doors["GAL-S"]]);
        Cut("w-UTILITY_M1-", false, -4.925f, [doors["UTILITY-P-DKM1"]]);
        Cut("w-UTILITY_M1-", false, 4.925f, [doors["UTILITY-S-DKM1"]]);
        foreach (var (side, suffix) in new[] { ("P", "port"), ("S", "stbd") })
        {
            var a = "AIRLOCK_A_" + suffix;
            var b = "AIRLOCK_B_" + suffix;
            var inner = doors["D1-" + side];
            var transfer = doors["D2-" + side];
            var outer = doors["D3-" + side];
            Cut("w-" + a + "-", false, OpeningFootprintCenter(inner).X, [inner]);
            Cut("w-" + a + "-", true, OpeningFootprintCenter(transfer).Z, [transfer]);
            Cut("w-" + b + "-", true, OpeningFootprintCenter(transfer).Z, [transfer]);
            Cut("shared-compartment-wall-d0-" + a + "-" + b, true, OpeningFootprintCenter(transfer).Z, [transfer]);
            Cut("w-" + b + "-", false, OpeningFootprintCenter(outer).X, [outer]);
        }
    }

    private static void AddPressureBoundaries(List<CadEntity> entities)
    {
        foreach (var door in entities.Where(e=>e.Kind=="opening" && e.Footprint?.Count>=3).ToArray())
        {
            var id=door.Name!;
            var outer=id.StartsWith("D3-");
            var sliding=outer || id.StartsWith("D2-") || id.StartsWith("D1-");
            var dressing=id.StartsWith("D1-");
            var hold=id.StartsWith("HOLD-");
            var cabin=id.StartsWith("CREW") || id.StartsWith("PAX");
            if(!sliding && !dressing && !hold && !cabin) continue;
            var props=door.Properties!;
            if (sliding || dressing)
                props["sillHeight"]=JsonSerializer.SerializeToElement(.015f);
            props["mechanism"]=JsonSerializer.SerializeToElement(sliding ? "opposed-sliding" : "slam-shut");
            props["trip"]=JsonSerializer.SerializeToElement("mechanical pressure capsule and stored spring");
            props["retention"]=JsonSerializer.SerializeToElement("positive dogs in both directions");
            props["manual"]=JsonSerializer.SerializeToElement("equalize, inspect, open and recock");
            props["seatToward"]=JsonSerializer.SerializeToElement(cabin ? "CROSSING" : hold ? "HOLD" :
                outer ? "SPACE" : (dressing ? "AIRLOCK_A_" : "AIRLOCK_B_")+(id.EndsWith("-P") ? "port" : "stbd"));
            if(sliding)
            {
                props["securityLock"]=JsonSerializer.SerializeToElement(dressing);
                props["joint"]=JsonSerializer.SerializeToElement("rebated sill, overlapping head and sealed center joint");
                continue;
            }
            var fp=door.Footprint!;
            const int along=0;
            var width=fp.Max(p=>p[along])-fp.Min(p=>p[along]);
            var center=OpeningFootprintCenter(door)+Vector3.UnitY*door.Height/2;
            var sign=Math.Sign(center.X);
            var axis=Vector3.UnitX;
            var into=(hold ? Vector3.UnitZ : -Vector3.UnitZ);
            var hingeSide=hold ? -sign : 1;
            var pivot=center+axis*(hingeSide*(width/2-.04f))+into*(hold ? .36f : .16f);
            // Cabin and hold leaves park against their jamb.
            var closed=pivot-axis*(hingeSide*(width/2-.04f));
            var parked=pivot+into*((width-.08f)/2);
            props["pivot"]=JsonSerializer.SerializeToElement(new[]{pivot.X,pivot.Y,pivot.Z});
            props["closedCenter"]=JsonSerializer.SerializeToElement(new[]{closed.X,closed.Y,closed.Z});
            props["parkedCenter"]=JsonSerializer.SerializeToElement(new[]{parked.X,parked.Y,parked.Z});
            var length=width/2;
            var half=Vector3.UnitY*(door.Height/2)+
                Vector3.Abs(into)*length+Vector3.Abs(axis)*.026f;
            var leaf=MakeSolid(id+"-swing-leaf",LayerDoor,ShapeUtil,parked,half,
                [.42f,.56f,.61f],"arrangement-fitout","P-SWING-"+id);
            leaf.Level=door.Level;
            leaf.Properties!["closureFor"]=JsonSerializer.SerializeToElement(id);
            entities.Add(leaf);
        }
    }
}