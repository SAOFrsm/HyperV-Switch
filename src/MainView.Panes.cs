using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HyperSwitch
{
    public partial class MainView
    {
        // These BAML resources are materialized once, on first use. Only the
        // home page and empty containers enter the initial visual tree.
        FrameworkElement LoadPane(Grid host, string resource)
        {
            var root = (FrameworkElement)((DataTemplate)FindResource(resource)).LoadContent();
            host.Children.Add(root);
            return root;
        }

        internal Button CopyReport;
        internal Button RetryDiag;
        internal ScrollViewer DiagScroll;
        internal TextBlock CpuName;
        internal StackPanel CpuFields;
        internal TextBlock CacheText;
        internal StackPanel FeatureFields;
        internal TextBlock CpuHint;
        internal TextBlock DockerState;
        internal TextBlock WslState;
        internal TextBlock AceState;
        internal StackPanel AceFields;
        internal Button OpenAce;
        internal Button AceHelp;
        void EnsureDiagnostics()
        {
            if (Diag.Children.Count != 0) return;
            var root = LoadPane(Diag, "DiagnosticsContent");
            CopyReport = (Button)root.FindName("CopyReport");
            RetryDiag = (Button)root.FindName("RetryDiag");
            DiagScroll = (ScrollViewer)root.FindName("DiagScroll");
            CpuName = (TextBlock)root.FindName("CpuName");
            CpuFields = (StackPanel)root.FindName("CpuFields");
            CacheText = (TextBlock)root.FindName("CacheText");
            FeatureFields = (StackPanel)root.FindName("FeatureFields");
            CpuHint = (TextBlock)root.FindName("CpuHint");
            DockerState = (TextBlock)root.FindName("DockerState");
            WslState = (TextBlock)root.FindName("WslState");
            AceState = (TextBlock)root.FindName("AceState");
            AceFields = (StackPanel)root.FindName("AceFields");
            OpenAce = (Button)root.FindName("OpenAce");
            AceHelp = (Button)root.FindName("AceHelp");
            ConfigureDetails();
        }

        internal Button ClearLog;
        internal Button CopyLog;
        internal TextBlock LastChangeText;
        internal ScrollViewer LogScroll;
        internal StackPanel LogItems;
        void EnsureHistory()
        {
            if (Logs.Children.Count != 0) return;
            var root = LoadPane(Logs, "HistoryContent");
            ClearLog = (Button)root.FindName("ClearLog");
            CopyLog = (Button)root.FindName("CopyLog");
            LastChangeText = (TextBlock)root.FindName("LastChangeText");
            LogScroll = (ScrollViewer)root.FindName("LogScroll");
            LogItems = (StackPanel)root.FindName("LogItems");
            ConfigureLog();
        }

        internal Border Dialog;
        internal Border DialogIconBox;
        internal Path DialogIcon;
        internal Button DialogClose;
        internal TextBlock DialogTitle;
        internal TextBlock DialogBody;
        internal Border Caution;
        internal TextBlock CautionText;
        internal Border DelayTrack;
        internal Border DelayBar;
        internal ScaleTransform DelayProgress;
        internal Button CancelButton;
        internal Button ConfirmButton;
        void EnsurePrompt()
        {
            if (Overlay.Children.Count != 0) return;
            var root = LoadPane(Overlay, "PromptContent");
            Dialog = (Border)root;
            DialogIconBox = (Border)root.FindName("DialogIconBox");
            DialogIcon = (Path)root.FindName("DialogIcon");
            DialogClose = (Button)root.FindName("DialogClose");
            DialogTitle = (TextBlock)root.FindName("DialogTitle");
            DialogBody = (TextBlock)root.FindName("DialogBody");
            Caution = (Border)root.FindName("Caution");
            CautionText = (TextBlock)root.FindName("CautionText");
            DelayTrack = (Border)root.FindName("DelayTrack");
            DelayBar = (Border)root.FindName("DelayBar");
            DelayProgress = (ScaleTransform)root.FindName("DelayProgress");
            CancelButton = (Button)root.FindName("CancelButton");
            ConfirmButton = (Button)root.FindName("ConfirmButton");
            ConfigurePrompt();
        }
    }
}
