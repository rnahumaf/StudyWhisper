using System.Globalization;

namespace StudyWhisper.App;

internal sealed class FlowDrawing : FrameworkElement
{
    private static readonly Point Center=new(36,36);
    private static readonly EllipseGeometry ClipCircle=new(Center,31.5,31.5);
    private static readonly Brush Cyan=Color(17,126,150),Blue=Color(41,111,176),Violet=Color(118,80,186);
    private static readonly Brush Amber=Color(173,112,20),Green=Color(40,123,91),Red=Color(167,56,72);
    private static readonly Pen[] Bars=[Bar(Color(11,137,161)),Bar(Color(48,113,184)),Bar(Color(117,80,190))];
    private static readonly Pen[] Standby=[new(Cyan,1.7),new(Violet,1.7),new(Amber,1.7)];
    private static readonly Geometry Mic=Geometry.Parse("M32,25 A4,4 0 0 1 40,25 V34 A4,4 0 0 1 32,34 Z M28,32 V34 A8,8 0 0 0 44,34 V32 M36,42 V46 M32,46 H40");
    private static readonly Geometry Filter=Geometry.Parse("M26,28 H46 M26,34 H46 M26,40 H46 M31,25 V31 M40,31 V37 M34,37 V43");
    private static readonly Geometry Transcript=Geometry.Parse("M28,23 H39 L44,28 V43 Q44,45 42,45 H30 Q28,45 28,43 Z M38,23 V29 H44 M32,33 H40 M32,37 H40 M32,41 H37");
    private static readonly Geometry Review=Geometry.Parse("M33,41 A8,8 0 1 1 33,25 A8,8 0 1 1 33,41 M39,39 L45,45");
    private static readonly Geometry Answer=Geometry.Parse("M26,26 H46 V41 H32 L26,46 Z M31,31 H41 M31,35 H38");
    private static readonly ScaleTransform IconScale=new(.84,.84,36,34);
    private static readonly TranslateTransform Lift=new(0,-1),Rest=new(0,2);
    private readonly OrbWindow owner;
    private readonly Dictionary<(string,double,Brush,bool),FormattedText> texts=new();
    public long RenderCount {get;private set;}
    public FlowDrawing(OrbWindow owner){this.owner=owner;UseLayoutRounding=true;}

    private static Brush Color(byte r,byte g,byte b)
    {
        var brush=new SolidColorBrush(System.Windows.Media.Color.FromRgb(r,g,b));brush.Freeze();return brush;
    }
    private static Pen Bar(Brush color)=>new(color,2.25){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
    private void Text(DrawingContext d,string value,double x,double y,double size,Brush color,bool icon=false)
    {
        var key=(value,size,color,icon);
        if(!texts.TryGetValue(key,out var text))
        {
            text=new(value,CultureInfo.GetCultureInfo("pt-BR"),FlowDirection.LeftToRight,
                new Typeface(icon?"Segoe MDL2 Assets":"Segoe UI"),size,color,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            texts[key]=text;
        }
        d.DrawText(text,new(x-text.Width/2,y-text.Height/2));
    }
    protected override void OnDpiChanged(DpiScale oldDpi,DpiScale newDpi){texts.Clear();base.OnDpiChanged(oldDpi,newDpi);}
    internal static string Label(LensScene scene,bool limited)=>scene switch
    {
        LensScene.Paused=>"Parado",LensScene.Listening when limited=>"Provedor limitado",
        LensScene.Listening or LensScene.Recording=>"Escutando",
        LensScene.Filtering=>"Filtrando",LensScene.FilterApproved=>"Fala detectada",LensScene.FilterRejected=>"Sem fala",
        LensScene.Transcribing=>"Transcrevendo",LensScene.TranscriptReady=>"Transcrito",LensScene.EmptyTranscript=>"Sem texto",
        LensScene.Classifying=>"Avaliando",LensScene.JevWaiting=>"Aguardando",LensScene.JevIgnored=>"Sem pergunta",
        LensScene.JevApproved=>"Pergunta",LensScene.Generating=>"Respondendo",LensScene.ResponseReady=>"Resposta pronta",
        LensScene.RecordingTransition or LensScene.Throttled=>"Aguardando",_=>"Falha"
    };
    protected override void OnRender(DrawingContext d)
    {
        base.OnRender(d);RenderCount++;
        d.PushClip(ClipCircle);
        d.DrawEllipse(owner.HasTools?Brushes.Transparent:Brushes.White,null,Center,31.5,31.5);
        var scene=owner.Scene;
        if(scene==LensScene.Paused||owner.HasTools&&!owner.ShowingRing)
        {
            d.DrawEllipse(null,new Pen(Ui.Line,.65),Center,24,24);
            d.PushOpacity(.2);
            for(var i=0;i<24;i++)
            {
                var angle=(-150+i/8*120+i%8*12)*Math.PI/180;
                var v=new Vector(Math.Cos(angle),Math.Sin(angle));
                d.DrawLine(Standby[i/8],Center+v*26,Center+v*27.5);
            }
            d.Pop();
            if(scene==LensScene.Paused)
            {
                Text(d,"\uE769",36,owner.HasTools?36:31,24,Ui.Muted,true);
                if(!owner.HasTools)Text(d,"Parado",36,50,11,Ui.Muted);
            }
            else Symbol(d,scene);
        }
        else
        {
            Ring(d,owner.Bands);
            d.PushOpacity(owner.SceneOpacity);Symbol(d,scene);d.Pop();
            var count=owner.Waiting;
            if(count>0)
            {
                d.DrawEllipse(Brushes.White,new Pen(Ui.Line,1),new(52,20),8,8);
                Text(d,count>9?"9+":count.ToString(),52,20,10,Ui.Ink);
            }
        }
        d.Pop();
    }
    private static void Ring(DrawingContext d,AudioBands bands)
    {
        for(var i=0;i<36;i++)
        {
            var band=(i/3)%3;
            var level=band switch{0=>bands.Low,1=>bands.Mid,_=>bands.High};
            var a=i*Math.PI/18-Math.PI/2;
            var v=new Vector(Math.Cos(a),Math.Sin(a));
            d.PushOpacity(.36+.64*level);
            d.DrawLine(Bars[band],Center+v*21.4,Center+v*(23.8+level*6.5));
            d.Pop();
        }
    }
    private void Symbol(DrawingContext d,LensScene scene)
    {
        var (path,glyph,color)=scene switch
        {
            LensScene.Recording or LensScene.Listening=>(Mic,"",Ui.Accent),
            LensScene.Filtering=>(Filter,"",Cyan),
            LensScene.Transcribing=>(Transcript,"",Blue),
            LensScene.Classifying=>(Review,"",Violet),
            LensScene.Generating=>(Answer,"",Violet),
            LensScene.RecordingTransition or LensScene.Throttled or LensScene.JevWaiting=>(null,"\uE823",Amber),
            LensScene.FilterApproved or LensScene.TranscriptReady or LensScene.JevApproved or LensScene.ResponseReady=>(null,"\uE73E",Green),
            LensScene.FilterRejected or LensScene.EmptyTranscript or LensScene.JevIgnored=>(null,"\uE711",Ui.Muted),
            _=>(null,"\uE7BA",Red)
        };
        var busy=scene is LensScene.Filtering or LensScene.Transcribing or LensScene.Classifying or LensScene.Generating or LensScene.RecordingTransition;
        d.PushOpacity(.05);d.DrawEllipse(color,null,Center,18.4,18.4);d.Pop();
        if(path!=null)
        {
            d.PushTransform(busy?Lift:Rest);d.PushTransform(IconScale);
            d.DrawGeometry(null,new Pen(color,1.8){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round},path);
            d.Pop();d.Pop();
        }
        else Text(d,glyph,36,busy?33:36,18,color,true);
        if(!busy)return;
        var motion=owner.Motion;
        for(var i=0;i<3;i++)
        {
            var radius=owner.EffectiveReduceMotion?1.1:1.05+.35*Math.Cos(5*motion-1.5*i);
            d.DrawEllipse(color,null,new(31+i*5,47),radius,radius);
        }
    }
}
