using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Forms = System.Windows.Forms;

// All targets use physical desktop pixels until the final conversion to WPF coordinates.
sealed class SelectionMap {
    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect {
        public int Left, Top, Right, Bottom;
        public Rect Bounds { get { return new Rect(Left,Top,Math.Max(0,Right-Left),Math.Max(0,Bottom-Top)); } }
    }
    delegate bool Visitor(IntPtr window, IntPtr state);
    [DllImport("user32.dll")] static extern bool EnumWindows(Visitor callback, IntPtr state);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out NativeRect bounds);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, int key, out NativeRect value, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, int key, out int value, int size);

    readonly List<Rect> windows = new List<Rect>();
    readonly Forms.Screen[] screens = Forms.Screen.AllScreens;
    public readonly System.Drawing.Rectangle Desktop;

    public SelectionMap(System.Drawing.Rectangle desktop, IntPtr pet, IDictionary<IntPtr,Rect> pictures) {
        Desktop = desktop;
        // EnumWindows is ordered front to back. Record it before creating the topmost overlay.
        EnumWindows(delegate(IntPtr hwnd, IntPtr unused) {
            if (hwnd == pet || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;
            int hidden;
            if (DwmGetWindowAttribute(hwnd,14,out hidden,4) == 0 && hidden != 0) return true;
            var name = new StringBuilder(128);
            GetClassName(hwnd,name,name.Capacity);
            switch (name.ToString()) {
                case "Progman": case "WorkerW": case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd":
                case "tooltips_class32": case "SysShadow": return true;
            }
            // A pin's native window also contains its shadow. Only recommend the picture.
            Rect bounds;
            if (!pictures.TryGetValue(hwnd, out bounds)) {
                NativeRect rect;
                if (DwmGetWindowAttribute(hwnd,9,out rect,16) != 0 && !GetWindowRect(hwnd,out rect)) return true;
                bounds = rect.Bounds;
            }
            if (Usable(bounds)) windows.Add(bounds);
            return true;
        },IntPtr.Zero);
    }

    static bool Usable(Rect r) { return !r.IsEmpty && r.Width >= 24 && r.Height >= 18; }
    public Rect WorkAt(Point p) {
        foreach (var monitor in screens) {
            if (!monitor.Bounds.Contains((int)Math.Floor(p.X),(int)Math.Floor(p.Y))) continue;
            var a = monitor.WorkingArea;
            return new Rect(a.X,a.Y,a.Width,a.Height);
        }
        return Rect.Empty;
    }

    public Rect WindowAt(Point point, Rect work) {
        if (!work.Contains(point)) return work;
        foreach (var window in windows) {
            if (!window.Contains(point)) continue;
            var frame = Rect.Intersect(work,window);
            if (Usable(frame)) return frame;
        }
        return work;
    }
}

sealed partial class CaptureWindow {
    readonly SelectionMap map;
    bool recommending;

    Rect ToCanvas(Rect r) {
        double sx = ActualWidth / screen.PixelWidth, sy = ActualHeight / screen.PixelHeight;
        return new Rect((r.X-map.Desktop.Left)*sx,(r.Y-map.Desktop.Top)*sy,r.Width*sx,r.Height*sy);
    }

    void StartRecommendations() {
        recommending = true;
        canvas.Cursor = Cursors.Cross;
        var cursor = Forms.Cursor.Position;
        PreviewWindow(new Point(cursor.X,cursor.Y));
    }

    void Recommend(Point pos) {
        if (!recommending || canvas.IsMouseCaptured) return;
        PreviewWindow(new Point(map.Desktop.Left + Math.Floor(pos.X*screen.PixelWidth/ActualWidth),
                                map.Desktop.Top + Math.Floor(pos.Y*screen.PixelHeight/ActualHeight)));
    }

    void PreviewWindow(Point point) {
        var area = map.WorkAt(point);
        if (area.IsEmpty) return;
        var frame = ToCanvas(map.WindowAt(point,area));
        if (frame == hole.Rect) return;
        workArea = ToCanvas(area);
        ShowSelection(frame,false);
        foreach (var handle in handles) handle.Visibility = Visibility.Collapsed;
        label.Text += "    单击确认 · 拖动框选";
        badge.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        Position(badge, Math.Min(frame.Left,workArea.Right-badge.DesiredSize.Width), Canvas.GetTop(badge));
    }
}
