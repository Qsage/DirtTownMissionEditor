using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Editor.Core.Models;
using Editor.Core.Serialization;
using Tomlyn.Model;

namespace Editor.App;

public partial class MainWindow
{
    private bool _viewportReady;
    private double _zoom = 1;
    private Vector _pan;
    private Point? _panStart;
    private BitmapSource? _previewImage;
    private Rect _previewBounds;
    private string _previewStatus = "";
    private object? _selectedMapObject;
    private static readonly Brush MapAccent = new SolidColorBrush(Color.FromRgb(229,179,67));
    private static readonly Brush MapTask = new SolidColorBrush(Color.FromRgb(209,153,232));
    private static double N(TomlTable t, string key, double fallback = 0) => TomlValues.Number(t,key,fallback);
    private static bool Pair(TomlTable t, string key, out Point p)
    {
        p = new Point();
        if (!t.TryGetValue(key,out var v) || v is not TomlArray a || a.Count < 2) return false;
        static double Num(object? o) => o switch { double d => d, long l => l, int i => i, float f => f, _ => double.NaN };
        p = new Point(Num(a[0]),Num(a[1]));
        return double.IsFinite(p.X) && double.IsFinite(p.Y);
    }
    private void InitializeViewport()
    {
        if (_viewportReady) return;
        _viewportReady = true;
        MapCanvas.Background = new SolidColorBrush(Color.FromRgb(16,20,25));
        MapCanvas.Focusable = true;
        MapCanvas.SizeChanged += (_,_) => DrawMap();
        MapCanvas.Loaded += (_,_) => DrawMap();
        MapCanvas.MouseWheel += (_,e) => {
            if (_drag != null || _roadDrag != null || _panStart != null) { e.Handled=true; return; }
            var p = e.GetPosition(MapCanvas);
            var old = _zoom;
            _zoom = Math.Clamp(_zoom * Math.Pow(1.2,e.Delta/120.0),0.2,100);
            var center = new Point(MapCanvas.ActualWidth/2,MapCanvas.ActualHeight/2);
            _pan = (p-center) - ((p-center)-_pan)*(_zoom/old);
            DrawMap(); e.Handled = true;
        };
        // Use the original tunneling mouse event, not the re-raised
        // PreviewMouseLeftButtonDown direct event.
        AddHandler(UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler(RoadPlacementMouseDown), true);
        MapCanvas.PreviewMouseDown += (_, e) => {
            if (e.ChangedButton == MouseButton.Left && _roadCreateMission == null)
            {
                MapCanvas.Focus();
                GeometryMouseDown(MapCanvas, e);
            }
        };
        MapCanvas.MouseMove += GeometryMouseMove;
        MapCanvas.PreviewMouseLeftButtonUp += GeometryMouseUp;
        MapCanvas.LostMouseCapture += (_,_) => { _panStart=null; FinishTransform(false); FinishRoadDrag(false); };
        PreviewKeyDown += GeometryKeyDown;
        MissionTree.SelectedItemChanged += (_,_) => {
            if (_rebuildingTree) return;
            _selectedMapObject = (MissionTree.SelectedItem as TreeViewItem)?.Tag;
            if(_roadCreateMission!=null && !ReferenceEquals(Owner(_selectedMapObject),_roadCreateMission)) CancelRoadCreation();
            DrawMap(); ShowProperties(_selectedMapObject);
        };
    }
    private void LoadViewport(SiteDocument doc)
    {
        FinishTransform(true); FinishRoadDrag(true); CancelRoadCreation(); _zoom=1; _pan=new Vector(); _selectedMapObject=null; _previewImage=null;
        _previewStatus = "No preview JPG; geometry preview";
        try
        {
            var folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(doc.FilePath))!;
            var name = doc.Name.Trim();
            var candidates = new[] {
                string.Join("_", name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)),
                string.Concat(name.Where(c => !char.IsWhiteSpace(c))),
                System.IO.Path.GetFileNameWithoutExtension(doc.FilePath)
            };
            foreach (var stem in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(stem) || stem.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 || stem.Contains('/') || stem.Contains('\\')) continue;
                var path = System.IO.Path.Combine(folder, stem + ".preview.jpg");
                if (!File.Exists(path)) continue;
                using var stream = File.OpenRead(path);
                var bitmap = new BitmapImage();
                bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = stream;
                bitmap.EndInit(); bitmap.Freeze();

                // Dirt Town previews are 1280 x 720 with a centered
                // square map and 280-pixel side margins.
                // Materialize the crop into an independent pixel buffer.
                int side = Math.Min(bitmap.PixelWidth, bitmap.PixelHeight);
                int left = (bitmap.PixelWidth - side) / 2;
                int top = (bitmap.PixelHeight - side) / 2;
                var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
                int stride = checked(side * 4);
                byte[] pixels = new byte[checked(stride * side)];
                converted.CopyPixels(new Int32Rect(left, top, side, side), pixels, stride, 0);
                var mapImage = BitmapSource.Create(side, side, 96, 96,
                    PixelFormats.Bgra32, null, pixels, stride);
                mapImage.Freeze();
                _previewBounds = new Rect(0, 0, doc.MapSize, doc.MapSize);
                _previewImage = mapImage;
                _previewStatus = $"{System.IO.Path.GetFileName(path)} | {bitmap.PixelWidth}x{bitmap.PixelHeight} -> {mapImage.PixelWidth}x{mapImage.PixelHeight}";
                break;
            }
        }
        catch (Exception ex) { _previewStatus = "Preview unreadable: " + ex.Message; }
        FitMap();
    }
    private void FitMap_Click(object sender, RoutedEventArgs e) => FitMap();
    private void FitMap()
    {
        FinishTransform(true); FinishRoadDrag(true); CancelRoadCreation();
        _zoom = 1;
        _pan = new Vector();
        _panStart = null;
        if (MapCanvas.IsMouseCaptured) MapCanvas.ReleaseMouseCapture();
        MapCanvas.UpdateLayout();
        DrawMap();
        // Recalculate after WPF has completed the pending layout pass.
        MapCanvas.Dispatcher.InvokeAsync(DrawMap, System.Windows.Threading.DispatcherPriority.Loaded);
    }
    private void DrawMap()
    {
        if(!_viewportReady || _document is not SiteDocument doc) return;
        MapCanvas.Children.Clear();
        _roadPreviewLine=null;
        var size=doc.MapSize; var w=MapCanvas.ActualWidth; var h=MapCanvas.ActualHeight;
        if(!double.IsFinite(size)||size<=0||w<=48||h<=48) return;
        var scale=Math.Min(w-48,h-48)/size*_zoom;
        var origin=new Point((w-size*scale)/2+_pan.X,(h-size*scale)/2+_pan.Y);
        Point Screen(double x,double z)=>new(origin.X+x*scale,origin.Y+z*scale);
        void Place(FrameworkElement el,double x,double y){Canvas.SetLeft(el,x);Canvas.SetTop(el,y);MapCanvas.Children.Add(el);}
        void Line(Point a,Point b,Brush color,double thickness=1){MapCanvas.Children.Add(new Line{X1=a.X,Y1=a.Y,X2=b.X,Y2=b.Y,Stroke=color,StrokeThickness=thickness,IsHitTestVisible=false});}
        void Label(string value,Point p,Brush color){Place(new TextBlock{Text=value,Foreground=color,FontSize=11,IsHitTestVisible=false,Background=new SolidColorBrush(Color.FromArgb(175,16,20,25))},p.X+4,p.Y+3);}
        var ground=new Rectangle{Width=size*scale,Height=size*scale,Fill=new SolidColorBrush(Color.FromRgb(92,79,64)),Stroke=Brushes.Gray,StrokeThickness=1};
        Place(ground,origin.X,origin.Y);
        if(_previewImage!=null){var p=Screen(_previewBounds.X,_previewBounds.Y);Place(new Image{Source=_previewImage,Width=_previewBounds.Width*scale,Height=_previewBounds.Height*scale,Stretch=Stretch.Fill,IsHitTestVisible=false},p.X,p.Y);}
        var grid=new SolidColorBrush(Color.FromArgb(45,235,235,235));
        var step=size/8;
        if(_preferences.ShowGrid) for(int i=0;i<=8;i++){var v=i*step;Line(Screen(v,0),Screen(v,size),grid);Line(Screen(0,v),Screen(size,v),grid);}
        foreach(var mission in doc.Missions)
        {
            if(mission.Road is RoadGuidance road) DrawRoad(road,scale,origin,false);
            foreach(var task in mission.Tasks)
            {
                if(task.Geometry is not (GeometryKind.Rectangle or GeometryKind.Circle)) continue;
                var t=task.Properties; var x=N(t,"x",double.NaN);var z=N(t,"z",double.NaN);
                if(!double.IsFinite(x)||!double.IsFinite(z))continue;
                var center=Screen(x,z);var selected=ReferenceEquals(_selectedMapObject,task)||ReferenceEquals(_selectedMapObject,mission);
                var stroke=selected?MapAccent:MapTask;
                var c=selected?Color.FromArgb(65,229,179,67):Color.FromArgb(35,209,153,232);
                var sx=task.Geometry==GeometryKind.Circle?2*N(t,"radius"):N(t,"sx");
                var sz=task.Geometry==GeometryKind.Circle?sx:N(t,"sz");
                if(!double.IsFinite(sx)||!double.IsFinite(sz)||sx<=0||sz<=0)continue;
                Shape shape=task.Geometry==GeometryKind.Circle?new Ellipse():new Rectangle();
                shape.Width=sx*scale; shape.Height=sz*scale;shape.Fill=new SolidColorBrush(c);shape.Stroke=stroke;shape.StrokeThickness=selected?2:1.2;
                shape.RenderTransformOrigin=new Point(.5,.5);
                if(task.Geometry==GeometryKind.Rectangle)shape.RenderTransform=new RotateTransform(N(t,"yaw_deg"));
                shape.ToolTip=$"{task.Name} [{task.Kind}] | {task.Id}";
                shape.Tag=task;
                Place(shape,center.X-shape.Width/2,center.Y-shape.Height/2);
                var dot=new Ellipse{Width=7,Height=7,Fill=stroke,ToolTip=task.Name};
                dot.Tag=task;
                Place(dot,center.X-3.5,center.Y-3.5);
                if(_preferences.ShowTaskLabels) Label(task.Name,center,Brushes.White);
            }
        }
        if(doc.Root.TryGetValue("avatar",out var av)&&av is TomlTable avatar&&Pair(avatar,"position",out var spawn))
        {var p=Screen(spawn.X,spawn.Y);Place(new Ellipse{Width=8,Height=8,Fill=Brushes.LightGreen,IsHitTestVisible=false},p.X-4,p.Y-4);Label("Player",p,Brushes.LightGreen);}
        DrawTransformHandles(scale, origin);
        if(_tool==MapTool.Road && _selectedMapObject is RoadGuidance selectedRoad) DrawRoad(selectedRoad,scale,origin,true);
        DrawRoadCreation(scale,origin);
        if(_roadCreateMission!=null) Label(_roadFirst==null?"Road: click FROM (Esc cancels)":"Road: click TO (Esc cancels)",new Point(5,35),Brushes.White);
        Label($"XZ | {size:G} m | {_zoom*100:0}% | Wheel: zoom · Left drag: pan/transform | {_tool} | v6.2",new Point(5,5),Brushes.White);
        Label(_previewStatus,new Point(5,20),Brushes.White);
        // During placement, the stable Canvas receives both clicks, not its children.
        if(_roadCreateMission!=null)
            foreach(UIElement child in MapCanvas.Children) child.IsHitTestVisible=false;
    }
    private void SelectTreeTask(MissionTask task)
    {
        foreach(var item in MissionTree.Items.OfType<TreeViewItem>())
            foreach(var child in item.Items.OfType<TreeViewItem>())
                if(ReferenceEquals(child.Tag,task)){item.IsExpanded=true;child.IsSelected=true;child.BringIntoView();return;}
    }
}
