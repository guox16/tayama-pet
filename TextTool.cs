using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

sealed partial class CaptureWindow {
    readonly StackPanel textOptions = new StackPanel { Orientation = Orientation.Horizontal };
    readonly TextBlock fontName = new TextBlock { Width = 96, TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };
    readonly TextBox pointSize = new TextBox { Width = 36, Height = 32, TextAlignment = TextAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(0),
        Background = Brushes.Transparent, MaxLength = 3, FontSize = 13, ToolTip = "字号（8–144）" };
    readonly TextBox editor = new TextBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0),
        Padding = new Thickness(0), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
        VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Cursor = Cursors.IBeam };
    readonly Grid editFrame = new Grid { Visibility = Visibility.Collapsed };
    Button bold, italic;
    Annotations.Caption editingText;
    Point textOrigin;
    Annotations.InkStyle TextStyle { get { return styles[Annotations.Tool.Text]; } }

    void BuildTextOptions() {
        var layer = new Canvas { Clip = hole };
        layer.Children.Add(editFrame);
        canvas.Children.Add(layer);
        editFrame.Children.Add(new Rectangle { Stroke = Theme.Blue, StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 4,3 }, RadiusX = 4, RadiusY = 4, IsHitTestVisible = false });
        editor.Margin = new Thickness(4);
        editFrame.Children.Add(editor);
        bold = AddButton(textOptions, "M6,3 H13 C21,3 21,12 13,12 H6 V3 M6,12 H14 C22,12 22,21 14,21 H6 Z",
            "加粗", () => { TextStyle.Bold = !TextStyle.Bold; RefreshText(); });
        italic = AddButton(textOptions, "M10,4 H20 M4,20 H14 M15,4 L9,20",
            "斜体", () => { TextStyle.Italic = !TextStyle.Italic; RefreshText(); });
        var family = AddButton(textOptions, Theme.Chevron, "字体", ShowFonts);
        family.Width = 126;
        family.Background = new SolidColorBrush(Color.FromRgb(237,240,244));
        family.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { fontName, Theme.Icon(Theme.Chevron,14) } };
        foreach (var b in new[] { bold, italic, family }) b.Margin = new Thickness(0,0,5,0);
        var group = OptionGroup();
        var row = (StackPanel)group.Child;
        row.Children.Add(pointSize);
        var sizes = AddButton(row, Theme.Chevron, "选择字号", () =>
            OpenChoices(group, new[]{"8","10","12","14","16","18","20","22","24","28","32","36","48","56","64","72","96","120","144"},
                TextStyle.Size.ToString(), false, value => SetTextSize(int.Parse(value))));
        sizes.Width = 21;
        sizes.Content = Theme.Icon(Theme.Chevron,14);
        textOptions.Children.Add(group);
        pointSize.GotKeyboardFocus += delegate { pointSize.SelectAll(); };
        pointSize.LostKeyboardFocus += delegate { ApplySize(); };
        toolbar.PreviewMouseLeftButtonDown += (s,e) => {
            if (pointSize.IsKeyboardFocusWithin && !pointSize.IsMouseOver) ReturnFocus();
        };
        textOptions.MouseWheel += (s,e) => { AdjustSize(Math.Sign(e.Delta)); e.Handled = true; };
    }

    static List<string> TextFonts() {
        var names = new List<string>();
        var language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN");
        foreach (var family in Fonts.SystemFontFamilies) {
            // Symbol fonts map the letters in their own preview names to icons.
            var face = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            GlyphTypeface glyphs;
            if (face.TryGetGlyphTypeface(out glyphs) && glyphs.Symbol) continue;
            string name;
            names.Add(family.FamilyNames.TryGetValue(language,out name) ? name : family.Source);
        }
        names.Sort(StringComparer.CurrentCultureIgnoreCase);
        foreach (string name in new[]{"Arial","楷体","黑体","宋体","微软雅黑"})
            if (names.Remove(name)) names.Insert(0,name);
        return names;
    }

    void ShowFonts() {
        OpenChoices(fontName, TextFonts(), TextStyle.Family, true, name => { TextStyle.Family = name; RefreshText(); });
    }

    void OpenChoices(UIElement target, IEnumerable<string> values, string current, bool fonts, Action<string> select) {
        var list = new ListBox { Width = fonts ? 210 : 84, MaxHeight = 252, BorderThickness = new Thickness(0),
            Background = Brushes.White, FontSize = 14 };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        var popup = new Popup { PlacementTarget = target, Placement = PlacementMode.Bottom,
            AllowsTransparency = true, StaysOpen = false };
        var frame = Theme.Panel(list,10,5);
        frame.Margin = new Thickness(9);
        popup.Child = frame;
        foreach (string value in values) {
            var item = new ListBoxItem { Content = value, Padding = new Thickness(7,5,7,5),
                FontFamily = fonts ? new FontFamily(value) : FontFamily };
            list.Items.Add(item);
            if (value == current) list.SelectedItem = item;
        }
        Action accept = () => {
            var item = list.SelectedItem as ListBoxItem;
            if (item != null) select((string)item.Content);
            popup.IsOpen = false;
        };
        list.PreviewMouseLeftButtonUp += (s,e) => {
            if (ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) is ListBoxItem) accept();
        };
        list.PreviewKeyDown += (s,e) => {
            if (e.Key == Key.Enter) { e.Handled = true; accept(); }
            if (e.Key == Key.Escape) { e.Handled = true; popup.IsOpen = false; }
        };
        popup.Closed += delegate { ReturnFocus(); };
        popup.Opened += delegate {
            list.Focus();
            if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
        };
        popup.IsOpen = true;
    }

    void ReturnFocus() {
        if (editor.IsVisible) editor.Focus();
        else Focus();
    }

    void ApplySize() {
        int size;
        SetTextSize(int.TryParse(pointSize.Text, out size) ? size : TextStyle.Size);
    }

    void SetTextSize(int size) {
        TextStyle.Size = Math.Max(8, Math.Min(144, size));
        RefreshText();
    }

    void RefreshText() {
        var style = TextStyle;
        foreach (var button in new[] { bold, italic }) {
            bool on = button == bold ? style.Bold : style.Italic;
            button.Foreground = on ? Brushes.White : Theme.Dark;
            button.Background = on ? Theme.Blue : new SolidColorBrush(Color.FromRgb(237,240,244));
        }
        fontName.Text = style.Family;
        pointSize.Text = style.Size.ToString();
        editor.FontFamily = new FontFamily(style.Family);
        editor.FontWeight = style.Bold ? FontWeights.Bold : FontWeights.Normal;
        editor.FontStyle = style.Italic ? FontStyles.Italic : FontStyles.Normal;
        editor.Foreground = new SolidColorBrush(style.Color);
        editor.CaretBrush = Theme.Blue;
        editor.FontSize = style.Size;
    }

    bool HandleTextKey(KeyEventArgs e) {
        if (e.OriginalSource is ListBoxItem || e.OriginalSource is ListBox) return true;
        if (pointSize.IsKeyboardFocusWithin) {
            if (e.Key == Key.Escape || e.Key == Key.Enter) {
                if (e.Key == Key.Escape) pointSize.Text = TextStyle.Size.ToString();
                ApplySize();
                ReturnFocus();
                e.Handled = true;
            }
            return true;
        }
        if (!editor.IsVisible) return false;
        if (e.Key == Key.Escape) { EndText(false); e.Handled = true; }
        return true;
    }

    bool HandleTextClick(Point p, int clicks) {
        if (pointSize.IsKeyboardFocusWithin) ReturnFocus();
        if (editor.IsVisible) { EndText(true); return true; }
        if (!hole.Rect.Contains(p)) return false;
        var hit = marks.CaptionAt(p);
        if (hit != null && (tool == Annotations.Tool.Text || tool == Annotations.Tool.None)) {
            if (clicks == 2) BeginText(hit.Origin, hit);
            return true;
        }
        if (tool != Annotations.Tool.Text) return false;
        BeginText(p, null);
        return true;
    }

    void BeginText(Point p, Annotations.Caption existing) {
        editingText = existing;
        if (existing != null) {
            styles[Annotations.Tool.Text] = existing.Style.Copy();
            existing.Visual.Opacity = 0;
        }
        Choose(Annotations.Tool.Text);
        var r = hole.Rect;
        if (existing == null) {
            p.X = Math.Max(r.X, Math.Min(p.X, r.Right - Math.Max(120, TextStyle.Size + 16)));
            p.Y = Math.Max(r.Y, Math.Min(p.Y, r.Bottom - TextStyle.Size * 1.6 - 10));
        }
        textOrigin = p;
        Canvas.SetLeft(editFrame,p.X);
        Canvas.SetTop(editFrame,p.Y);
        editFrame.MaxWidth = Math.Max(1,r.Right - p.X);
        editFrame.MinWidth = Math.Min(180,editFrame.MaxWidth);
        editFrame.MaxHeight = Math.Max(1,r.Bottom - p.Y);
        editor.IsUndoEnabled = false;
        editor.Text = existing == null ? "" : existing.Value;
        editor.IsUndoEnabled = true;
        editFrame.Visibility = Visibility.Visible;
        editor.Focus();
        editor.CaretIndex = editor.Text.Length;
        RefreshUndo();
    }

    void EndText(bool commit) {
        if (pointSize.IsKeyboardFocusWithin) { ApplySize(); Focus(); }
        if (editFrame.Visibility != Visibility.Visible) return;
        if (editingText != null) editingText.Visual.Opacity = 1;
        if (commit) {
            editor.UpdateLayout();
            marks.ChangeCaption(editingText, editor.Text, TextStyle, textOrigin,
                Math.Max(1,editFrame.MaxWidth - 12), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }
        editingText = null;
        editFrame.Visibility = Visibility.Collapsed;
        Focus();
        RefreshUndo();
    }
}

sealed partial class Annotations {
    public sealed class Caption {
        public Point Origin;
        public Rect Area;
        public string Value;
        public InkStyle Style;
        public DrawingGroup Visual;
    }
    readonly List<Caption> texts = new List<Caption>();

    public Caption CaptionAt(Point p) {
        return texts.FindLast(t => t.Area.Contains(p));
    }

    public void ChangeCaption(Caption old, string value, InkStyle style, Point origin, double width, double dpi) {
        bool remove = string.IsNullOrWhiteSpace(value);
        if (remove && old == null) return;
        if (old != null && value == old.Value && style.Size == old.Style.Size && style.Color == old.Style.Color &&
            style.Family == old.Style.Family && style.Bold == old.Style.Bold && style.Italic == old.Style.Italic) return;

        int index = old == null ? Count : drawings.Children.IndexOf(old.Visual);
        int slot = old == null ? texts.Count : texts.IndexOf(old);
        if (old != null) {
            drawings.Children.RemoveAt(index);
            texts.RemoveAt(slot);
        }
        if (!remove) {
            var typeface = new Typeface(new FontFamily(style.Family), style.Italic ? FontStyles.Italic : FontStyles.Normal,
                style.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
            var text = new FormattedText(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface,
                style.Size, new SolidColorBrush(style.Color), dpi) { MaxTextWidth = width };
            var visual = new DrawingGroup();
            using (var dc = visual.Open()) dc.DrawText(text, new Point(origin.X + 6, origin.Y + 4));
            drawings.Children.Insert(index,visual);
            texts.Insert(slot,new Caption { Visual = visual, Origin = origin, Style = style.Copy(), Value = value,
                Area = new Rect(origin, new Size(text.Width + 12, text.Height + 8)) });
        }
        // Restore both the original text and its stacking order on undo.
        history.Push(delegate {
            if (!remove) { drawings.Children.RemoveAt(index); texts.RemoveAt(slot); }
            if (old != null) { drawings.Children.Insert(index,old.Visual); texts.Insert(slot,old); }
        });
    }
}
