using System.Numerics;
using System.Text;
using System.Globalization;

// Sections share a metric transform within each sheet. Coordinates come
// from the released CAD entities, including the knuckles at the aft taper.
internal sealed class CrownSheets
{
    readonly StringBuilder svg=new();
    const string ink="#153448", teal="#087769", rust="#b44b27", steel="#476f8a", paper="#f7f6ef";
    static string N(double v)=>v.ToString("0.###",CultureInfo.InvariantCulture);
    void Add(FormattableString s)=>svg.AppendLine(FormattableString.Invariant(s));
    void Text(double x,double y,string value,int size=20,string color=ink,int weight=400)=>
        Add($"<text x='{x:F2}' y='{y:F2}' font-weight='{weight}' font-size='{size}' fill='{color}'>{value}</text>");
    void Rect(double x,double y,double width,double height,string color)=>
        Add($"<rect x='{x:F2}' y='{y:F2}' width='{width:F2}' height='{height:F2}' fill='{color}'/>");
    void Line(double x,double y,double ex,double ey,string color=ink,double weight=2)=>
        Add($"<path d='M{x:F2} {y:F2} L{ex:F2} {ey:F2}' stroke='{color}' stroke-width='{weight}' fill='none'/>");
    void Start(string title,string subtitle,string code)
    {
        svg.Clear();
        Add($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 1440 840' width='1440' height='840' font-family='Arial, sans-serif'>");
        Rect(0,0,1440,840,paper);Rect(0,0,1440,100,ink);
        Text(44,46,title,32,"white",700);Text(45,78,subtitle,18,"#abdcd4");
        Text(1180,54,"CALYPSO   /   "+(CalypsoCad.Session.CalypsoInputs.Ramp?"K":"J")+"   /   "+code,17,"white",700);
    }
    void GratingSequence(string root)
    {
        Start("Goods lift   /   Screw-operated deck covers","End view   /   Hold to Deck +1   /   Independent drive at each hinge   /   One landing shown in detail","05");
        Text(42,145,"01    ONE WING   /   HINGE AND ACTUATOR",18,teal,700);
        for(int i=0;i<3;i++)
        {
            float angle=i*MathF.PI/4;
            var (a,b)=CalypsoCad.Session.GoodsMotion.Drive(angle);
            double x=122+454*i,y=333,k=180;
            Rect(x-72,y,72,14,steel);
            Rect(x,y+8,10,9,ink);
            Line(x,y,x+Math.Cos(angle)*.945*k,y-Math.Sin(angle)*.945*k,teal,8);
            var c=a+Vector2.Normalize(b-a)*.20f;
            Line(x+a.X*k,y-a.Y*k,x+b.X*k,y-b.Y*k,"#d6851d",8);
            Line(x+a.X*k,y-a.Y*k,x+c.X*k,y-c.Y*k,steel,16);
            Line(x,y,x+b.X*k,y-b.Y*k,ink,7);
            foreach(var pin in new[]{Vector2.Zero,a,b})
                Add($"<circle cx='{x+k*pin.X:F2}' cy='{y-k*pin.Y:F2}' r='5' stroke='{ink}' stroke-width='2' fill='{paper}'/>");
            Text(x+142,211,new[]{"CLOSED","OPENING","OPEN"}[i],18,ink,700);
            Text(x+142,246,N(i*45)+" degrees",18);
            Text(x+142,274,N(Math.Round(1000*Vector2.Distance(a,b)))+" mm between pins",17,steel);
            Text(x+67,392,new[]{"Rests on ledge","Bed held stationary","Bed can travel"}[i],19,teal,700);
        }
        Line(44,454,1396,454,steel,1);
        Text(42,494,"02    DIRECT TRIP   /   DECK -1 TO DECK +1",18,teal,700);
        var route=CalypsoCad.Session.GoodsMotion.Route(0,2).ToArray();
        var states=new[]{route[0],route.First(p=>p.Lower==1),route.First(p=>p.Bed>=4.4f),
            route.First(p=>p.Bed>5 && p.Lower==0),route.First(p=>p.Upper==1),route[^1]};
        for(int i=0;i<states.Length;i++)
        {
            var pose=states[i];
            double x=135+i*230;
            double Y(double up)=>708-15*(up-.5);
            foreach(var (up,open) in new[]{(4.4,pose.Lower),(8.0,pose.Upper)})
            {
                double hinge=x-27;
                Line(hinge,Y(up),hinge-36,Y(up),steel,3);
                Line(hinge,Y(up),hinge+50*Math.Cos(open*Math.PI/2),Y(up)-50*Math.Sin(open*Math.PI/2),teal,4);
            }
            Rect(x-22,Y(pose.Bed+1.95f),44,29,"#ffe2a9");
            Rect(x-25,Y(pose.Bed),50,4,"#de8b22");
            Text(x-38,534,N(Math.Round(pose.Bed,2))+" m",18,ink,700);
            Text(x-69,747,new[]{"Start in hold","Open Deck 0","Pass Deck 0","Close Deck 0","Open Deck +1","Unload at +1"}[i],17);
        }
        Save(root,"goods-lift-motion");
    }
    void GoodsLift(string root,Box[] boxes)
    {
        Start("Cargo hold   /   Single-mast pallet lift","Deck -1 to both mezzanines    /    Platform parked flush with the hold floor    /    Port side","04");
        var lift=boxes.Where(b=>b.Name.StartsWith("pallet-lift-")).ToArray();
        var platform=lift.Single(b=>b.Name=="pallet-lift-platform");
        var mast=lift.Single(b=>b.Name=="pallet-lift-mast");
        const string gold="#e5a134";
        Text(48,151,"01    FROM INBOARD   /   FULL TRAVEL",18,teal,700);
        double Height(double up)=>681-46*(up-platform.Max.Y);
        foreach(var b in lift.Where(b=>!b.Name.Contains("grate") && !b.Name.Contains("-drive-")).OrderBy(b=>b.C.X))
            Rect(289-46*(b.Max.Z-platform.C.Z),Height(b.Max.Y),92*b.H.Z,92*b.H.Y,
                b==platform||b==mast?gold:ink);
        foreach(var (up,label) in new[]{(.5,"Hold"),(4.4,"Deck 0"),(8.0,"Deck +1")})
        {
            double y=Height(up);
            Line(48,y,246,y,steel,3);Line(332,y,485,y,steel,3);
            Text(48,y-11,label,20,ink,700);Text(370,y-11,N(up)+" m",19);
            if(up>.5)
            {
                Rect(251,y,76,5,gold);
                foreach(int sign in new[]{-1,1}) Rect(289+(sign>0?2:-41),y-43,39,42,teal);
            }
        }
        Text(48,742,"One bed shown at each stop. Travel 7.50 m.",18);
        Text(548,151,"02    PLATFORM   /   PLAN FROM ABOVE",18,teal,700);
        const double k=300;
        double X(float z)=>951-k*(z-platform.C.Z);
        double Y(float x)=>387+k*(x-platform.C.X);
        void Plan(Box b,string color)=>Rect(X(b.Max.Z),Y(b.Min.X),2*b.H.Z*k,2*b.H.X*k,color);
        Plan(mast,ink);Plan(lift.Single(b=>b.Name.EndsWith("-track")),steel);
        Plan(lift.Single(b=>b.Name.EndsWith("-carriage")),ink);
        Plan(platform,gold);
        Text(1010,188,"Centered post",18,ink,700);
        Rect(684,234,258,13,teal);Rect(960,234,258,13,teal);
        Text(548,219,"60 mm gap for 40 mm web",18,teal,700);Line(780,215,951,232,teal,1);
        Rect(711,267,480,240,teal); Rect(714,270,357,234,"#fff0ce");
        for(int i=0;i<5;i++) Rect(725+i*70,280,53,213,"#f6dfab");
        Rect(735,348,311,78,"#fff0ce");
        Text(766,380,"1.20 x 0.80 m pallet",23,ink,700);
        Text(760,410,"Compact loader underneath",18);
        Text(1096,380,"Parked",17,"white",700);Text(1096,405,"tiller",17,"white",700);
        Text(1218,380,"0.86 m",21,ink,700);Text(1218,405,"deep",18);
        Text(880,544,"1.66 m wide",21,ink,700);
        Text(548,303,"30 mm",19,ink,700);Text(548,328,"margin",19);
        Line(620,308,706,308,ink,2);
        Text(548,594,"03    END VIEW   /   BOTH GRATES FOLD BACK TO THE POST",18,teal,700);
        for(int i=0;i<3;i++)
        {
            double x=666+i*288;
            var angle=i*MathF.PI/4;
            double p=x-41;
            Line(p,683,p-37,683,steel,7);
            Line(p,683,p+80*Math.Cos(angle),683-80*Math.Sin(angle),teal,6);
            var (a,b)=CalypsoCad.Session.GoodsMotion.Drive(angle);
            Line(p+a.X*85,683-a.Y*85,p+b.X*85,683-b.Y*85,gold,5);
            Line(p,683,p+b.X*85,683-b.Y*85,ink,4);
            Text(x-84,739,new[]{"Closed and flush","Lift waits during stroke","Open for passage"}[i],17,ink,700);
        }
        Text(48,766,"Goods only   /   1.60 x 0.80 m combined footprint   /   Load from inboard   /   No gate or rider   /   Close after the load clears",19,steel,700);

        Save(root,"goods-lift");
        GratingSequence(root);
        Start("Goods lift   /   Warnings and presence detection","All three stops   /   Open cargo bed   /   Functional diagram   /   Coverage and stopping distance require separate qualification","06");
        Text(50,150,"01    WARN AT EVERY STOP",20,teal,700);
        for(int i=0;i<3;i++)
        {
            int y=225+i*176;
            Text(52,y+10,new[]{"Deck +1","Deck 0","Hold"}[i],24,ink,700);
            Rect(192,y-26,252,130,ink);
            for(int j=0;j<12;j++) Rect(194+j*21,y-26,11,130,"#ffd252");
            Rect(200,y-18,236,114,paper);
            Rect(204,y-14,228,106,"#d6e9e6");
            Text(238,y+45,"Presence zone",21,teal,700);
            Add($"<circle cx='478' cy='{y}' r='17' fill='#eea023'/>");
            Text(509,y+7,"Amber beacon",18);
            Text(509,y+37,"Audible warning",18);
        }
        Text(710,150,"02    SEND OR SUMMON",20,teal,700);
        string[][] steps=[
            ["Before motion","Activate all three beacons and sound the warning.","Check restraint, rider absence and sensor feedback."],
            ["During motion","Monitor both grates and their swing areas. Check","above and below the bed. Run only one drive group."],
            ["Obstruction or fault","Inhibit motion or stop and hold. Keep warnings active.","A clear signal alone does not authorize a restart."],
            ["At the destination","Keep beacons on until the bed and covers are still","and the applicable locks are confirmed."]];
        for(int i=0;i<steps.Length;i++){
            int y=215+i*132;
            Text(710,y,steps[i][0],23,ink,700);
            Text(710,y+34,steps[i][1],20);Text(710,y+62,steps[i][2],20);
        }
        Text(52,742,"Yellow and black deck markings define the footprint. The center slot and temporarily open deck remain exposed.",20,rust,700);
        Save(root,"goods-lift-warnings");
    }

    void Motion(string root,CalypsoCad.Session.RampAssembly motion)
    {
        Start("Aft closure   /   Guided opening and transfer","Longitudinal projection   /   Bow left   /   Port and starboard drives projected together","01");
        var states=motion.States;
        for(int i=0;i<3;i++)
        {
            float[] state=(float[])states[new[]{0,5,10}[i]].Clone();
            if(i==1)state[2]=45;
            int x=45+i*458;
            Text(x,150,new[]{"01    SEATED","02    ROTATING","03    SUPPORTED"}[i],21,teal,700);
            double X(float station)=>x+29*(station-63);
            double Y(float up)=>530-29*up;
            Line(X(63),Y(-.5f),X(78),Y(-.5f),steel);
            Rect(X(63),Y(.5f),145,3,ink);
            foreach(var p in motion.Fixed().Concat(motion.Pose(state)).Where(p=>p.Left<0 &&
                !p.Id.Contains("jamb") && !p.Id.Contains("port") && !p.Id.Contains("stbd")))
            {
                var points=string.Join(" ",p.Profile.Select(q=>FormattableString.Invariant($"{X(q.X):F2},{Y(q.Y):F2}")));
                var fill=p.Id=="leaf-core"?teal:p.Id.StartsWith("foot")||p.Id.Contains("fork")?rust:steel;
                Add($"<polygon points='{points}' fill='{fill}' stroke='{ink}' stroke-width='0.7'/>");
            }
            Text(x,590,new[]{"Equalize and release retainers.","Raise 150 mm. Shift aft 125 mm.","Lower to the transfer plane."}[i],18);
            Text(x,619,new[]{"Draw 25 mm inboard.","Five drives on one shaft.","Extend and lift the sill strip."}[i],18);
            Text(x,648,new[]{"Sides retract 500 mm, header 270 mm.","Rotate under brake control.","Lock three feet on the receiver."}[i],18);
        }
        Text(45,710,"RollerDeck interruption 260 mm    /    Common sled 13.4 x 12.192 m    /    Horizontal transfer only",22,ink,700);
        Text(45,747,"Use a receiving deck. The 5 degree incline needs toe clearance below the landing plane. No apron.",18);
        Save(root,"stern-motion");
    }
    void Save(string root,string name)
    {
        Line(45,777,1395,777,"#a1b3b6");
        Text(45,812,"ARR-002     /     NOMINAL DIMENSIONS IN METRES     /     FICTIONAL ARRANGEMENT     /     NOT FOR FABRICATION",16,steel,700);
        Add($"</svg>");
        File.WriteAllText(Path.Combine(root,name+".svg"),svg.ToString());
    }
    public void Write(string root,float loa,Box[] boxes,Vector3[] profile,float lift,float incline,float support,CalypsoCad.Session.RampAssembly? motion=null)
    {
        Box Part(string name)=>boxes.Single(b=>b.Name==name);
        var door=Part("ext-access-leaf-CARGO-AFT");
        var unit=boxes.First(b=>b.Name.StartsWith("C40-c"));
        var leaf=door.H.Y*2;var length=unit.H.Z*2;
        var floor=boxes.First(b=>b.Name.StartsWith("transfer-sled-") || b.Name=="hold-rigging-sled-underside-wear").Min.Y;
        var sill=Part("coaming-aft-sill").Max.Y;
        var head=Part("coaming-aft-head").Min.Y;
        if(motion is null){
        var shoe=Part("aft-distal-support-1");
        var toe=shoe.C.Y-door.Min.Y;
        Start("Aft hatch and supported transfer","Longitudinal projection    /    Hold on left    /    RollerDeck faces up when lowered","01");
        const double s=46, origin=720, deck=584;
        double U(double z)=>origin+s*z;
        double V(double y)=>deck-s*(y-floor);
        Rect(46,deck,origin-46,16,ink);
        Rect(origin-12,V(head+1),12,s,ink);
        Rect(origin-12,V(sill),12,20,ink);
        Rect(U(-length-1),V(floor+.1+2*unit.H.Y),length*s,2*unit.H.Y*s,"#d6e6ec");
        for(int i=0;i<29;i++)Line(U(-length-1+(i+.5)*length/29),V(floor+.1+2*unit.H.Y),U(-length-1+(i+.5)*length/29),deck-5,"#bed1db",3);
        Text(185,519,"C40   /   "+N(length)+" m",25,ink,700);
        Text(185,548,"One of five transfer lanes",18);
        Rect(U(.04),V(door.Max.Y),2*door.H.Z*s,leaf*s,rust);
        Text(48,161,"01    SEALED",19,rust,700);
        Text(48,195,N(2*door.H.X)+" x "+N(leaf)+" m leaf",25,ink,700);
        Text(48,233,"Mechanical catches and four bearing faces",20);
        Text(48,266,"Equalize before powered or manual release.");
        Text(48,320,"02    GUIDED OPENING",19,rust,700);
        Text(48,354,"Lift "+N(lift)+" m, clear the catches and rotate.");
        Text(48,387,"The bottom carriage brings the deck faces flush.");
        Line(441,260,origin,260,rust);
        Text(451,250,N(head-sill)+" m clear opening",18,rust);
        Add($"<path d='M{origin} {deck-leaf*s} A{leaf*s} {leaf*s} 0 0 1 {U(leaf)} {deck}' fill='none' stroke='{rust}' stroke-width='2' stroke-dasharray='8 7'/>");
        Text(1015,159,"03    TRANSFER",19,teal,700);
        Text(1015,193,"Deploy and retain both supports.");
        Text(1015,225,"Confirm the receiving deck is ready.");
        Rect(origin,deck,s*leaf,s*door.H.Z*2,teal);
        Rect(U(leaf),deck,1394-U(leaf),16,steel);
        Rect(U(toe)-6,deck+s*2*door.H.Z,12,s*support,teal);
        Rect(U(toe)-20,deck+s*(2*door.H.Z+support),40,5,ink);
        Line(origin,deck,U(leaf*Math.Cos(incline)),deck+leaf*s*Math.Sin(incline),rust,3);
        Text(806,650,N(incline*180/Math.PI)+" deg incline shown in orange",18,rust);
        Line(origin,429,U(length),429,ink);
        foreach(var z in new[]{0f,leaf,length})Line(U(z),418,U(z),445);
        Rect(origin,450,leaf*s,118,"#d9ede6");Rect(U(leaf),450,(length-leaf)*s,118,"#d6e6ec");
        Text(804,496,N(leaf)+" m leaf",25,teal,700);
        Text(804,532,"Supported RollerDeck");
        Text(U(leaf)+14,496,N(length-leaf)+" m",24,steel,700);
        Text(U(leaf)+14,532,"Receiver",19);
        Text(48,694,"The hatch is the ramp. Keep the sled supported across the joint throughout transfer.",24,ink,700);
        Text(48,736,"The incline is a study position for compatible vehicles. Support travel and bearing loads require separate qualification.");
        Save(root,"stern-motion");
        }
        else { Motion(root,motion); GoodsLift(root,boxes); }

        Start("Hold crown and upper mezzanine","Transverse sections    /    Looking forward    /    Port on left    /    Both views at the same scale","02");
        var sections=profile.Chunk(6).ToArray();
        var mat=Part("recreation-interlocking-mats");var net=Part("recreation-net-deployed");
        for(int i=0;i<2;i++)
        {
            var ring=i==0?sections.First():sections.Last();
            const double k=38;
            double X(double x)=>369+i*699+k*x;
            double Y(double y)=>656-k*(y-floor);
            var poly=string.Join(" ",ring.Select(p=>N(X(p.X))+","+N(Y(p.Y))));
            Add($"<polygon points='{poly}' fill='#e5eeed' stroke='{ink}' stroke-width='3'/>");
            Text(X(-7.9),150,i==0?"UPPER PLATFORM   /   STATION 55.25":"AFT LIMIT   /   STATION "+N(loa/2-ring[0].Z),19,ink,700);
            Text(X(-3.4),223,N(ring.Max(p=>p.Y))+" m inner crown",19,teal,700);
            if(i==0)
            {
                foreach(var y in new[]{4.4,8.0}){Line(X(-7.775),Y(y),X(7.775),Y(y),steel,6);Text(X(-7.1),Y(y)+32,N(y)+" m",17);}
                Rect(X(mat.Min.X),Y(mat.Max.Y),mat.H.X*2*k,3,teal);
                Line(X(net.C.X),Y(net.Min.Y),X(net.C.X),Y(net.Max.Y),rust,4);
                Text(X(-6.8),286,"4.392 m at centre",19,ink,700);
                Text(X(1),286,N(ring[2].Y-8)+" m at edge",19,ink,700);
                Text(X(-4.5),Y(6.1),"Two 6 m platforms over the hold",19);
                Text(X(-6),Y(2.25),"15.8 m nominal floor width",21,ink,700);
            }
            else
            {
                Rect(X(-7),Y(head),14*k,(head-sill)*k,"#cadde7");
                Line(X(-7),Y(floor),X(7),Y(floor),ink);
                Text(X(-4.6),Y(5),"14 x 8.5 m clear opening",22,ink,700);
                Text(X(-4.6),Y(4),"Crown continues above the head",18);
            }
        }
        Text(66,713,"Mira's removable mats and James's net use the upper platform. Keep lift and ladder landings clear.",21,teal,700);
        Text(66,749,"The sections follow the inner mould line. Gross heights exclude frames, services and equipment.");
        Save(root,"hold-detail");

        Start("HOLD-WC   /   Recessed utility compartment","Starboard liner    /    Viewed from the hold    /    Bow on left    /    Recesses cut into the liner","03");
        var privacy=Part("wc-sliding-leaf");var tank=Part("brown-water-tank");
        const double zoom=165;
        double Z(float z)=>70+(loa/2-z-(loa/2-tank.Max.Z))*zoom;
        double H(float y)=>704-y*zoom;
        Rect(70,H(2.95f),tank.H.Z*2*zoom,2.45*zoom,"#d9e2e4");
        foreach(var part in boxes.Where(b=>b.Name.StartsWith("wc-foot")||b.Name is "wc-handhold" or "wc-sliding-leaf" or "brown-water-tank"))
            Rect(Z(part.Max.Z),H(part.Max.Y),part.H.Z*2*zoom,part.H.Y*2*zoom,part==privacy?teal:steel);
        
        Text(70,158,"FORE     /     "+N(loa/2-tank.Max.Z)+" - "+N(loa/2-tank.Min.Z)+" m     /     AFT",17);
        Text(75,369,"Pocket",16);
        Text(Z(privacy.Max.Z)+7,369,"Flush leaf",16,"white",700);
        Text(79,689,"Brown-water tank below deck",16,"white");
        Line(50,H(floor),445,H(floor),ink,3);
        Text(478,175,"01   MANUAL SLIDE",19,teal,700);
        Text(478,214,N(2*privacy.H.Z)+" x "+N(2*privacy.H.Y)+" m clear",25,ink,700);
        Text(478,251,"Lift off the seat and slide forward.");
        Text(478,281,"The grip stays in the aft jamb.");
        Text(478,349,"02   ACCESS",19,teal,700);
        Text(478,387,N(privacy.Min.Y)+" m raised floor",23,ink,700);
        Text(478,427,"Two 225 mm recessed treads");
        Text(478,458,"225 mm above the hold floor");
        Text(478,526,"03   WASTE",19,teal,700);
        Text(478,564,"The line runs inboard before");
        Text(478,595,"dropping to the original tank.");
        Text(478,647,"No projection into the cargo lane.",19,ink,700);
        Text(947,153,"TRANSVERSE   /   FITOUT",19,ink,700);
        double Side(float x)=>930+(x-7)*zoom;
        foreach(var b in boxes.Where(b=>b.Name is "wc-raised-floor" or "wc-pan-base" or "wc-pan" or "wc-vent" or "wc-upper-liner" or "wc-ceiling" or "brown-water-tank" or "wc-tank-inlet" || b.Name.StartsWith("wc-waste")))
            Rect(Side(b.Min.X),H(b.Max.Y),2*b.H.X*zoom,2*b.H.Y*zoom,b.Name.StartsWith("wc-waste")||b.Name=="wc-tank-inlet"?rust:steel);
        Line(Side(privacy.Min.X),H(privacy.Min.Y),Side(privacy.Min.X),H(privacy.Max.Y),teal,7);
        Line(913,H(floor),Side(privacy.Min.X),H(floor),ink,3);
        Text(944,737,"Inboard left   /   Waste path in orange",17,rust);
        Save(root,"wc-detail");
    }
}