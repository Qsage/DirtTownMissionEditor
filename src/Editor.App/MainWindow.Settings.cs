using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Tomlyn;
using Tomlyn.Model;

namespace Editor.App;

public partial class MainWindow
{
    private sealed class EditorPreferences
    {
        public double Left = double.NaN, Top = double.NaN, Width = double.NaN, Height = double.NaN;
        public double MissionsWidth = double.NaN, PropertiesWidth = double.NaN;
        public bool Maximized, ShowGrid = true, ShowTaskLabels = true;
        public double MoveStep = 1, ResizeStep = .5, RotateStep = 15;
        public string LastDirectory = "";
        public List<string> Recent = new();
    }
    private EditorPreferences _preferences = new();
    private bool _settingsReady, _settingsLayoutApplied;
    private Grid? _panelGrid;
    private GridLength _defaultMissionsWidth, _defaultPropertiesWidth;
    private Rect _defaultWindowBounds;
    private static readonly CultureInfo SettingsCulture = CultureInfo.InvariantCulture;
    private static string SettingsPath
    {
        get
        {
            // Debug builds are routinely cleaned: keep development settings in the solution root.
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName,"src","Editor.App","Editor.App.csproj")))
                    return Path.Combine(dir.FullName,"settings.toml");
            return Path.Combine(AppContext.BaseDirectory,"settings.toml");
        }
    }

    // Call once after InitializeComponent(). No map data is changed here.
    private void InitializeSettings()
    {
        if (_settingsReady) return;
        _settingsReady = true;
        InitializeSaveUi();
        LoadSettings();
        Loaded += (_, _) =>
        {
            if (_settingsLayoutApplied) return;
            _settingsLayoutApplied = true;
            _defaultWindowBounds = new Rect(Left, Top, ActualWidth, ActualHeight);
            for (DependencyObject? p = MapCanvas; p != null; p = VisualTreeHelper.GetParent(p))
            {
                if (p is not Grid g || g.ColumnDefinitions.Count != 5) continue;
                if (!IsVisualChild(MissionTree, g) || !IsVisualChild(PropertiesHost, g)) continue;
                _panelGrid = g;
                _defaultMissionsWidth = g.ColumnDefinitions[0].Width;
                _defaultPropertiesWidth = g.ColumnDefinitions[4].Width;
                break;
            }
            ApplyWindowLayout();
        };
        Closing += CaptureSettingsOnClose;
        Closed += (_, _) => PersistSettings();
    }
    private static bool IsVisualChild(DependencyObject child, DependencyObject parent)
    {
        for (DependencyObject? p = child; p != null; p = VisualTreeHelper.GetParent(p))
            if (ReferenceEquals(p, parent)) return true;
        return false;
    }
    private void LoadSettings()
    {
        if (!File.Exists(SettingsPath)) return;
        try
        {
            var t = TomlSerializer.Deserialize<TomlTable>(File.ReadAllText(SettingsPath)) ?? throw new InvalidDataException("Empty settings file.");
            TomlTable Section(string key) => t.TryGetValue(key, out var o) && o is TomlTable section ? section : new TomlTable();
            double Read(TomlTable a, string key, double fallback, double min, double max)
            {
                if (!a.TryGetValue(key, out var o)) return fallback;
                double d = o switch { double f => f, long l => l, int i => i, _ => double.NaN };
                return double.IsFinite(d) && d >= min && d <= max ? d : fallback;
            }
            bool Flag(TomlTable a, string key, bool fallback) => a.TryGetValue(key, out var o) && o is bool b ? b : fallback;
            var w = Section("window"); var l = Section("layout"); var v = Section("viewport"); var f = Section("files");
            var s = new EditorPreferences
            {
                Left = Read(w,"left",double.NaN,-100000,100000), Top = Read(w,"top",double.NaN,-100000,100000),
                Width = Read(w,"width",double.NaN,200,20000), Height = Read(w,"height",double.NaN,200,20000),
                Maximized = Flag(w,"maximized",false),
                MissionsWidth = Read(l,"missions_width",double.NaN,80,5000), PropertiesWidth = Read(l,"properties_width",double.NaN,80,5000),
                ShowGrid = Flag(v,"show_grid",true), ShowTaskLabels = Flag(v,"show_task_labels",true),
                MoveStep = Read(v,"move_step",1,.001,10000), ResizeStep = Read(v,"resize_step",.5,.001,10000), RotateStep = Read(v,"rotate_step",15,.001,360),
                LastDirectory = f.TryGetValue("last_directory",out var dir) && dir is string path ? path : ""
            };
            if (f.TryGetValue("recent",out var recent) && recent is TomlArray arr)
                s.Recent = arr.OfType<string>().Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).Take(10).ToList();
            _preferences = s;
        }
        catch (Exception ex) { StatusText.Text = "Settings ignored: " + ex.Message; }
    }
    private void ApplyWindowLayout()
    {
        var s = _preferences;
        // Restore only if the saved rectangle intersects the current virtual desktop.
        var desktop = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (double.IsFinite(s.Width) && double.IsFinite(s.Height))
        {
            Width = Math.Max(MinWidth, Math.Min(s.Width, desktop.Width));
            Height = Math.Max(MinHeight, Math.Min(s.Height, desktop.Height));
        }
        if (double.IsFinite(s.Left) && double.IsFinite(s.Top))
        {
            var candidate = new Rect(s.Left,s.Top,Math.Max(1,Width),Math.Max(1,Height));
            candidate.Intersect(desktop);
            if (!candidate.IsEmpty && candidate.Width >= 80 && candidate.Height >= 60 && desktop.Contains(new Point(s.Left+40,s.Top+20)))
            { Left = s.Left; Top = s.Top; }
            else { Left = SystemParameters.WorkArea.Left + 20; Top = SystemParameters.WorkArea.Top + 20; }
        }
        if (_panelGrid is Grid g)
        {
            double available = Math.Max(0, (double.IsFinite(Width) && !s.Maximized ? Math.Min(g.ActualWidth, Width) : g.ActualWidth) - 180);
            double a = double.IsFinite(s.MissionsWidth) ? s.MissionsWidth : g.ColumnDefinitions[0].ActualWidth;
            double b = double.IsFinite(s.PropertiesWidth) ? s.PropertiesWidth : g.ColumnDefinitions[4].ActualWidth;
            double factor = a+b > available && available > 0 ? available/(a+b) : 1;
            if (double.IsFinite(s.MissionsWidth)) g.ColumnDefinitions[0].Width = new GridLength(Math.Max(g.ColumnDefinitions[0].MinWidth,a*factor));
            if (double.IsFinite(s.PropertiesWidth)) g.ColumnDefinitions[4].Width = new GridLength(Math.Max(g.ColumnDefinitions[4].MinWidth,b*factor));
        }
        if (s.Maximized) WindowState = WindowState.Maximized;
    }
    private void CaptureSettingsOnClose(object? sender, CancelEventArgs e)
    {
        if (e.Cancel) return;
        var r = WindowState == WindowState.Normal ? new Rect(Left,Top,ActualWidth,ActualHeight) : RestoreBounds;
        if (!r.IsEmpty && double.IsFinite(r.Width) && double.IsFinite(r.Height))
        { _preferences.Left=r.Left; _preferences.Top=r.Top; _preferences.Width=r.Width; _preferences.Height=r.Height; }
        if (WindowState != WindowState.Minimized) _preferences.Maximized = WindowState == WindowState.Maximized;
        if (_panelGrid is Grid g)
        {
            _preferences.MissionsWidth=g.ColumnDefinitions[0].ActualWidth;
            _preferences.PropertiesWidth=g.ColumnDefinitions[4].ActualWidth;
        }
    }
    private static string SettingsQuote(string value)
    {
        var b = new StringBuilder().Append('"');
        foreach (char c in value)
        {
            if (c == '\\' || c == '"') b.Append('\\').Append(c);
            else if (c < 32 || c == 127) b.Append("\\u").Append(((int)c).ToString("X4",SettingsCulture));
            else b.Append(c);
        }
        return b.Append('"').ToString();
    }
    private void PersistSettings()
    {
        string? temp = null;
        try
        {
            var s = _preferences; var text = new StringBuilder("# Dirt Town Mission Editor preferences\n");
            void Number(string key,double v) { if (double.IsFinite(v)) text.AppendLine(key+" = "+v.ToString("R",SettingsCulture)); }
            void Flag(string key,bool v) => text.AppendLine(key+" = "+(v?"true":"false"));
            text.AppendLine("[window]"); Number("left",s.Left); Number("top",s.Top); Number("width",s.Width); Number("height",s.Height); Flag("maximized",s.Maximized);
            text.AppendLine("\n[layout]"); Number("missions_width",s.MissionsWidth); Number("properties_width",s.PropertiesWidth);
            text.AppendLine("\n[viewport]"); Flag("show_grid",s.ShowGrid); Flag("show_task_labels",s.ShowTaskLabels); Number("move_step",s.MoveStep); Number("resize_step",s.ResizeStep); Number("rotate_step",s.RotateStep);
            text.AppendLine("\n[files]"); text.AppendLine("last_directory = "+SettingsQuote(s.LastDirectory)); text.AppendLine("recent = ["+string.Join(", ",s.Recent.Select(SettingsQuote))+"]");
            // Validate before replacing the separate preferences file.
            _ = TomlSerializer.Deserialize<TomlTable>(text.ToString()) ?? throw new InvalidDataException("Invalid settings.");
            temp = SettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temp,text.ToString(),new UTF8Encoding(false));
            File.Move(temp,SettingsPath,true);
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Settings: " + ex); if (IsLoaded && IsVisible) StatusText.Text = "Settings could not be saved: " + ex.Message; }
        finally { if (temp != null && File.Exists(temp)) { try { File.Delete(temp); } catch { } } }
    }
    private void RememberMap(string path)
    {
        path = Path.GetFullPath(path);
        _preferences.LastDirectory = Path.GetDirectoryName(path) ?? "";
        _preferences.Recent.RemoveAll(p => string.Equals(p,path,StringComparison.OrdinalIgnoreCase));
        _preferences.Recent.Insert(0,path);
        if (_preferences.Recent.Count>10) _preferences.Recent.RemoveRange(10,_preferences.Recent.Count-10);
        PersistSettings();
    }
    private void RecentFiles_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem menu || !ReferenceEquals(e.Source,menu)) return;
        menu.Items.Clear();
        foreach (string path in _preferences.Recent.ToArray())
        {
            var item = new MenuItem { Header=Path.GetFileName(path).Replace("_","__"), ToolTip=path, IsEnabled=File.Exists(path) };
            item.Click += async (_,_) => await OpenMapPathAsync(path);
            menu.Items.Add(item);
        }
        if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header="No recent files", IsEnabled=false });
        else
        {
            menu.Items.Add(new Separator()); var clear = new MenuItem { Header="Clear recent files" };
            clear.Click += (_,_) => { _preferences.Recent.Clear(); PersistSettings(); }; menu.Items.Add(clear);
        }
    }
    private void Settings_Click(object sender,RoutedEventArgs e)
    {
        if (_openingMap || _savingMap || _drag != null || _roadDrag != null || _roadCreateMission != null) return;
        var dialog = new Window { Owner=this, Title="Editor settings", Width=440, SizeToContent=SizeToContent.Height,
            MaxHeight=SystemParameters.WorkArea.Height-30, WindowStartupLocation=WindowStartupLocation.CenterOwner,
            ResizeMode=ResizeMode.NoResize, WindowStyle=WindowStyle.None, AllowsTransparency=true, Background=Brushes.Transparent, Foreground=Brushes.White, ShowInTaskbar=false };
        Brush ColorOf(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
        var body = new StackPanel();
        dialog.Content = new Border { Background=ColorOf("#20252D"), BorderBrush=ColorOf("#434A54"), BorderThickness=new Thickness(1), CornerRadius=new CornerRadius(8), Padding=new Thickness(20), Child=new ScrollViewer { Content=body, VerticalScrollBarVisibility=ScrollBarVisibility.Auto } };
        var title = new TextBlock { Text="Editor settings", FontSize=18, FontWeight=FontWeights.SemiBold, Margin=new Thickness(0,0,0,14) };
        title.MouseLeftButtonDown += (_,args) => { if(args.LeftButton==System.Windows.Input.MouseButtonState.Pressed) dialog.DragMove(); }; body.Children.Add(title);
        TextBox Field(string caption,double value)
        {
            body.Children.Add(new TextBlock{Text=caption,Foreground=Brushes.LightGray,Margin=new Thickness(0,6,0,3)});
            var input=new TextBox{Text=value.ToString("G",SettingsCulture)}; body.Children.Add(input);return input;
        }
        var move=Field("Move snap (m)",_preferences.MoveStep); var resize=Field("Resize / road width snap (m)",_preferences.ResizeStep); var rotate=Field("Rotation snap (degrees)",_preferences.RotateStep);
        var grid=new CheckBox{Content="Show map grid",IsChecked=_preferences.ShowGrid,Foreground=Brushes.White,Margin=new Thickness(0,12,0,4)};body.Children.Add(grid);
        var labels=new CheckBox{Content="Show task labels",IsChecked=_preferences.ShowTaskLabels,Foreground=Brushes.White,Margin=new Thickness(0,4,0,12)};body.Children.Add(labels);
        var error=new TextBlock{Foreground=Brushes.IndianRed,TextWrapping=TextWrapping.Wrap};body.Children.Add(error);
        var hint=new TextBlock{Text=SettingsPath,Foreground=Brushes.Gray,FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,12)};body.Children.Add(hint);
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};body.Children.Add(buttons);
        Button Add(string caption,bool primary=false)
        {
            var b=new Button{Content=caption,Margin=new Thickness(4),MinWidth=80};if(TryFindResource(primary?"AccentButton":"BaseButtonStyle") is Style style)b.Style=style;buttons.Children.Add(b);return b;
        }
        bool reset=false;
        Add("Reset all").Click+=(_,_)=>{reset=true;move.Text="1";resize.Text="0.5";rotate.Text="15";grid.IsChecked=true;labels.IsChecked=true;error.Text="Apply to reset layout and recent files too.";};
        var cancel=Add("Cancel");cancel.IsCancel=true;
        var apply=Add("Apply",true);apply.IsDefault=true;
        apply.Click+=(_,_)=>
        {
            bool Parse(TextBox box,double max,out double v) => double.TryParse(box.Text.Replace(',','.'),NumberStyles.Float,SettingsCulture,out v)&&double.IsFinite(v)&&v>=.001&&v<=max;
            if(!Parse(move,10000,out double a)||!Parse(resize,10000,out double b)||!Parse(rotate,360,out double c)){error.Text="Enter positive finite snap steps (rotation ≤ 360°).";return;}
            if(reset) _preferences=new EditorPreferences();
            _preferences.MoveStep=a;_preferences.ResizeStep=b;_preferences.RotateStep=c;_preferences.ShowGrid=grid.IsChecked==true;_preferences.ShowTaskLabels=labels.IsChecked==true;
            dialog.DialogResult=true;
        };
        if(dialog.ShowDialog()!=true)return;
        if(reset)
        {
            WindowState=WindowState.Normal;
            if(!_defaultWindowBounds.IsEmpty && _defaultWindowBounds.Width>0){Width=Math.Max(MinWidth,_defaultWindowBounds.Width);Height=Math.Max(MinHeight,_defaultWindowBounds.Height);Left=_defaultWindowBounds.Left;Top=_defaultWindowBounds.Top;}
            if(_panelGrid is Grid g){g.ColumnDefinitions[0].Width=_defaultMissionsWidth;g.ColumnDefinitions[4].Width=_defaultPropertiesWidth;}
        }
        DrawMap();PersistSettings();
    }
}
