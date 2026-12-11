using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Editor.Core.Models;
using Tomlyn.Model;

namespace Editor.App;
public partial class MainWindow
{
    private static readonly Brush RoadGreen = UiBrush("#8DDBB2");
    private Mission? _roadCreateMission;
    private Point? _roadFirst, _roadHover;
    private Line? _roadPreviewLine;
    private sealed record RoadHandle(RoadGuidance Road, string Key);
    private sealed record RoadDrag(RoadGuidance Road, string Key, Point Start, Point A, Point B, double Width, Point Origin, double Scale, object? Original, bool Existed, bool Dirty, string Status);
    private RoadDrag? _roadDrag;
    private readonly Dictionary<string,TextBox> _roadInputs = new();
    private void RoadTool_Click(object sender,RoutedEventArgs e) => ActivateRoadTool();
    private void ActivateRoadTool()
    {
        SetTool(MapTool.Road);
        if(_document==null)return;
        var mission=Owner(_selectedMapObject);
        if(mission==null){StatusText.Text="Road: select a mission first";return;}
        if(mission.Road is RoadGuidance road) SelectRoadNode(road);
        else BeginRoad(mission);
    }
    private void BeginRoad(Mission mission)
    {
        if(_document==null || !_document.Missions.Contains(mission))return;
        SetTool(MapTool.Road);
        if(mission.Road is RoadGuidance road){SelectRoadNode(road);return;}
        _roadCreateMission=mission;_roadFirst=null;_roadHover=null;
        StatusText.Text="Road: click FROM inside the map";
        DrawMap();
    }
    private void SelectRoadNode(RoadGuidance road)
    {
        var node=TreeNodes().FirstOrDefault(n=>ReferenceEquals(n.Tag,road));
        if(node==null)return;
        var parent=MissionTree.Items.OfType<TreeViewItem>().FirstOrDefault(n=>ReferenceEquals(n.Tag,Owner(road)));
        if(parent!=null)parent.IsExpanded=true;
        node.IsSelected=true;node.BringIntoView();
    }
    private static TomlArray RoadPair(Point p) => new TomlArray { p.X,p.Y };
    private bool RoadView(out Point origin,out double scale)
    {
        origin=new Point();scale=0;
        if(_document==null || _document.MapSize<=0)return false;
        var size=_document.MapSize;
        scale=Math.Min(MapCanvas.ActualWidth-48,MapCanvas.ActualHeight-48)/size*_zoom;
        if(!double.IsFinite(scale)||scale<=0)return false;
        origin=new Point((MapCanvas.ActualWidth-size*scale)/2+_pan.X,(MapCanvas.ActualHeight-size*scale)/2+_pan.Y);
        return true;
    }
    private static Point RoadWorld(Point p,Point origin,double scale)=>new((p.X-origin.X)/scale,(p.Y-origin.Y)/scale);
    private Point RoadPlacement(Point p)
    {
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))p=new Point(Snap(p.X,_preferences.MoveStep),Snap(p.Y,_preferences.MoveStep));
        return new Point(Math.Clamp(p.X,0,_document!.MapSize),Math.Clamp(p.Y,0,_document.MapSize));
    }
    private void RoadPlacementMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_roadCreateMission == null || _tool != MapTool.Road ||
            e.ChangedButton != MouseButton.Left || !MapCanvas.IsMouseOver) return;
        // Intercept before the Canvas or any child receives the click.
        var p = e.GetPosition(MapCanvas);
        e.Handled = true;
        _panStart = null;
        if (MapCanvas.IsMouseCaptured) MapCanvas.ReleaseMouseCapture();
        RoadMouseDown(e, p, null);
    }
    private bool RoadMouseDown(MouseButtonEventArgs e,Point p,object? tag)
    {
        if(_tool!=MapTool.Road)return false;
        if(!RoadView(out var origin,out var scale))return false;
        var world=RoadWorld(p,origin,scale);
        if(_roadCreateMission is Mission mission)
        {
            if(!_document!.Missions.Contains(mission)||mission.Road!=null){CancelRoadCreation();return false;}
            if(world.X<0||world.Y<0||world.X>_document.MapSize||world.Y>_document.MapSize){StatusText.Text="Road: click inside map bounds";e.Handled=true;return true;}
            world=RoadPlacement(world);
            if(_roadFirst is not Point a){_roadFirst=world;_roadHover=world;StatusText.Text=$"Road: FROM ({world.X:F2}, {world.Y:F2}); click TO";DrawMap();}
            else if((world-a).Length>=.1)
            {
                var t=new TomlTable { ["tool"]="mission_set",["kind"]="road",["mission"]=(long)mission.Index,["from"]=RoadPair(a),["to"]=RoadPair(world),["width"]=8.0,["window"]=20.0,["from_reach"]=10.0,["to_reach"]=10.0 };
                var road=new RoadGuidance(t);_document.SetRoad(mission,road);CancelRoadCreation();StructureChanged(road);
                StatusText.Text=$"Road created | FROM ({a.X:F2}, {a.Y:F2}) | TO ({world.X:F2}, {world.Y:F2}) | Modified in memory";
            }
            else StatusText.Text="Road: TO must be at least 0.1 m from FROM";
            e.Handled=true;return true;
        }
        if(tag is RoadHandle handle)
        {
            var road=handle.Road;SelectRoadNode(road);
            if(Pair(road.Properties,"from",out var a)&&Pair(road.Properties,"to",out var b))
            {
                bool exists=road.Properties.TryGetValue(handle.Key,out var value);
                _history.EndGroup();
                _roadDrag=new RoadDrag(road,handle.Key,world,a,b,Math.Max(.1,N(road.Properties,"width",8)),origin,scale,value,exists,_propertiesDirty,StatusText.Text);
                if(!MapCanvas.CaptureMouse())_roadDrag=null;
            }
            e.Handled=true;return true;
        }
        if(tag is RoadGuidance r){SelectRoadNode(r);e.Handled=true;return true;}
        return false;
    }
    private bool RoadMouseMove(MouseEventArgs e)
    {
        var p=e.GetPosition(MapCanvas);
        if(_roadDrag is RoadDrag d)
        {
            if(e.LeftButton!=MouseButtonState.Pressed){FinishRoadDrag(false);return true;}
            var world=RoadWorld(p,d.Origin,d.Scale);var delta=world-d.Start;
            bool snap=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if(d.Key=="width")
            {
                var direction=d.B-d.A;if(direction.Length<.001)return true;
                direction.Normalize();var normal=new Vector(-direction.Y,direction.X);
                double width=d.Width+2*Vector.Multiply(delta,normal);
                d.Road.Properties["width"]=Math.Max(.1,snap?Snap(width,_preferences.ResizeStep):width);
            }
            else
            {
                var original=d.Key=="from"?d.A:d.B;var next=original+delta;
                if(snap)next=new Point(Snap(next.X,_preferences.MoveStep),Snap(next.Y,_preferences.MoveStep));
                d.Road.Properties[d.Key]=RoadPair(next);
            }
            SyncRoadInputs(d.Road);PropertyChanged(d.Road);e.Handled=true;return true;
        }
        if(_roadCreateMission!=null && _roadFirst!=null && RoadView(out var origin,out var scale))
        {
            _roadHover=RoadPlacement(RoadWorld(p,origin,scale));
            // Do not destroy the hit-test target under the pointer on every move.
            if(_roadPreviewLine is Line line)
            {
                line.X2=origin.X+_roadHover.Value.X*scale;
                line.Y2=origin.Y+_roadHover.Value.Y*scale;
            }
            e.Handled=true;
            return true;
        }
        return false;
    }
    private void CancelRoadCreation(){_roadCreateMission=null;_roadFirst=null;_roadHover=null;_roadPreviewLine=null;}
    private void FinishRoadDrag(bool cancel)
    {
        if(_roadDrag is not RoadDrag d)return;
        _roadDrag=null;
        if(cancel){if(d.Existed)d.Road.Properties[d.Key]=d.Original!;else d.Road.Properties.Remove(d.Key);_propertiesDirty=d.Dirty;StatusText.Text=d.Status;SyncRoadInputs(d.Road);DrawMap();}
        RecordHistory();
        if(MapCanvas.IsMouseCaptured)MapCanvas.ReleaseMouseCapture();
    }
    private void RemoveRoad(RoadGuidance road)
    {
        var mission=Owner(road);if(_document==null||mission==null)return;
        if(ShowSaveDialog("Remove road guidance?","Road guidance",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
        FinishRoadDrag(true);CancelRoadCreation();_document.SetRoad(mission,null);StructureChanged(mission);
    }
    private void RoadEndpointFields(RoadGuidance road,string key)
    {
        for(int i=0;i<2;i++)
        {
            int axis=i;string id=key+(axis==0?"_x":"_z");
            PropertiesHost.Children.Add(new TextBlock{Text=$"{key.ToUpperInvariant()} {(axis==0?"X":"Z")} (m)",Foreground=Brushes.White,Margin=new Thickness(0,8,0,4)});
            bool valid=Pair(road.Properties,key,out var point);
            var input=new TextBox{Text=valid?(axis==0?point.X:point.Y).ToString("G10",Inv):"",MinHeight=30,Margin=new Thickness(0,0,0,4)};
            _roadInputs[id]=input;PropertiesHost.Children.Add(input);
            input.LostKeyboardFocus+=(_,_)=>_history.EndGroup();
            input.TextChanged+=(_,_)=>{
                if(_syncGeometryInputs)return;
                if(!double.TryParse(input.Text.Trim().Replace(',','.'),NumberStyles.Float,Inv,out var number)||!double.IsFinite(number)){input.BorderBrush=Brushes.IndianRed;return;}
                Pair(road.Properties,key,out var current);
                road.Properties[key]=RoadPair(axis==0?new Point(number,current.Y):new Point(current.X,number));input.ClearValue(Control.BorderBrushProperty);PropertyChanged(road, input);
            };
        }
    }
    private void SyncRoadInputs(RoadGuidance road)
    {
        if(!ReferenceEquals(_selectedMapObject,road))return;
        _syncGeometryInputs=true;
        try{foreach(var (key,input) in _roadInputs){if(key=="width")input.Text=N(road.Properties,key,8).ToString("G10",Inv);else if(Pair(road.Properties,key.StartsWith("from")?"from":"to",out var p))input.Text=(key.EndsWith("_x")?p.X:p.Y).ToString("G10",Inv);else input.Text="";input.ClearValue(Control.BorderBrushProperty);input.ToolTip=null;}}
        finally{_syncGeometryInputs=false;}
    }
    private void DrawRoad(RoadGuidance road,double scale,Point origin,bool handles)
    {
        if(!Pair(road.Properties,"from",out var a)||!Pair(road.Properties,"to",out var b))return;
        Point Screen(Point p)=>new(origin.X+p.X*scale,origin.Y+p.Y*scale);
        var A=Screen(a);var B=Screen(b);var direction=B-A;double length=direction.Length;
        var stroke=ReferenceEquals(_selectedMapObject,road)?MapAccent:RoadGreen;
        double width=Math.Max(.1,N(road.Properties,"width",8))*scale;
        void AddLine(Point p,Point q,Brush color,double thickness,bool dashed=false,object? tag=null){var line=new Line{X1=p.X,Y1=p.Y,X2=q.X,Y2=q.Y,Stroke=color,StrokeThickness=thickness,IsHitTestVisible=tag!=null,Tag=tag};if(dashed)line.StrokeDashArray=new DoubleCollection{4,3};MapCanvas.Children.Add(line);}
        void Mark(Point p,string key,Brush brush){var el=new Rectangle{Width=11,Height=11,Fill=brush,Stroke=Brushes.Black,StrokeThickness=1,Tag=new RoadHandle(road,key),Cursor=Cursors.SizeAll,ToolTip=key};Canvas.SetLeft(el,p.X-5.5);Canvas.SetTop(el,p.Y-5.5);MapCanvas.Children.Add(el);}
        void Reach(Point p,string key){double r=N(road.Properties,key)*scale;if(r<=0||!double.IsFinite(r))return;var el=new Ellipse{Width=2*r,Height=2*r,Stroke=RoadGreen,StrokeDashArray=new DoubleCollection{4,3},Fill=new SolidColorBrush(Color.FromArgb(16,141,219,178)),IsHitTestVisible=false};Canvas.SetLeft(el,p.X-r);Canvas.SetTop(el,p.Y-r);MapCanvas.Children.Add(el);}
        void Text(Point p,string text){var el=new TextBlock{Text=text,Foreground=Brushes.White,Background=UiBrush("#101419"),FontSize=11,IsHitTestVisible=false};Canvas.SetLeft(el,p.X+7);Canvas.SetTop(el,p.Y+7);MapCanvas.Children.Add(el);}
        if(handles){if(length>.001){direction.Normalize();var normal=new Vector(-direction.Y,direction.X);Mark(A+direction*(length/2)+normal*(width/2),"width",MapAccent);}Mark(A,"from",RoadGreen);Mark(B,"to",MapAccent);return;}
        Reach(A,"from_reach");Reach(B,"to_reach");
        AddLine(A,B,new SolidColorBrush(Color.FromArgb(65,141,219,178)),width,false,road);
        if(length>.001){direction.Normalize();var normal=new Vector(-direction.Y,direction.X);var side=normal*(width/2);AddLine(A+side,B+side,stroke,1,true);AddLine(A-side,B-side,stroke,1,true);var mid=A+direction*(length/2);AddLine(mid-direction*10+normal*5,mid,stroke,2);AddLine(mid-direction*10-normal*5,mid,stroke,2);}
        AddLine(A,B,Brushes.Transparent,8,false,road);AddLine(A,B,stroke,1.5);Text(A,"FROM");Text(B,"TO");
    }
    private void DrawRoadCreation(double scale,Point origin)
    {
        if(_roadFirst is not Point a)return;var b=_roadHover??a;
        var A=new Point(origin.X+a.X*scale,origin.Y+a.Y*scale);var B=new Point(origin.X+b.X*scale,origin.Y+b.Y*scale);
        _roadPreviewLine=new Line{X1=A.X,Y1=A.Y,X2=B.X,Y2=B.Y,Stroke=RoadGreen,StrokeThickness=2,StrokeDashArray=new DoubleCollection{4,3},IsHitTestVisible=false};
        MapCanvas.Children.Add(_roadPreviewLine);
        var dot=new Ellipse{Width=10,Height=10,Fill=RoadGreen,IsHitTestVisible=false};Canvas.SetLeft(dot,A.X-5);Canvas.SetTop(dot,A.Y-5);MapCanvas.Children.Add(dot);
    }
}
