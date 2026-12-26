using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace HyperSwitch
{
    internal static class Theme
    {
        // All colors are internal #RRGGBB or #AARRGGBB literals.
        internal static Color ColorOf(string hex)
        {
            uint result = hex.Length == 7 ? 255u : 0;
            for (int i=1; i<hex.Length; ++i)
            {
                int c = hex[i];
                result = (result << 4) | (uint)(c <= '9' ? c - '0' : (c & 31) + 9);
            }
            return Color.FromArgb((byte)(result>>24), (byte)(result>>16), (byte)(result>>8), (byte)result);
        }

        internal static SolidColorBrush Paint(string hex)
        {
            var brush = new SolidColorBrush(ColorOf(hex));
            brush.Freeze();
            return brush;
        }

        internal static void Apply(ResourceDictionary res, bool dark)
        {
            // Both palettes share roles so mode changes do not require rebuilding the visual tree.
            Action<string, string, string> put = (name, night, day) => res[name] = Paint(dark ? night : day);
            Edition.Palette(put);
            put("Scroll",     "#454F60", "#C2CCDA");
            put("Hover",      "#11FFFFFF", "#0E1F436E");
            put("Warn",       "#F7C477", "#884E04");
            put("WarnTint",   "#31291F", "#FFF3DE");
            put("WarnBorder", "#735838", "#D6AC66");
            put("Bad",        "#FF8F8F", "#C13C43");
            put("Toast",      "#E8F0FC", "#1D2D45");
            put("ToastText",  "#172438", "#FFFFFF");
            res["Active"] = res["Docker"];
            res["Radius"] = new CornerRadius(Edition.Radius);
            res["ButtonRadius"] = new CornerRadius(3);
            res["CardRadius"] = new CornerRadius(4);
            res["BadgeRadius"] = new CornerRadius(2);
            res["IconRadius"] = new CornerRadius(3);
        }
    }

    internal static class Motion
    {
        internal static bool Enabled
        {
            get { return SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast; }
        }

        internal static DoubleAnimation Tween(double from, double to, int ms, int delay = 0)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                BeginTime = TimeSpan.FromMilliseconds(delay), FillBehavior = FillBehavior.Stop
            };
        }

        internal static void Reveal(UIElement element, double offset = 8, int duration = 220)
        {
            if (!Enabled) return;
            var translate = new TranslateTransform();
            element.RenderTransform = translate;
            translate.BeginAnimation(TranslateTransform.YProperty, Tween(offset, 0, duration));
            element.BeginAnimation(UIElement.OpacityProperty, Tween(.68, 1, duration));
        }

        internal static void Move(TranslateTransform position, double x)
        {
            double old = position.X;
            position.BeginAnimation(TranslateTransform.XProperty, null);
            position.X = x;
            if (Enabled && Math.Abs(old - x) > 0.5)
                position.BeginAnimation(TranslateTransform.XProperty, Tween(old, x, 210));
        }
    }
}
