using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace HyperSwitch
{
    // One retained visual. Geometry and brushes are composed once per mode and
    // palette; playback only moves WPF transforms, never the control layout.
    internal sealed partial class Illustration : FrameworkElement
    {
        const double WidthRef = 760, HeightRef = 210, X = 566, Y = 105;
        internal readonly BootKind Emblem;
        readonly Geometry glyph;
        readonly bool dark, game, idle;
        readonly TranslateTransform lift = new TranslateTransform();
        readonly List<Action> release = new List<Action>();
        readonly DrawingGroup background, core;
        internal double Offset { get { return lift.Y; } }
        internal bool Playing { get { return release.Count > 0; } }

        internal Illustration(bool night, BootKind mode, Geometry logo)
        {
            dark = night;
            Emblem = mode;
            game = mode == BootKind.Off;
            idle = mode == BootKind.Unknown;
            glyph = logo;
            background = Draw(Backdrop);
            core = Draw(Instrument);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            double sx = w / WidthRef, sy = h / HeightRef;
            double scale = Math.Min(sx * 1.14, sy);
            double r = Edition.Radius - 1;
            dc.PushClip(new RectangleGeometry(new Rect(-.1, -.1, w + .2, h + r + .1), r, r));
            var map = new ScaleTransform(sx, sy);
            dc.PushTransform(map);
            dc.DrawDrawing(background);
            dc.Pop();
            dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, X * sx, Y * sy));
            dc.DrawDrawing(core);
            dc.Pop();
            dc.Pop();
        }

        static DrawingGroup Draw(Action<DrawingContext> build)
        {
            var group = new DrawingGroup();
            using (var dc = group.Open()) build(dc);
            return group;
        }

        static void Plate(DrawingContext parent, Action<DrawingContext> details)
        {
            var layer = Draw(details);
            layer.Freeze();
            parent.DrawDrawing(layer);
        }

        static Point P(double x, double y) { return new Point(x, y); }
        static Point Polar(double x, double y, double r, double degrees)
        {
            var a = degrees * Math.PI / 180;
            return P(x + Math.Cos(a) * r, y + Math.Sin(a) * r);
        }

        static SolidColorBrush Ink(string hex, double alpha = 1)
        {
            var c = Theme.ColorOf(hex);
            c.A = (byte)(alpha * c.A);
            var b = new SolidColorBrush(c);
            b.Freeze(); return b;
        }

        static Pen Pen(Brush b, double size)
        {
            if (b == null) return null;
            var pen = new Pen(b, size) { LineJoin = PenLineJoin.Round };
            pen.Freeze(); return pen;
        }

        static LinearGradientBrush Grad(double x1, double y1, double x2, double y2, params string[] colors)
        {
            var b = new LinearGradientBrush { StartPoint = P(x1,y1), EndPoint = P(x2,y2) };
            for (int i = 0; i < colors.Length; ++i)
                b.GradientStops.Add(new GradientStop(Theme.ColorOf(colors[i]), (double)i / (colors.Length - 1)));
            b.Freeze(); return b;
        }

        static void Glow(DrawingContext dc, double x, double y, double w, double h, string hex, double opacity)
        {
            Color c = Theme.ColorOf(hex); c.A = (byte)(255 * opacity);
            var b = new RadialGradientBrush();
            b.GradientStops.Add(new GradientStop(c, 0));
            c.A = (byte)(c.A * .46);
            b.GradientStops.Add(new GradientStop(c, .44));
            c.A = 0;
            b.GradientStops.Add(new GradientStop(c, 1));
            b.Freeze();
            dc.DrawEllipse(b, null, P(x,y), w,h);
        }

        static void Line(DrawingContext dc, Pen pen, double x, double y, double xx, double yy)
        {
            dc.DrawLine(pen, P(x,y), P(xx,yy));
        }

        static void Dot(DrawingContext dc, Brush fill, double x, double y, double r)
        {
            dc.DrawEllipse(fill, null, P(x,y), r, r);
        }

        static StreamGeometry Shape(params double[] xy)
        {
            var g = new StreamGeometry();
            using (var path = g.Open())
            {
                path.BeginFigure(P(xy[0], xy[1]), true, true);
                for (int i = 2; i < xy.Length; i += 2) path.LineTo(P(xy[i], xy[i+1]), true, false);
            }
            g.Freeze(); return g;
        }

        void Symbol(DrawingContext dc, double x, double y, double size, Brush fill, double slope = 1)
        {
            if (glyph == null)
            {
                dc.PushTransform(new MatrixTransform(size/65,0,0,size/65*slope,x,y));
                for (int i = -1; i <= 1; ++i)
                    dc.DrawGeometry(fill, null, Shape(-22, i*10, 0, i*10-11, 22, i*10, 22, i*10+5, 0, i*10-6, -22, i*10+5));
                dc.Pop(); return;
            }
            var b = glyph.Bounds;
            double s = size / b.Width;
            dc.PushTransform(new MatrixTransform(s, 0, 0, s * slope, x - s * (b.Left + b.Width/2),
                y - s * slope * (b.Top + b.Height/2)));
            dc.DrawGeometry(fill, null, glyph);
            dc.Pop();
        }

        // Animation clocks have a finite lifetime. They also detach on page
        // changes, minimize, palette changes and close, including mid-flight.
        internal void Stop()
        {
            BeginAnimation(OpacityProperty, null);
            foreach (var clear in release) clear();
            release.Clear();
        }

        void Track(Animatable target, DependencyProperty property, int ms, bool linear, params double[] frames)
        {
            var animation = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(ms), FillBehavior = FillBehavior.Stop };
            for (int i = 0; i < frames.Length; ++i)
            {
                var t = KeyTime.FromPercent((double)i / (frames.Length - 1));
                if (linear) animation.KeyFrames.Add(new LinearDoubleKeyFrame(frames[i], t));
                else animation.KeyFrames.Add(new SplineDoubleKeyFrame(frames[i], t, new KeySpline(.33, 0, .22, 1)));
            }
            Action clear = () => target.BeginAnimation(property, null);
            release.Add(clear);
            animation.Completed += (sender, args) => { if (release.Remove(clear)) clear(); };
            target.BeginAnimation(property, animation);
        }

        internal void Play(bool changed)
        {
            Stop();
            if (!Motion.Enabled || idle) return;
            Choreograph(changed);
        }
    }
}
