using System.Text;

// Orthographic section and enlarged sill detail. Inputs are the actual
// closed and deployed envelopes checked by verify-calypso-arrangement.
internal static class SternMotionFigure
{
    public static void Write(string path, float loa, Box closed, Box lowered, Box stowed,
        Box deployed, float head, float top, float withdrawal, float seat, Box[] cargo)
    {
        var svg = new StringBuilder();
        void Draw(FormattableString line) => svg.AppendLine(FormattableString.Invariant(line));
        void Label(double x, double y, string text, int size=19, string color="#142f46", int weight=400) =>
            Draw($"<text x='{x:F1}' y='{y:F1}' font-size='{size}' fill='{color}' font-weight='{weight}'>{text}</text>");
        void Rect(double x,double y,double w,double h,string fill) =>
            Draw($"<rect x='{x:F2}' y='{y:F2}' width='{w:F2}' height='{h:F2}' fill='{fill}'/>");
        string M(double value) => value.ToString("0.###",System.Globalization.CultureInfo.InvariantCulture);
        string Mm(double value) => M(Math.Round(value*1000))+" mm";
        const string blue="#315d79", orange="#ba4b1c", green="#007b70";
        Draw($"<svg xmlns='http://www.w3.org/2000/svg' width='1440' height='826' viewBox='0 0 1440 826' font-family='Arial, sans-serif'>");
        Rect(0,0,1440,826,"#f4f3ed");
        Rect(0,0,1440,94,"#143346");
        Label(40,44,"Stern hatch and cargo apron",33,"white",700);
        Label(40,75,"LONGITUDINAL SECTION    /    HOLD AT LEFT    /    AFT TO THE RIGHT",16,"#b3e4dd");
        Label(990,55,$"{M(closed.H.X*2-2*seat)} m wide    x    {M(head-closed.Min.Y-seat)} m high    /    clear",22,"white",700);
        for (var i=0;i<2;i++)
        {
            var left=32+i*696;
            Rect(left,117,680,400,"white");
            Label(left+22,154,i==0 ? "01   Seated and locked" : "02   Lowered and ready for transfer",24,blue,700);
            Label(left+22,185,i==0 ? "Isolate and vent the hold before releasing the dogs." :
                $"Withdraw {Mm(withdrawal)} from the seat, then pivot down 90 degrees.",18);
            const double scale=24;
            var stern=left+330;
            var baseY=461;
            double X(float worldZ) => stern-(worldZ+loa/2)*scale;
            double Y(float up) => baseY-up*scale;
            void Body(Box box,string fill) => Rect(X(box.Max.Z),Y(box.Max.Y),2*box.H.Z*scale,2*box.H.Y*scale,fill);
            Rect(left+23,Y(head+.45f),307,.45*scale,blue);
            Rect(left+23,Y(deployed.Max.Y),307,4,blue);
            Rect(left+23,baseY,307,4,blue);
            foreach(var unit in cargo.Where(c=>Math.Abs(c.C.X)<.01f))
            {
                Rect(X(unit.Max.Z),Y(unit.Max.Y),unit.H.Z*2*scale,unit.H.Y*2*scale-2,"#dce8ed");
            }
            Label(left+55,348,"Three container tiers",19,blue,700);
            Label(left+55,371,$"{Mm(head-top)} clear overhead",17,blue);
            if(i==0)
            {
                Body(closed,orange);
                Body(stowed,green);
                Rect(stern-2,Y(head),3,10,"#f3bb3c");
                Rect(stern-2,Y(closed.Min.Y+seat),3,5,"#f3bb3c");
                Label(stern+27,297,"One pressure hatch",21,orange,700);
                Label(stern+27,327,"Perimeter seat and draw dogs",18);
                Label(left+26,495,"Apron stowed below the hold floor",18,green,700);
            }
            else
            {
                var x=X(lowered.Max.Z);
                var y=Y(lowered.Max.Y);
                var r=2*lowered.H.Z*scale;
                Draw($"<path d='M {x:F2} {y-r:F2} A {r:F2} {r:F2} 0 0 1 {x+r:F2} {y:F2}' fill='none' stroke='{orange}' stroke-width='2.5' stroke-dasharray='7 6'/>");
                Body(lowered,orange);
                Body(deployed,green);
                Label(stern+21,381,"Hatch sweep",18,orange,700);
                Label(stern+22,495,$"{M(2*deployed.H.Z)} m apron at deck level",18,green,700);
            }
            Draw($"<circle cx='{X(i==0 ? closed.Max.Z : lowered.Max.Z):F2}' cy='{Y(lowered.Max.Y):F2}' r='5' fill='#143346'/>");
        }
        Rect(32,538,1376,256,"white");
        Label(55,575,"Sill detail during extension",23,blue,700);
        Label(55,609,"The apron slides out above the lowered hatch.",18);
        Label(55,637,"Once fully extended, it rises to the cargo deck.",18);
        Label(55,683,"After loading, lower and retract the apron first.",18);
        Label(55,711,"Raise the hatch, draw it onto the gasket, engage",18);
        Label(55,739,"the dogs and check for leaks before repressurizing.",18);
        double Up(float value) => 760-300*value;
        Rect(568,Up(deployed.Max.Y),189,10,blue);
        Rect(757,Up(deployed.Max.Y),246,2*deployed.H.Y*300,"#99d7c9");
        Rect(569,Up(stowed.Max.Y),434,2*stowed.H.Y*300,green);
        Rect(780,Up(lowered.Max.Y),223,2*lowered.H.Y*300,orange);
        Label(570,598,"Hold floor",17,blue,700);
        Label(803,598,"Raised apron",17,green,700);
        Label(800,733,"Lowered hatch",18,"white",700);
        Label(1046,619,$"Lift {Mm(deployed.Max.Y-stowed.Max.Y)} after extension",18,green);
        Label(1046,664,$"{Mm(2*stowed.H.Y)} apron in transit",18,green,700);
        Label(1046,697,$"{Mm(stowed.Min.Y-lowered.Max.Y)} gap",18,orange,700);
        Label(1046,734,$"{Mm(2*lowered.H.Y)} hatch thickness",18,orange);
        Draw($"<path d='M1012 {Up(stowed.Min.Y):F1} h12 v{Up(lowered.Max.Y)-Up(stowed.Min.Y):F1} h-12' fill='none' stroke='{orange}' stroke-width='2'/>");
        Draw($"</svg>");
        File.WriteAllText(path,svg.ToString());
    }
}
