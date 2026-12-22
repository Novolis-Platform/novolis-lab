using System.Numerics;
using System.Text.Json;

namespace CalypsoCad.Session;

// Transverse extrusions. Profile coordinates are station from stem and up,
// both in metres on the original vessel datum. A single solver supplies
// fabrication envelopes, the posed CAD assembly and clearance checks.
internal sealed record RampPrism(string Id,float Left,float Right,Vector2[] Profile)
{
    public float Fore => Profile.Min(q=>q.X);
    public float Aft => Profile.Max(q=>q.X);
    public float Bottom => Profile.Min(q=>q.Y);
    public float Top => Profile.Max(q=>q.Y);
    public static RampPrism Rect(string id,float l,float r,float a,float b,float y,float z) =>
        new(id,l,r,[new(a,y),new(b,y),new(b,z),new(a,z)]);
}

internal sealed class RampAssembly(JsonElement hold)
{
    private readonly JsonElement spec=hold.GetProperty("RAMP");
    private float D(string key)=>spec.GetProperty(key).GetSingle();
    public float[][] States => spec.GetProperty("states").EnumerateObject()
        .Select(p=>p.Value.EnumerateArray().Select(v=>v.GetSingle()).ToArray()).ToArray();
    public IEnumerable<RampPrism> Fixed()
    {
        yield return RampPrism.Rect("coaming-aft-sill",-7,7,68.90f,69,-.49f,.25f);
        yield return RampPrism.Rect("header-backing",-7,7,68.9f,68.992f,9.35f,11.7f);
        foreach(int sign in new[]{-1,1})
        {
            RampPrism Part(string id,float a,float b,float c,float d,float e,float f)=>
                RampPrism.Rect(id+"-"+sign,sign<0?-b:a,sign<0?-a:b,c,d,e,f);
            yield return Part("jamb-backing",7.82f,8.02f,68.95f,69,.25f,8.75f);
            yield return Part("gear",7.0925f,7.4075f,66.10f,66.43f,-.4375f,-.1225f);
            yield return Part("fore-bearing",7.1f,7.4f,66.43f,66.48f,-.43f,-.13f);
            yield return Part("aft-bearing",7.155f,7.345f,68.24f,68.38f,-.375f,-.185f);
            yield return Part("rail-in",7.08f,7.13f,66.48f,68.24f,-.465f,-.38f);
            yield return Part("rail-out",7.37f,7.42f,66.48f,68.24f,-.465f,-.38f);
            yield return Part("screw",7.17f,7.33f,66.48f,68.24f,-.36f,-.20f);
        }
        int i=0;
        foreach(var m in spec.GetProperty("motorX").EnumerateArray())
        {
            float x=m.GetSingle();
            yield return RampPrism.Rect("motor-"+i,x-.115f,x+.115f,65.40f,65.85f,-.405f,-.155f);
            yield return RampPrism.Rect("coupling-"+i,x-.04f,x+.04f,65.85f,66.15f,-.32f,-.24f);
            yield return RampPrism.Rect("input-"+i++,x-.12f,x+.12f,66.15f,66.43f,-.43f,-.13f);
        }
        yield return RampPrism.Rect("shaft",-7.25f,7.25f,66.265f,66.335f,-.315f,-.245f);
    }

    public IEnumerable<RampPrism> Pose(float[] q)
    {
        float p=q[0],z=q[1],t=q[2]*MathF.PI/180,side=q[3],header=q[4],cs=q[5],cz=q[6],legs=q[7];
        var (sin,cos)=MathF.SinCos(t);
        Vector2 At(float b,float a)=>new(p+b*cos+a*sin,z-b*sin+a*cos);
        float w=D("coreWidth")/2, depth=D("coreDepth"), lip=D("flangeThickness");
        float half=hold.GetProperty("DOOR_W").GetSingle()/2+hold.GetProperty("SEAT_WIDTH").GetSingle();
        yield return new("leaf-core",-w,w,[At(.28f-depth,.29f),At(.28f,.29f),At(.28f,8.75f),At(.28f-depth,8.75f)]);
        yield return new("ext-access-leaf-CARGO-AFT",-half,half,[At(.18f-lip,.23f),At(.18f,.23f),At(.18f,8.81f),At(.18f-lip,8.81f)]);
        yield return RampPrism.Rect("coaming-aft-head",-7,7,68.9f,69,8.75f+header,9.05f+header);
        yield return RampPrism.Rect("sill-cassette",-6.98f,6.98f,67.15f+cs,68+cs,cz-.15f,cz);
        var tip=At(-D("crank"),0);
        float sz=D("screwUp"),du=tip.Y-sz,L=D("linkLength");
        if(Math.Abs(du)>=L) throw new InvalidDataException("Ramp link cannot reach crank");
        var slider=new Vector2(tip.X-MathF.Sqrt(L*L-du*du),sz);
        foreach(int sign in new[]{-1,1})
        {
            RampPrism Poly(string name,float a,float b,params Vector2[] pts)=>
                new(name+"-"+sign,sign<0?-b:a,sign<0?-a:b,pts);
            RampPrism Circle(string name,float a,float b,Vector2 c,float r)=>
                Poly(name,a,b,Enumerable.Range(0,24).Select(i=>c+new Vector2(MathF.Cos(i*MathF.PI/12),MathF.Sin(i*MathF.PI/12))*(r/MathF.Cos(MathF.PI/24))).ToArray());
            float x=7+side;
            yield return RampPrism.Rect(sign<0?"coaming-aft-port":"coaming-aft-stbd",sign<0?-x-.28f:x,sign<0?-x:x+.28f,68.9f,69,.25f,8.75f);
            foreach(var a in new[]{7.05f,7.35f})
                yield return Poly(a<7.2f?"inner-fork":"outer-fork",a,a+.1f,At(.175f,-.25f),At(.175f,.25f),At(-.55f,.16f),At(-.70f,.17f),At(-.87f,0),At(-.70f,-.17f),At(-.55f,-.16f));
            yield return Poly("heel",7.04f,7.15f,At(-.12f,-.1f),At(.1f,-.1f),At(.16f,.30f),At(-.30f,.34f));
            yield return Circle("lug",7.16f,7.34f,new(p,z),.175f);
            yield return Circle("pin",7.05f,7.45f,new(p,z),.12f);
            var u=Vector2.Normalize(tip-slider)*.08f;
            var v=new Vector2(-u.Y,u.X);
            yield return Poly("link",7.16f,7.34f,slider-u-v,tip+u-v,tip+u+v,slider-u+v);
            yield return Circle("eye-top",7.16f,7.34f,tip,.17f);
            yield return Circle("eye-bottom",7.16f,7.34f,slider,.17f);
            yield return RampPrism.Rect("slider-"+sign,sign<0?-7.38f:7.12f,sign<0?-7.12f:7.38f,slider.X-.125f,slider.X+.125f,-.445f,-.115f);
        }
        foreach(var value in spec.GetProperty("supportX").EnumerateArray())
        {
            float x=value.GetSingle(),a=x==0?4:8,r=x==0?.6f:.3f;
            // Retracted feet occupy blind pockets in the leaf. The pressure face is uninterrupted.
            var id=x==0?"centre":x<0?"port":"starboard";
            RampPrism Shoe(string name,float h,float b0,float b1)=>new(name+"-"+id,x-h,x+h,
                [At(b0,a-h),At(b1,a-h),At(b1,a+h),At(b0,a+h)]);
            float b=.23f+.20f*legs;
            yield return Shoe("jack",.15f,b-.15f,b);
            yield return Shoe("foot",r,b,b+.05f);
        }
    }
}