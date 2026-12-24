using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace HyperSwitch
{
    internal static class Theme
    {
        internal static Color ColorOf(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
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
            put("Page",       "#101318", "#F4F6F9");
            put("TopBar",     "#11151B", "#FFFFFF");
            put("Text",       "#F2F5FB", "#172233");
            put("Sub",        "#C2CCDB", "#43546B");
            put("Muted",      "#99A6B8", "#5A697D");
            put("Edge",       "#2B323E", "#DCE3EB");
            put("Panel",      "#191E26", "#FFFFFF");
            put("Control",    "#252D39", "#EFF3F8");
            put("Scroll",     "#454F60", "#C2CCDA");
            put("Modal",      "#1C222B", "#FFFFFF");
            put("Hover",      "#11FFFFFF", "#0E1F436E");
            put("Accent",     "#74B5FF", "#1367D5");
            put("OnAccent",   "#091525", "#FFFFFF");
            put("Game",       "#56E0B0", "#007C5C");
            put("GameEdge",   "#44CFA3", "#159E79");
            put("GameTint",   "#183D36", "#D9F6ED");
            put("GamePanel",  "#132A27", "#F0FCF7");
            put("Docker",     "#72B4FF", "#136BDA");
            put("DockerEdge", "#579EF6", "#3380EF");
            put("DockerTint", "#1C395E", "#DCEBFF");
            put("DockerPanel","#16283F", "#F1F7FF");
            put("Strip",      "#191F28", "#FFFFFF");
            put("Warn",       "#F7C477", "#884E04");
            put("WarnTint",   "#31291F", "#FFF3DE");
            put("WarnBorder", "#735838", "#D6AC66");
            put("Bad",        "#FF8F8F", "#C13C43");
            put("LogoA",      "#82C5FF", "#388BFA");
            put("LogoB",      "#4B99FB", "#1F6AD7");
            put("LogoC",      "#385EE4", "#2147AF");
            put("Toast",      "#E8F0FC", "#1D2D45");
            put("ToastText",  "#172438", "#FFFFFF");
            res["Active"] = res["Docker"];
        }

        internal static LinearGradientBrush Hero(bool dark, bool game)
        {
            var stops = dark
                ? (game ? new[] { "#192628", "#16332F", "#102A27" } : new[] { "#192333", "#172D49", "#132540" })
                : (game ? new[] { "#F6FFFC", "#DCFAEF", "#D0F5E7" } : new[] { "#F6FAFF", "#E2EEFF", "#D5E7FF" });
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.6), EndPoint = new Point(1, 0.35)
            };
            brush.GradientStops.Add(new GradientStop(ColorOf(stops[0]), 0));
            brush.GradientStops.Add(new GradientStop(ColorOf(stops[1]), 0.69));
            brush.GradientStops.Add(new GradientStop(ColorOf(stops[2]), 1));
            brush.Freeze();
            return brush;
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
            element.BeginAnimation(UIElement.OpacityProperty, Tween(0, 1, duration));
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
