using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace HyperSwitch
{
    public partial class MainView
    {
        void StyleEdition()
        {
            Title = "HyperV Switch  ·  三角洲战术版";
            BuildLabel.Text = "v2.3.1   DELTA";
            double r = Edition.Radius - 1;
            InfoStrip.CornerRadius = new CornerRadius(0,0,r,r);
            BrandBase.Data = Geometry.Parse("M0 8 L8 0 H32 V24 L24 32 H0Z");
            BrandMid.Data = Geometry.Parse("M11 24 L19 10 28 24 H23 L19 18 16 24Z");
            BrandTop.Data = Geometry.Parse("M4 24 L15 5 H19 L8 24Z");
            Brand.FontFamily = new FontFamily("Segoe UI Bold");
            SectionMark.Data = Geometry.Parse("M0 16 L7 0 H12 L5 16Z M8 16 L15 0 H18 L11 16Z");
        }

        void SignalChoice(Button button)
        {
            if (button == null || !Motion.Enabled) return;
            Border badge = button == GameChoice ? GameIndicator : DockerIndicator;
            badge.RenderTransformOrigin = new Point(.5,.5);
            var pop = new ScaleTransform();
            badge.RenderTransform = pop;
            var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(330), FillBehavior = FillBehavior.Stop };
            a.KeyFrames.Add(new LinearDoubleKeyFrame(.58, KeyTime.FromPercent(0)));
            a.KeyFrames.Add(new SplineDoubleKeyFrame(1.15, KeyTime.FromPercent(.58), new KeySpline(.34,0,.22,1)));
            a.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(1)));
            pop.BeginAnimation(ScaleTransform.ScaleXProperty,a);
            pop.BeginAnimation(ScaleTransform.ScaleYProperty,a);
        }
    }

    // Decorative marks share a single drawing pass with the card.
    public sealed class ModeTile : Border
    {
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth, h = ActualHeight;
            if (w < 100 || h < 50) return;
            var paint = TryFindResource(Tag) as Brush;
            if (paint == null) return;
            dc.DrawRectangle(paint, null, new Rect(0, h*.29, 3, h*.42));
            dc.PushOpacity(.46);
            dc.PushTransform(new TranslateTransform(w-42,7));
            dc.DrawGeometry(paint,null,Geometry.Parse("M0 6 L3 0 H7 L4 6Z M8 6 L11 0 H15 L12 6Z M16 6 L19 0 H23 L20 6Z M24 6 L27 0 H31 L28 6Z"));
            dc.Pop(); dc.Pop();
        }
    }
}
