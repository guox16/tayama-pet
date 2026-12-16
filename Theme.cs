using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

static class Theme {
    static readonly ResourceDictionary styles;
    public static readonly BitmapFrame AppIcon;
    public static readonly Brush Blue = new SolidColorBrush(Color.FromRgb(8,120,243));
    public static readonly Brush Dark = new SolidColorBrush(Color.FromArgb(230,16,22,32));
    public static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(93,108,130));

    static Theme() {
        using (var stream = typeof(Theme).Assembly.GetManifestResourceStream("tayama.ico")) {
            var frames = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
            AppIcon = frames[frames.Count - 1];
        }
        using (var stream = typeof(Theme).Assembly.GetManifestResourceStream("theme"))
            styles = (ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);
    }
    public static Style Style(string name) { return (Style)styles[name]; }

    public const string ScanText = "M8,3 H3 V8 M16,3 H21 V8 M3,16 V21 H8 M16,21 H21 V16 M8,8 H16 M12,8 V16 M10,16 H14";
    public const string Translate = "M2,6 H15 M8,3 V6 M12,6 Q10,14 3,17 M5,9 Q7,13 11,15 M12,21 L17,9 L22,21 M14,17 H20";
    public const string Pin = "M14,2 L22,10 18,10 13,15 13,20 4,11 9,11 14,6 Z M8,16 L2,22";
    public const string Close = "M5,5 L19,19 M5,19 L19,5";
    public const string Expand = "M3,10 V3 H10 M14,3 H21 V10 M21,14 V21 H14 M10,21 H3 V14";
    public const string Reset = "M3,4 V10 H9 M3,10 A9,9 0 1 1 4,17";
    public const string Copy = "M9,8 H19 Q21,8 21,10 V19 Q21,21 19,21 H9 Q7,21 7,19 V10 Q7,8 9,8 Z M3,16 V5 Q3,3 5,3 H16";
    public const string Save = "M12,2 V15 M6,9 L12,15 18,9 M3,15 V21 H21 V15";
    public const string Box = "M3,4 H21 V20 H3 Z";
    public const string Line = "M4,20 L20,4";
    public const string ArrowStart = " M4,10 V20 H14";
    public const string ArrowEnd = " M10,4 H20 V14";
    public const string Chevron = "M5,9 L12,16 19,9";
    public const string Pencil = "M3,21 L4,16 17,3 Q18,2 19,3 L21,5 Q22,6 21,7 L8,20 Z M14,6 L18,10 M4,16 L8,20";
    public const string Number = "M12,2 A10,10 0 1 1 11.99,2 M10,9 L12,7 V17 M10,17 H14";
    public const string Undo = "M8,4 L2,10 8,16 M3,10 H15 A6,6 0 0 1 15,22 H12";
    public const string Pause = "M6,4 H9 V20 H6 Z M15,4 H18 V20 H15 Z";
    public const string Play = "M6,3 L20,12 6,21 Z";
    public const string Swap = "M3,7 H21 L16,2 M21,17 H3 L8,22";
    public const string Smoke = "M2,15 H18 V19 H2 Z M7,15 V19 M21,15 V19 M17,11 C17,7 12,10 12,5 M21,11 C21,5 16,8 16,3";
    public const string Exit = "M10,3 H4 V21 H10 M9,12 H22 M17,7 L22,12 17,17";
    public const string Capture = "M8,3 H3 V8 M16,3 H21 V8 M21,16 V21 H16 M8,21 H3 V16 M7,7 H17 V17 H7 Z";
    public const string Clear = "M3,16 V3 H16 M7,7 H21 V21 H7 Z M11,11 L17,17 M17,11 L11,17";
    public const string Keys = "M2,5 H22 V19 H2 Z M6,9 H6.3 M10,9 H10.3 M14,9 H14.3 M18,9 H18.3 M7,14 H17";

    public static Viewbox Icon(string data, int size = 17) {
        var path = new Path { Data = Geometry.Parse(data), StrokeThickness = 2,
            StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        path.SetBinding(Path.StrokeProperty, new System.Windows.Data.Binding {
            Path = new PropertyPath(Control.ForegroundProperty),
            Source = path
        });
        return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24, Children = { path } } };
    }

    public static void Menu(ContextMenu menu, params string[] icons) {
        menu.Style = Style("Menu");
        int i = 0;
        foreach (Control control in menu.Items) {
            var item = control as MenuItem;
            if (item == null) control.Style = Style("Line");
            else {
                item.Style = Style("Item");
                item.Icon = Icon(icons[i++]);
            }
        }
    }

    public static Border Panel(UIElement child, int radius, int padding) {
        return new Border { Background = Brushes.White, CornerRadius = new CornerRadius(radius),
            Padding = new Thickness(padding), Child = child, BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromRgb(224,230,238)),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = .22 } };
    }
}
