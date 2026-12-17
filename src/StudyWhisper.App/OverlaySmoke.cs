using System.Windows.Input;
using System.Windows.Threading;
namespace StudyWhisper.App;

internal static class OverlaySmoke
{
    internal static async Task RunAsync(Controller c,string dir,Action<string,bool> check)
    {
        foreach(var dpi in new uint[]{96,120,144,192,96})
        foreach(var work in new[]{new System.Drawing.Rectangle(0,0,1920,1040),new System.Drawing.Rectangle(-2560,-400,2560,1400),new System.Drawing.Rectangle(1920,120,1280,680)})
        {
            var r=MonitorAnchor.Bounds(work,dpi);
            check($"Physical work area {work.X},{work.Y} DPI {dpi}",r.Width==r.Height&&r.Width==(int)Math.Round(72*dpi/96.0)&&work.Contains(r)&&r.Right==work.Right-(int)Math.Round(20*dpi/96.0));
            var panel=MonitorAnchor.Bounds(work,dpi,c.Orb.OverlaySize);
            check($"Fixed indicator anchor {work.X},{work.Y} DPI {dpi}",panel.Width==(int)Math.Round(116*dpi/96.0)&&panel.Height==(int)Math.Round(158*dpi/96.0)&&panel.Right==r.Right&&panel.Top==r.Top&&work.Contains(panel));
        }
        check("Primary switch preserves existing monitor",MonitorAnchor.Select("HDMI",new[]{("Laptop",true),("HDMI",false)})=="HDMI");
        check("HDMI removal falls back to primary",MonitorAnchor.Select("HDMI",new[]{("Laptop",true)})=="Laptop");
        check("HDMI reconnect preserves fallback monitor",MonitorAnchor.Select("Laptop",new[]{("Laptop",false),("HDMI",true)})=="Laptop");
        var topology=new[]{new MonitorAnchor.Display("Laptop",true,new(0,0,1920,1040),96),new MonitorAnchor.Display("HDMI",false,new(-2560,-400,2560,1400),144)};
        var placements=new List<System.Drawing.Rectangle>();var simulatedWindow=new Window();
        using(var anchor=new MonitorAnchor(simulatedWindow,()=>topology,placements.Add))
        {
            anchor.Request();await Idle();
            var initial=placements[^1];
            // Call the same notification entry point as the native hook, without sending OS messages.
            anchor.Notify(0x0218);anchor.Notify(0x007E);anchor.Notify(0x001A);anchor.Notify(0x02E0);await Idle();
            check("Simulated resume coalesces power/display/DPI burst without drift",anchor.ApplyCount==2&&placements[^1]==initial&&anchor.Device=="Laptop");
            topology=new[]{topology[0] with{Primary=false},topology[1] with{Primary=true}};
            anchor.Notify(0x007E);await Idle();
            check("Native notification path preserves current monitor after primary switch",anchor.Device=="Laptop"&&placements[^1]==initial);
            topology=new[]{topology[1]};anchor.Notify(0x007E);await Idle();
            check("Native notification path falls back after current display removal",anchor.Device=="HDMI"&&placements[^1]==MonitorAnchor.Bounds(topology[0].Work,144));
            topology=new[]{topology[0] with{Work=new(-1920,100,1920,1000),Dpi=192}};
            anchor.Notify(0x02E0);anchor.Notify(0x0218);await Idle();
            check("Resume after resolution/DPI change uses fresh topology once",anchor.ApplyCount==5&&placements[^1].Width==144&&topology[0].Work.Contains(placements[^1]));
            for(var n=0;n<10;n++){anchor.Notify(0x0218);await Idle();}
            check("Repeated simulated resume has no cumulative size or position drift",placements.TakeLast(10).Distinct().Count()==1);
        }
        simulatedWindow.Close();
        var click=new OrbClick();click.Begin(new(36,36));check("One click accepted",click.End(new(36,36),true));check("Duplicate mouse-up ignored",!click.End(new(36,36),true));
        click.Begin(new(36,36));click.Move(new(60,36));check("Drag returning to origin ignored",!click.End(new(36,36),true));
        click.Begin(new(36,36));click.Cancel();check("Lost capture ignored",!click.End(new(36,36),true));
        click.Begin(new(36,36));check("Release outside ignored",!click.End(new(36,36),false));
        var toggles=0;for(var n=0;n<50;n++){click.Begin(new(36,36));if(click.End(new(36,36),true))toggles++;if(click.End(new(36,36),true))toggles++;}
        check("Fifty rapid clicks produce exactly fifty toggles despite duplicate releases",toggles==50);
        var sources=new List<FakeCapture>();var active=0;var maximum=0;var received=0;
        using(var capture=new CaptureRecovery(()=>{var source=new FakeCapture(()=>{active++;maximum=Math.Max(maximum,active);},()=>active--);sources.Add(source);return source;},_=>received++,()=>{}))
        {
            for(var i=0;i<30;i++){capture.Start();sources[^1].Push();capture.Stop();sources[^1].Push();}
            check("Rapid pause/resume has one capture source and rejects late frames",active==0&&maximum==1&&received==30&&!capture.DesiredRunning);
            capture.Start();var old=sources[^1];capture.Stop();old.Fail();
            check("Late capture failure cannot reopen after pause",active==0&&sources.Count==31);
        }
        var recoveryWait=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var recoveryRelease=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        sources.Clear();active=maximum=received=0;
        using(var capture=new CaptureRecovery(()=>{var source=new FakeCapture(()=>{active++;maximum=Math.Max(maximum,active);},()=>active--);sources.Add(source);return source;},_=>received++,()=>{},async(_,token)=>{recoveryWait.TrySetResult();await recoveryRelease.Task.WaitAsync(token);}))
        {
            capture.Start();sources[^1].Push();sources[^1].Fail();await recoveryWait.Task.WaitAsync(TimeSpan.FromSeconds(3));
            check("Simulated device interruption closes capture before recovery",active==0);
            recoveryRelease.TrySetResult();
            for(var n=0;n<100&&sources.Count<2;n++)await Task.Delay(10);
            sources[^1].Push();check("Recovery after simulated resume opens exactly one replacement",sources.Count==2&&active==1&&maximum==1&&capture.Health.Streaming);
            capture.Stop();sources[^1].Push();check("Pause after recovery closes source and rejects late data",active==0&&received==2&&!capture.Health.Requested);
        }
        var waiting=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        sources.Clear();active=0;
        using(var capture=new CaptureRecovery(()=>{var source=new FakeCapture(()=>active++,()=>active--);sources.Add(source);return source;},_=>{},()=>{},async(_,token)=>{waiting.TrySetResult();try{await Task.Delay(Timeout.Infinite,token);}finally{cancelled.TrySetResult();}}))
        {
            capture.Start();sources[0].Fail();await waiting.Task.WaitAsync(TimeSpan.FromSeconds(3));capture.Stop();await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(3));
            check("Pause cancels pending resume recovery without reopening a loop",sources.Count==1&&active==0&&!capture.DesiredRunning);
        }
        c.Orb.Show();await Idle();
        var foreground=PassiveWindow.GetForegroundWindow();
        var strip=c.Orb.Strip;
        var ring=UiSmoke.Descendants(c.Orb).OfType<FlowDrawing>().Single();
        var controls=UiSmoke.Descendants(c.Orb).OfType<CaptureControls>().Single();
        var startStop=controls.Children.OfType<Button>().Single();
        var parts=new FrameworkElement[]{c.Orb,strip,ring,controls,startStop};
        var initialBounds=parts.Select(UiSmoke.ScreenBounds).ToArray();
        bool Stable()=>parts.Select(UiSmoke.ScreenBounds).SequenceEqual(initialBounds);
        bool Reset()=>strip.IsVisible&&!strip.IsHitTestVisible&&strip.View is null&&strip.Following&&c.Orb.Caption=="Parado"&&
            UiSmoke.Descendants(strip).OfType<TextBlock>().Where(t=>t.IsVisible).Select(t=>t.Text).SequenceEqual(["00:00","00:00"])&&
            !UiSmoke.Descendants(strip).Any(t=>t is Button {IsVisible:true} or System.Windows.Shapes.Ellipse {IsVisible:true});
        check("Idle indicator reserves the entire strip with zero times",c.Orb.ActualWidth==116&&c.Orb.ActualHeight==158&&
            strip.ActualWidth==100&&strip.ActualHeight==42&&Reset());
        foreach(var dpi in new[]{96,120,144,192})
        {
            var bitmap=UiSmoke.Capture(c.Orb,Path.Combine(dir,$"ring-idle-{dpi}.png"),dpi);
            check("Idle ring and strip render at "+dpi,bitmap.PixelWidth==116*dpi/96&&bitmap.PixelHeight==(int)Math.Ceiling(158*dpi/96.0));
        }
        c.ToggleHistory();await Idle();
        var popover=UiSmoke.ScreenBounds(c.Popover);
        c.ToggleCapture();await Idle();check("Demo monitoring enables",c.MonitoringEnabled);
        check("An open popover stays in place without overlapping controls",c.Popover.IsVisible&&
            UiSmoke.ScreenBounds(c.Popover)==popover&&(c.Popover.Top>=c.Orb.Top+c.Orb.ActualHeight-1||c.Popover.Left+c.Popover.ActualWidth<=c.Orb.Left+1));
        c.Popover.Hide();
        void Feed(int voice,int quiet)
        {
            foreach(var frame in Wav.Synthetic(voice,quiet)){c.SimulateFrame(frame);Array.Clear(frame);}
        }
        check("Questions activates the strip without moving the indicator or its controls",strip.IsVisible&&strip.IsHitTestVisible&&Stable());
        Feed(0,2700);Feed(450,500);Feed(200,0);await Idle();
        check("Questions renders measured input during STT and the three real destinations",c.Orb.Bands.Intensity>0&&
            strip.View!.Spans.Select(s=>s.Destination).Distinct().Count()==3&&c.Orb.Caption=="Transcrevendo");
        foreach(var dpi in new[]{96,120,144,192})
        {
            var bitmap=UiSmoke.Capture(c.Orb,Path.Combine(dir,$"ring-questions-{dpi}.png"),dpi);
            check("Ring and strip render at "+dpi,bitmap.PixelWidth==116*dpi/96&&bitmap.PixelHeight==(int)Math.Ceiling(158*dpi/96.0));
        }
        strip.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,-120){RoutedEvent=Mouse.PreviewMouseWheelEvent});
        var pinned=strip.View!.End;
        Feed(50,0);await Idle();
        check("Reviewing older intervals pins capture time while samples keep arriving",!strip.Following&&strip.View.End==pinned&&strip.View.Captured>pinned);
        UiSmoke.Capture(c.Orb,Path.Combine(dir,"ring-review.png"),192);
        ((Grid)strip.Children[0]).Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check("Back to live restores following without changing focus",strip.Following&&strip.View.End==strip.View.Captured&&
            c.Orb.NoActivateVerified&&PassiveWindow.GetForegroundWindow()==foreground);
        c.Pause();await Idle();check("Pause stops monitoring and preserves history",!c.MonitoringEnabled&&c.History.Count==0);
        check("Pause clears the strip without moving the indicator or its controls",Reset()&&Stable());
        for(var n=0;n<50;n++)
        {
            click.Begin(new(36,36));if(click.End(new(36,36),true))c.ToggleCapture();
            if(click.End(new(36,36),true))c.ToggleCapture();
            check($"Rapid gesture updates actual controller state {n}",c.MonitoringEnabled==(n%2==0));
        }
        c.SelectMode(StudyMode.Transcription);await c.StartRecordingAsync();var wasRecording=c.RecordingActive;
        c.SelectMode(StudyMode.Questions);
        check("Mode selection leaves active recording intact",wasRecording&&c.RecordingActive&&!c.MonitoringEnabled);
        Feed(500,0);await Idle();
        check("Recording keeps the ring and controls in place",Stable());
        check("Recording measures sound before sending its first block",c.Orb.Bands.Intensity>0&&strip.IsVisible&&
            strip.View!.Spans is [{Destination:AudioDestination.Pending}]&&c.Orb.Caption=="Escutando");
        Feed(1200,0);
        for(var attempt=0;attempt<40&&c.Orb.Caption!="Transcrevendo";attempt++)await Task.Delay(5);
        await Idle();
        check("Recording STT remains visible alongside new captured audio",c.Orb.Caption=="Transcrevendo"&&
            strip.View!.Spans is [{Destination:AudioDestination.Sent,End:30*Vad.Rate},{Destination:AudioDestination.Pending,End:34*Vad.Rate}]);
        c.Orb.Configure(true);await Idle();
        UiSmoke.Capture(c.Orb,Path.Combine(dir,"ring-transcription.png"),192);
        check("Reduced motion preserves real recording levels and focus",c.Orb.Bands.Intensity>0&&!c.Orb.AnimationRunning&&
            c.Orb.NoActivateVerified&&PassiveWindow.GetForegroundWindow()==foreground);
        c.Orb.Configure(false);
        var stopping=c.StopRecordingAsync();await Idle();
        check("Finalization keeps the indicator and controls in place",Stable());
        await stopping;await Idle();
        check("Recording stops through its existing dedicated action",!c.RecordingActive&&!c.MonitoringEnabled);
        check("Stop resets the strip without moving controls or taking focus",Reset()&&Stable()&&
            c.Orb.NoActivateVerified&&PassiveWindow.GetForegroundWindow()==foreground);
        c.SelectMode(StudyMode.Questions);
        // Ensure native DPI/resize notifications restore the canonical DIP content.
        c.Orb.Width=110;c.Orb.Height=50;await Idle();await Idle();
        check("Native resize restores the fixed indicator and controls",Stable());
        UiSmoke.Capture(c.Orb,Path.Combine(dir,"overlay-canonical.png"));
    }
    private static async Task Idle()=>await System.Windows.Application.Current.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
    private sealed class FakeCapture(Action start,Action stop):IAudioCapture
    {
        private bool started;
        public event Action<short[]>? Frame;
        public event Action<CaptureFault>? Failed;
        public void Start(){started=true;start();}
        public void Push()=>Frame?.Invoke(new short[320]);
        public void Fail()=>Failed?.Invoke(new("fixture"));
        public void Dispose(){if(started){started=false;stop();}}
    }
}
