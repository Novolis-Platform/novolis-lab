using System.Text;
using Novolis.Cad.Primitives;

namespace CalypsoCad.Blueprints.DrawingPackage;

// The first page projects the installed equipment. Retain the second
// page as a ship-scale locator with the compartment volume and register.
internal static class CirculationDetail
{
    private const string Ink="#17364b", Teal="#08756b", Gold="#ecac42", Steel="#859fae", Pale="#e2eaec";

    public static string Add(string html,DrawingEntry entry,CadDocument cad,string id)
    {
        if(!Session.CalypsoInputs.Ramp || !(id is "STAIRS_P" or "ELEV_S" || id.StartsWith("AIRLOCK_")))return html;
        var svg=new StringBuilder();
        void Emit(FormattableString s)=>svg.AppendLine(FormattableString.Invariant(s));
        void Label(double x,double y,string text,int size=17,string color=Ink)=>
            Emit($"<text x='{x:F2}' y='{y:F2}' font-size='{size}' fill='{color}' font-weight='600'>{text}</text>");
        void Rect(double x,double y,double w,double h,string color,string name="",double stroke=1)=>
            Emit($"<rect x='{x:F2}' y='{y:F2}' width='{w:F2}' height='{h:F2}' fill='{color}' stroke='{Ink}' stroke-width='{stroke}'><title>{name}</title></rect>");
        var pieces=cad.Entities.Where(e=>e.Points is {Count:2} && e.Kind is "box" or "mesh" && e.Name!=null)
            .Select(e=>(Name:e.Name!,C:e.Points![0],H:e.Points[1])).ToArray();
        bool stairs=id=="STAIRS_P",lift=id=="ELEV_S",port=id.EndsWith("port");
        var side=port?"port":"stbd";
        var letter=port?"P":"S";
        bool chamber=id.StartsWith("AIRLOCK_B");
        string title=stairs?"Forward stairs   /   Port":lift?"Forward passenger and service lift   /   Starboard":
            (port?"Port":"Starboard")+" airlock   /   "+(chamber?"B   Cycling chamber":"A   Suit preparation");
        Emit($"<div class='sheet' style='break-after:page'><svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 1440 1017' aria-label='Installed detail {id}'>");
        Rect(0,0,1440,1017,"#faf9f4","",0);
        Rect(0,0,1440,98,Ink);
        Label(44,46,title,32,"white");
        Label(44,78,"CALYPSO    /    INSTALLED GEOMETRY    /    NOMINAL DIMENSIONS IN METRES",16,"#b4dcd7");
        Label(1130,53,entry.DrawingNumber+"    /    REV K",21,"white");
        if(stairs)
        {
            var stair=pieces.Where(p=>p.Name.StartsWith("outfit-STAIRS_P-")).ToArray();
            Label(50,147,"01    PROFILE   /   FOUR FLIGHTS",19,Teal);
            Label(724,147,"02    PLAN   /   LOWER PAIR",19,Teal);
            foreach(var (name,up) in new[]{("Deck -1",.5),("Deck 0",4.4),("Deck +1",8.0)})
            {
                var y=900-up*78;
                Rect(42,y,119,2,Steel);
                Label(44,y-12,name);
            }
            foreach(var (name,c,h) in stair.OrderBy(p=>p.Name.Contains("tread")))
            {
                bool landing=name.Contains("landing"),step=name.Contains("tread");
                string color=landing?Gold:step?Teal:name.Contains("riser")?Ink:Steel;
                Rect(162+(19.375-c[2]-h[2])*78,900-(c[1]+h[1])*78,h[2]*156,h[1]*156,color,name,.55);
                if(c[1]<4.4 && (landing||step||name.Contains("post")))
                    Rect(724+(19.375-c[2]-h[2])*119,235+(c[0]+3.93-h[0])*119,h[2]*238,h[0]*238,color,name);
            }
            Label(724,209,"Deck landing",17);Label(1188,209,"Half landing",17);
            Label(884,277,"UP   >   >   >",17,"white");Label(884,480,"&lt;   &lt;   &lt;   UP",17,"white");
            Label(724,625,"Three deck landings and two turns",22);
            Label(724,667,"1.20 deep at each landing    /    1.25 clear flight width");
            Label(724,710,"Deck -1 to 0     20 rises of 195 mm    /    3.90 total");
            Label(724,747,"Deck 0 to +1    20 rises of 180 mm    /    3.60 total");
            Label(724,790,"280 mm going    /    10 treads per flight");
            Label(724,838,"Gold   Landings       Teal   Treads       Grey   Rails and supports",16,Teal);
        }
        else if(lift)
        {
            Label(46,147,"01    SHAFT   /   CAR AT DECK 0",19,Teal);
            Label(620,147,"02    FIT CHECK   /   DOORS SHUT",19,Teal);
            var car=pieces.Single(p=>p.Name=="outfit-ELEV_S-car-floor");
            double X(double x)=>660+(x-car.C[0]+1)*290;
            double Y(double z)=>245+(car.C[2]+.9-z)*290;
            foreach(var (name,c,h) in pieces.Where(p=>p.Name.StartsWith("outfit-ELEV_S-")).OrderBy(p=>!p.Name.EndsWith("floor")))
            {
                bool door=name.Contains("leaf");
                string color=door?Gold:name.Contains("guide")?Steel:name.EndsWith("floor")?Pale:Teal;
                if(!name.Contains("side-"))
                    Rect(205+(c[0]-h[0])*65,908-(c[1]+h[1])*65,h[0]*130,h[1]*130,color,name);
                if(name.Contains("-car-")&&!name.EndsWith("ceiling") || name.EndsWith("-d0")&&!name.Contains("lintel"))
                    Rect(X(c[0]-h[0]),Y(c[2]+h[2]),h[0]*580,h[2]*580,color,name);
                if(name.Contains("door-sill"))
                {
                    double y=908-(c[1]+h[1])*65;
                    Rect(45,y,232,3,Ink);Label(48,y-15,FormattableString.Invariant($"Stop   {c[1]+h[1]:0.00} m"));
                }
            }
            var doorZ=pieces.Single(p=>p.Name=="outfit-ELEV_S-door-sill-d0").C[2];
            Rect(X(car.C[0]-.8),Y(doorZ+.4),464,232,"#b2dad1");
            Label(756,396,"1.60 x 0.80    /    Pallet and mover",20);
            Label(798,435,"Tiller parked upright",17);
            foreach(var offset in new[]{-.4,.4})
            {
                var x=X(car.C[0]+offset);var y=Y(car.C[2]-.525);
                Rect(x-79.75,y-79.75,159.5,159.5,"#fff0cb");
                Emit($"<circle cx='{x:F2}' cy='{y:F2}' r='48' fill='{Ink}'/>");
                Label(x-20,y+6,"0.55",17,"white");
            }
            Label(750,200,"2.00 x 1.80 floor    /    2.165 clear height");
            Label(660,835,"Two standing positions, each 0.55 square.");
            Label(660,873,"Landing and car leaves telescope aft on separate tracks.");
            Label(660,911,"Gold   Doors       Grey   Guides       Green   Car and frames",16,Teal);
        }
        else
        {
            Label(45,147,"01    DECK 0   /   BOW AT TOP",19,Teal);
            var lockParts=pieces.Where(p=>p.Name.StartsWith("outfit-AIRLOCK_A_"+side) ||
                p.Name.StartsWith("outfit-AIRLOCK_B_"+side) || p.Name.StartsWith("EAC-"+side) ||
                p.Name=="B-pressure-ceiling-"+side ||
                Enumerable.Range(1,3).Any(i=>p.Name.StartsWith($"D{i}-{letter}-"))).ToArray();
            double X(double x)=>260+(x+(port?8.7:-8.7))*104;
            double Y(double z)=>183+(15.5-z)*104;
            Rect(X(port?-10.15:7),Y(15.5),3.15*104,416,chamber?Pale:"#d4eae4");
            Rect(X(port?-10.372:7.15),Y(11.5),3.222*104,301.6,chamber?"#d4eae4":Pale);
            foreach(var (name,c,h) in lockParts.OrderBy(p=>p.Name.Contains("leaf")))
            {
                bool door=name.Contains("leaf");
                string color=door?Gold:name.Contains("control")||name.Contains("lamp")?"#ac4926":
                    name.StartsWith("EAC")||name.Contains("bench")?Steel:Teal;
                if(!name.Contains("ceiling")&&!name.Contains("light")&&!name.Contains("guide")&&!name.Contains("-deck"))
                    Rect(X(c[0]-h[0]),Y(c[2]+h[2]),208*h[0],208*h[2],color,name);
                bool inside=chamber?c[2]<11.51:c[2]>11.49;
                if(!inside || name.Contains("threshold") || name.StartsWith("D2-") || name.StartsWith("D1-"))continue;
                double scale=chamber?183:149;
                double start=chamber?11.5:15.5;
                Rect(660+(start-c[2]-h[2])*scale,734-(c[1]+h[1]-4.35)*scale,
                    2*scale*h[2],2*scale*h[1],color,name,.7);
            }
            Label(233,403,"A",34);Label(233,753,"B",34);
            Label(port?446:35,459,"D1",20);Label(238,546,"D2",20);Label(port?38:453,765,"D3",20);
            Label(649,147,"02    "+(chamber?"B   /   PRESSURE CEILING AND OUTER HATCH":"A   /   SUIT LOCKERS AND BENCH"),19,Teal);
            Label(649,196,chamber?"3.222 x 2.90    /    2.50 pressure height":"3.15 x 4.00    /    3.20 clear height",21);
            Label(660,237,"FORE",14,Steel);Label(1180,237,"AFT",14,Steel);
            if(!chamber)
            {
                Label(832,698,"EAC 1",16,"white");Label(1055,698,"EAC 2",16,"white");
                Label(891,626,"Preparation bench",16);
            }
            else
            {
                Label(723,251,"Pressure ceiling",16);
                Label(891,538,"D3",22);
                Label(1058,584,"Manual vent",15);
            }
            Label(649,786,"D1   Passage to A       D2   A to B       D3   Outer seal",18);
            Label(649,825,"Gold   Sliding leaves       Red   Controls and status lamps",17);
            Label(649,864,chamber?"Depressurize B for EVA. Verify the dock seal for freight transfer.":"Two emergency air canisters sit below the preparation bench.",16);
            Label(649,905,"1.20 opening width    /    15 mm sill    /    130 mm freight headroom",16,Teal);
        }
        Rect(44,953,1352,1,Steel);
        Label(44,986,"ARR-002    /    FICTIONAL ARRANGEMENT    /    FOLLOWING PAGE SHOWS THE LOCATION IN THE HULL",15,Steel);
        Emit($"</svg></div>");
        return html.Replace("<body>","<body>"+svg);
    }
}
