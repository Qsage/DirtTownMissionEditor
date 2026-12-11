using System.Windows;

namespace Editor.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        InitializeSettings();
        InitializeReleaseUi();
    }

    private void Exit_Click(
        object sender,
        RoutedEventArgs e)
    {
        Close();
    }
}