using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Editor.Core.Models;
using Editor.Core.Registry;
using Tomlyn.Model;

namespace Editor.App;
public partial class MainWindow
{
    private bool _missionUiReady, _rebuildingTree;
    private long _nextTaskId;
    private Point _treeDragStart;
    private TreeViewItem? _treeDragNode;
    private static Brush UiBrush(string s) => (Brush)new BrushConverter().ConvertFromString(s)!;
    private static FrameworkElement MissionIcon(string key, Brush color)
    {
        string data = key switch {
            "folder" => "M1,4 L6,4 8,6 15,6 14,14 1,14 Z",
            "circle" => "M8,2 A6,6 0 1 1 8,14 A6,6 0 1 1 8,2",
            "global" => "M8,1 A7,7 0 1 1 8,15 A7,7 0 1 1 8,1 M1,8 H15 M8,1 Q1,8 8,15 Q15,8 8,1",
            "road" => "M2,13 L5,4 11,12 14,3 M2,10 V15 H6 M10,3 H14 V7",
            "plus" => "M8,2 V14 M2,8 H14", "copy" => "M5,5 H14 V14 H5 Z M11,2 H2 V11",
            "rename" => "M2,11 L11,2 14,5 5,14 2,14 Z", "up" => "M8,14 V2 M3,7 L8,2 13,7",
            "down" => "M8,2 V14 M3,9 L8,14 13,9", "delete" => "M2,4 H14 M5,4 V2 H11 V4 M4,4 L5,14 H11 L12,4 M7,6 V12 M9,6 V12",
            _ => "M3,3 H13 V13 H3 Z" };
        return new System.Windows.Shapes.Path { Data=System.Windows.Media.Geometry.Parse(data), Stroke=color, StrokeThickness=1.35, Width=14, Height=14, Stretch=Stretch.Uniform, VerticalAlignment=VerticalAlignment.Center };
    }
    private void InitializeMissionUi()
    {
        if (_missionUiReady) return;
        var dictionary = new ResourceDictionary { Source = new Uri($"pack://application:,,,/{typeof(MainWindow).Assembly.GetName().Name};component/Themes/MissionTree.xaml", UriKind.Absolute) };
        Resources.MergedDictionaries.Add(dictionary);
        _missionUiReady=true;
        MissionTree.Background=UiBrush("#16191F"); MissionTree.BorderThickness=new Thickness(0);
        MissionTree.Foreground=Brushes.White;
        MissionTree.ContextMenu=BuildMissionMenu(null);
        MissionTree.PreviewMouseRightButtonDown += (_,e)=> { if(TreeNodeAt(e.OriginalSource as DependencyObject) is TreeViewItem n) {n.IsSelected=true;n.Focus();} };
        MissionTree.SelectedItemChanged += (_,_)=> { if(!_rebuildingTree) RefreshTreeIcons(); };
        MissionTree.PreviewMouseLeftButtonDown += (_,e)=> { _treeDragStart=e.GetPosition(MissionTree); _treeDragNode=TreeNodeAt(e.OriginalSource as DependencyObject); };
        MissionTree.PreviewMouseMove += (_,e)=> {
            if(e.LeftButton!=MouseButtonState.Pressed || _treeDragNode?.Tag is not MissionTask task) return;
            var p=e.GetPosition(MissionTree); if(Math.Abs(p.X-_treeDragStart.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(p.Y-_treeDragStart.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            _treeDragNode=null; DragDrop.DoDragDrop(MissionTree,new DataObject(typeof(MissionTask),task),DragDropEffects.Move);
        };
        MissionTree.AllowDrop=true;
        MissionTree.DragOver += (_,e)=> {e.Effects=e.Data.GetDataPresent(typeof(MissionTask)) && (TreeNodeAt(e.OriginalSource as DependencyObject)?.Tag is Mission or MissionTask) ? DragDropEffects.Move:DragDropEffects.None;e.Handled=true;};
        MissionTree.Drop += (_,e)=> {
            if(e.Data.GetData(typeof(MissionTask)) is not MissionTask task || TreeNodeAt(e.OriginalSource as DependencyObject) is not TreeViewItem target)return;
            var dest=Owner(target.Tag); if(dest==null || ReferenceEquals(target.Tag,task))return;
            var index=target.Tag is MissionTask other ? dest.Tasks.IndexOf(other)+(e.GetPosition(target).Y>target.ActualHeight/2?1:0):dest.Tasks.Count;
            TransferTask(task,dest,index);e.Handled=true;
        };
        MissionTree.MouseDoubleClick += (_,e)=> {if(TreeNodeAt(e.OriginalSource as DependencyObject)?.Tag is MissionTask t){FrameObject(t);e.Handled=true;}};
        PreviewKeyDown += MissionDeleteKeyDown;
        MissionTree.PreviewKeyDown += (_,e)=> {
            if(_document==null)return; var obj=(MissionTree.SelectedItem as TreeViewItem)?.Tag;
            if(e.Key==Key.F2){RenameObject(obj);e.Handled=true;}
            else if(e.Key==Key.D && Keyboard.Modifiers==ModifierKeys.Control){DuplicateObject(obj);e.Handled=true;}
        };
    }
    private void MissionDeleteKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Delete || Keyboard.Modifiers != ModifierKeys.None || _document == null)
            return;
        // Never delete a mission while editing a property or using a menu.
        for (var d = Keyboard.FocusedElement as DependencyObject; d != null;
             d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is TextBoxBase or PasswordBox or ComboBox or ComboBoxItem or MenuItem or System.Windows.Controls.ContextMenu || ReferenceEquals(d, PropertiesHost))
                return;
        }
        if (_drag != null || _roadDrag != null || _roadCreateMission != null || _panStart != null)
            return;
        var obj = (MissionTree.SelectedItem as TreeViewItem)?.Tag;
        if (obj is not (Mission or MissionTask or RoadGuidance) || Owner(obj) == null)
            return;
        e.Handled = true;
        if (!e.IsRepeat) DeleteObject(obj);
    }
    private static TreeViewItem? TreeNodeAt(DependencyObject? d)
    {
        while(d!=null){if(d is TreeViewItem n)return n; d=d is Visual or System.Windows.Media.Media3D.Visual3D?VisualTreeHelper.GetParent(d):LogicalTreeHelper.GetParent(d);}return null;
    }
    private new Mission? Owner(object? obj) => obj as Mission ?? _document?.Missions.FirstOrDefault(m=>obj is MissionTask t && m.Tasks.Contains(t) || ReferenceEquals(m.Road,obj) && obj!=null);
    private IEnumerable<TreeViewItem> TreeNodes() => MissionTree.Items.OfType<TreeViewItem>().SelectMany(n=>new[]{n}.Concat(n.Items.OfType<TreeViewItem>()));
    private void SetNodeHeader(TreeViewItem node)
    {
        var (label,icon,color)=node.Tag switch {
            Mission m => ($"{m.Title}","folder",MapAccent),
            MissionTask t => (t.Name,t.Geometry switch {GeometryKind.Circle=>"circle",GeometryKind.Rectangle=>"square",_=>"global"},node.IsSelected?MapAccent:t.Geometry==GeometryKind.None?UiBrush("#81B9D9"):MapTask),
            _ => ("Road guidance","road",UiBrush("#83B99A")) };
        var panel=new StackPanel{Orientation=Orientation.Horizontal}; panel.Children.Add(MissionIcon(icon,color));
        panel.Children.Add(new TextBlock{Text=label,Foreground=Brushes.White,Margin=new Thickness(7,0,0,0),VerticalAlignment=VerticalAlignment.Center});node.Header=panel;
    }
    private void RefreshTreeIcons(){foreach(var n in TreeNodes())SetNodeHeader(n);}
    private TreeViewItem MakeNode(object obj)
    {
        var n=new TreeViewItem{Tag=obj,Style=(Style)FindResource("MissionNodeStyle")};SetNodeHeader(n);n.ContextMenu=BuildMissionMenu(obj);return n;
    }
    private void RebuildMissionTree(object? select=null,bool initial=false)
    {
        if(_document==null)return;
        var expanded=MissionTree.Items.OfType<TreeViewItem>().Where(n=>n.IsExpanded).Select(n=>n.Tag).ToHashSet();
        var previous=MissionTree.Items.OfType<TreeViewItem>().Select(n=>n.Tag).ToHashSet();
        _rebuildingTree=true;
        try{
            MissionTree.Items.Clear();
            foreach(var m in _document.Missions){var n=MakeNode(m);n.IsExpanded=initial||!previous.Contains(m)||expanded.Contains(m)||ReferenceEquals(Owner(select),m);foreach(var t in m.Tasks)n.Items.Add(MakeNode(t));if(m.Road!=null)n.Items.Add(MakeNode(m.Road));MissionTree.Items.Add(n);}
            var selected=TreeNodes().FirstOrDefault(n=>ReferenceEquals(n.Tag,select));if(selected!=null){selected.IsSelected=true;selected.BringIntoView();}
        }finally{_rebuildingTree=false;}
        _selectedMapObject=select;RefreshTreeIcons();ShowProperties(select);DrawMap();
    }
    private ContextMenu BuildMissionMenu(object? obj)
    {
        var menu=new ContextMenu{Style=(Style)FindResource("MissionMenuStyle")};
        void Add(string text,string icon,Action action,string shortcut="",bool destructive=false){var color=destructive?UiBrush("#E77B7B"):Brushes.White;var item=new MenuItem{Header=text,Icon=MissionIcon(icon,color),InputGestureText=shortcut,Foreground=color,Style=(Style)FindResource("MissionMenuItemStyle")};item.Click+=(_,_)=>{if(_document!=null)action();};menu.Items.Add(item);}
        Add("Add Mission","plus",AddMission);
        if(obj is Mission or MissionTask){Add("Add Task","plus",()=>AddTask(Owner(obj)));Add("Duplicate","copy",()=>DuplicateObject(obj),"Ctrl+D");Add("Rename","rename",()=>RenameObject(obj),"F2");Add("Move Up","up",()=>MoveObject(obj,-1));Add("Move Down","down",()=>MoveObject(obj,1));if(obj is MissionTask task)Add("Move to Mission","folder",()=>ChooseDestination(task));Add("Frame on Map","global",()=>FrameObject(obj));menu.Items.Add(new Separator());Add("Delete","delete",()=>DeleteObject(obj),"Del",true);}
        if(obj is Mission mission){Add(mission.Road==null?"Add Road Guidance":"Edit Road Guidance","road",()=>BeginRoad(mission));}
        if(obj is RoadGuidance road){Add("Edit Road Guidance","road",()=>{SetTool(MapTool.Road);SelectRoadNode(road);});Add("Remove Road Guidance","delete",()=>RemoveRoad(road),"Del",true);}
        return menu;
    }
    private void InitTaskIds()
    {
        _nextTaskId=0; if(_document==null)return;
        foreach(var id in _document.Operations.Select(o=>Editor.Core.Serialization.TomlValues.Text(o.Raw,"id")).Concat(_document.Missions.SelectMany(m=>m.Tasks).Select(t=>t.Id)))
            if(id.StartsWith("task:",StringComparison.Ordinal)&&long.TryParse(id[5..],out long n)&&n>=_nextTaskId&&n<long.MaxValue)_nextTaskId=n+1;
    }
    private string NextTaskId(){if(_nextTaskId==long.MaxValue)throw new InvalidOperationException("Task ID range exhausted");return $"task:{_nextTaskId++}";}
    private void StructureChanged(object? select)
    {
        if(_document==null)return;FinishRoadDrag(true);CancelRoadCreation();_document.ReindexMissions();_propertiesDirty=true;RecordHistory();RebuildMissionTree(select);StatusText.Text=$"Modified in memory | {_document.Missions.Count} missions | {_document.Missions.Sum(m=>m.Tasks.Count)} tasks | Ctrl+S to save";
    }
    private void NewMission_Click(object sender, RoutedEventArgs e)
    {
        if (_document == null) return;
        AddMission();
    }
    private void NewTask_Click(object sender, RoutedEventArgs e)
    {
        if (_document == null) return;
        var mission = Owner((MissionTree.SelectedItem as TreeViewItem)?.Tag);
        if (mission == null)
        {
            ShowSaveDialog("Select a mission or one of its tasks first.",
                "Add task", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        AddTask(mission);
    }
    private void AddMission(){if(_document==null)return;var m=new Mission();m.Properties["title"]=$"Mission {_document.Missions.Count+1}";m.Properties["brief"]="";m.Properties["done"]="";m.Properties["tracked"]=true;_document.Missions.Add(m);StructureChanged(m);}
    private Point VisibleMapCenter()
    {
        double size=_document!.MapSize,scale=Math.Min(MapCanvas.ActualWidth-48,MapCanvas.ActualHeight-48)/size*_zoom;
        if(!double.IsFinite(scale)||scale<=0)return new Point(size/2,size/2);
        return new Point(Math.Clamp(size/2-_pan.X/scale,0,size),Math.Clamp(size/2-_pan.Y/scale,0,size));
    }
    private void AddTask(Mission? m)
    {
        if(m==null)return;
        var choices=TaskRegistry.All.OrderBy(t=>t.Geometry).ThenBy(t=>t.Kind).ToList();
        var d=ChooseItem("Add task",choices.Select(t=>$"{t.Geometry}  ·  {t.Kind} — {t.DefaultName}").ToArray());if(d<0)return;
        var def=choices[d];var p=TaskDefaults.Create(def.Kind);p["tool"]="task_add";p["kind"]=def.Kind;p["id"]=NextTaskId();p["name"]=def.DefaultName;
        if(def.Geometry is GeometryKind.Rectangle or GeometryKind.Circle){var center=VisibleMapCenter();p["x"]=center.X;p["z"]=center.Y;}
        var task=new MissionTask{Properties=p};m.Tasks.Add(task);StructureChanged(task);
    }
    private static object CopyValue(object value)
    {
        if(value is TomlTable t){var c=new TomlTable();foreach(var kv in t)c[kv.Key]=CopyValue(kv.Value);return c;}
        if(value is TomlArray a){var c=new TomlArray();foreach(var v in a)c.Add(CopyValue(v!));return c;}return value;
    }
    private MissionTask CloneTask(MissionTask t){var p=(TomlTable)CopyValue(t.Properties);p["id"]=NextTaskId();return new MissionTask{Properties=p};}
    private void DuplicateObject(object? obj)
    {
        if(_document==null)return;
        if(obj is Mission m){var copy=new Mission();foreach(var kv in m.Properties)copy.Properties[kv.Key]=CopyValue(kv.Value);copy.Properties["title"]=m.Title+" (copy)";foreach(var child in m.Tasks)copy.Tasks.Add(CloneTask(child));_document.InsertMissionCopy(m,copy);StructureChanged(copy);}
        else if(obj is MissionTask t && Owner(t) is Mission owner){var copy=CloneTask(t);copy.Properties["name"]=t.Name+" (copy)";owner.Tasks.Insert(owner.Tasks.IndexOf(t)+1,copy);StructureChanged(copy);}
    }
    private void DeleteObject(object? obj)
    {
        if(obj is RoadGuidance road){RemoveRoad(road);return;}
        if(_document==null||obj is not (Mission or MissionTask))return;
        string name=obj is Mission m?$"{m.Title} and its {m.Tasks.Count} tasks":((MissionTask)obj).Name;
        if(ShowSaveDialog($"Delete {name}?","Delete",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
        var owner=Owner(obj);if(obj is Mission mission){_document.Missions.Remove(mission);StructureChanged(_document.Missions.FirstOrDefault());}else if(owner!=null){owner.Tasks.Remove((MissionTask)obj);StructureChanged(owner);}
    }
    private void MoveObject(object obj,int delta)
    {
        if(_document==null)return;
        if(obj is Mission m){var list=_document.Missions;int i=list.IndexOf(m),j=i+delta;if(i<0||j<0||j>=list.Count)return;(list[i],list[j])=(list[j],list[i]);}
        else if(obj is MissionTask t && Owner(t) is Mission owner){var list=owner.Tasks;int i=list.IndexOf(t),j=i+delta;if(i<0||j<0||j>=list.Count)return;(list[i],list[j])=(list[j],list[i]);}else return;
        StructureChanged(obj);
    }
    private void TransferTask(MissionTask t,Mission dest,int index)
    {
        var source=Owner(t);if(source==null)return;int old=source.Tasks.IndexOf(t);if(ReferenceEquals(source,dest)&&old<index)index--;source.Tasks.RemoveAt(old);dest.Tasks.Insert(Math.Clamp(index,0,dest.Tasks.Count),t);StructureChanged(t);
    }
    private void ChooseDestination(MissionTask t){if(_document==null)return;var ms=_document.Missions.Where(m=>!ReferenceEquals(m,Owner(t))).ToArray();if(ms.Length==0)return;int i=ChooseItem("Move to mission",ms.Select(m=>$"{m.Index}: {m.Title}").ToArray());if(i>=0)TransferTask(t,ms[i],ms[i].Tasks.Count);}
    private void RenameObject(object? obj)
    {
        if(obj is not (Mission or MissionTask))return;
        var input=new TextBox{Text=obj is Mission m?m.Title:((MissionTask)obj).Name,Margin=new Thickness(12),MinHeight=30};
        var w=DialogWindow("Rename",input);w.Loaded+=(_,_)=>{input.Focus();input.SelectAll();};if(w.ShowDialog()!=true)return;
        if(obj is Mission mission)mission.Properties["title"]=input.Text;else ((MissionTask)obj).Properties["name"]=input.Text;StructureChanged(obj);
    }
    private Window DialogWindow(string title,FrameworkElement content)
    {
        var w = new Window { Title = title, Owner = this, Width = 440,
            SizeToContent = SizeToContent.Height, MaxHeight = Math.Min(650, SystemParameters.WorkArea.Height - 32),
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.Transparent,
            Foreground = Brushes.White, ShowInTaskbar = false, WindowStyle = WindowStyle.None,
            AllowsTransparency = true, ResizeMode = ResizeMode.NoResize };
        var panel = new DockPanel();
        var root = new Border { Background = UiBrush("#20252D"), BorderBrush = UiBrush("#434A54"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Child = panel };
        var heading = new DockPanel { Margin = new Thickness(8,4,8,8) };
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
        close.Click += (_,_) => w.Close(); DockPanel.SetDock(close, Dock.Right); heading.Children.Add(close);
        var label = new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        label.MouseLeftButtonDown += (_,e) => { if (e.ButtonState == MouseButtonState.Pressed) w.DragMove(); };
        heading.Children.Add(label); DockPanel.SetDock(heading, Dock.Top); panel.Children.Add(heading);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(8) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 80 };
        if (TryFindResource("AccentButton") is Style accent) ok.Style = accent;
        ok.Click += (_,_) => w.DialogResult = true; buttons.Children.Add(ok);
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 });
        panel.Children.Add(buttons); panel.Children.Add(content); w.Content = root; return w;
    }
    private int ChooseItem(string title,string[] items){var list=new ListBox{ItemsSource=items,SelectedIndex=0,MaxHeight=470,MinHeight=120,Margin=new Thickness(12),Background=UiBrush("#16191F"),Foreground=Brushes.White};var w=DialogWindow(title,list);list.MouseDoubleClick+=(_,_)=>{if(list.SelectedIndex>=0)w.DialogResult=true;};return w.ShowDialog()==true?list.SelectedIndex:-1;}
    private void FrameObject(object obj)
    {
        if(_document==null)return;var tasks=obj is Mission m?m.Tasks:obj is MissionTask single?new List<MissionTask>{single}:new List<MissionTask>();var spatial=tasks.Where(t=>t.Geometry is GeometryKind.Rectangle or GeometryKind.Circle).ToArray();if(spatial.Length==0)return;
        var bounds=Rect.Empty;foreach(var t in spatial){var p=t.Properties;double radius=t.Geometry==GeometryKind.Circle?N(p,"radius",1):Math.Sqrt(Math.Pow(N(p,"sx",1),2)+Math.Pow(N(p,"sz",1),2))/2;double x=N(p,"x"),z=N(p,"z");if(double.IsFinite(radius)&&radius>0&&double.IsFinite(x)&&double.IsFinite(z))bounds.Union(new Rect(x-radius,z-radius,2*radius,2*radius));}if(bounds.IsEmpty)return;
        double size=_document.MapSize,fit=Math.Min(MapCanvas.ActualWidth-48,MapCanvas.ActualHeight-48)/size;if(!double.IsFinite(fit)||fit<=0)return;
        _zoom=Math.Clamp(Math.Min((MapCanvas.ActualWidth-100)/Math.Max(bounds.Width,1),(MapCanvas.ActualHeight-100)/Math.Max(bounds.Height,1))/fit,.2,100);_pan=new Vector((size/2-bounds.X-bounds.Width/2)*fit*_zoom,(size/2-bounds.Y-bounds.Height/2)*fit*_zoom);DrawMap();
    }
}
