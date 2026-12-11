using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Editor.App;

public partial class MainWindow
{
    private MessageBoxResult ShowSaveDialog(string message, string title,
        MessageBoxButton buttons, MessageBoxImage image)
    {
        bool confirm = buttons == MessageBoxButton.YesNoCancel;
        bool delete = buttons == MessageBoxButton.YesNo;
        MessageBoxResult answer = MessageBoxResult.Cancel;
        Brush BrushOf(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
        var accent = BrushOf("#E5B343");
        var dialog = new Window
        {
            Owner = this, Title = title, Width = 460,
            SizeToContent = SizeToContent.Height,
            MaxHeight = SystemParameters.WorkArea.Height - 32,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true, Background = Brushes.Transparent,
            Foreground = Brushes.White, ShowInTaskbar = false
        };
        var root = new Border
        {
            Background = BrushOf("#20252D"), BorderBrush = BrushOf("#434A54"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(20)
        };
        var body = new StackPanel();
        root.Child = body;
        dialog.Content = root;
        var heading = new DockPanel { LastChildFill = true, Margin = new Thickness(0,0,0,14) };
        var close = new Button
        {
            Content = new TextBlock
            {
                Text = "\uE8BB",
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 12,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            },

            Width = 30,
            Height = 30,
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Thickness(0),
            Margin = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = "Close"
        };
        close.Click += (_, _) => dialog.Close();
        DockPanel.SetDock(close, Dock.Right); heading.Children.Add(close);
        var caption = new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        caption.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) dialog.DragMove(); };
        heading.Children.Add(caption); body.Children.Add(heading);
        body.Children.Add(new Border { Height = 1, Background = BrushOf("#434A54"), Margin = new Thickness(0,0,0,18) });
        var messagePanel = new DockPanel { LastChildFill = true, Margin = new Thickness(0,0,0,22) };
        var symbol = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19),
            BorderThickness = new Thickness(1), BorderBrush = (delete || image == MessageBoxImage.Error) ? BrushOf("#E77B7B") : accent,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0,0,13,0) };
        symbol.Child = new TextBlock { Text = confirm ? "?" : image == MessageBoxImage.Information ? "i" : "!", FontSize = 22,
            Foreground = symbol.BorderBrush, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(symbol, Dock.Left); messagePanel.Children.Add(symbol);
        messagePanel.Children.Add(new ScrollViewer { MaxHeight = Math.Max(60, Math.Min(280, dialog.MaxHeight - 190)),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White,
                FontSize = 14, LineHeight = 21 } });
        body.Children.Add(messagePanel);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        body.Children.Add(actions);
        void Add(string label, MessageBoxResult result, bool primary, bool cancel = false, bool destructive = false)
        {
            var button = new Button { Content = label, MinWidth = 100, MinHeight = 34,
                Margin = new Thickness(6,0,0,0), IsDefault = primary, IsCancel = cancel };
            if (TryFindResource(primary ? "AccentButton" : "BaseButtonStyle") is Style style) button.Style = style;
            if (destructive)
            {
                // Local template keeps the destructive color independent of theme triggers.
                var border = new FrameworkElementFactory(typeof(Border));
                border.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
                border.SetValue(Border.PaddingProperty, new Thickness(12, 8, 12, 8));
                border.SetValue(Border.BackgroundProperty, BrushOf("#A63D45"));
                border.Name = "DeleteBackground";
                var content = new FrameworkElementFactory(typeof(ContentPresenter));
                content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
                content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
                content.SetBinding(ContentPresenter.ContentProperty, new System.Windows.Data.Binding("Content")
                { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
                border.AppendChild(content);
                var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
                var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                hover.Setters.Add(new Setter(Border.BackgroundProperty, BrushOf("#BF4B53"), "DeleteBackground"));
                template.Triggers.Add(hover);
                var pressed = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
                pressed.Setters.Add(new Setter(Border.BackgroundProperty, BrushOf("#893039"), "DeleteBackground"));
                template.Triggers.Add(pressed);
                var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
                focus.Setters.Add(new Setter(Border.BorderBrushProperty, BrushOf("#F3B1B1"), "DeleteBackground"));
                focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "DeleteBackground"));
                template.Triggers.Add(focus);
                button.Template = template;
                button.Foreground = Brushes.White;
            }
            button.Click += (_, _) => { answer = result; dialog.DialogResult = true; };
            actions.Children.Add(button);
        }
        if (confirm)
        {
            Add("Save", MessageBoxResult.Yes, true);
            Add("Don't save", MessageBoxResult.No, false);
            Add("Cancel", MessageBoxResult.Cancel, false, true);
        }
        else if (delete)
        {
            Add("Delete", MessageBoxResult.Yes, false, destructive: true);
            Add("Cancel", MessageBoxResult.No, false, true);
            if (actions.Children[1] is Button cancelButton)
            {
                cancelButton.IsDefault = true;
                dialog.Loaded += (_, _) => cancelButton.Focus();
            }
        }
        else Add("OK", MessageBoxResult.OK, true, true);
        dialog.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; dialog.Close(); } };
        dialog.ShowDialog();
        return answer;
    }
}
