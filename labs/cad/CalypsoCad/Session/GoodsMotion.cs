using System.Numerics;

namespace CalypsoCad.Session;

// Both leaves pivot toward the centred mast, one on each side of the web.
// Keep the bed still for the entire screw stroke, in either direction.
internal static class GoodsMotion
{
    public const float Pivot=.08f, Leaf=.945f, Slot=.06f, Below=2.03f, Above=1.06f;
    public static (Vector2 Base,Vector2 Tip) Drive(float angle)
    {
        float t=angle-MathF.PI/4;
        // Positive local distance is toward the centre of the opening.
        return (new(.03f,-.40f),new(.17f*MathF.Cos(t),.17f*MathF.Sin(t)));
    }
    public readonly record struct Pose(float Bed,float Lower,float Upper);
    public static IEnumerable<Pose> Route(int from,int to)
    {
        float[] stops=[.5f,4.4f,8];
        float bed=stops[from];
        float[] wings=[from==1?1:0,from==2?1:0];
        IEnumerable<Pose> Move(float target)
        {
            float start=bed;
            int count=(int)MathF.Ceiling(Math.Abs(target-start)/.005f);
            for(int i=1;i<=count;i++)
            {
                bed=float.Lerp(start,target,(float)i/count);
                yield return new(bed,wings[0],wings[1]);
            }
        }
        bool up=to>from;
        yield return new(bed,wings[0],wings[1]);
        foreach(int level in up?new[]{1,2}:new[]{2,1})
        {
            if(level<Math.Min(from,to)||level>Math.Max(from,to))continue;
            foreach(bool opening in new[]{true,false})
            {
                if(opening?level==from:level==to)continue;
                float wait=stops[level]+(opening==up?-Below:Above);
                foreach(var p in Move(wait))yield return p;
                for(int i=1;i<=360;i++)
                {
                    wings[level-1]=opening?i/360f:1-i/360f;
                    yield return new(bed,wings[0],wings[1]);
                }
            }
        }
        foreach(var p in Move(stops[to]))yield return p;
    }
}
