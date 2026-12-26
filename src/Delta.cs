using System;
using System.Windows;
using System.Windows.Media;

namespace HyperSwitch
{
    internal static class Edition
    {
        internal const string Name = "Delta", Preference = "theme-Delta.txt";
        internal const double Radius = 5;

        internal static void Palette(Action<string,string,string> put)
        {
            put("Page",         "#0C1111", "#ECF1EE");
            put("TopBar",       "#101615", "#F8FAF8");
            put("Text",         "#F3FAF7", "#0C2421");
            put("Sub",          "#BDD1CB", "#335249");
            put("Muted",        "#97ADA7", "#526D64");
            put("Edge",         "#2B3A37", "#C1D0CA");
            put("Panel",        "#151D1D", "#FFFFFF");
            put("Strip",        "#131D1C", "#F6FAF8");
            put("Control",      "#24332E", "#E2EDE7");
            put("Modal",        "#192422", "#FFFFFF");
            put("Accent",       "#5BF4AB", "#006C47");
            put("OnAccent",     "#061F15", "#FFFFFF");
            put("Game",         "#5BF4AB", "#006B49");
            put("GameEdge",     "#57F0AC", "#00845D");
            put("GameTint",     "#163F32", "#CBF3DC");
            put("GamePanel",    "#102B22", "#E5F7ED");
            put("Docker",       "#62D6FF", "#006597");
            put("DockerEdge",   "#4DC9F7", "#047AAB");
            put("DockerTint",   "#133747", "#D5F1FF");
            put("DockerPanel",  "#102732", "#E6F6FC");
            put("LogoA",        "#62FFB6", "#06865C");
            put("LogoB",        "#55EDA9", "#0A6A4D");
            put("LogoC",        "#1C5640", "#D2EADD");
        }
    }

    internal sealed partial class Illustration
    {
        readonly RotateTransform sweep = new RotateTransform();
        readonly RotateTransform compass = new RotateTransform();
        readonly ScaleTransform lockOn = new ScaleTransform();
        string Signal { get { return idle ? (dark ? "#B0C8C1" : "#647D78") :
            game ? (dark ? "#53FFAE" : "#007257") : (dark ? "#59DDFF" : "#0072AB"); } }

        void Backdrop(DrawingContext dc)
        {
            Plate(dc, map =>
            {
                var c = Signal;
                var light = Ink(c, .75);
                var fine = Pen(Ink(c,.115), .74);
                var terrain = Pen(Ink(c, dark ? .22 : .17), .8);
                var contour = Pen(Ink(c, dark ? .35 : .27), 1);
                var grid = Pen(Ink(c,.33), .9);
                Glow(map, 545,90,341,245,c,dark ? .18 : .17);
                for (int x=286;x<780;x+=40)
                {
                    Line(map, fine, x,0,x,210);
                    for (int y=25;y<220;y+=40)
                    {
                        if (x==286) Line(map, fine, 286,y,760,y);
                        Line(map, grid, x-2,y,x+2,y);
                        Line(map, grid, x,y-2,x,y+2);
                    }
                }
                // Parametric contour lines bend around two ridgelines.
                for (int i=-8;i<=58;i++)
                {
                    var g = new StreamGeometry();
                    using (var path = g.Open())
                    {
                        for (int step=-4;step<=50;step++)
                        {
                            double v=step*5, u=260+i*9.3;
                            double x=u+Math.Sin(v*.028+u*.006)*23 + Math.Cos(v*.055+.76+u*.017)*9
                                + Math.Sin(v*.092+u*.039)*4 + Math.Sin(v*.025+u*.042)*9;
                            double y=v+12*Math.Sin(u*.023+v*.016)+2*Math.Sin(u*.081+v*.039);
                            if (step==-4) path.BeginFigure(P(x,y),false,false); else path.LineTo(P(x,y),true,false);
                        }
                    }
                    g.Freeze();
                    map.DrawGeometry(null, (i%5==0) ? contour : terrain, g);
                }
                map.DrawRectangle(Grad(0,0,1,0,dark?"#12201D":"#F7FBF8",dark?"#EF12201D":"#EFF7FBF8",dark?"#0012201D":"#00F7FBF8"),null,new Rect(0,0,475,210));
                var route = new Pen(Ink(c,.78), 1.15) { DashStyle = new DashStyle(new double[]{4,4},1) };
                map.DrawGeometry(null,route,Geometry.Parse("M299 188 L372 150 407 73 464 54 534 91 630 145 697 124 745 60"));
                foreach (var point in new [] { P(372,150),P(407,73),P(697,124) })
                {
                    Glow(map,point.X,point.Y,16,16,c,.45);
                    map.DrawEllipse(Ink(dark ? "#0A211D" : "#EBFAF3"), Pen(light,.95),point,5,5);
                    map.DrawEllipse(light,null,point,2,2);
                }
                var tick = Pen(Ink(c,.52),1);
                for (int j=-9;j<=9;j++)
                {
                    double y=105+j*9;
                    Line(map,tick,744-(j%3==0?9:4),y,744,y);
                }
                for (int j=0;j<10;j++)
                {
                    double x=17+7*j;
                    map.DrawGeometry(Ink(c,j<3?.78:.21),null,Shape(x,193,x+3.5,187,x+7.5,187,x+4,193));
                }
                Line(map,grid,100,190,192,190);
                map.DrawGeometry(Ink(c,.92),null, Shape(0,0,109,0,104,3,0,3));
                map.DrawGeometry(light,null, Shape(727,105,732,101,732,109));
            });
        }

        static void Arc(DrawingContext dc, Pen stroke, double r, double start, double end)
        {
            var g = new StreamGeometry();
            using (var path=g.Open())
            {
                path.BeginFigure(Polar(0,0,r,start),false,false);
                path.ArcTo(Polar(0,0,r,end),new Size(r,r),0,false,SweepDirection.Clockwise,true,false);
            }
            g.Freeze();
            dc.DrawGeometry(null,stroke,g);
        }

        void Instrument(DrawingContext dc)
        {
            string c = Signal;
            var fg = Ink(c);
            var fine = Pen(Ink(c,.47),.8);
            var etched = Pen(Ink(c,.87),1.3);
            var bright = Pen(fg,2.6);
            Plate(dc, d =>
            {
                Glow(d,0,0,141,138,c,.17);
                d.DrawEllipse(Ink(dark ? "#021311" : "#E5FAED",.64),fine,P(0,0),90,90);
                for (int r=19;r<=80;r+=20) d.DrawEllipse(null,fine,P(0,0),r,r);
                var ruler = Pen(Ink(c,.24),.85);
                for (int j=0;j<12;j++) d.DrawLine(ruler,Polar(0,0,8,j*30),Polar(0,0,78,j*30));
                for (int j=0;j<4;j++)
                {
                    d.PushTransform(new RotateTransform(90*j));
                    Line(d,etched,71,0,103,0);
                    Line(d,fine,109,0,136,0);
                    d.DrawGeometry(fg,null,Shape(92,0,98,-3.5,98,3.5));
                    d.Pop();
                }
                var dim = Pen(Ink(c,.2),1);
                for (int j=-4;j<=4;j++)
                {
                    if (j==0) continue;
                    Line(d,dim,-126,j*15,-93,j*15);
                    Line(d,dim,93,j*15,126,j*15);
                }
            });
            dc.PushTransform(sweep);
            Plate(dc, d =>
            {
                for (int i=0;i<32;i++)
                {
                    double a= -28-i*2;
                    var p=Polar(0,0,80,a); var q=Polar(0,0,80,a-2.2);
                    d.DrawGeometry(Ink(c,(32-i)*.013),null,Shape(0,0,p.X,p.Y,q.X,q.Y));
                }
                d.DrawLine(etched,P(0,0),Polar(0,0,80,-28));
                var p1=Polar(0,0,70,-28);
                Glow(d,p1.X,p1.Y,13,13,c,.78);
                d.DrawEllipse(Ink(dark?"#FFFFFF":c),null,p1,2.6,2.6);
            });
            dc.Pop();
            dc.PushTransform(compass);
            Plate(dc, d =>
            {
                var major=Pen(Ink(c,.8),1.3);
                for(int j=0;j<120;j++)
                    d.DrawLine(j%5==0 ? major : fine,Polar(0,0,j%5==0?80:84,j*3),Polar(0,0,87,j*3));
                for(int j=0;j<4;j++)
                {
                    Arc(d,bright,90, j*90+13,j*90+43);
                    Arc(d,etched,90, j*90+48,j*90+69);
                    Arc(d,bright,61, j*90+31,j*90+36);
                    Arc(d,etched,61, j*90+38,j*90+59);
                }
            });
            dc.Pop();
            dc.PushTransform(lockOn);
            Plate(dc, d =>
            {
                for(int i=0;i<4;i++)
                {
                    d.PushTransform(new RotateTransform(i*90));
                    Line(d,bright,64,74,74,74);
                    Line(d,bright,74,74,74,64);
                    d.Pop();
                }
            });
            dc.Pop();
            dc.PushTransform(lift);
            Plate(dc, d =>
            {
                var steel = Shape(-54,-19,-21,-49,21,-49,54,-19,54,19,21,49,-21,49,-54,19);
                d.DrawGeometry(Grad(0,0,1,1,dark ? "#213931" : "#FFFFFF",dark ? "#071613" : "#CAEFE5"),etched,steel);
                d.PushTransform(new ScaleTransform(.91,.91));
                d.DrawGeometry(Ink(c,.07),fine,steel); d.Pop();
                Glow(d,0,0,52,48,c,.21);
                Symbol(d,0,game ? -2 : 0,game ? 67 : 63,Grad(.3,0,.65,1,dark ? "#EBFFFB":c,c));
                for(int i=0;i<3;i++) Line(d,etched,-7+i*6,40,-4+i*6,40);
            });
            dc.Pop();
        }

        void Choreograph(bool changed)
        {
            Track(sweep,RotateTransform.AngleProperty,3100,true,-360,0);
            Track(compass,RotateTransform.AngleProperty,1050,false,changed ? 75 : 32,-2,0);
            Track(lift,TranslateTransform.YProperty,780,false,6,-4.3,0);
            Track(lockOn,ScaleTransform.ScaleXProperty,720,false,1.34,.91,1);
            Track(lockOn,ScaleTransform.ScaleYProperty,720,false,1.22,.91,1);
        }
    }
}
