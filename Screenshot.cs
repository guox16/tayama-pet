using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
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
    [DllImport("dwmapi.dll")]
    static extern int DwmFlush();
    [DllImport("user32.dll")]
    static extern uint GetClipboardSequenceNumber();

    readonly Window pet;
    readonly Action<string> trayStatus;
    CancellationTokenSource copyRequest;
    readonly List<PinWindow> pins = new List<PinWindow>();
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

    public ScreenshotTools(Window owner, Action<string> trayStatus) {
        pet = owner;
        this.trayStatus = trayStatus;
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
            var translation = new MenuItem { Header = "提取文字与翻译设置…" };
            translation.Click += delegate {
                editing = true;
                try { ScreenshotText.ConfigureSettings(pet); }
                finally { editing = false; }
            };
            pet.ContextMenu.Items.Insert(index++, translation);
            pet.ContextMenu.Items.Insert(index, new Separator());
            Theme.Menu(pet.ContextMenu, Theme.Swap, Theme.Smoke, Theme.Pause, Theme.Capture, Theme.Pin, Theme.Clear,
                Theme.Keys, Theme.Translate, Theme.Exit);
            try {
                if (System.IO.File.Exists(config)) {
                    var saved = System.IO.File.ReadAllLines(config);
                    Validate(saved);
                    keys = saved;
                }
            } catch (Exception ex) {
                string warning = "已恢复默认快捷键。\n" + ex.Message;
                pet.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                    new Action(() => Theme.ShowMessage(pet, warning, "读取快捷键失败")));
            }
            Register(keys);
        };
        pet.Closing += delegate {
            if (copyRequest != null) copyRequest.Cancel();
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
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "点击输入框，按下功能键或组合键。按 Esc 取消。",
            Foreground = Theme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        var fields = new TextBox[keys.Length];
        var status = new TextBlock { Foreground = Brushes.Firebrick, Margin = new Thickness(0,10,0,0),
            FontSize = 13, TextWrapping = TextWrapping.Wrap };
        var unavailable = new List<string>();
        for (int i = 0; i < keys.Length; i++) {
            var row = new DockPanel { Margin = new Thickness(0,12,0,0) };
            row.Children.Add(new TextBlock { Text = (string)items[i].Header, Width = 136,
                VerticalAlignment = VerticalAlignment.Center });
            var field = fields[i] = new TextBox { Text = keys[i], IsReadOnly = true,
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
        var buttons = new DockPanel { LastChildFill = false };
        var dialog = Theme.Dialog(pet, "快捷键设置", 380, panel, buttons);
        var reset = Theme.ActionButton("恢复默认", null, delegate {
            for (int i = 0; i < fields.Length; i++) fields[i].Text = defaults[i];
            status.Text = "";
        });
        var cancel = Theme.ActionButton("取消", null, dialog.Close);
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0,0,14,0);
        var save = Theme.ActionButton("保存", null, delegate {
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
        }, true);
        Theme.DockAt(buttons, reset, Dock.Left);
        Theme.DockAt(buttons, save, Dock.Right);
        Theme.DockAt(buttons, cancel, Dock.Right);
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
        StartCapture(null, false);
    }

    void StartCapture(ScreenshotText result, bool translate) {
        if (capture != null) { capture.Activate(); return; }
        try {
            if (result != null) {
                result.Hide();
                DwmFlush();
            }
            var bounds = Forms.SystemInformation.VirtualScreen;
            var pictures = new Dictionary<IntPtr,Rect>();
            foreach (var pin in pins) pictures[new WindowInteropHelper(pin).Handle] = pin.PictureBounds;
            var targets = new SelectionMap(bounds, source.Handle, pictures);
            var screen = Snapshot(bounds);
            capture = new CaptureWindow(screen, Pin, items[1].InputGestureText, targets,
                result == null ? (bool?)null : translate) { Owner = pet };
            capture.TextSelected += (image, auto) => OnTextSelected(image, auto, result);
            capture.Closed += delegate {
                bool textRequested = capture.TextRequested;
                capture = null;
                if (!textRequested && result != null && pet.IsLoaded) {
                    result.Show();
                    result.Activate();
                }
            };
            Place(capture, screen, bounds.Left, bounds.Top);
            capture.Activate();
        } catch (Exception ex) {
            if (capture != null) capture.Close();
            if (result != null && !result.IsVisible && pet.IsLoaded) result.Show();
            Theme.ShowMessage(pet, ex.Message, "无法截图");
        }
    }

    async void OnTextSelected(BitmapSource image, bool translate, ScreenshotText previous) {
        if (copyRequest != null) copyRequest.Cancel();
        if (translate || !OcrOptions.AutoCopy) {
            if (copyRequest != null) trayStatus("已取消上一次提取");
            ScreenshotText.ShowResult(pet, image, translate, StartCapture);
            return;
        }

        // A confirmed retake replaces the hidden result. Do not show it again, even briefly.
        if (previous != null) previous.Close();
        uint clipboard = GetClipboardSequenceNumber();
        using (var current = new CancellationTokenSource()) {
            copyRequest = current;
            trayStatus("正在提取文字…");
            try {
                string text = await Task.Run(() => LocalOcr.Read(image, current.Token), current.Token);
                if (current.IsCancellationRequested) return;
                if (String.IsNullOrWhiteSpace(text)) trayStatus("未识别到文字");
                else if (clipboard != GetClipboardSequenceNumber()) trayStatus("剪贴板已更新，未覆盖");
                else {
                    Clipboard.SetText(text);
                    trayStatus("已复制提取的文字");
                }
            } catch (Exception) {
                if (!current.IsCancellationRequested) trayStatus("提取或复制失败，请重试");
            } finally {
                if (copyRequest == current) copyRequest = null;
            }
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
                Theme.ShowMessage(pet, "请先截图或复制一张图片。", "贴图");
                return;
            }
            var mouse = Forms.Cursor.Position;
            var area = Forms.Screen.FromPoint(mouse).WorkingArea;
            Pin(image, Math.Max(area.Left, Math.Min(mouse.X, area.Right - image.PixelWidth)),
                Math.Max(area.Top, Math.Min(mouse.Y, area.Bottom - image.PixelHeight)));
        } catch (Exception ex) { Theme.ShowMessage(pet, ex.Message, "无法贴图"); }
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
        var pin = new PinWindow(image) { Owner = pet };
        var close = new MenuItem { Header = "关闭这张贴图" };
        close.Click += delegate { pin.Close(); };
        var all = new MenuItem { Header = "关闭所有贴图" };
        all.Click += delegate { ClosePins(); };
        pin.ContextMenu = new ContextMenu { Items = { close, all } };
        Theme.Menu(pin.ContextMenu, Theme.Close, Theme.Clear);
        pin.Closed += delegate { pins.Remove(pin); };
        pin.ShowAt(x, y);
        pins.Add(pin);
    }

    void ClosePins() {
        foreach (var pin in pins.ToArray()) pin.Close();
    }
}

sealed class PinWindow : Window {
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    const uint NoZOrder = 0x0004, NoActivate = 0x0010;
    const int MaxSide = 8192;
    const int ShadowMargin = 16;

    [StructLayout(LayoutKind.Sequential)]
    struct MinMaxInfo {
        public Drawing.Point Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }

    readonly int imageWidth, imageHeight;
    readonly double minZoom, maxZoom;
    readonly Grid picture = new Grid { Margin = new Thickness(ShadowMargin) };
    int insetX, insetY;
    IntPtr handle;
    double zoom, startZoom;
    Point startMouse, fixedPoint;
    Vector dragAxis, fixedFraction;

    public PinWindow(BitmapSource image) {
        imageWidth = image.PixelWidth;
        imageHeight = image.PixelHeight;
        int longest = Math.Max(imageWidth, imageHeight);
        minZoom = Math.Min(1, 32.0 / longest);
        maxZoom = Math.Max(1, (double)MaxSide / longest);
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        UseLayoutRounding = true;
        Topmost = true;
        ShowInTaskbar = false;
        Title = "贴图";
        Cursor = Cursors.SizeAll;
        // Only the backing layer casts a shadow, leaving the image pixels sharp.
        var shadow = new System.Windows.Media.Effects.DropShadowEffect {
            BlurRadius = 14, ShadowDepth = 2, Direction = 270, Opacity = .26
        };
        Activated += delegate { shadow.Color = Theme.Blue.Color; shadow.Opacity = .42; };
        Deactivated += delegate { shadow.Color = Colors.Black; shadow.Opacity = .26; };
        picture.Children.Add(new Border {
            Background = Brushes.White, IsHitTestVisible = false, Effect = shadow
        });
        picture.Children.Add(new Image { Source = image, Stretch = Stretch.Fill });
        Content = picture;
        MouseWheel += (s,e) => {
            e.Handled = true;
            if (IsMouseCaptured) return;
            var p = e.GetPosition(picture);
            ZoomAt(zoom * Math.Pow(1.1, e.Delta / 120.0), picture.PointToScreen(p),
                new Vector(p.X / picture.ActualWidth, p.Y / picture.ActualHeight));
        };
        MouseLeftButtonDown += (s,e) => {
            if (e.ClickCount == 2) { Close(); return; }
            if (e.LeftButton != MouseButtonState.Pressed) return;
            var p = e.GetPosition(picture);
            var grip = Grip(p);
            if (grip == new Vector()) { DragMove(); return; }
            BeginResize(p, grip);
            CaptureMouse();
        };
        MouseMove += (s,e) => {
            var p = e.GetPosition(picture);
            if (!IsMouseCaptured) Cursor = GripCursor(Grip(p));
            else if (e.LeftButton == MouseButtonState.Pressed) ResizeTo(picture.PointToScreen(p));
            else ReleaseMouseCapture();
        };
        MouseLeftButtonUp += delegate { if (IsMouseCaptured) ReleaseMouseCapture(); };
        KeyDown += (s,e) => { if (e.Key == Key.Escape) Close(); };
    }

    public Rect PictureBounds {
        get {
            return new Rect(picture.PointToScreen(new Point()),
                            picture.PointToScreen(new Point(picture.ActualWidth, picture.ActualHeight)));
        }
    }

    public void ShowAt(int x, int y) {
        // Install the size limits before positioning even the first frame of a large image.
        handle = new WindowInteropHelper(this).EnsureHandle();
        var source = HwndSource.FromHwnd(handle);
        var scale = source.CompositionTarget.TransformToDevice;
        insetX = (int)Math.Round(ShadowMargin * scale.M11);
        insetY = (int)Math.Round(ShadowMargin * scale.M22);
        source.AddHook(WindowMessage);
        ZoomAt(1, new Point(x, y), new Vector());
        Show();
    }

    // Let both Windows and WPF use the same limit. The desktop's default tracking
    // limits would otherwise clamp only one dimension when zooming past a screen edge.
    IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled) {
        if (message == 0x0024) { // WM_GETMINMAXINFO
            var limits = (MinMaxInfo)Marshal.PtrToStructure(lParam, typeof(MinMaxInfo));
            limits.MinTrackSize = new Drawing.Point(1 + 2 * insetX, 1 + 2 * insetY);
            limits.MaxTrackSize = new Drawing.Point(Math.Max(MaxSide, imageWidth) + 2 * insetX,
                                                    Math.Max(MaxSide, imageHeight) + 2 * insetY);
            Marshal.StructureToPtr(limits, lParam, false);
        } else if (message == 0x0084 && IsLoaded) { // WM_NCHITTEST
            int pos = (int)lParam.ToInt64();
            var p = picture.PointFromScreen(new Point((short)pos, pos >> 16));
            if (p.X < 0 || p.Y < 0 || p.X >= picture.ActualWidth || p.Y >= picture.ActualHeight) {
                handled = true;
                return new IntPtr(-1); // HTTRANSPARENT outside the picture
            }
        }
        return IntPtr.Zero;
    }

    Vector Grip(Point p) {
        double x = Math.Min(7, picture.ActualWidth / 4), y = Math.Min(7, picture.ActualHeight / 4);
        return new Vector(p.X < x ? -1 : p.X >= picture.ActualWidth - x ? 1 : 0,
                          p.Y < y ? -1 : p.Y >= picture.ActualHeight - y ? 1 : 0);
    }

    static Cursor GripCursor(Vector grip) {
        if (grip.X == 0) return grip.Y == 0 ? Cursors.SizeAll : Cursors.SizeNS;
        if (grip.Y == 0) return Cursors.SizeWE;
        return grip.X == grip.Y ? Cursors.SizeNWSE : Cursors.SizeNESW;
    }

    void BeginResize(Point p, Vector grip) {
        startMouse = picture.PointToScreen(p);
        startZoom = zoom;
        dragAxis = new Vector(grip.X * imageWidth, grip.Y * imageHeight);
        // Keep the opposite corner (or the opposite edge's midpoint) stationary.
        fixedFraction = new Vector((1 - grip.X) / 2, (1 - grip.Y) / 2);
        fixedPoint = picture.PointToScreen(new Point(fixedFraction.X * picture.ActualWidth, fixedFraction.Y * picture.ActualHeight));
    }

    void ResizeTo(Point mouse) {
        // Project the movement onto the original diagonal or edge normal.
        var delta = mouse - startMouse;
        ZoomAt(startZoom + (delta * dragAxis) / dragAxis.LengthSquared, fixedPoint, fixedFraction);
    }

    // Move and resize together in device pixels, always deriving both sides from the source.
    void ZoomAt(double value, Point anchor, Vector fraction) {
        value = Math.Max(minZoom, Math.Min(maxZoom, value));
        if (value == zoom) return;
        int width = Math.Max(1, (int)Math.Round(imageWidth * value));
        int height = Math.Max(1, (int)Math.Round(imageHeight * value));
        int x = (int)Math.Round(anchor.X - fraction.X * width);
        int y = (int)Math.Round(anchor.Y - fraction.Y * height);
        if (SetWindowPos(handle, IntPtr.Zero, x - insetX, y - insetY, width + 2 * insetX, height + 2 * insetY,
                         NoZOrder | NoActivate))
            zoom = value;
    }
}

sealed partial class CaptureWindow : Window {
    public event Action<BitmapSource,bool> TextSelected;
    readonly bool? retakeTranslation;
    readonly BitmapSource screen;
    readonly Action<BitmapSource,int,int> pin;
    readonly Canvas canvas = new Canvas { Background = Brushes.Transparent };
    readonly RectangleGeometry hole = new RectangleGeometry();
    readonly StackPanel bar = new StackPanel { Orientation = Orientation.Horizontal };
    readonly StackPanel side = new StackPanel { Cursor = Cursors.Arrow };
    readonly StackPanel toolbar = new StackPanel { Cursor = Cursors.Arrow };
    readonly StackPanel options = new StackPanel { Orientation = Orientation.Horizontal };
    readonly Border arrowOptions = OptionGroup();
    readonly Border styleBar;
    readonly TextBlock sizeText = new TextBlock { Width = 26, TextAlignment = TextAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center, FontSize = 13, Foreground = Theme.Dark };
    readonly Dictionary<Annotations.Tool, Annotations.InkStyle> styles =
        new Dictionary<Annotations.Tool, Annotations.InkStyle>();
    readonly List<Border> swatches = new List<Border>();
    Button smaller, larger;
    readonly Border customColor = new Border { CornerRadius = new CornerRadius(5) };
    readonly TextBlock label = new TextBlock { Foreground = Brushes.White, FontSize = 13 };
    readonly Border badge;
    readonly SolidColorBrush shade = new SolidColorBrush(Color.FromArgb(128,10,17,30));
    Rect workArea = Rect.Empty;
    readonly List<FrameworkElement> handles = new List<FrameworkElement>();
    readonly Annotations marks = new Annotations();
    readonly Dictionary<Annotations.Tool, Button> tools = new Dictionary<Annotations.Tool, Button>();
    readonly Button undo;
    Annotations.Tool tool;
    Point start;
    Rect original;
    // -2 waits for a click or drag, -1 crops, 4 moves, others resize.
    int drag = -1;

    public CaptureWindow(BitmapSource image, Action<BitmapSource,int,int> onPin, string pinKey,
                         SelectionMap targets = null, bool? retakeTranslation = null) {
        this.retakeTranslation = retakeTranslation;
        map = targets;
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
        SizeChanged += delegate {
            outer.Rect = new Rect(RenderSize);
            marks.Width = ActualWidth;
            marks.Height = ActualHeight;
        };
        marks.Clip = hole;
        marks.IsHitTestVisible = false;
        canvas.Children.Add(marks);
        canvas.Children.Add(new System.Windows.Shapes.Path {
            Data = new CombinedGeometry(GeometryCombineMode.Exclude, outer, hole),
            Fill = shade, IsHitTestVisible = false
        });
        canvas.Children.Add(new System.Windows.Shapes.Path {
            Data = hole, Stroke = Theme.Blue, StrokeThickness = 4, IsHitTestVisible = false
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
        var mainBar = Theme.Panel(bar, 11, 4);
        mainBar.HorizontalAlignment = HorizontalAlignment.Right;
        toolbar.Children.Add(mainBar);
        styleBar = Theme.Panel(new StackPanel { Orientation = Orientation.Horizontal,
            Children = { arrowOptions, textOptions, options } }, 11, 4);
        styleBar.HorizontalAlignment = HorizontalAlignment.Left;
        styleBar.Margin = new Thickness(0,5,0,0);
        styleBar.Visibility = Visibility.Collapsed;
        toolbar.Children.Add(styleBar);
        BuildStyleBar();
        BuildTextOptions();
        canvas.Children.Add(toolbar);
        canvas.Children.Add(side);
        AddButton(side, Theme.Expand, "全选屏幕", () => ShowSelection(new Rect(RenderSize), true));
        AddButton(side, Theme.Reset, "重新框选", Reset);
        AddTool(Annotations.Tool.Box, Theme.Box, "矩形框");
        AddTool(Annotations.Tool.Pen, Theme.Pencil, "画笔");
        AddLineTool();
        AddTool(Annotations.Tool.Text, "M4,8 V4 H20 V8 M12,4 V20 M8,20 H16", "文本");
        styles[Annotations.Tool.Text].Size = 24;
        AddTool(Annotations.Tool.Number, Theme.Number, "顺序标签");
        undo = AddButton(bar, Theme.Undo, "撤销标注  Ctrl+Z", Undo);
        bar.Children.Add(new Border { Width = 1, Height = 18, Background = Brushes.Gainsboro, Margin = new Thickness(5,0,5,0) });
        string extractTip = OcrOptions.AutoCopy ? "提取文字并直接复制" : "提取文字";
        AddButton(bar, Theme.ScanText, extractTip + (retakeTranslation == false ? "  Enter" : ""), () => Extract(false));
        AddButton(bar, Theme.Translate, retakeTranslation == true ? "提取文字并翻译  Enter" : "提取文字并翻译", () => Extract(true));
        AddButton(bar, Theme.Pin, "贴图  " + pinKey, () => Finish(true));
        AddButton(bar, Theme.Save, "保存为 PNG", Save);
        bar.Children.Add(new Border { Width = 1, Height = 18, Background = Brushes.Gainsboro, Margin = new Thickness(5,0,5,0) });
        AddButton(bar, Theme.Close, "取消  Esc", Close);
        AddButton(bar, Theme.Copy, retakeTranslation.HasValue ? "复制" : "复制  Enter", () => Finish(false));
        Loaded += delegate { Reset(); };
        canvas.MouseLeftButtonDown += (s,e) => {
            if (toolbar.IsMouseOver || side.IsMouseOver || editor.IsMouseOver) return;
            start = e.GetPosition(canvas);
            if (recommending) {
                Recommend(start);
                if (!canvas.CaptureMouse()) return;
                recommending = false;
                original = hole.Rect;
                drag = -2;
                return;
            }
            original = hole.Rect;
            if (HandleTextClick(start, e.ClickCount)) return;
            drag = Hit(start);
            if (tool != Annotations.Tool.None && original.Contains(start)) {
                if (canvas.CaptureMouse()) marks.Begin(tool, start);
                return;
            }
            if (drag < 0) {
                if (tool != Annotations.Tool.None) Choose(Annotations.Tool.None);
                return;
            }
            if (drag == 4 && e.ClickCount == 2) { ConfirmSelection(); return; }
            canvas.CaptureMouse();
            SelectTo(start);
        };
        canvas.MouseMove += (s,e) => {
            var pos = e.GetPosition(canvas);
            if (recommending) { Recommend(pos); return; }
            if (marks.Drawing) marks.Update(pos, Keyboard.Modifiers == ModifierKeys.Shift);
            else if (canvas.IsMouseCaptured) SelectTo(pos);
            else if (tool == Annotations.Tool.Text && hole.Rect.Contains(pos)) canvas.Cursor = Cursors.IBeam;
            else if (tool != Annotations.Tool.None && hole.Rect.Contains(pos)) canvas.Cursor = Cursors.Cross;
            else canvas.Cursor = CursorFor(Hit(pos));
        };
        canvas.MouseLeftButtonUp += (s,e) => {
            if (!canvas.IsMouseCaptured) return;
            if (marks.Drawing) {
                marks.Update(e.GetPosition(canvas), Keyboard.Modifiers == ModifierKeys.Shift);
                marks.End();
                canvas.ReleaseMouseCapture();
                RefreshUndo();
                return;
            }
            SelectTo(e.GetPosition(canvas));
            canvas.ReleaseMouseCapture();
            if (hole.Rect.Width < 1 || hole.Rect.Height < 1) ShowSelection(original,true);
            else ShowSelection(hole.Rect, true);
        };
        canvas.LostMouseCapture += delegate {
            if (marks.Drawing) { marks.End(); RefreshUndo(); }
        };
        PreviewMouseRightButtonDown += (s,e) => {
            e.Handled = true;
            if (recommending) { Close(); return; }
            if (canvas.IsMouseCaptured) canvas.ReleaseMouseCapture();
            Reset();
        };
        PreviewKeyDown += (s,e) => {
            if (HandleTextKey(e)) return;
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Enter) ConfirmSelection();
            else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) Undo();
        };
    }

    void ConfirmSelection() {
        if (!retakeTranslation.HasValue) Finish(false);
        else if (!recommending) Extract(retakeTranslation.Value);
    }

    void Reset() {
        EndText(false);
        marks.Clear();
        Choose(Annotations.Tool.None);
        RefreshUndo();
        hole.Rect = Rect.Empty;
        toolbar.Visibility = side.Visibility = Visibility.Collapsed;
        foreach (var handle in handles) handle.Visibility = Visibility.Collapsed;
        label.Text = "";
        if (map != null) StartRecommendations();
    }

    void AddTool(Annotations.Tool mode, string icon, string tip) {
        styles[mode] = new Annotations.InkStyle { Size = mode == Annotations.Tool.Number ? 16 : 3 };
        tools[mode] = AddButton(bar, icon, tip + "（再次点击退出）", () =>
            Choose(tool == mode ? Annotations.Tool.None : mode));
    }

    static Border OptionGroup() {
        return new Border {
            CornerRadius = new CornerRadius(7), Padding = new Thickness(2,0,2,0),
            Background = new SolidColorBrush(Color.FromRgb(237,240,244)),
            Child = new StackPanel { Orientation = Orientation.Horizontal }
        };
    }

    void AddLineTool() {
        AddTool(Annotations.Tool.Line, Theme.Line, "直线 · 按住 Shift 锁定方向");
        var preview = new System.Windows.Shapes.Path { Width = 36, Height = 18,
            StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round, Data = Geometry.Parse("M2,9 H32") };
        var foreground = new System.Windows.Data.Binding { Source = preview, Path = new PropertyPath(Control.ForegroundProperty) };
        preview.SetBinding(System.Windows.Shapes.Path.StrokeProperty, foreground);
        var menu = new ContextMenu();
        var names = new[] { "无箭头", "终点箭头", "起点箭头", "双向箭头" };
        var icons = new[] { Theme.Line, Theme.Line + Theme.ArrowEnd, Theme.Line + Theme.ArrowStart,
            Theme.Line + Theme.ArrowStart + Theme.ArrowEnd, "M3,19 L19,3 M9,5 L20,2 17,13 Z M13,6 L16,9" };
        Action<Annotations.Arrow> select = style => {
            marks.Arrows = style;
            string path = "M2,9 H32";
            string close = marks.Filled ? " Z" : "";
            if ((style & Annotations.Arrow.Start) != 0) path += " M10,4 L2,9 10,14" + close;
            if ((style & Annotations.Arrow.End) != 0) path += " M24,4 L32,9 24,14" + close;
            preview.Data = Geometry.Parse(path);
            if (marks.Filled) preview.SetBinding(System.Windows.Shapes.Path.FillProperty, foreground);
            else preview.Fill = null;
        };
        for (int i = 0; i < names.Length; i++) {
            var style = (Annotations.Arrow)i;
            var item = new MenuItem { Header = names[i] };
            item.Click += delegate { select(style); };
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var filled = new MenuItem { Header = "实心箭头" };
        filled.Click += delegate {
            marks.Filled = !marks.Filled;
            select(marks.Arrows == Annotations.Arrow.None ? Annotations.Arrow.End : marks.Arrows);
        };
        menu.Items.Add(filled);
        Theme.Menu(menu, icons);
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        var dropdown = AddButton((StackPanel)arrowOptions.Child, Theme.Chevron, "箭头样式", () => {
            for (int i = 0; i < names.Length; i++)
                ((MenuItem)menu.Items[i]).InputGestureText = (int)marks.Arrows == i ? "✓" : "";
            filled.InputGestureText = marks.Filled ? "✓" : "";
            menu.IsOpen = true;
        });
        menu.PlacementTarget = dropdown;
        dropdown.Width = 62;
        dropdown.Content = new StackPanel { Orientation = Orientation.Horizontal,
            Children = { preview, Theme.Icon(Theme.Chevron, 14) } };
        arrowOptions.Margin = new Thickness(0,0,5,0);
    }

    void Choose(Annotations.Tool mode) {
        if (mode != Annotations.Tool.Text) EndText(true);
        tool = mode;
        textOptions.Visibility = mode == Annotations.Tool.Text ? Visibility.Visible : Visibility.Collapsed;
        options.Children[0].Visibility = mode == Annotations.Tool.Text ? Visibility.Collapsed : Visibility.Visible;
        arrowOptions.Visibility = mode == Annotations.Tool.Line ? Visibility.Visible : Visibility.Collapsed;
        styleBar.Visibility = mode == Annotations.Tool.None ? Visibility.Collapsed : Visibility.Visible;
        if (mode != Annotations.Tool.None) {
            marks.StyleChoice = styles[mode];
            RefreshStyle();
        }
        foreach (var pair in tools) {
            pair.Value.Background = pair.Key == mode ? Theme.Blue : Brushes.Transparent;
            pair.Value.Foreground = pair.Key == mode ? Brushes.White : Theme.Dark;
        }
        if (!hole.Rect.IsEmpty) ShowSelection(hole.Rect, true);
    }

    void BuildStyleBar() {
        var sizeGroup = OptionGroup();
        options.Children.Add(sizeGroup);
        var controls = (StackPanel)sizeGroup.Child;
        smaller = AddButton(controls, "M5,12 H19", "减小", () => AdjustSize(-1));
        controls.Children.Add(sizeText);
        larger = AddButton(controls, "M5,12 H19 M12,5 V19", "增大", () => AdjustSize(1));
        smaller.Width = larger.Width = 26;
        options.MouseWheel += (s,e) => { AdjustSize(Math.Sign(e.Delta)); e.Handled = true; };
        options.Children.Add(new Border { Width = 1, Height = 18, Background = Brushes.Gainsboro, Margin = new Thickness(6,0,6,0) });
        var colors = new[] { "#EB313E", "#FFBC22", "#13A566", "#1178ED", "#15181E", "#FFFFFF" };
        var names = new[] { "红色", "黄色", "绿色", "蓝色", "黑色", "白色" };
        for (int i = 0; i < colors.Length; i++) {
            var color = (Color)ColorConverter.ConvertFromString(colors[i]);
            var ring = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(2), Padding = new Thickness(2), Tag = color,
                Child = new Border { Background = new SolidColorBrush(color), CornerRadius = new CornerRadius(5),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(35,0,0,0)), BorderThickness = new Thickness(1) } };
            swatches.Add(ring);
            var button = new Button { Content = ring, Width = 29, Height = 30, Background = Brushes.Transparent,
                Focusable = false, Style = Theme.Style("Action"), ToolTip = names[i] };
            button.Click += delegate { marks.StyleChoice.Color = color; RefreshStyle(); };
            options.Children.Add(button);
        }
        var custom = AddButton(options, "M5,12 H19 M12,5 V19", "自定义颜色", PickColor);
        custom.Width = 30;
        custom.Content = new Border { Width = 22, Height = 22, Padding = new Thickness(2),
            CornerRadius = new CornerRadius(7), Background = new LinearGradientBrush {
                GradientStops = { new GradientStop(Colors.DeepPink,0), new GradientStop(Colors.Gold,.3),
                    new GradientStop(Colors.SpringGreen,.55), new GradientStop(Colors.DodgerBlue,.8),
                    new GradientStop(Colors.MediumPurple,1) } },
            Child = customColor };
    }

    void AdjustSize(int delta) {
        var ink = marks.StyleChoice;
        if (tool == Annotations.Tool.Text) { SetTextSize(ink.Size + delta); return; }
        bool number = tool == Annotations.Tool.Number;
        ink.Size = Math.Max(number ? 10 : 1, Math.Min(number ? 48 : 16, ink.Size + delta * (number ? 2 : 1)));
        RefreshStyle();
    }

    void RefreshStyle() {
        var ink = marks.StyleChoice;
        bool number = tool == Annotations.Tool.Number;
        sizeText.Text = ink.Size.ToString();
        sizeText.ToolTip = number ? "标签大小" : "线条粗细";
        smaller.IsEnabled = ink.Size > (number ? 10 : 1);
        larger.IsEnabled = ink.Size < (number ? 48 : 16);
        smaller.Opacity = smaller.IsEnabled ? 1 : .3;
        larger.Opacity = larger.IsEnabled ? 1 : .3;
        foreach (var ring in swatches)
            ring.BorderBrush = (Color)ring.Tag == ink.Color ? Theme.Blue : Brushes.Transparent;
        customColor.Background = new SolidColorBrush(ink.Color);
        if (tool == Annotations.Tool.Text) RefreshText();
    }

    sealed class DialogOwner : Forms.IWin32Window {
        public IntPtr Handle { get; set; }
    }

    void PickColor() {
        var ink = marks.StyleChoice;
        using (var dialog = new Forms.ColorDialog { FullOpen = true,
            Color = Drawing.Color.FromArgb(ink.Color.R, ink.Color.G, ink.Color.B) }) {
            if (dialog.ShowDialog(new DialogOwner { Handle = new WindowInteropHelper(this).Handle }) != Forms.DialogResult.OK) return;
            ink.Color = Color.FromRgb(dialog.Color.R, dialog.Color.G, dialog.Color.B);
            RefreshStyle();
        }
    }

    void RefreshUndo() {
        undo.IsEnabled = marks.CanUndo || editor.IsVisible;
        undo.Opacity = undo.IsEnabled ? 1 : .3;
    }

    void Undo() {
        if (marks.Drawing) return;
        if (editor.IsVisible) {
            if (editor.CanUndo) editor.Undo();
            else EndText(false);
            return;
        }
        marks.Undo();
        RefreshUndo();
    }

    Button AddButton(StackPanel panel, string icon, string tip, Action action) {
        bool round = panel == side;
        var button = new Button { Content = Theme.Icon(icon, 19), Style = Theme.Style("Action"),
            Width = 34, Height = 34, Margin = round ? new Thickness(0,0,0,5) : new Thickness(1,0,1,0),
            Background = round ? Theme.Dark : Brushes.Transparent, Tag = round ? "round" : "",
            ToolTip = tip, Foreground = round ? Brushes.White : Theme.Dark };
        System.Windows.Automation.AutomationProperties.SetName(button, tip);
        ToolTipService.SetInitialShowDelay(button, 250);
        button.Click += delegate { action(); };
        button.Focusable = false;
        panel.Children.Add(button);
        return button;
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
        if (ready && retakeTranslation.HasValue)
            label.Text += retakeTranslation.Value ? "    Enter 提取并翻译" : "    Enter 提取文字";
        // Adjacent pixels on the virtual desktop may fall in a gap between monitors.
        var area = !workArea.IsEmpty && workArea.Contains(r) ? workArea : new Rect(RenderSize);
        bool badgeBelow = r.Top - area.Top < 38 && r.Height < 48;
        badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Position(badge, Math.Min(r.Left, area.Right - badge.DesiredSize.Width),
            badgeBelow ? r.Bottom + 10 : r.Top - area.Top >= 38 ? r.Top - 37 : r.Top + 9);
        toolbar.Visibility = side.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        if (!ready) return;
        toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double y = r.Bottom + (badgeBelow ? 43 : 10);
        double height = toolbar.DesiredSize.Height;
        if (y + height > area.Bottom)
            y = r.Top - area.Top > height + 44 ? r.Top - 44 - height : r.Bottom - height - 10;
        Position(toolbar, Math.Max(area.Left, r.Right - toolbar.DesiredSize.Width), Math.Max(area.Top, y));
        // Keep the side buttons clear of both floating panels, even for a very narrow crop.
        double right = r.Right, left = r.Left;
        side.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double sideHeight = side.DesiredSize.Height;
        double top = Math.Min(r.Top + (r == workArea ? 10 : 0), area.Bottom - sideHeight);
        foreach (var panel in new FrameworkElement[] { badge, toolbar }) {
            if (Canvas.GetTop(panel) + panel.DesiredSize.Height < top || Canvas.GetTop(panel) > top + sideHeight) continue;
            left = Math.Min(left, Canvas.GetLeft(panel));
            right = Math.Max(right, Canvas.GetLeft(panel) + panel.DesiredSize.Width);
        }
        double x = right + 46 <= area.Right ? right + 11 : left - 46 >= area.Left ? left - 45 : r.Right - 45;
        Position(side, x, top);
    }

    void SelectTo(Point end) {
        end = new Point(Clamp(end.X, ActualWidth), Clamp(end.Y, ActualHeight));
        // Allow small pointer jitter while confirming a recommendation.
        if (drag == -2) {
            if (Math.Abs(end.X - start.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(end.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            drag = -1;
        }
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
        EndText(true);
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "PNG 图片|*.png",
            FileName = "截图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png" };
        if (dialog.ShowDialog(this) != true) return;
        try {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(marks.Export(screen, Pixels(hole.Rect, RenderSize, screen))));
            using (var stream = dialog.OpenFile()) encoder.Save(stream);
            Close();
        } catch (Exception ex) { Theme.ShowMessage(this, ex.Message, "保存失败"); }
    }

    internal static Int32Rect Pixels(Rect rect, Size size, BitmapSource image) {
        double sx = image.PixelWidth / size.Width, sy = image.PixelHeight / size.Height;
        int left = (int)Math.Round(rect.Left * sx), top = (int)Math.Round(rect.Top * sy);
        return new Int32Rect(left, top, (int)Math.Round(rect.Right * sx) - left,
            (int)Math.Round(rect.Bottom * sy) - top);
    }

    public void Finish(bool asPin) {
        if (canvas.IsMouseCaptured || hole.Rect.IsEmpty) return;
        EndText(true);
        var bounds = Pixels(hole.Rect, RenderSize, screen);
        if (bounds.Width < 1 || bounds.Height < 1) return;
        var origin = PointToScreen(new Point());
        var crop = marks.Export(screen, bounds);
        var owner = Owner;
        Close();
        if (asPin) pin(crop, (int)origin.X + bounds.X, (int)origin.Y + bounds.Y);
        else {
            try { Clipboard.SetImage(crop); }
            catch (ExternalException ex) { Theme.ShowMessage(owner, ex.Message, "复制截图失败"); }
        }
    }
}

// Keep annotations in screen coordinates so resizing the crop never stretches a stroke.
sealed partial class Annotations : FrameworkElement {
    public enum Tool { None, Box, Pen, Number, Line, Text }
    [Flags] public enum Arrow { None = 0, End = 1, Start = 2, Both = Start | End }
    public Arrow Arrows { get; set; }
    public bool Filled { get; set; }
    GeometryDrawing straight;
    readonly DrawingGroup drawings = new DrawingGroup();
    readonly Stack<Action> history = new Stack<Action>();
    public bool CanUndo { get { return history.Count > 0; } }
    public sealed class InkStyle {
        public int Size = 3;
        public string Family = "微软雅黑";
        public bool Bold, Italic;
        public InkStyle Copy() { return (InkStyle)MemberwiseClone(); }
        public Color Color = System.Windows.Media.Color.FromRgb(235,49,62);
        public Color TextColor {
            get { return Color.R * .299 + Color.G * .587 + Color.B * .114 > 155 ? Colors.Black : Colors.White; }
        }
    }
    public InkStyle StyleChoice = new InkStyle();
    Point anchor;
    RectangleGeometry box;
    PolyLineSegment line;
    int number;
    public bool Drawing { get; private set; }
    public int Count { get { return drawings.Children.Count; } }

    protected override void OnRender(DrawingContext dc) {
        dc.DrawDrawing(drawings);
    }

    public void Begin(Tool tool, Point p) {
        anchor = p;
        Drawing = true;
        history.Push(delegate {
            drawings.Children.RemoveAt(Count - 1);
            if (tool == Tool.Number) number--;
        });
        var ink = new SolidColorBrush(StyleChoice.Color);
        var pen = new Pen(ink, StyleChoice.Size) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round };
        if (tool == Tool.Number) {
            var foreground = new SolidColorBrush(StyleChoice.TextColor);
            var text = new FormattedText((++number).ToString(), System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI Bold"), StyleChoice.Size, foreground,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            // Center the visible digits, excluding the font's line spacing and side bearings.
            var digits = text.BuildGeometry(new Point());
            var bounds = digits.Bounds;
            var badge = new DrawingGroup();
            using (var dc = badge.Open()) {
                double radius = Math.Max(StyleChoice.Size * .81, text.Width / 2 + StyleChoice.Size * .3);
                dc.DrawEllipse(ink, new Pen(StyleChoice.TextColor == Colors.Black ? Brushes.DimGray : Brushes.White, 1.5), p, radius, radius);
                dc.PushTransform(new TranslateTransform(p.X - bounds.X - bounds.Width / 2,
                    p.Y - bounds.Y - bounds.Height / 2));
                dc.DrawGeometry(foreground, null, digits);
                dc.Pop();
            }
            drawings.Children.Add(badge);
        } else if (tool == Tool.Line) {
            straight = new GeometryDrawing(Filled ? ink : null, pen, Geometry.Empty);
            drawings.Children.Add(straight);
        } else if (tool == Tool.Box) {
            box = new RectangleGeometry(new Rect(p,p));
            drawings.Children.Add(new GeometryDrawing(null, pen, box));
        } else {
            line = new PolyLineSegment();
            line.Points.Add(p);
            var figure = new PathFigure { StartPoint = p, Segments = { line } };
            drawings.Children.Add(new GeometryDrawing(null, pen, new PathGeometry(new[] { figure })));
        }
    }

    public void Update(Point p, bool snap = false) {
        if (straight != null) straight.Geometry = LineGeometryFor(p, snap);
        if (box != null) box.Rect = new Rect(anchor, p);
        if (line != null && p != line.Points[line.Points.Count - 1]) line.Points.Add(p);
    }

    Geometry LineGeometryFor(Point end, bool snap) {
        Vector direction = end - anchor;
        double length = direction.Length;
        if (length < 1) return Geometry.Empty;
        direction /= length;
        if (snap) {
            const double step = Math.PI / 4;
            double angle = Math.Round(Math.Atan2(direction.Y, direction.X) / step) * step;
            direction = new Vector(Math.Cos(angle), Math.Sin(angle));
            end = anchor + direction * length;
        }
        var shape = new StreamGeometry();
        using (var dc = shape.Open()) {
            dc.BeginFigure(anchor, false, false);
            dc.LineTo(end, true, false);
            Vector head = direction * Math.Min(7 + 2 * straight.Pen.Thickness, length * (Arrows == Arrow.Both ? .4 : .7));
            if ((Arrows & Arrow.Start) != 0) DrawHead(dc, anchor, -head);
            if ((Arrows & Arrow.End) != 0) DrawHead(dc, end, head);
        }
        return shape;
    }

    void DrawHead(StreamGeometryContext dc, Point tip, Vector head) {
        Vector wing = new Vector(-head.Y, head.X) * .48;
        dc.BeginFigure(tip - head + wing, Filled, Filled);
        dc.LineTo(tip, true, false);
        dc.LineTo(tip - head - wing, true, false);
    }

    public void End() {
        if (straight != null && straight.Geometry.IsEmpty()) Undo();
        straight = null;
        if (box != null && (box.Rect.Width < 1 || box.Rect.Height < 1)) Undo();
        if (line != null && line.Points.Count == 1) {
            var pen = ((GeometryDrawing)drawings.Children[Count - 1]).Pen;
            drawings.Children[Count - 1] = new GeometryDrawing(pen.Brush, null,
                new EllipseGeometry(anchor, pen.Thickness / 2, pen.Thickness / 2));
        }
        box = null;
        line = null;
        Drawing = false;
    }

    public void Undo() {
        if (CanUndo) history.Pop()();
    }

    public void Clear() {
        drawings.Children.Clear();
        texts.Clear();
        history.Clear();
        number = 0;
    }

    public BitmapSource Export(BitmapSource screen, Int32Rect bounds) {
        var crop = new CroppedBitmap(screen, bounds);
        if (Count == 0) {
            var plain = new WriteableBitmap(crop);
            plain.Freeze();
            return plain;
        }
        // Composite only the source pixels and ink, excluding all editing controls.
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) {
            dc.DrawImage(crop, new Rect(0, 0, bounds.Width, bounds.Height));
            dc.PushTransform(new MatrixTransform(screen.PixelWidth / Width, 0, 0,
                screen.PixelHeight / Height, -bounds.X, -bounds.Y));
            dc.DrawDrawing(drawings);
            dc.Pop();
        }
        var result = new RenderTargetBitmap(bounds.Width, bounds.Height, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        result.Freeze();
        return result;
    }
}
