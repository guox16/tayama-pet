using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

sealed partial class ScreenshotTools {
    const string KeyHint = "点击输入框，按下功能键或组合键。";

    static void Heading(Panel panel, string icon, string title, Control action = null) {
        if (panel.Children.Count != 0)
            panel.Children.Add(new Separator { Style = Theme.Style("Line"), Margin = new Thickness(0,10,0,5) });
        var row = new DockPanel { Height = 32 };
        if (action != null) Theme.DockAt(row, action, Dock.Right);
        var glyph = Theme.Icon(icon, 19);
        glyph.SetValue(Control.ForegroundProperty, Theme.Blue);
        Theme.DockAt(row, glyph, Dock.Left);
        row.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(8,0,0,0), VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(row);
    }

    static TextBlock Hint(string text) {
        return new TextBlock { Text = text, Foreground = Theme.Muted, FontSize = 12,
            LineHeight = 20, TextWrapping = TextWrapping.Wrap };
    }

    static void Field(Panel panel, string caption, Control input) {
        panel.Children.Add(new TextBlock { Text = caption, FontSize = 13, Foreground = Theme.Dark,
            Margin = new Thickness(0,8,0,5) });
        System.Windows.Automation.AutomationProperties.SetName(input, caption);
        input.Background = Brushes.Transparent;
        input.BorderThickness = new Thickness(0);
        input.Padding = new Thickness(10,8,10,8);
        panel.Children.Add(new Border { Style = Theme.Style("TextPane"), Child = input,
            Padding = new Thickness(0), CornerRadius = new CornerRadius(8) });
    }

    TextBox[] HotkeyFields(Panel panel, TextBlock hint) {
        var fields = new TextBox[keys.Length];
        var reset = Theme.ActionButton("恢复默认", Theme.Reset, delegate {
            for (int i = 0; i < fields.Length; i++) fields[i].Text = defaults[i];
            hint.Foreground = Theme.Muted;
            hint.Text = "保存后恢复默认快捷键。";
        });
        reset.ToolTip = "仅恢复默认快捷键";
        Heading(panel, Theme.Keys, "快捷键", reset);
        var row = new UniformGrid { Rows = 1, Margin = new Thickness(-6,0,-6,6) };
        for (int i = 0; i < keys.Length; i++) {
            var cell = new StackPanel { Margin = new Thickness(6,0,6,0) };
            var field = fields[i] = new TextBox { Text = keys[i], IsReadOnly = true,
                TextAlignment = TextAlignment.Center, FontWeight = FontWeights.SemiBold };
            field.PreviewKeyDown += (s,e) => {
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Escape || key == Key.Tab) return;
                e.Handled = true;
                if (key >= Key.LeftShift && key <= Key.RightAlt || key == Key.LWin || key == Key.RWin) return;
                try {
                    field.Text = converter.ConvertToInvariantString(new KeyGesture(key, Keyboard.Modifiers));
                    hint.Foreground = Theme.Muted;
                    hint.Text = KeyHint;
                } catch (NotSupportedException) {
                    hint.Foreground = Brushes.Firebrick;
                    hint.Text = "请使用功能键，或搭配 Ctrl、Alt 等修饰键。";
                }
            };
            Field(cell, (string)items[i].Header, field);
            row.Children.Add(cell);
        }
        panel.Children.Add(row);
        var unavailable = keys.Where((key,i) => !active[i]).ToArray();
        if (unavailable.Length > 0) {
            hint.Foreground = Brushes.Firebrick;
            hint.Text = string.Join("、", unavailable) + " 不可用，请更换快捷键或释放占用后重新保存。";
        }
        panel.Children.Add(hint);
        return fields;
    }

    void SaveSettings(string[] newKeys, bool direct, Translation translation) {
        // Keep the old shortcuts and copy preference until all requested writes succeed.
        bool previousCopy = OcrOptions.AutoCopy;
        if (newKeys != null) {
            Directory.CreateDirectory(Path.GetDirectoryName(config));
            File.WriteAllLines(config, newKeys);
        }
        try {
            OcrOptions.Save(direct);
            if (translation != null) translation.Save();
        } catch {
            if (newKeys != null) File.WriteAllLines(config, keys);
            OcrOptions.Save(previousCopy);
            throw;
        }
        if (newKeys != null) keys = newKeys;
    }

    public bool ShowSettings(Window owner, bool translateAfter = false) {
        if (settingsDialog != null) {
            settingsDialog.Activate();
            return false;
        }
        var panel = new StackPanel();
        var hint = Hint(KeyHint);
        var fields = HotkeyFields(panel, hint);
        var direct = OcrOptions.AutoCopySwitch("直接复制，不弹窗");
        Heading(panel, Theme.ScanText, "提取文字", direct);
        panel.Children.Add(Hint("开启后，提取的文字会自动复制到剪贴板。翻译时仍会显示结果窗口。"));

        Heading(panel, Theme.Translate, "翻译");
        Translation current;
        var warning = Hint("");
        warning.Foreground = Brushes.Firebrick;
        warning.Visibility = Visibility.Collapsed;
        try { current = Translation.Load() ?? new Translation(); }
        catch {
            current = new Translation();
            warning.Text = "无法读取原有翻译配置，请重新填写。";
            warning.Visibility = Visibility.Visible;
        }
        var url = new TextBox { Text = current.Url };
        var model = new TextBox { Text = current.Model };
        var key = new PasswordBox { Password = current.Key };
        var target = new TextBox { Text = current.Target };
        Field(panel, "接口地址（Chat Completions）", url);
        Field(panel, "API Key", key);
        url.TextChanged += delegate { key.Clear(); };
        var pair = new Grid { Margin = new Thickness(0,0,0,9) };
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        var left = new StackPanel { Margin = new Thickness(0,0,6,0) };
        var right = new StackPanel { Margin = new Thickness(6,0,0,0) };
        Grid.SetColumn(right, 1);
        pair.Children.Add(left);
        pair.Children.Add(right);
        Field(left, "模型名称", model);
        Field(right, "目标语言", target);
        panel.Children.Add(pair);
        panel.Children.Add(Hint("翻译时只发送原文，服务商可能收费。\n密钥在本机加密保存，更换接口地址后需重新填写。"));
        panel.Children.Add(warning);

        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var dialog = Theme.Dialog(owner, "设置", 540, panel, bar, owner is ScreenshotText);
        var cancel = Theme.ActionButton("取消", null, dialog.Close);
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0,0,14,0);
        bar.Children.Add(cancel);
        var save = Theme.ActionButton(translateAfter ? "保存并翻译" : "保存设置", null, delegate {
            var next = new Translation { Url = url.Text.Trim(), Key = key.Password.Trim(),
                Target = target.Text.Trim(), Model = model.Text.Trim() };
            bool translationChanged = next.Url != current.Url || next.Key != current.Key ||
                                      next.Model != current.Model || next.Target != current.Target;
            var nextKeys = Array.ConvertAll(fields, field => field.Text);
            bool keysChanged = !keys.SequenceEqual(nextKeys);
            // An existing unavailable shortcut must not block changes to OCR or translation.
            if (keysChanged) {
                try {
                    Validate(nextKeys);
                    string conflict = Register(nextKeys);
                    if (conflict != null)
                        throw new InvalidOperationException(conflict + " 已被占用或系统不支持，请换一个。");
                } catch (Exception ex) {
                    Unregister();
                    hint.Foreground = Brushes.Firebrick;
                    hint.Text = ex.Message;
                    hint.BringIntoView();
                    return;
                }
            }
            try {
                if (translateAfter || translationChanged) next.Endpoint();
                SaveSettings(keysChanged ? nextKeys : null, direct.IsChecked == true, translationChanged ? next : null);
                dialog.DialogResult = true;
            } catch (Exception ex) {
                Unregister();
                warning.Text = ex.Message;
                warning.Visibility = Visibility.Visible;
                warning.BringIntoView();
            }
        }, true);
        save.IsDefault = true;
        bar.Children.Add(save);
        dialog.Loaded += delegate {
            if (translateAfter && key.Password.Length == 0) key.Focus();
            else if (translateAfter) target.Focus();
            else if (owner is ScreenshotText) direct.Focus();
        };

        // Release registered combinations while the keyboard fields listen for input.
        settingsDialog = dialog;
        Unregister();
        try {
            if (dialog.ShowDialog() != true) return false;
            var result = pet.OwnedWindows.OfType<ScreenshotText>().FirstOrDefault();
            if (result != null) result.RefreshSettings();
            return true;
        } finally {
            settingsDialog = null;
            if (!source.IsDisposed && !active.Any(registered => registered)) Register(keys);
        }
    }
}
