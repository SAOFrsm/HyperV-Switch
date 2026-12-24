using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace HyperSwitch
{
    // Retained-mode vector layers. Only transforms and the signal dots move, and only on interaction.
    internal sealed class Illustration
    {
        const double W = 570, H = 220, Cx = 367;
        static readonly Point Origin = new Point(0, 0);
        readonly bool game, dark;
        readonly Color accent, spark;
        readonly Canvas scene = new Canvas { Width = W, Height = H, SnapsToDevicePixels = false };
        readonly List<Point[]> circuits = new List<Point[]>();
        readonly List<Ellipse> signals = new List<Ellipse>();
        readonly TranslateTransform top = new TranslateTransform(), mid = new TranslateTransform();
        readonly ScaleTransform logoScale = new ScaleTransform(1, 1, Cx, 72);
        readonly Image light;
        readonly UIElement sheen;
        readonly TranslateTransform sheenOffset = new TranslateTransform(-190, 0);
        readonly Viewbox viewport;
        internal FrameworkElement Element { get { return viewport; } }
        internal BootKind Emblem { get; private set; }

        internal Illustration(bool dark, BootKind emblem, Geometry symbol)
        {
            this.dark = dark;
            Emblem = emblem;
            game = emblem == BootKind.Off;
            accent = Theme.ColorOf(game ? (dark ? "#29F5BA" : "#09AA7D") : (dark ? "#439EFF" : "#3888F8"));
            spark = Theme.ColorOf(game ? (dark ? "#91FFE3" : "#1FAC89") : (dark ? "#91E7FF" : "#398EFA"));
            viewport = new Viewbox { Child = scene, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            RenderOptions.SetEdgeMode(scene, EdgeMode.Unspecified);
            Layer(Background);
            foreach (var circuit in circuits)
            {
                var dot = new Ellipse { Width = 4, Height = 4, Fill = Ink(spark, 0.97), Opacity = 0 };
                Canvas.SetLeft(dot, -2);
                Canvas.SetTop(dot, -2);
                scene.Children.Add(dot);
                signals.Add(dot);
            }
            Layer(dc => Slab(dc, 134, 111, 13, 0));
            light = Layer(dc => Glow(dc, Cx, 133, 145, 66, dark ? 0.36 : 0.25, accent));
            Layer(dc => Slab(dc, 105, 109, 12, 1)).RenderTransform = mid;
            var lid = new Canvas { Width = W, Height = H, RenderTransform = top };
            scene.Children.Add(lid);
            Layer(dc => Slab(dc, 72, 108, 14, 2), lid);
            Layer(dc => Logo(dc, symbol), lid).RenderTransform = logoScale;
            var clip = new Canvas { Clip = Diamond(72, 107, 0.472), Width = W, Height = H };
            lid.Children.Add(clip);
            var gradient = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.3)
            };
            gradient.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
            gradient.GradientStops.Add(new GradientStop(Color.FromArgb(48, 255, 255, 255), 0.52));
            gradient.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            gradient.Freeze();
            sheen = new Rectangle { Width = 76, Height = 132, Fill = gradient, RenderTransform = sheenOffset };
            Canvas.SetLeft(sheen, Cx - 38);
            clip.Children.Add(sheen);
        }

        Image Layer(Action<DrawingContext> draw, Canvas parent = null)
        {
            var group = new DrawingGroup();
            using (var dc = group.Open())
            {
                var rect = new Rect(0, 0, W, H);
                dc.DrawRectangle(Brushes.Transparent, null, rect);
                dc.PushClip(new RectangleGeometry(rect));
                draw(dc);
                dc.Pop();
            }
            group.Freeze();
            var image = new DrawingImage(group);
            image.Freeze();
            var layer = new Image { Width = W, Height = H, Source = image, Stretch = Stretch.Fill };
            (parent ?? scene).Children.Add(layer);
            return layer;
        }

        static SolidColorBrush Ink(Color color, double alpha)
        {
            color.A = (byte)(255 * Math.Min(1, Math.Max(0, alpha)));
            var b = new SolidColorBrush(color); b.Freeze(); return b;
        }
        static Pen Stroke(Brush brush, double width)
        {
            var p = new Pen(brush, width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            p.Freeze(); return p;
        }
        static LinearGradientBrush Gradient(string from, string to, double angle = 90)
        {
            var b = new LinearGradientBrush(Theme.ColorOf(from), Theme.ColorOf(to), angle);
            b.Freeze(); return b;
        }
        static void Glow(DrawingContext dc, double x, double y, double rx, double ry, double opacity, Color c)
        {
            var edge = Color.FromArgb(0, c.R, c.G, c.B);
            var center = Color.FromArgb((byte)(255 * opacity), c.R, c.G, c.B);
            var b = new RadialGradientBrush(center, edge);
            b.Freeze();
            dc.DrawEllipse(b, null, new Point(x, y), rx, ry);
        }

        void Background(DrawingContext dc)
        {
            Glow(dc, Cx, 119, 260, 150, dark ? .2 : .19, accent);
            var fade = new LinearGradientBrush();
            fade.StartPoint = Origin;
            fade.EndPoint = new Point(1, 0);
            fade.GradientStops.Add(new GradientStop(Colors.Transparent, 0.03));
            fade.GradientStops.Add(new GradientStop(Colors.White, 0.46));
            fade.GradientStops.Add(new GradientStop(Colors.White, 0.87));
            fade.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            dc.PushOpacityMask(fade);
            var gridPen = Stroke(Ink(accent, dark ? .15 : .16), .72);
            for (int n = -15; n <= 15; ++n)
            {
                double y = 136 + 26.4 * n;
                foreach (int sign in new[] { 1, -1 })
                    dc.DrawLine(gridPen, new Point(0, y - Cx * .48 * sign), new Point(W, y + (W - Cx) * .48 * sign));
            }
            for (int i = -12; i <= 12; i++)
                for (int j = -12; j <= 12; j++)
                {
                    var pt = new Point(Cx + 27.5 * (i - j), 136 + 13.2 * (i + j));
                    if (pt.X > 2 && pt.X < W - 2 && pt.Y > 3 && pt.Y < H - 3)
                        dc.DrawEllipse(Ink(spark, .35), null, pt, .85, .85);
                }
            // Printed traces fan out at the same angle as the processor's substrate.
            Circuit(dc, 0.62, 81, 59, 149, 92, 194, 92, 311, 148);
            Circuit(dc, 0.39, 110, 177, 182, 142, 228, 142, 308, 104);
            Circuit(dc, 0.60, 181, 203, 200, 194, 255, 194, 317, 164);
            Circuit(dc, 0.35, 224, 26, 224, 53, 274, 77, 302, 77, 340, 95);
            Circuit(dc, 0.58, 539, 29, 501, 47, 475, 47, 417, 75);
            Circuit(dc, 0.55, 550, 159, 525, 147, 486, 147, 439, 124);
            Circuit(dc, 0.55, 519, 206, 488, 191, 466, 191, 400, 159);
            var marks = new[] { new Point(172, 67), new Point(122, 126), new Point(255, 167),
                new Point(514, 98), new Point(446, 25), new Point(429, 195), new Point(302, 30) };
            foreach (var p in marks)
            {
                var pen = Stroke(Ink(spark, .74), 1.15);
                dc.DrawLine(pen, new Point(p.X - 3, p.Y), new Point(p.X + 3, p.Y));
                dc.DrawLine(pen, new Point(p.X, p.Y - 3), new Point(p.X, p.Y + 3));
            }
            dc.Pop();
        }

        void Circuit(DrawingContext dc, double opacity, params double[] xy)
        {
            var points = new Point[xy.Length / 2];
            for (int i = 0; i < points.Length; i++) points[i] = new Point(xy[i * 2], xy[i * 2 + 1]);
            var line = Stroke(Ink(accent, opacity), 1.2);
            for (int i = 1; i < points.Length; ++i) dc.DrawLine(line, points[i - 1], points[i]);
            var node = points[0];
            Glow(dc, node.X, node.Y, 10, 10, .35, accent);
            dc.DrawEllipse(Ink(spark, .92), null, node, 2.7, 2.7);
            dc.DrawEllipse(null, Stroke(Ink(spark, .4), .8), node, 5, 5);
            dc.DrawEllipse(Ink(spark, .9), null, points[1], 1.6, 1.6);
            circuits.Add(points);
        }

        static StreamGeometry Diamond(double y, double r, double slope)
        {
            var g = new StreamGeometry();
            double h = r * slope, b = r * .105, k = b * slope;
            using (var p = g.Open())
            {
                p.BeginFigure(new Point(Cx - b, y - h + k), true, true);
                p.QuadraticBezierTo(new Point(Cx, y - h), new Point(Cx + b, y - h + k), true, false);
                p.LineTo(new Point(Cx + r - b, y - k), true, false);
                p.QuadraticBezierTo(new Point(Cx + r, y), new Point(Cx + r - b, y + k), true, false);
                p.LineTo(new Point(Cx + b, y + h - k), true, false);
                p.QuadraticBezierTo(new Point(Cx, y + h), new Point(Cx - b, y + h - k), true, false);
                p.LineTo(new Point(Cx - r + b, y + k), true, false);
                p.QuadraticBezierTo(new Point(Cx - r, y), new Point(Cx - r + b, y - k), true, false);
            }
            g.Freeze(); return g;
        }

        void Slab(DrawingContext dc, double y, double r, double depth, int order)
        {
            const double slope = .472;
            double h = r * slope, half = r * .9475, bottom = h * .9475;
            bool lid = order == 2;
            var surface = Diamond(y, r, slope);
            var underside = Diamond(y + depth, r, slope);
            if (order == 0)
            {
                dc.DrawGeometry(Ink(accent, .045), Stroke(Ink(accent, .4), 1), Diamond(y + depth + 6, r + 11, slope));
                Glow(dc, Cx, y + 25, 150, 60, dark ? .7 : .23, Theme.ColorOf("#03152E"));
            }
            var a = game ? (dark ? "#0A6357" : "#38A98C") : (dark ? "#174C97" : "#4481CD");
            var b = game ? (dark ? "#07362F" : "#1F8069") : (dark ? "#112C5C" : "#295DA6");
            var c = game ? (dark ? "#1DD5A8" : "#38E0AE") : (dark ? "#248DFF" : "#45A6FF");
            var d = game ? "#96FFDF" : "#85D7FF";
            var side = new LinearGradientBrush { StartPoint = Origin, EndPoint = new Point(1, 0) };
            side.GradientStops.Add(new GradientStop(Theme.ColorOf(d), 0));
            side.GradientStops.Add(new GradientStop(Theme.ColorOf(lid ? c : a), .025));
            side.GradientStops.Add(new GradientStop(Theme.ColorOf(a), .44));
            side.GradientStops.Add(new GradientStop(Theme.ColorOf(c), .493));
            side.GradientStops.Add(new GradientStop(Theme.ColorOf(lid ? d : c), .5));
            side.GradientStops.Add(new GradientStop(Theme.ColorOf(b), .536));
            side.GradientStops.Add(new GradientStop(Theme.ColorOf(b), .916));
            side.GradientStops.Add(new GradientStop(Theme.ColorOf(c), 1));
            side.Freeze();
            dc.DrawGeometry(side, Stroke(Ink(spark, .83), .9), underside);
            dc.DrawRectangle(side, null, new Rect(Cx - half, y, 2 * half, depth));
            dc.DrawLine(Stroke(Ink(spark, .85), 1), new Point(Cx - half, y), new Point(Cx - half, y + depth));
            dc.DrawLine(Stroke(Ink(spark, .75), 1), new Point(Cx + half, y), new Point(Cx + half, y + depth));

            // Parallel contact strips and tiny status lights on the front bevels.
            for (int i = 0; i < (lid ? 3 : 10); i++)
            {
                double u = (lid ? .56 : .20) + i * .060;
                var x0 = Cx - r * u;
                var y0 = y + h * (1 - u) + 3.6;
                dc.DrawLine(Stroke(Ink(Colors.White, lid ? .85 : .49), lid ? 2.3 : 1.35),
                    new Point(x0, y0), new Point(x0, y0 + depth - 7));
            }
            for (int i = 0; i < 3; i++)
            {
                double u = .68 + i * .066;
                dc.DrawEllipse(Ink(Colors.White, .87 - .17 * i), null, new Point(Cx + u * r, y + h * (1 - u) + depth * .48), 1.7, 1.6);
            }
            dc.DrawLine(Stroke(Ink(spark, .9), 1), new Point(Cx, y + bottom), new Point(Cx, y + bottom + depth));
            var bright = game ? (dark ? "#49F4BA" : "#24D7A6") : (dark ? "#65BBFF" : "#479EFF");
            var baseColor = game ? (dark ? "#078D76" : "#00825F") : (dark ? "#1B5CE5" : "#1450CF");
            var fill = lid ? Gradient(bright, baseColor, 63) : Gradient(a, b, 20);
            dc.DrawGeometry(fill, Stroke(Ink(Theme.ColorOf(d), .98), 1.6), surface);
            dc.PushClip(surface);
            if (!lid)
            {
                Glow(dc, Cx, y, 115, 50, .88, accent);
                dc.DrawGeometry(null, Stroke(Ink(Theme.ColorOf(d), .9), 2.5), Diamond(y, r - 10, slope));
                dc.DrawGeometry(null, Stroke(Ink(Colors.White, .49), 1), Diamond(y, r - 14, slope));
                dc.DrawGeometry(null, Stroke(Ink(accent, .95), 1), Diamond(y, r - 19, slope));
            }
            else
            {
                Glow(dc, Cx - 30, y - 31, 130, 81, .32, Colors.White);
                dc.DrawGeometry(null, Stroke(Ink(Colors.White, .58), 1.1), Diamond(y, r - 8, slope));
                dc.DrawGeometry(null, Stroke(Ink(Colors.White, .2), .8), Diamond(y, r - 13, slope));
                var glint = new StreamGeometry();
                using (var p = glint.Open())
                {
                    p.BeginFigure(new Point(Cx - r, y - h), true, true);
                    p.LineTo(new Point(Cx - r, y + h), true, false);
                    p.LineTo(new Point(Cx + r, y - h), true, false);
                }
                dc.DrawGeometry(Ink(Colors.White, .08), null, glint);
            }
            dc.Pop();
        }

        void Logo(DrawingContext dc, Geometry emblem)
        {
            // Project the mode emblem onto the top plate, maintaining the same viewing angle.
            var symbol = emblem ?? Geometry.Parse("M0,6 L12,0 24,6 12,12 Z M0,11 L3,9.5 12,14 21,9.5 24,11 12,17Z M0,16 L3,14.5 12,19 21,14.5 24,16 12,22Z");
            var m = game ? new Matrix(4.0, 0, 0, 2.28, Cx - 48, 43) :
                emblem == null ? new Matrix(3.45, 0, 0, 2.16, Cx - 41.4, 47) :
                new Matrix(4.25, .7, -1.48, 2.05, Cx - 34.9, 39.2);
            var shadow = m; shadow.OffsetY += 3;
            dc.PushTransform(new MatrixTransform(shadow));
            dc.DrawGeometry(Ink(Theme.ColorOf(game ? "#005A46" : "#183F9E"), .36), null, symbol);
            dc.Pop();
            dc.PushTransform(new MatrixTransform(m));
            dc.DrawGeometry(Brushes.White, null, symbol);
            dc.Pop();
        }

        internal void Stop()
        {
            logoScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            logoScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            top.BeginAnimation(TranslateTransform.YProperty, null);
            mid.BeginAnimation(TranslateTransform.YProperty, null);
            sheenOffset.BeginAnimation(TranslateTransform.XProperty, null);
            light.BeginAnimation(UIElement.OpacityProperty, null);
            for (int i = 0; i < signals.Count; ++i)
            {
                var dot = signals[i];
                dot.BeginAnimation(UIElement.OpacityProperty, null);
                dot.RenderTransform = Transform.Identity;
            }
        }

        internal void Play(bool changing = false)
        {
            Stop();
            if (!Motion.Enabled) return;
            if (changing)
            {
                var appear = new DoubleAnimation(.48, 1, TimeSpan.FromMilliseconds(390))
                {
                    EasingFunction = new BackEase { Amplitude = .44, EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                };
                logoScale.BeginAnimation(ScaleTransform.ScaleXProperty, appear);
                logoScale.BeginAnimation(ScaleTransform.ScaleYProperty, appear);
            }
            var wave = new DoubleAnimation(0, -5.5, TimeSpan.FromMilliseconds(1450))
            {
                AutoReverse = true, RepeatBehavior = new RepeatBehavior(2), FillBehavior = FillBehavior.Stop,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            top.BeginAnimation(TranslateTransform.YProperty, wave);
            var lower = wave.Clone(); lower.To = -2.4; lower.BeginTime = TimeSpan.FromMilliseconds(100);
            mid.BeginAnimation(TranslateTransform.YProperty, lower);
            var pulse = wave.Clone(); pulse.From = 1; pulse.To = .4;
            light.BeginAnimation(UIElement.OpacityProperty, pulse);
            sheenOffset.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-190, 190, TimeSpan.FromMilliseconds(1150))
                { BeginTime = TimeSpan.FromMilliseconds(210), FillBehavior = FillBehavior.Stop });
            for (int i = 0; i < signals.Count; i++)
            {
                var points = circuits[i];
                var dot = signals[i];
                var offset = new TranslateTransform();
                dot.RenderTransform = offset;
                var path = new PathGeometry(new[] { new PathFigure(points[0],
                    new PathSegment[] { new LineSegment(points[1], true), new LineSegment(points[2], true), new LineSegment(points[3], true) }, false) });
                path.Freeze();
                var move = new DoubleAnimationUsingPath
                {
                    PathGeometry = path, Duration = TimeSpan.FromMilliseconds(1440), Source = PathAnimationSource.X,
                    BeginTime = TimeSpan.FromMilliseconds((i * 461) % 1234), FillBehavior = FillBehavior.Stop
                };
                offset.BeginAnimation(TranslateTransform.XProperty, move);
                var yMove = move.Clone(); yMove.Source = PathAnimationSource.Y;
                offset.BeginAnimation(TranslateTransform.YProperty, yMove);
                var show = new DoubleAnimationUsingKeyFrames { Duration = move.Duration, BeginTime = move.BeginTime, FillBehavior = FillBehavior.Stop };
                show.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(.15)));
                show.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(.84)));
                show.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
                dot.BeginAnimation(UIElement.OpacityProperty, show);
            }
        }
    }
}
