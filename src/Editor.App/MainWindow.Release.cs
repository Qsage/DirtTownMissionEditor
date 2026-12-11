using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Editor.App;

public partial class MainWindow
{
    private static string ReleaseVersion => typeof(MainWindow).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "Unknown";

    private void InitializeReleaseUi()
    {
        var uri = new Uri(
            "pack://application:,,,/Assets/App.ico",
            UriKind.Absolute
        );

        var decoder = BitmapDecoder.Create(
            uri,
            BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad
        );

        Icon = System.Linq.Enumerable.First(
            System.Linq.Enumerable.OrderByDescending(
                decoder.Frames,
                frame => frame.PixelWidth
            )
        );

        if (FindName("VersionText") is TextBlock version)
            version.Text = "Version " + ReleaseVersion;
    }

    private void About_Click(object sender, RoutedEventArgs e)
    {
        var body = new StackPanel { Margin = new Thickness(12) };
        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,0,0,18) };
        var logo = new Image
        {
            Source = Icon,
            Width = 56,
            Height = 56,
            Margin = new Thickness(0, 0, 14, 0)
        };

        System.Windows.Media.RenderOptions.SetBitmapScalingMode(
            logo,
            System.Windows.Media.BitmapScalingMode.HighQuality
        );

        header.Children.Add(logo);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = "DIRT TOWN", FontSize = 21, FontWeight = FontWeights.SemiBold });
        titles.Children.Add(new TextBlock { Text = "Mission Editor", FontSize = 15, Foreground = UiBrush("#E5B343") });
        header.Children.Add(titles); body.Children.Add(header);
        body.Children.Add(new TextBlock { Text = "Version " + ReleaseVersion, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,8) });
        body.Children.Add(new TextBlock { Text = "Standalone mission editor for Dirt Town TOML maps. Edit missions, task geometry and road guidance while preserving the original map recipe.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,14) });
        body.Children.Add(new TextBlock { Text = $".NET {Environment.Version} · {RuntimeInformation.ProcessArchitecture}", Foreground = UiBrush("#AAB2BD") });
        body.Children.Add(new TextBlock { Text = "Unofficial community tool", Foreground = UiBrush("#AAB2BD"), Margin = new Thickness(0,4,0,0) });
        var window = DialogWindow("About", body);
        // About is informational: remove the redundant Cancel action.
        if (window.Content is Border border && border.Child is DockPanel panel && panel.Children[1] is StackPanel actions && actions.Children.Count > 1)
            actions.Children.RemoveAt(1);
        window.PreviewKeyDown += (_, args) => { if (args.Key == System.Windows.Input.Key.Escape) { args.Handled = true; window.Close(); } };
        window.ShowDialog();
    }
}
