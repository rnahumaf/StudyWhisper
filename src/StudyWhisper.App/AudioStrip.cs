using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace StudyWhisper.App;

/// <summary>Passive history in capture time. Moving away from the live edge pins the viewport.</summary>
internal sealed class AudioStrip : Grid
{
    internal const double StripHeight=42;
    private const double TrackTop=6,TrackHeight=13;
    private static readonly Brush Sent=UiBrush(16,121,101);
    private static readonly Brush Cut=Pattern(true),Pending=Pattern(false);
    private static readonly Pen Tick=new(Ui.Line,1);
    private static readonly Pen CursorLine=new(Ui.Ink,1);
    private readonly TextBlock from=new(){Foreground=Ui.Muted,VerticalAlignment=VerticalAlignment.Center};
    private readonly TextBlock to=new(){FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
    private readonly StackPanel live=new(){Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
    private readonly System.Windows.Shapes.Ellipse lamp=new(){Width=5,Height=5,Fill=UiBrush(189,67,82),Margin=new Thickness(0,0,4,0)};
    private readonly Button follow;
    private readonly ToolTip detail=new(){Placement=PlacementMode.Left,FontSize=11,StaysOpen=true,IsHitTestVisible=false};
    private AudioTimeline? source;
    private long? pinnedEnd;
    private double? pointer;
    private (double X,long End)? drag;
    private bool moved;
    internal AudioView? View {get;private set;}
    internal bool Following=>pinnedEnd is null;

    internal AudioStrip()
    {
        Height=StripHeight;Width=100;Background=Brushes.Transparent;Visibility=Visibility.Collapsed;
        var row=new Grid{Height=16,VerticalAlignment=VerticalAlignment.Bottom};
        live.Children.Add(lamp);live.Children.Add(to);
        follow=Ui.Button("Ao vivo →",()=>Seek(long.MaxValue));
        follow.HorizontalAlignment=HorizontalAlignment.Right;follow.Focusable=false;
        follow.Height=16;follow.MinHeight=0;follow.Margin=new Thickness(0);follow.Padding=new Thickness(1,0,0,0);
        follow.Background=Brushes.Transparent;follow.Foreground=Ui.Accent;follow.BorderThickness=new Thickness(0);
        follow.Cursor=Cursors.Hand;follow.FontWeight=FontWeights.SemiBold;
        AutomationProperties.SetName(follow,"Voltar ao áudio ao vivo");
        row.Children.Add(from);row.Children.Add(live);row.Children.Add(follow);Children.Add(row);
        detail.PlacementTarget=this;
        AutomationProperties.SetName(this,"Destino do áudio captado");
        AutomationProperties.SetHelpText(this,"Verde, enviado. Listrado, descartado. Pontilhado, pendente. Role ou arraste para rever. Ao vivo volta ao final.");
        PreviewMouseWheel+=(_,e)=>{Scroll(e.Delta);e.Handled=true;};
        MouseLeftButtonDown+=(_,e)=>
        {
            if(View is null||e.GetPosition(this).Y>26)return;
            drag=(e.GetPosition(this).X,View.End);moved=false;
            CaptureMouse();e.Handled=true;
        };
        MouseMove+=(_,e)=>
        {
            var p=e.GetPosition(this);
            pointer=p.Y<=26||drag!=null?Math.Clamp(p.X,0,ActualWidth):null;
            if(drag is { } start&&(moved||Math.Abs(start.X-p.X)>=SystemParameters.MinimumHorizontalDragDistance))
            {
                moved=true;
                Seek(start.End+(long)((start.X-p.X)*AudioTimeline.VisibleSamples/ActualWidth));
            }
            else UpdateDetail();
        };
        MouseLeftButtonUp+=(_,e)=>{if(drag!=null){ReleaseMouseCapture();e.Handled=true;}};
        LostMouseCapture+=(_,_)=>{drag=null;if(!IsMouseOver)HideDetail();};
        MouseLeave+=(_,_)=>{if(drag==null)HideDetail();};
        IsVisibleChanged+=(_,_)=>{if(!IsVisible)HideDetail();};
    }

    private static Brush UiBrush(byte r,byte g,byte b)
    {
        var brush=new SolidColorBrush(Color.FromRgb(r,g,b));brush.Freeze();return brush;
    }
    private static Brush Pattern(bool stripes)
    {
        var tile=new DrawingGroup();
        using(var d=tile.Open())
        {
            d.DrawRectangle(stripes?UiBrush(135,149,164):UiBrush(186,114,19),null,new Rect(0,0,5,TrackHeight));
            if(stripes)
            {
                var stroke=new Pen(UiBrush(227,233,239),2);
                for(int x=-10;x<=5;x+=5)d.DrawLine(stroke,new Point(x,TrackHeight),new Point(x+10,0));
            }
            else d.DrawEllipse(Brushes.White,null,new Point(2.5,TrackHeight/2),.9,.9);
        }
        var rect=new Rect(0,0,5,TrackHeight);
        var brush=new DrawingBrush(tile){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=rect,ViewportUnits=BrushMappingMode.Absolute,
            Viewport=new Rect(0,TrackTop,rect.Width,rect.Height),TileMode=TileMode.Tile};
        brush.Freeze();return brush;
    }

    internal void Bind(AudioTimeline? timeline)
    {
        if(IsMouseCaptured)ReleaseMouseCapture();
        HideDetail();source=timeline;pinnedEnd=null;View=null;
        Visibility=source is null?Visibility.Collapsed:Visibility.Visible;
        Refresh(false);
    }
    private static string Time(long sample,bool precise=false)
    {
        var t=TimeSpan.FromSeconds((double)sample/Vad.Rate);
        var label=t.TotalHours>=1?$"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}":$"{t.Minutes:00}:{t.Seconds:00}";
        return precise?$"{label},{t.Milliseconds:000}":label;
    }
    internal void Refresh(bool capturing)
    {
        if(source is null)return;
        View=source.Read(pinnedEnd);
        if(!Following)pinnedEnd=View.End;
        from.Text=Time(View.Start);to.Text=Time(View.End);
        lamp.Visibility=capturing&&View.Captured>0?Visibility.Visible:Visibility.Collapsed;
        live.Visibility=Following?Visibility.Visible:Visibility.Collapsed;
        follow.Visibility=Following?Visibility.Collapsed:Visibility.Visible;
        UpdateDetail();
    }
    private void Scroll(int delta)
    {
        if(View is null)return;
        Seek(View.End+(long)(delta/120.0*12*Vad.Rate));
    }
    private void Seek(long end)
    {
        if(View is null)return;
        pinnedEnd=end>=View.Captured||View.Captured<=AudioTimeline.VisibleSamples?null:end;
        Refresh(lamp.Visibility==Visibility.Visible);
    }
    private void HideDetail(){pointer=null;detail.IsOpen=false;InvalidateVisual();}
    private void UpdateDetail()
    {
        InvalidateVisual();
        if(pointer is not double x||View is not { Spans.Length:>0 } view||!IsVisible||ActualWidth<=0)
        {detail.IsOpen=false;return;}
        var sample=view.Start+Math.Min(view.End-view.Start-1,(long)((view.End-view.Start)*x/ActualWidth));
        var span=view.Spans.First(r=>sample>=r.Start&&sample<r.End);
        var label=span.Destination switch
        {
            AudioDestination.Sent=>"Enviado para transcrição",
            AudioDestination.Discarded=>"Descartado sem envio",
            _=>"Pendente"
        };
        detail.Content=$"{label} · {Time(span.Start,true)} – {Time(span.End,true)}";
        detail.IsOpen=true;
    }
    protected override void OnRender(DrawingContext d)
    {
        base.OnRender(d);
        var width=ActualWidth;
        var rect=new Rect(0,TrackTop,width,TrackHeight);
        d.PushClip(new RectangleGeometry(rect,3,3));
        d.DrawRectangle(Ui.Line,null,rect);
        if(View is { } view&&view.End>view.Start)
        {
            double X(long sample)=>width*(sample-view.Start)/(view.End-view.Start);
            foreach(var span in view.Spans)
            {
                var brush=span.Destination switch{AudioDestination.Sent=>Sent,AudioDestination.Discarded=>Cut,_=>Pending};
                d.DrawRectangle(brush,null,new Rect(X(span.Start),TrackTop,X(span.End)-X(span.Start),TrackHeight));
            }
            if(pointer is double x)d.DrawLine(CursorLine,new(x,TrackTop),new(x,TrackTop+TrackHeight));
        }
        d.Pop();
        for(var n=0;n<=10;n++)
        {
            var x=.5+(width-1)*n/10;
            d.DrawLine(Tick,new(x,20),new(x,n%5==0?24:22));
        }
    }
}
