using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

sealed class ScreenshotTools {
    [DllImport("user32.dll")]
    static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, int key);
    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    readonly Window pet;
    readonly List<Window> pins = new List<Window>();
    readonly MenuItem[] items = new MenuItem[3];
    readonly Action[] actions;
    readonly bool[] active = new bool[3];
    readonly string config = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tayama", "hotkeys.txt");
    static readonly string[] defaults = { "F1", "F2", "Alt+2" };
    string[] keys = defaults;
    CaptureWindow capture;
    HwndSource source;
    bool editing;

    public ScreenshotTools(Window owner) {
        pet = owner;
        actions = new Action[] { StartCapture, Paste, ClosePins };
        pet.SourceInitialized += delegate {
            source = (HwndSource)PresentationSource.FromVisual(pet);
            source.AddHook(HandleMessage);
            int index = pet.ContextMenu.Items.Count - 1;
            pet.ContextMenu.Items.Insert(index++, new Separator());
            string[] labels = { "截图", "贴图", "关闭所有贴图" };
            for (int i = 0; i < items.Length; i++) {
                var action = actions[i];
                var item = items[i] = new MenuItem { Header = labels[i] };
                item.Click += delegate {
                    pet.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, action);
                };
                pet.ContextMenu.Items.Insert(index++, item);
            }
            var settings = new MenuItem { Header = "快捷键设置…" };
            settings.Click += delegate { EditKeys(); };
            pet.ContextMenu.Items.Insert(index++, settings);
            pet.ContextMenu.Items.Insert(index, new Separator());
            try {
                if (System.IO.File.Exists(config)) {
                    var saved = System.IO.File.ReadAllLines(config);
                    Validate(saved);
                    keys = saved;
                }
            } catch (Exception ex) {
                MessageBox.Show("已恢复默认快捷键。\n" + ex.Message, "读取快捷键失败");
            }
            Register(keys);
        };
        pet.Closing += delegate {
            Unregister();
            source.RemoveHook(HandleMessage);
        };
    }

    static readonly KeyGestureConverter converter = new KeyGestureConverter();

    static KeyGesture Parse(string text) {
        var gesture = (KeyGesture)converter.ConvertFromInvariantString(text);
        if (gesture == null || gesture.Key == Key.None || KeyInterop.VirtualKeyFromKey(gesture.Key) == 0)
            throw new ArgumentException("请选择有效的快捷键。");
        return gesture;
    }

    static void Validate(string[] values) {
        if (values.Length != defaults.Length) throw new ArgumentException("快捷键数量不正确。");
        var seen = new HashSet<string>();
        foreach (string value in values)
            if (!seen.Add(converter.ConvertToInvariantString(Parse(value))))
                throw new ArgumentException("三个操作需要不同的快捷键。");
    }

    string Register(string[] values) {
        var conflicts = new List<string>();
        for (int i = 0; i < values.Length; i++) {
            var gesture = Parse(values[i]);
            // WPF ModifierKeys has the same bit values as Win32 MOD_*.
            active[i] = RegisterHotKey(source.Handle, 100 + i,
                0x4000u | (uint)gesture.Modifiers, KeyInterop.VirtualKeyFromKey(gesture.Key));
            items[i].InputGestureText = values[i] + (active[i] ? "" : "（不可用）");
            if (!active[i]) conflicts.Add(values[i]);
        }
        return conflicts.Count == 0 ? null : string.Join("、", conflicts);
    }

    void Unregister() {
        for (int i = 0; i < active.Length; i++) {
            if (active[i]) UnregisterHotKey(source.Handle, 100 + i);
            active[i] = false;
        }
    }

    void EditKeys() {
        var panel = new StackPanel { Margin = new Thickness(20) };
        var dialog = new Window {
            Title = "快捷键设置", Owner = pet, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            SizeToContent = SizeToContent.WidthAndHeight, Content = panel, ResizeMode = ResizeMode.NoResize,
            Topmost = true, ShowInTaskbar = false
        };
        panel.Children.Add(new TextBlock { Text = "点击输入框，按下功能键或组合键。按 Esc 取消。" });
        var fields = new TextBox[keys.Length];
        var status = new TextBlock { Foreground = Brushes.Firebrick, Margin = new Thickness(0,10,0,10),
            TextWrapping = TextWrapping.Wrap, Width = 320 };
        var unavailable = new List<string>();
        for (int i = 0; i < keys.Length; i++) {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,12,0,0) };
            row.Children.Add(new TextBlock { Text = (string)items[i].Header, Width = 120,
                VerticalAlignment = VerticalAlignment.Center });
            var field = fields[i] = new TextBox { Text = keys[i], IsReadOnly = true, Width = 200,
                Padding = new Thickness(6), HorizontalContentAlignment = HorizontalAlignment.Center };
            field.PreviewKeyDown += (s,e) => {
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Escape || key == Key.Tab) return;
                e.Handled = true;
                if (key >= Key.LeftShift && key <= Key.RightAlt || key == Key.LWin || key == Key.RWin) return;
                try {
                    field.Text = converter.ConvertToInvariantString(new KeyGesture(key, Keyboard.Modifiers));
                    status.Text = "";
                } catch (NotSupportedException) { status.Text = "请使用功能键，或搭配 Ctrl、Alt 等修饰键。"; }
            };
            row.Children.Add(field);
            panel.Children.Add(row);
            if (!active[i]) unavailable.Add(keys[i]);
        }
        if (unavailable.Count > 0)
            status.Text = string.Join("、", unavailable) + " 不可用，请更换快捷键或释放占用后重新保存。";
        panel.Children.Add(status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var reset = new Button { Content = "恢复默认", Width = 90, Height = 30 };
        var cancel = new Button { Content = "取消", IsCancel = true, Width = 70, Margin = new Thickness(8,0,8,0) };
        var save = new Button { Content = "保存", Width = 70 };
        buttons.Children.Add(reset);
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        panel.Children.Add(buttons);
        reset.Click += delegate {
            for (int i = 0; i < fields.Length; i++) fields[i].Text = defaults[i];
            status.Text = "";
        };
        save.Click += delegate {
            try {
                var next = Array.ConvertAll(fields, field => field.Text);
                Validate(next);
                string conflict = Register(next);
                if (conflict != null) throw new InvalidOperationException(conflict + " 已被占用或系统不支持，请换一个。");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(config));
                System.IO.File.WriteAllLines(config, next);
                keys = next;
                dialog.DialogResult = true;
            } catch (Exception ex) {
                Unregister();
                status.Text = ex.Message;
            }
        };
        // Let the editor receive even the currently registered key combinations.
        editing = true;
        Unregister();
        try { dialog.ShowDialog(); }
        finally {
            editing = false;
            if (dialog.DialogResult != true) Register(keys);
        }
    }

    IntPtr HandleMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) {
        if (msg == 0x0312 && !editing) {
            int i = wParam.ToInt32() - 100;
            if (i >= 0 && i < actions.Length && active[i]) {
                handled = true;
                pet.Dispatcher.BeginInvoke(actions[i]);
            }
        }
        return IntPtr.Zero;
    }

    void StartCapture() {
        if (capture != null) { capture.Activate(); return; }
        try {
            var bounds = Forms.SystemInformation.VirtualScreen;
            var screen = Snapshot(bounds);
            capture = new CaptureWindow(screen, Pin, items[1].InputGestureText) { Owner = pet };
            capture.Closed += delegate { capture = null; };
            Place(capture, screen, bounds.Left, bounds.Top);
            capture.Activate();
        } catch (Exception ex) {
            if (capture != null) capture.Close();
            MessageBox.Show(pet, ex.Message, "无法截图");
        }
    }

    static BitmapSource Snapshot(Drawing.Rectangle bounds) {
        using (var bitmap = new Drawing.Bitmap(bounds.Width, bounds.Height, Drawing.Imaging.PixelFormat.Format32bppRgb)) {
            using (var graphics = Drawing.Graphics.FromImage(bitmap))
                graphics.CopyFromScreen(bounds.Location, Drawing.Point.Empty, bounds.Size);
            var data = bitmap.LockBits(new Drawing.Rectangle(Drawing.Point.Empty, bounds.Size),
                Drawing.Imaging.ImageLockMode.ReadOnly, bitmap.PixelFormat);
            try {
                var image = BitmapSource.Create(bounds.Width, bounds.Height, 96, 96, PixelFormats.Bgr32,
                    null, data.Scan0, data.Stride * bounds.Height, data.Stride);
                image.Freeze();
                return image;
            } finally { bitmap.UnlockBits(data); }
        }
    }

    void Paste() {
        if (capture != null) { capture.Finish(true); return; }
        try {
            var image = Clipboard.GetImage();
            if (image == null) {
                MessageBox.Show(pet, "请先截图或复制一张图片。", "贴图");
                return;
            }
            var mouse = Forms.Cursor.Position;
            var area = Forms.Screen.FromPoint(mouse).WorkingArea;
            Pin(image, Math.Max(area.Left, Math.Min(mouse.X, area.Right - image.PixelWidth)),
                Math.Max(area.Top, Math.Min(mouse.Y, area.Bottom - image.PixelHeight)));
        } catch (Exception ex) { MessageBox.Show(pet, ex.Message, "无法贴图"); }
    }

    // Screen captures use pixels. WPF positions and sizes use device-independent units.
    void Place(Window window, BitmapSource image, int x, int y) {
        var scale = source.CompositionTarget.TransformFromDevice;
        window.Left = x * scale.M11;
        window.Top = y * scale.M22;
        window.Width = image.PixelWidth * scale.M11;
        window.Height = image.PixelHeight * scale.M22;
        window.Show();
    }

    void Pin(BitmapSource image, int x, int y) {
        var pin = new Window {
            Owner = pet, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            Topmost = true, ShowInTaskbar = false, Title = "贴图", Cursor = Cursors.SizeAll,
            Content = new Image { Source = image, Stretch = Stretch.Fill }
        };
        pin.MouseLeftButtonDown += (s,e) => {
            if (e.ClickCount == 2) pin.Close();
            else if (e.LeftButton == MouseButtonState.Pressed) pin.DragMove();
        };
        pin.KeyDown += (s,e) => { if (e.Key == Key.Escape) pin.Close(); };
        var close = new MenuItem { Header = "关闭这张贴图" };
        close.Click += delegate { pin.Close(); };
        var all = new MenuItem { Header = "关闭所有贴图" };
        all.Click += delegate { ClosePins(); };
        pin.ContextMenu = new ContextMenu { Items = { close, all } };
        pin.Closed += delegate { pins.Remove(pin); };
        Place(pin, image, x, y);
        pins.Add(pin);
    }

    void ClosePins() {
        foreach (var pin in pins.ToArray()) pin.Close();
    }
}

sealed class CaptureWindow : Window {
    readonly BitmapSource screen;
    readonly Action<BitmapSource,int,int> pin;
    readonly Canvas canvas = new Canvas { Background = Brushes.Transparent };
    readonly RectangleGeometry hole = new RectangleGeometry();
    readonly StackPanel bar = new StackPanel { Orientation = Orientation.Horizontal };
    readonly TextBlock hint = new TextBlock {
        Background = Brushes.Black, Foreground = Brushes.White, Padding = new Thickness(10,6,10,6)
    };
    Point start;

    public CaptureWindow(BitmapSource image, Action<BitmapSource,int,int> onPin, string pinKey) {
        hint.Text = "拖动框选   ·   Enter 复制   ·   " + pinKey + " 贴图   ·   Esc 取消";
        screen = image;
        pin = onPin;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Title = "截图";
        Content = canvas;
        canvas.Cursor = Cursors.Cross;
        canvas.Background = new ImageBrush(image) { Stretch = Stretch.Fill };
        var outer = new RectangleGeometry();
        SizeChanged += delegate { outer.Rect = new Rect(RenderSize); };
        canvas.Children.Add(new System.Windows.Shapes.Path {
            Data = new CombinedGeometry(GeometryCombineMode.Exclude, outer, hole),
            Fill = new SolidColorBrush(Color.FromArgb(105,0,0,0)), IsHitTestVisible = false
        });
        canvas.Children.Add(new System.Windows.Shapes.Path {
            Data = hole, Stroke = Brushes.DeepSkyBlue, StrokeThickness = 1, IsHitTestVisible = false
        });
        canvas.Children.Add(hint);
        canvas.Children.Add(bar);
        bar.Visibility = Visibility.Collapsed;
        bar.Cursor = Cursors.Arrow;
        AddButton("复制", () => Finish(false));
        AddButton("贴图", () => Finish(true));
        AddButton("取消", Close);
        Loaded += delegate {
            var pos = Mouse.GetPosition(canvas);
            Position(hint, pos.X + 12, pos.Y + 18);
        };
        canvas.MouseLeftButtonDown += (s,e) => {
            if (bar.IsMouseOver) return;
            start = e.GetPosition(canvas);
            hint.Visibility = bar.Visibility = Visibility.Collapsed;
            hole.Rect = Rect.Empty;
            canvas.CaptureMouse();
        };
        canvas.MouseMove += (s,e) => {
            if (canvas.IsMouseCaptured) SelectTo(e.GetPosition(canvas));
        };
        canvas.MouseLeftButtonUp += (s,e) => {
            if (!canvas.IsMouseCaptured) return;
            SelectTo(e.GetPosition(canvas));
            canvas.ReleaseMouseCapture();
            var rect = hole.Rect;
            if (rect.Width < 1 || rect.Height < 1) { hole.Rect = Rect.Empty; return; }
            bar.Visibility = Visibility.Visible;
            bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Position(bar, rect.Right - bar.DesiredSize.Width, rect.Bottom + 5);
        };
        MouseRightButtonDown += delegate { Close(); };
        PreviewKeyDown += (s,e) => {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Enter) Finish(false);
        };
    }

    void AddButton(string text, Action action) {
        var button = new Button { Content = text, Padding = new Thickness(14,6,14,6) };
        button.Click += delegate { action(); };
        bar.Children.Add(button);
    }

    void Position(FrameworkElement element, double x, double y) {
        Canvas.SetLeft(element, Math.Max(0, Math.Min(x, ActualWidth - element.DesiredSize.Width)));
        Canvas.SetTop(element, Math.Max(0, Math.Min(y, ActualHeight - element.DesiredSize.Height)));
    }

    void SelectTo(Point end) {
        var rect = new Rect(start, end);
        rect.Intersect(new Rect(RenderSize));
        hole.Rect = rect;
    }

    internal static Int32Rect Pixels(Rect rect, Size size, BitmapSource image) {
        double sx = image.PixelWidth / size.Width, sy = image.PixelHeight / size.Height;
        int left = (int)Math.Round(rect.Left * sx), top = (int)Math.Round(rect.Top * sy);
        return new Int32Rect(left, top, (int)Math.Round(rect.Right * sx) - left,
            (int)Math.Round(rect.Bottom * sy) - top);
    }

    public void Finish(bool asPin) {
        if (canvas.IsMouseCaptured || hole.Rect.IsEmpty) return;
        var bounds = Pixels(hole.Rect, RenderSize, screen);
        if (bounds.Width < 1 || bounds.Height < 1) return;
        var origin = PointToScreen(new Point());
        // Detach the selection so a small pin does not retain the entire desktop.
        var crop = new WriteableBitmap(new CroppedBitmap(screen, bounds));
        crop.Freeze();
        Close();
        if (asPin) pin(crop, (int)origin.X + bounds.X, (int)origin.Y + bounds.Y);
        else {
            try { Clipboard.SetImage(crop); }
            catch (ExternalException ex) { MessageBox.Show(ex.Message, "复制截图失败"); }
        }
    }
}
