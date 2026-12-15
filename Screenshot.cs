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
            Theme.Menu(pet.ContextMenu, Theme.Swap, Theme.Pause, Theme.Capture, Theme.Pin, Theme.Clear, Theme.Keys, Theme.Exit);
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
        var panel = new StackPanel { Width = 336 };
        var frame = Theme.Panel(panel, 16, 23);
        frame.Margin = new Thickness(12);
        var dialog = new Window {
            Title = "快捷键设置", Owner = pet, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            SizeToContent = SizeToContent.WidthAndHeight, Content = frame, ResizeMode = ResizeMode.NoResize,
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            FontFamily = new FontFamily("Microsoft YaHei UI"), FontSize = 13, Foreground = Theme.Dark,
            Topmost = true, ShowInTaskbar = false
        };
        var heading = new DockPanel { Margin = new Thickness(0,0,0,8), Background = Brushes.Transparent };
        var dismiss = new Button { Content = Theme.Icon(Theme.Close), Style = Theme.Style("Action"),
            Background = Brushes.Transparent, Width = 28, Height = 28, ToolTip = "关闭" };
        dismiss.Click += delegate { dialog.Close(); };
        DockPanel.SetDock(dismiss, Dock.Right);
        heading.Children.Add(dismiss);
        heading.Children.Add(new TextBlock { Text = "快捷键设置", FontSize = 18, FontWeight = FontWeights.SemiBold });
        heading.MouseLeftButtonDown += delegate { dialog.DragMove(); };
        panel.Children.Add(heading);
        panel.Children.Add(new TextBlock { Text = "点击输入框，按下功能键或组合键。按 Esc 取消。", Foreground = Theme.Muted, FontSize = 12 });
        var fields = new TextBox[keys.Length];
        var status = new TextBlock { Foreground = Brushes.Firebrick, Margin = new Thickness(0,10,0,10),
            TextWrapping = TextWrapping.Wrap, Width = 320 };
        var unavailable = new List<string>();
        for (int i = 0; i < keys.Length; i++) {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,12,0,0) };
            row.Children.Add(new TextBlock { Text = (string)items[i].Header, Width = 136,
                VerticalAlignment = VerticalAlignment.Center });
            var field = fields[i] = new TextBox { Text = keys[i], IsReadOnly = true, Width = 200,
                Style = Theme.Style("KeyField"), TextAlignment = TextAlignment.Center, FontWeight = FontWeights.SemiBold };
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
        var reset = new Button { Content = "恢复默认", Width = 80, Height = 34, Style = Theme.Style("Action"), Background = Brushes.Transparent };
        var cancel = new Button { Content = "取消", IsCancel = true, Width = 74, Margin = new Thickness(96,0,8,0), Style = Theme.Style("Action") };
        var save = new Button { Content = "保存", Width = 78, Style = Theme.Style("Action"), Background = Theme.Blue, Foreground = Brushes.White };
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
        Theme.Menu(pin.ContextMenu, Theme.Close, Theme.Clear);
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
    readonly StackPanel side = new StackPanel { Cursor = Cursors.Arrow };
    readonly Border toolbar;
    readonly TextBlock label = new TextBlock { Foreground = Brushes.White, FontSize = 13 };
    readonly Border badge;
    readonly string instructions;
    readonly SolidColorBrush shade = new SolidColorBrush(Color.FromArgb(145,10,17,30));
    readonly List<FrameworkElement> handles = new List<FrameworkElement>();
    Point start;
    Rect original;
    // -1 starts a selection, 4 moves it, other values index the 3 by 3 handle grid.
    int drag = -1;

    public CaptureWindow(BitmapSource image, Action<BitmapSource,int,int> onPin, string pinKey) {
        instructions = "拖动框选   ·   Enter 复制   ·   " + pinKey + " 贴图   ·   Esc 取消";
        screen = image;
        pin = onPin;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Title = "截图";
        FontFamily = new FontFamily("Microsoft YaHei UI");
        Content = canvas;
        canvas.Cursor = Cursors.Cross;
        canvas.Background = new ImageBrush(image) { Stretch = Stretch.Fill };
        var outer = new RectangleGeometry();
        SizeChanged += delegate { outer.Rect = new Rect(RenderSize); };
        canvas.Children.Add(new System.Windows.Shapes.Path {
            Data = new CombinedGeometry(GeometryCombineMode.Exclude, outer, hole),
            Fill = shade, IsHitTestVisible = false
        });
        canvas.Children.Add(new System.Windows.Shapes.Path {
            Data = hole, Stroke = Theme.Blue, StrokeThickness = 2, IsHitTestVisible = false
        });
        for (int i = 0; i < 9; i++) {
            if (i == 4) continue;
            var handle = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Tag = i,
                Fill = Theme.Blue, Stroke = Brushes.White, StrokeThickness = 1, IsHitTestVisible = false };
            handles.Add(handle);
            canvas.Children.Add(handle);
        }
        badge = new Border { Child = label, Background = Theme.Dark, CornerRadius = new CornerRadius(13),
            Padding = new Thickness(10,4,10,4), IsHitTestVisible = false };
        canvas.Children.Add(badge);
        toolbar = Theme.Panel(bar, 11, 4);
        toolbar.Cursor = Cursors.Arrow;
        canvas.Children.Add(toolbar);
        canvas.Children.Add(side);
        AddButton(side, Theme.Expand, "全选屏幕", () => ShowSelection(new Rect(RenderSize), true));
        AddButton(side, Theme.Shade, "切换遮罩深浅", () => shade.Color =
            Color.FromArgb((byte)(shade.Color.A == 145 ? 72 : 145),10,17,30));
        AddButton(side, Theme.Reset, "重新框选", Reset);
        AddButton(bar, Theme.Pin, "贴图  " + pinKey, () => Finish(true));
        AddButton(bar, Theme.Save, "保存为 PNG", Save);
        bar.Children.Add(new Border { Width = 1, Height = 18, Background = Brushes.Gainsboro, Margin = new Thickness(5,0,5,0) });
        AddButton(bar, Theme.Close, "取消  Esc", Close);
        AddButton(bar, Theme.Copy, "复制  Enter", () => Finish(false));
        Loaded += delegate { Reset(); };
        canvas.MouseLeftButtonDown += (s,e) => {
            if (toolbar.IsMouseOver || side.IsMouseOver) return;
            start = e.GetPosition(canvas);
            original = hole.Rect;
            drag = Hit(start);
            if (drag == 4 && e.ClickCount == 2) { Finish(false); return; }
            canvas.CaptureMouse();
            SelectTo(start);
        };
        canvas.MouseMove += (s,e) => {
            var pos = e.GetPosition(canvas);
            if (canvas.IsMouseCaptured) SelectTo(pos);
            else canvas.Cursor = CursorFor(Hit(pos));
        };
        canvas.MouseLeftButtonUp += (s,e) => {
            if (!canvas.IsMouseCaptured) return;
            SelectTo(e.GetPosition(canvas));
            canvas.ReleaseMouseCapture();
            if (hole.Rect.Width < 1 || hole.Rect.Height < 1) Reset();
            else ShowSelection(hole.Rect, true);
        };
        MouseRightButtonDown += delegate { Close(); };
        PreviewKeyDown += (s,e) => {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Enter) Finish(false);
        };
    }

    void Reset() {
        hole.Rect = Rect.Empty;
        toolbar.Visibility = side.Visibility = Visibility.Collapsed;
        foreach (var handle in handles) handle.Visibility = Visibility.Collapsed;
        label.Text = instructions;
        var pos = Mouse.GetPosition(canvas);
        Position(badge, pos.X + 12, pos.Y + 18);
    }

    void AddButton(StackPanel panel, string icon, string tip, Action action) {
        bool round = panel == side;
        var button = new Button { Content = Theme.Icon(icon, 19), Style = Theme.Style("Action"),
            Width = 34, Height = 34, Margin = round ? new Thickness(0,0,0,5) : new Thickness(1,0,1,0),
            Background = round ? Theme.Dark : Brushes.Transparent, Tag = round ? "round" : "",
            ToolTip = tip, Foreground = round ? Brushes.White : Theme.Dark };
        System.Windows.Automation.AutomationProperties.SetName(button, tip);
        ToolTipService.SetInitialShowDelay(button, 250);
        button.Click += delegate { action(); };
        panel.Children.Add(button);
    }

    int Hit(Point pos) {
        var r = hole.Rect;
        if (r.IsEmpty) return -1;
        double best = 49;
        int result = r.Contains(pos) ? 4 : -1;
        foreach (var h in handles) {
            var distance = (pos - new Point(Canvas.GetLeft(h)+5, Canvas.GetTop(h)+5)).LengthSquared;
            if (distance < best) { best = distance; result = (int)h.Tag; }
        }
        return result;
    }

    static Cursor CursorFor(int hit) {
        switch (hit) {
            case 0: case 8: return Cursors.SizeNWSE;
            case 2: case 6: return Cursors.SizeNESW;
            case 1: case 7: return Cursors.SizeNS;
            case 3: case 5: return Cursors.SizeWE;
            case 4: return Cursors.SizeAll;
            default: return Cursors.Cross;
        }
    }

    static double Clamp(double value, double max) { return Math.Max(0, Math.Min(value, max)); }

    void Position(FrameworkElement element, double x, double y) {
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(element, Clamp(x, ActualWidth - element.DesiredSize.Width));
        Canvas.SetTop(element, Clamp(y, ActualHeight - element.DesiredSize.Height));
    }

    void ShowSelection(Rect r, bool ready) {
        hole.Rect = r;
        foreach (var h in handles) {
            int i = (int)h.Tag;
            Canvas.SetLeft(h, r.Left + (i % 3) * r.Width / 2 - 5);
            Canvas.SetTop(h, r.Top + (i / 3) * r.Height / 2 - 5);
            h.Visibility = Visibility.Visible;
        }
        var px = Pixels(r, RenderSize, screen);
        var origin = PointToScreen(new Point());
        label.Text = string.Format("{0},{1}   {2} × {3} px", (int)origin.X + px.X, (int)origin.Y + px.Y, px.Width, px.Height);
        bool badgeBelow = r.Top < 38 && r.Height < 48;
        Position(badge, r.Left, badgeBelow ? r.Bottom + 10 : r.Top >= 38 ? r.Top - 37 : r.Top + 9);
        toolbar.Visibility = side.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        if (!ready) return;
        toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double y = r.Bottom + (badgeBelow ? 43 : 10);
        if (y + toolbar.DesiredSize.Height > ActualHeight)
            y = r.Top > 92 ? r.Top - 44 - toolbar.DesiredSize.Height : r.Bottom - toolbar.DesiredSize.Height - 10;
        Position(toolbar, r.Right - toolbar.DesiredSize.Width, y);
        // Keep the side buttons clear of both floating panels, even for a very narrow crop.
        double right = r.Right, left = r.Left;
        double top = Clamp(r.Top, ActualHeight - 117);
        foreach (var panel in new[] { badge, toolbar }) {
            if (Canvas.GetTop(panel) + panel.DesiredSize.Height < top || Canvas.GetTop(panel) > top + 117) continue;
            left = Math.Min(left, Canvas.GetLeft(panel));
            right = Math.Max(right, Canvas.GetLeft(panel) + panel.DesiredSize.Width);
        }
        double x = right + 46 <= ActualWidth ? right + 11 : left >= 46 ? left - 45 : r.Right - 45;
        Position(side, x, r.Top);
    }

    void SelectTo(Point end) {
        end = new Point(Clamp(end.X, ActualWidth), Clamp(end.Y, ActualHeight));
        if (drag < 0) { ShowSelection(new Rect(start, end), false); return; }
        var r = original;
        Vector delta = end - start;
        if (drag == 4) {
            r.X = Clamp(r.X + delta.X, ActualWidth - r.Width);
            r.Y = Clamp(r.Y + delta.Y, ActualHeight - r.Height);
        } else {
            var a = r.TopLeft;
            var b = r.BottomRight;
            if (drag % 3 == 0) a.X = Clamp(a.X + delta.X, ActualWidth);
            if (drag % 3 == 2) b.X = Clamp(b.X + delta.X, ActualWidth);
            if (drag / 3 == 0) a.Y = Clamp(a.Y + delta.Y, ActualHeight);
            if (drag / 3 == 2) b.Y = Clamp(b.Y + delta.Y, ActualHeight);
            r = new Rect(a,b);
        }
        ShowSelection(r, false);
    }

    void Save() {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "PNG 图片|*.png",
            FileName = "截图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png" };
        if (dialog.ShowDialog(this) != true) return;
        try {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(new CroppedBitmap(screen, Pixels(hole.Rect, RenderSize, screen))));
            using (var stream = dialog.OpenFile()) encoder.Save(stream);
            Close();
        } catch (Exception ex) { MessageBox.Show(this, ex.Message, "保存失败"); }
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
