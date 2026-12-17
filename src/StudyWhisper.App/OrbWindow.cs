using System.Diagnostics;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Threading;
namespace StudyWhisper.App;

public enum LensScene { Paused, Listening, Filtering, FilterApproved, FilterRejected, Transcribing, TranscriptReady, EmptyTranscript, Classifying, JevIgnored, JevWaiting, JevApproved, Generating, ResponseReady, Throttled, Error, Recording, RecordingTransition }

/// <summary>Passive, top-right capture controls, spectrum and timeline.</summary>
public sealed class OrbWindow : PassiveWindow
{
    public const double PanelSize=116;
    internal bool HasTools {get;private set;}
    internal bool ShowingRing=>HasTools&&timeline!=null;
    internal Size OverlaySize=>HasTools?new Size(PanelSize,PanelSize+AudioStrip.StripHeight):new Size(72,72);
    internal Rect AvailablePanelSpace(double minimumWidth,double minimumHeight)
    {
        var work=SystemParameters.WorkArea;
        var bounds=new Rect(new Point(double.IsFinite(Left)?Left:work.Right-OverlaySize.Width,double.IsFinite(Top)?Top:work.Top),OverlaySize);
        if(PresentationSource.FromVisual(this)?.CompositionTarget is { } target)
        {
            var screen=System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle).WorkingArea;
            var logical=target.TransformFromDevice;
            work=new Rect(logical.Transform(new Point(screen.Left,screen.Top)),logical.Transform(new Point(screen.Right,screen.Bottom)));
            bounds=new Rect(logical.Transform(PointToScreen(new Point())),logical.Transform(PointToScreen(new Point(ActualWidth,ActualHeight))));
        }
        work.Inflate(-8,-8);
        var below=Math.Clamp(bounds.Bottom+8,work.Top,work.Bottom);
        var leftSpace=Math.Max(0,bounds.Left-8-work.Left);
        if(work.Bottom-below<minimumHeight&&leftSpace>=minimumWidth)
            return new Rect(work.Left,work.Top,leftSpace,work.Height);
        var right=Math.Clamp(bounds.Right,work.Left,work.Right);
        return new Rect(work.Left,below,Math.Max(1,right-work.Left),Math.Max(1,work.Bottom-below));
    }
    internal void AttachTools(CaptureControls tools)
    {
        HasTools=true;Width=OverlaySize.Width;Height=OverlaySize.Height;
        Content=null;
        var layout=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        var indicator=new Grid{Height=76,Margin=new Thickness(0,0,0,3)};
        drawing.Width=drawing.Height=72;drawing.HorizontalAlignment=HorizontalAlignment.Center;
        drawing.VerticalAlignment=VerticalAlignment.Top;drawing.Margin=new Thickness(0,-4,0,0);
        indicator.Children.Add(drawing);indicator.Children.Add(caption);
        layout.Children.Add(Strip);layout.Children.Add(indicator);layout.Children.Add(tools);
        var surface=new Border{Background=Brushes.White,BorderBrush=Ui.Line,BorderThickness=new Thickness(1),Padding=new Thickness(2),CornerRadius=new CornerRadius(16),Child=layout,ContextMenu=drawing.ContextMenu};
        drawing.ContextMenu=null;Content=surface;UpdateHelp();anchor.Request();
    }
    public FlowState Flow {get;}=new();
    public AudioBands Bands {get;private set;}
    public bool EffectiveReduceMotion=>reduceMotion||!SystemParameters.ClientAreaAnimation;
    public bool AnimationRunning=>pulse.IsEnabled;
    public long RenderCount=>drawing.RenderCount;
    private CaptureHealth? captureHealth;
    private long processedFrames,processingFaults;
    public bool RemoteLimited=>status.Phase==Phase.Throttled;
    public bool CaptureStreaming=>captureHealth?.Streaming==true;
    public string CaptureSummary=>captureHealth is null?"":!captureHealth.Requested?"Áudio local: pausado":$"Áudio local: {(captureHealth.Streaming?"ouvindo":"sem quadros recentes")} · quadros recebidos {captureHealth.Frames}, processados {processedFrames} · falhas locais {processingFaults} · aberturas {captureHealth.SourceOpens} · último quadro há {captureHealth.LastFrameAgeMs:0} ms";
    public void SetCaptureHealth(CaptureHealth health,long processed,long faults)
    {
        var before=Scene;captureHealth=health;processedFrames=processed;processingFaults=faults;
        if(health.Requested&&!health.Streaming)Bands=AudioBands.Silent;
        ChangedScene(before);RefreshVisual();RefreshTimer();
    }
    public LensScene Scene
    {
        get
        {
            if(recordingLabel.Length>0)
            {
                if(timeline?.Transcribing==true)return LensScene.Transcribing;
                if(!recordingLive)return LensScene.RecordingTransition;
                return recordingFilter&&Bands.Intensity>0?LensScene.Filtering:LensScene.Recording;
            }
            if(status.Phase==Phase.Recovering)return LensScene.Throttled;
            if(status.Phase==Phase.Throttled)return CaptureStreaming?LensScene.Listening:LensScene.Throttled;
            if(status.Phase==Phase.Blocked)return LensScene.Error;
            if(captureHealth is {Requested:true,Streaming:false})return LensScene.Throttled;
            if(!Flow.Enabled)return status.Phase==Phase.Error?LensScene.Error:LensScene.Paused;
            if(!Flow.Expanded)return LensScene.Listening;
            if(Flow.Cloud==StepMark.Error||Flow.Jev==StepMark.Error||Flow.Whisper==StepMark.Error)return LensScene.Error;
            if(Flow.Cloud==StepMark.Approved)return LensScene.ResponseReady;
            if(Flow.Cloud==StepMark.Active)return LensScene.Generating;
            if(Flow.Jev==StepMark.Approved)return LensScene.JevApproved;
            if(Flow.Jev==StepMark.Rejected)return LensScene.JevIgnored;
            if(Flow.Jev==StepMark.Waiting)return LensScene.JevWaiting;
            if(Flow.Jev==StepMark.Active)return LensScene.Classifying;
            if(Flow.Whisper==StepMark.Approved)return LensScene.TranscriptReady;
            if(Flow.Whisper==StepMark.Rejected)return LensScene.EmptyTranscript;
            if(Flow.Whisper==StepMark.Active)return LensScene.Transcribing;
            return Flow.Filter switch {StepMark.Active=>LensScene.Filtering,StepMark.Approved=>LensScene.FilterApproved,StepMark.Rejected=>LensScene.FilterRejected,_=>LensScene.Listening};
        }
    }
    private readonly FlowDrawing drawing;
    private readonly TextBlock caption=new(){FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=Ui.Ink,
        VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Center,IsHitTestVisible=false};
    internal AudioStrip Strip {get;}=new();
    private AudioTimeline? timeline;
    private bool recordingFilter;
    internal int Waiting=>recordingLabel.Length>0?timeline?.Waiting??0:Flow.Queued;
    internal string Caption=>caption.Text;
    internal void SetTimeline(AudioTimeline? value,bool filtering=false)
    {
        timeline=value;recordingFilter=filtering;Bands=AudioBands.Silent;
        Strip.Bind(value);
        RefreshVisual();RefreshTimer();
    }
    private readonly MonitorAnchor anchor;
    private readonly OrbClick click=new();
    private OutsideClickDismissal? menuDismissal;
    private readonly DispatcherTimer pulse=new(){Interval=TimeSpan.FromMilliseconds(1000.0/15)};
    private readonly DispatcherTimer settle=new(){Interval=TimeSpan.FromSeconds(3)};
    private bool reduceMotion;
    private DateTimeOffset bandAt;
    private long transitionAt;
    private Status status=new(Phase.Paused,"Monitoramento pausado");
    private string recordingLabel="";
    private bool recordingLive,finishing;
    public string RecordingLabel=>recordingLabel;
    public void SetRecordingState(string label,bool live=false,bool finalizing=false)
    {
        recordingLabel=label;recordingLive=live;finishing=finalizing;
        if(!live)Bands=AudioBands.Silent;
        RefreshVisual();RefreshTimer();
    }
    public Status CurrentStatus=>status;
    internal double Motion=>EffectiveReduceMotion?0:Environment.TickCount64/1000.0;
    internal double SceneOpacity=>EffectiveReduceMotion||!Flow.Enabled?1:.4+.6*Math.Clamp(Stopwatch.GetElapsedTime(transitionAt).TotalMilliseconds/150,0,1);
    private bool Transitioning=>Stopwatch.GetElapsedTime(transitionAt).TotalMilliseconds<150;
    public OrbWindow(Action togglePanel,Action clear,Action exit,Action? openPanel=null,Action? clearRecordings=null)
    {
        Title="StudyWhisper · Monitoramento";Width=Height=72;AllowsTransparency=true;Background=Brushes.Transparent;
        drawing=new FlowDrawing(this){Cursor=Cursors.Hand};Content=drawing;
        AutomationProperties.SetName(drawing,"Abrir ou fechar painel do StudyWhisper");
        anchor=new MonitorAnchor(this,size:()=>OverlaySize);
        drawing.MouseLeftButtonDown+=(_,e)=>{click.Begin(e.GetPosition(drawing));drawing.CaptureMouse();e.Handled=true;};
        drawing.MouseMove+=(_,e)=>click.Move(e.GetPosition(drawing));
        drawing.LostMouseCapture+=(_,_)=>click.Cancel();
        drawing.MouseLeftButtonUp+=(_,e)=>{var p=e.GetPosition(drawing);var invoke=click.End(p,p.X>=0&&p.Y>=0&&p.X<=drawing.ActualWidth&&p.Y<=drawing.ActualHeight);drawing.ReleaseMouseCapture();e.Handled=true;if(invoke)togglePanel();};
        var menu=(ContextMenu)Application.LoadComponent(new Uri("/StudyWhisper;component/OrbMenu.xaml",UriKind.Relative));
        menu.Opened+=(_,_)=>{menuDismissal?.Dispose();menuDismissal=new(()=>new[]{(PresentationSource.FromVisual(menu) as System.Windows.Interop.HwndSource)?.Handle??IntPtr.Zero},()=>menu.IsOpen=false);};
        menu.Closed+=(_,_)=>{menuDismissal?.Dispose();menuDismissal=null;};
        void AddItem(string label,Action action)
        {
            var item=new MenuItem{Header=label};item.Click+=(_,_)=>action();menu.Items.Add(item);
        }
        AddItem("Abrir painel",openPanel??togglePanel);
        AddItem("Limpar conversa",clear);
        if(clearRecordings!=null)AddItem("Limpar transcrições…",clearRecordings);
        AddItem("Sair",exit);
        drawing.ContextMenu=menu;
        pulse.Tick+=(_,_)=>
        {
            if(Bands.Intensity>0&&DateTimeOffset.UtcNow-bandAt>TimeSpan.FromMilliseconds(350)){Bands=AudioBands.Silent;UpdateHelp();}
            drawing.InvalidateVisual();RefreshTimer();
        };
        settle.Tick+=(_,_)=>{settle.Stop();if(!Flow.RemoteBusy&&Flow.Filter!=StepMark.Active){var before=Scene;Flow.Collapse();ChangedScene(before);RefreshVisual();RefreshTimer();}};
        SystemParameters.StaticPropertyChanged+=SystemChanged;UpdateHelp();
    }
    private void SystemChanged(object? s,System.ComponentModel.PropertyChangedEventArgs e)
    {if(e.PropertyName==nameof(SystemParameters.WorkArea))anchor.Request();if(e.PropertyName==nameof(SystemParameters.ClientAreaAnimation)){drawing.InvalidateVisual();RefreshTimer();}}
    private void ChangedScene(LensScene previous){if(previous!=Scene)transitionAt=Stopwatch.GetTimestamp();}
    private void RefreshTimer()
    {
        if(!EffectiveReduceMotion&&(Flow.RemoteBusy||Scene is LensScene.Filtering or LensScene.Transcribing or LensScene.RecordingTransition
            ||Bands.Intensity>0||Flow.Enabled&&Transitioning))pulse.Start();
        else pulse.Stop();
    }
    public void Configure(bool reduced){reduceMotion=reduced;RefreshTimer();drawing.InvalidateVisual();}
    public void Spectrum(AudioBands bands)
    {
        if(!Flow.Enabled&&timeline is null)return;
        var before=Scene;Bands=bands;bandAt=DateTimeOffset.UtcNow;
        Strip.Refresh(Streaming);RefreshTimer();
        if(before!=Scene)UpdateHelp();
        if(!AnimationRunning)drawing.InvalidateVisual();
    }
    private bool Streaming=>recordingLabel.Length>0?recordingLive:Flow.Enabled&&
        status.Phase is not (Phase.Recovering or Phase.Blocked)&&captureHealth is not {Requested:true,Streaming:false};
    private void RefreshVisual()
    {
        Strip.Refresh(Streaming);UpdateHelp();drawing.InvalidateVisual();
    }
    public void Apply(FlowEvent signal)
    {
        var before=Scene;if(!Flow.Apply(signal))return;
        if(signal.Kind is FlowKind.Cancelled or FlowKind.Enabled)Bands=AudioBands.Silent;
        settle.Stop();if(Flow.Expanded&&!Flow.RemoteBusy&&Flow.Filter!=StepMark.Active)settle.Start();
        ChangedScene(before);RefreshVisual();RefreshTimer();
    }
    // Actionable errors remain in the tooltip. Status never fabricates a stage result.
    public void SetStatus(Status value){var before=Scene;status=value;ChangedScene(before);RefreshVisual();RefreshTimer();}
    public void EndThrottle()
    {
        if(status.Phase!=Phase.Throttled)return;
        if(!Flow.RemoteBusy&&Flow.Filter!=StepMark.Active)Flow.Collapse();
        SetStatus(new(Phase.Listening,"Monitoramento ativado"));
    }
    public void EndRecovery()
    {
        if(status.Phase!=Phase.Recovering)return;
        if(!Flow.RemoteBusy)Flow.Collapse();
        SetStatus(new(Phase.Listening,"Entrada de áudio reconectada"));
    }
    private void UpdateHelp()
    {
        var message=(status.Phase is Phase.Error or Phase.Throttled or Phase.Recovering or Phase.Blocked?status.Message:Flow.Reason)+(Flow.Queued>0?$" · Fila {Flow.Queued}/2":"")+(Flow.Incoming.Length>0?" · "+Flow.Incoming:"");
        caption.Text=HasTools?FlowDrawing.Label(Scene,RemoteLimited):"";
        if(recordingLabel.Length>0)
        {
            if(Scene==LensScene.RecordingTransition&&ShowingRing&&finishing)caption.Text="Finalizando";
            message=recordingLive?caption.Text+(Waiting>0?$" · Fila {Waiting}":""):recordingLabel;
        }
        else if(RemoteLimited&&CaptureStreaming)message="Ouvindo normalmente. O provedor limitou temporariamente os envios. "+message;
        if(CaptureSummary.Length>0)message+="\n"+CaptureSummary;
        drawing.ToolTip=message+"\nClique para abrir ou fechar o painel. Clique com o botão direito para ver as ações.";
        AutomationProperties.SetHelpText(drawing,message);AutomationProperties.SetHelpText(this,message);
    }
    protected override void OnClosed(EventArgs e){anchor.Dispose();menuDismissal?.Dispose();pulse.Stop();settle.Stop();SystemParameters.StaticPropertyChanged-=SystemChanged;base.OnClosed(e);}
}
