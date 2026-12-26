using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace HyperSwitch
{
    public partial class MainView
    {
        internal Opening OpeningLayer { get; private set; }

        void StartOpening()
        {
            if (!Motion.Enabled || closed || promptOnly || page != 0 ||
                WindowState == WindowState.Minimized || Overlay.Visibility == Visibility.Visible) return;
            // Only the radar has a shutter. The verified text and all controls
            // remain available, even if Windows takes longer than the sequence.
            var accent = status != null && status.HasTarget ? "Active" : "Accent";
            OpeningLayer = new Opening(dark, (SolidColorBrush)BrushOf(accent));
            HeroScene.Children.Insert(1, OpeningLayer);
            OpeningLayer.Play(EndOpening);
        }

        internal void EndOpening()
        {
            var layer = OpeningLayer;
            if (layer == null) return;
            OpeningLayer = null;
            layer.Stop();
            HeroScene.Children.Remove(layer);
        }
    }

    // One-shot compositor animation. No per-frame layout, timer or disk access.
    internal sealed class Opening : FrameworkElement
    {
        internal const int Duration = 1540;
        readonly TranslateTransform upper = new TranslateTransform();
        readonly TranslateTransform lower = new TranslateTransform();
        readonly TranslateTransform scan = new TranslateTransform(-226,0);
        readonly ScaleTransform lockSize = new ScaleTransform(1.65,1.65);
        readonly ScaleTransform insignia = new ScaleTransform(1,1);
        readonly RotateTransform bezel = new RotateTransform();
        readonly ScaleTransform pulse = new ScaleTransform(.01,.01);
        readonly List<Action> stop = new List<Action>();
        readonly DrawingGroup plate, crest, corners, beam, echo;
        internal double Reveal { get { return lower.Y; } }

        internal Opening(bool dark, SolidColorBrush accent)
        {
            IsHitTestVisible = false;
            Focusable = false;
            var ink = dark ? "#101D1B" : "#EFF8F3";
            var line = new Pen(accent,1);
            var edge = new Pen(accent,2.2);
            var paper = Theme.Paint(ink);
            var rim = Theme.Paint(dark ? "#DFFFF5" : "#0B4F42");
            var shade = Theme.Paint(dark ? "#172C28" : "#DBEEE6");
            plate = StaticLayer(d =>
            {
                // Interlocking cuts meet exactly after the lower panel rotates.
                const string seam = "M-245 0 H-119 L-96 -18 H-61 L-43 0 H43 L61 18 H96 L119 0 H245";
                d.DrawGeometry(paper,null,Geometry.Parse(seam + " V-115 H-245Z"));
                d.PushOpacity(.12);
                d.DrawGeometry(accent,null,Geometry.Parse("M-237 -110 H-170 L-120 -60 H-71 L-59 -48 H-128 L-156 -76 H-237Z M171 -110 H245 V-65 H126Z"));
                for (int x=-240;x<=232;x+=16)
                    d.DrawLine(line,new Point(x,-103),new Point(x,-96));
                for (int y=-84;y<=-23;y+=12)
                    for (int x=-178;x<187;x+=12)
                        d.DrawRectangle(accent,null,new Rect(x,y,1.5,1.5));
                d.Pop();
                d.PushOpacity(.28);
                d.DrawGeometry(null,line,Geometry.Parse("M-240 -84 H-142 L-111 -53 H-68 M240 -84 H142 L111 -53 H68"));
                d.DrawGeometry(null,edge,Geometry.Parse(seam));
                d.Pop();
                d.DrawGeometry(null,edge,Geometry.Parse("M-147 0 H-119 L-96 -18 H-70 M70 18 H96 L119 0 H147"));
                for (int j=0;j<5;j++)
                {
                    d.PushOpacity(1-j*.15);
                    d.DrawLine(new Pen(accent,3),new Point(-129-7*j,-13),new Point(-134-7*j,-7));
                    d.Pop();
                }
                d.DrawGeometry(accent,null,Geometry.Parse("M-6 -97 H6 L0 -91Z"));
            });
            crest = StaticLayer(d =>
            {
                var shield = Geometry.Parse("M-56 -26 L-26 -56 H26 L56 -26 V26 L26 56 H-26 L-56 26Z");
                d.DrawGeometry(shade,line,shield);
                d.PushTransform(new ScaleTransform(.91,.91));
                d.DrawGeometry(paper,null,shield);
                d.Pop();
                // Original slanted HV stencil, independent of the selected mode.
                d.DrawGeometry(rim,null,Geometry.Parse("M-36 15 L-26 -15 H-18 L-22 -4 H-11 L-7 -15 H1 L-9 15 H-17 L-13 3 H-24 L-28 15Z"));
                d.DrawGeometry(accent,null,Geometry.Parse("M4 -15 H13 L17 4 L30 -15 H40 L19 15 H10Z"));
                d.DrawGeometry(accent,null,Geometry.Parse("M-14 30 H14 L11 33 H-17Z M-12 -33 H16 L13 -30 H-15Z"));
            });
            corners = StaticLayer(d =>
            {
                for(int i=0;i<4;i++)
                {
                    d.PushTransform(new RotateTransform(90*i));
                    d.DrawGeometry(null,edge,Geometry.Parse("M-49 -67 H-67 V-49"));
                    d.DrawGeometry(null,line,Geometry.Parse("M-43 -67 H-39 M-67 -43 V-39 M0 -81 V-69"));
                    d.DrawGeometry(accent,null,Geometry.Parse("M-4 -67 H4 L0 -62Z"));
                    d.Pop();
                }
            });
            beam = StaticLayer(d =>
            {
                var c = accent.Color;
                var fade = Color.FromArgb(0,c.R,c.G,c.B);
                var bright = Color.FromArgb(96,c.R,c.G,c.B);
                d.DrawRectangle(new LinearGradientBrush(fade,bright,0.0),null,new Rect(-66,-110,66,220));
                d.DrawRectangle(accent,null,new Rect(-1,-110,2,220));
                d.DrawRectangle(rim,null,new Rect(0,-40,1,80));
                d.DrawGeometry(accent,null,Geometry.Parse("M-8 -98 L0 -89 8 -98Z M-8 98 L0 89 8 98Z"));
            });
            echo = StaticLayer(d =>
            {
                d.PushOpacity(.65);
                d.DrawEllipse(null,line,new Point(),66,66);
                d.PushOpacity(.45);
                d.DrawEllipse(null,new Pen(accent,3),new Point(),62,62);
                d.Pop();d.Pop();
            });
        }

        static DrawingGroup StaticLayer(Action<DrawingContext> paint)
        {
            var layer = new DrawingGroup();
            using (var dc = layer.Open()) paint(dc);
            layer.Freeze();
            return layer;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double sx = ActualWidth / 760.0, sy = ActualHeight / 210.0;
            if (sx <= 0 || sy <= 0) return;
            double scale = Math.Min(1.14*sx,sy), r = Edition.Radius-1;
            dc.PushClip(new RectangleGeometry(new Rect(0,0,ActualWidth,ActualHeight+r),r,r));
            var mask = new LinearGradientBrush();
            mask.GradientStops.Add(new GradientStop(Colors.Transparent,0));
            mask.GradientStops.Add(new GradientStop(Colors.Black,.21));
            mask.GradientStops.Add(new GradientStop(Colors.Black,1));
            mask.StartPoint = new Point(0,0);
            mask.EndPoint = new Point(1,0);
            mask.Freeze();
            dc.PushTransform(new TranslateTransform(566*sx,105*sy));
            dc.PushTransform(new ScaleTransform(sx,sy));
            dc.PushOpacityMask(mask);
            dc.PushTransform(upper);
            dc.DrawDrawing(plate);
            dc.Pop();
            dc.PushTransform(lower);
            dc.PushTransform(new RotateTransform(180));
            dc.DrawDrawing(plate);
            dc.Pop(); dc.Pop();
            dc.Pop(); dc.Pop();

            dc.PushTransform(new ScaleTransform(scale,scale));
            dc.PushTransform(insignia);
            dc.DrawDrawing(crest);
            dc.Pop();
            dc.PushTransform(lockSize);
            dc.PushTransform(bezel);
            dc.DrawDrawing(corners);
            dc.Pop(); dc.Pop();
            dc.PushTransform(pulse);
            dc.DrawDrawing(echo);
            dc.Pop(); dc.Pop();
            dc.PushTransform(new ScaleTransform(sx,sy));
            dc.PushTransform(scan);
            dc.DrawDrawing(beam);
            dc.Pop();dc.Pop();
            dc.Pop();dc.Pop();
        }

        // Keyframes use milliseconds from the same start instant.
        static DoubleAnimationUsingKeyFrames Sequence(params double[] points)
        {
            var a = new DoubleAnimationUsingKeyFrames
            {
                FillBehavior = FillBehavior.HoldEnd,
                Duration = TimeSpan.FromMilliseconds(points[points.Length-2])
            };
            for(int i=0;i<points.Length;i+=2)
                a.KeyFrames.Add(new SplineDoubleKeyFrame(points[i+1],KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(points[i])),
                    new KeySpline(.28,0,.18,1)));
            return a;
        }

        void Animate(Animatable obj,DependencyProperty prop,DoubleAnimationUsingKeyFrames frames)
        {
            obj.BeginAnimation(prop,frames);
            stop.Add(()=>obj.BeginAnimation(prop,null));
        }

        void Scale(ScaleTransform obj,params double[] points)
        {
            var animation = Sequence(points);
            Animate(obj,ScaleTransform.ScaleXProperty,animation);
            Animate(obj,ScaleTransform.ScaleYProperty,animation);
        }

        internal void Play(Action finish)
        {
            Animate(upper,TranslateTransform.YProperty,Sequence(0,0,370,0,865,-134));
            Animate(lower,TranslateTransform.YProperty,Sequence(0,0,370,0,865,134));
            Scale(insignia,0,.75,180,1.06,315,1,365,1,505,0);
            Animate(scan,TranslateTransform.XProperty,Sequence(0,-222,320,-5,905,272));
            Animate(bezel,RotateTransform.AngleProperty,Sequence(0,-46,335,0,620,0,1070,90));
            Scale(lockSize,0,1.65,280,1.02,460,1.02,740,1.40,1090,.86,1220,1.07,Duration,1.07);
            Scale(pulse,0,0,820,0,1020,.82,Duration,2.15);
            var fade = Sequence(0,1,1160,1,Duration,0);
            fade.Completed += (s,e)=>finish();
            BeginAnimation(OpacityProperty,fade);
        }

        internal void Stop()
        {
            BeginAnimation(OpacityProperty,null);
            foreach(var clear in stop) clear();
            stop.Clear();
        }
    }
}
