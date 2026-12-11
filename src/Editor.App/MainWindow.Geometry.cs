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

namespace Editor.App;

public partial class MainWindow
{
    private enum MapTool { Select, Move, Resize, Rotate, Road }
    private MapTool _tool = MapTool.Select;
    private static readonly HashSet<string> GeometryKeys = new() { "x", "z", "sx", "sz", "radius", "yaw_deg" };
    private readonly Dictionary<string, TextBox> _geometryInputs = new();
    private bool _syncGeometryInputs;
    private sealed record Handle(MissionTask Task, int X, int Z);
    private sealed record Drag(MissionTask Task, MapTool Tool, Point Start, Point Center, double Sx, double Sz, double Radius, double Yaw, int Hx, int Hz, double Scale, Point Origin, Dictionary<string,object?> Original, bool Dirty, string Status);
    private Drag? _drag;
    private const double MinSize = .1;

    private void SelectTool_Click(object sender, RoutedEventArgs e) => SetTool(MapTool.Select);
    private void MoveTool_Click(object sender, RoutedEventArgs e) => SetTool(MapTool.Move);
    private void ResizeTool_Click(object sender, RoutedEventArgs e) => SetTool(MapTool.Resize);
    private void RotateTool_Click(object sender, RoutedEventArgs e) => SetTool(MapTool.Rotate);
    private void SetTool(MapTool tool)
    {
        FinishTransform(true); FinishRoadDrag(true); CancelRoadCreation();
        _tool=tool;
        foreach (var (name, value) in new[]{("SelectToolButton",MapTool.Select),("MoveToolButton",MapTool.Move),("ResizeToolButton",MapTool.Resize),("RotateToolButton",MapTool.Rotate),("RoadToolButton",MapTool.Road)})
            if (FindName(name) is Button button)
            {
                if (TryFindResource(value==tool?"AccentButton":"BaseButtonStyle") is Style style) button.Style=style;
            }
        DrawMap();
    }
    private void GeometryKeyDown(object sender, KeyEventArgs e)
    {
        if(e.Key==Key.Escape && (_roadDrag!=null || _roadCreateMission!=null)){FinishRoadDrag(true);CancelRoadCreation();DrawMap();e.Handled=true;return;}
        if(e.Key==Key.Escape && _drag!=null){ FinishTransform(true); e.Handled=true; return; }
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return;
        if (Keyboard.FocusedElement is TextBoxBase or PasswordBox or ComboBox) return;
        switch(e.Key){case Key.Q:SetTool(MapTool.Select);break;case Key.W:SetTool(MapTool.Move);break;case Key.E:SetTool(MapTool.Rotate);break;case Key.R:SetTool(MapTool.Resize);break;case Key.T:ActivateRoadTool();break;case Key.F:FitMap();break;default:return;}
        e.Handled=true;
    }
    private static Vector RotateVector(Vector v,double degrees)
    {
        double a=degrees*Math.PI/180, c=Math.Cos(a), s=Math.Sin(a);
        return new Vector(c*v.X-s*v.Y,s*v.X+c*v.Y);
    }
    private static double Snap(double v,double step) => Math.Round(v/step, MidpointRounding.AwayFromZero)*step;
    private void GeometryMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_document is null || _drag!=null) return;
        var p=e.GetPosition(MapCanvas);
        var tag=(e.OriginalSource as FrameworkElement)?.Tag;
        if(RoadMouseDown(e,p,tag))return;
        if(tag is RoadGuidance road){SelectRoadNode(road);e.Handled=true;return;}
        var handle=tag as Handle;
        var task=handle?.Task ?? tag as MissionTask;
        if(task==null){_panStart=p;MapCanvas.CaptureMouse();e.Handled=true;return;}
        SelectTreeTask(task);
        bool circle=task.Geometry==GeometryKind.Circle;
        if(_tool is MapTool.Select or MapTool.Road || (_tool==MapTool.Resize && handle==null) || (_tool==MapTool.Rotate && circle)){e.Handled=true;return;}
        var t=task.Properties; var size=_document.MapSize;
        double scale=Math.Min(MapCanvas.ActualWidth-48,MapCanvas.ActualHeight-48)/size*_zoom;
        if(!double.IsFinite(scale)||scale<=0)return;
        var origin=new Point((MapCanvas.ActualWidth-size*scale)/2+_pan.X,(MapCanvas.ActualHeight-size*scale)/2+_pan.Y);
        var center=new Point(N(t,"x"),N(t,"z"));
        var start=new Point((p.X-origin.X)/scale,(p.Y-origin.Y)/scale);
        if(_tool==MapTool.Rotate && (start-center).Length<1/scale){e.Handled=true;return;}
        var original=GeometryKeys.Where(t.ContainsKey).ToDictionary(k=>k,k=>(object?)t[k]);
        _history.EndGroup();
        _drag=new Drag(task,_tool,start,center,N(t,"sx"),N(t,"sz"),N(t,"radius"),N(t,"yaw_deg"),handle?.X??0,handle?.Z??0,scale,origin,original,_propertiesDirty,StatusText.Text);
        if(!MapCanvas.CaptureMouse()) _drag=null;
        e.Handled=true;
    }
    private void GeometryMouseMove(object sender, MouseEventArgs e)
    {
        if(RoadMouseMove(e))return;
        if(e.LeftButton!=MouseButtonState.Pressed){FinishTransform(false);_panStart=null;return;}
        var p=e.GetPosition(MapCanvas);
        if(_drag is not Drag d){if(_panStart is Point start){_pan+=p-start;_panStart=p;DrawMap();}return;}
        var w=new Point((p.X-d.Origin.X)/d.Scale,(p.Y-d.Origin.Y)/d.Scale);
        var delta=w-d.Start;
        bool snap=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        var t=d.Task.Properties;
        switch(d.Tool)
        {
            case MapTool.Move:
                t["x"]=d.Center.X+(snap?Snap(delta.X,_preferences.MoveStep):delta.X);
                t["z"]=d.Center.Y+(snap?Snap(delta.Y,_preferences.MoveStep):delta.Y);break;
            case MapTool.Rotate:
                var a=d.Start-d.Center;var b=w-d.Center;
                if(b.Length<1/d.Scale)return;
                double angle=d.Yaw+Math.Atan2(a.X*b.Y-a.Y*b.X,a.X*b.X+a.Y*b.Y)*180/Math.PI;
                if(snap)angle=Snap(angle,_preferences.RotateStep);
                t["yaw_deg"]=((angle+180)%360+360)%360-180;break;
            case MapTool.Resize:
                if(d.Task.Geometry==GeometryKind.Circle){double r=d.Radius+(w-d.Center).Length-(d.Start-d.Center).Length;t["radius"]=Math.Max(MinSize,snap?Snap(r,_preferences.ResizeStep):r);}
                else
                {
                    var local=RotateVector(delta,-d.Yaw);
                    double sx=d.Hx==0?d.Sx:Math.Max(MinSize,snap?Snap(d.Sx+d.Hx*local.X,_preferences.ResizeStep):d.Sx+d.Hx*local.X);
                    double sz=d.Hz==0?d.Sz:Math.Max(MinSize,snap?Snap(d.Sz+d.Hz*local.Y,_preferences.ResizeStep):d.Sz+d.Hz*local.Y);
                    var shift=RotateVector(new Vector(d.Hx*(sx-d.Sx)/2,d.Hz*(sz-d.Sz)/2),d.Yaw);
                    t["sx"]=sx;t["sz"]=sz;t["x"]=d.Center.X+shift.X;t["z"]=d.Center.Y+shift.Y;
                }break;
        }
        SyncGeometry(d.Task); PropertyChanged(d.Task); e.Handled=true;
    }
    private void GeometryMouseUp(object sender, MouseButtonEventArgs e)
    {
        if(_roadDrag!=null){FinishRoadDrag(false);e.Handled=true;return;}
        if(_drag==null && _panStart==null)return;
        FinishTransform(false);_panStart=null;if(MapCanvas.IsMouseCaptured)MapCanvas.ReleaseMouseCapture();e.Handled=true;
    }
    private void FinishTransform(bool cancel)
    {
        if(_drag is not Drag d)return;
        _drag=null;
        if(cancel)
        {
            foreach(var key in GeometryKeys){if(d.Original.TryGetValue(key,out var v))d.Task.Properties[key]=v!;else d.Task.Properties.Remove(key);}
            _propertiesDirty=d.Dirty;StatusText.Text=d.Status;SyncGeometry(d.Task);DrawMap();
        }
        RecordHistory();
        if(MapCanvas.IsMouseCaptured)MapCanvas.ReleaseMouseCapture();
    }
    private void SyncGeometry(MissionTask task)
    {
        if(!ReferenceEquals(_selectedMapObject,task))return;
        _syncGeometryInputs=true;
        try{foreach(var (key,input) in _geometryInputs){input.Text=task.Properties.ContainsKey(key)?N(task.Properties,key).ToString("G10",Inv):"";input.ClearValue(Control.BorderBrushProperty);input.ToolTip=null;}}
        finally{_syncGeometryInputs=false;}
    }
    private void DrawTransformHandles(double scale,Point origin)
    {
        if(_selectedMapObject is not MissionTask task || task.Geometry is not (GeometryKind.Rectangle or GeometryKind.Circle) || _tool is MapTool.Select or MapTool.Road)return;
        var t=task.Properties;double x=N(t,"x",double.NaN),z=N(t,"z",double.NaN);
        if(!double.IsFinite(x)||!double.IsFinite(z))return;
        var center=new Point(origin.X+x*scale,origin.Y+z*scale);
        bool circle=task.Geometry==GeometryKind.Circle;
        double sx=circle?2*N(t,"radius"):N(t,"sx"), sz=circle?sx:N(t,"sz"), yaw=circle?0:N(t,"yaw_deg");
        if(!double.IsFinite(sx)||!double.IsFinite(sz)||sx<=0||sz<=0)return;
        void Mark(Point p,int hx,int hz,Cursor cursor)
        {
            var el=new Rectangle{Width=10,Height=10,Fill=MapAccent,Stroke=Brushes.Black,StrokeThickness=1,Tag=new Handle(task,hx,hz),Cursor=cursor};
            Canvas.SetLeft(el,p.X-5);Canvas.SetTop(el,p.Y-5);MapCanvas.Children.Add(el);
        }
        if(_tool==MapTool.Move){Mark(center,0,0,Cursors.SizeAll);return;}
        if(_tool==MapTool.Rotate){if(!circle){var p=center+RotateVector(new Vector(0,-sz*scale/2-24),yaw);MapCanvas.Children.Add(new Line{X1=center.X,Y1=center.Y,X2=p.X,Y2=p.Y,Stroke=MapAccent,StrokeThickness=1,IsHitTestVisible=false});Mark(p,0,0,Cursors.Hand);}return;}
        foreach(int hx in new[]{-1,0,1})foreach(int hz in new[]{-1,0,1})
        {
            if(hx==0&&hz==0 || circle&&hx!=0&&hz!=0)continue;
            Mark(center+RotateVector(new Vector(hx*sx*scale/2,hz*sz*scale/2),yaw),hx,hz,Cursors.SizeAll);
        }
    }
}
