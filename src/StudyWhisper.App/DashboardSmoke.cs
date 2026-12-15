using System.Windows.Automation;
using System.Windows.Threading;

namespace StudyWhisper.App;

internal static class DashboardSmoke
{
    private static Task Idle()=>Application.Current.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;
    private static IEnumerable<T> Find<T>(DependencyObject root) where T:DependencyObject
    {
        for(var i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
        {
            var child=VisualTreeHelper.GetChild(root,i);
            if(child is T value)yield return value;
            foreach(var nested in Find<T>(child))yield return nested;
        }
    }
    private static T Named<T>(DependencyObject root,string name) where T:FrameworkElement =>
        Find<T>(root).Single(item=>AutomationProperties.GetName(item)==name);
    private static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static bool Fits(FrameworkElement root,FrameworkElement child)
    {
        var p=child.TranslatePoint(new Point(),root);
        return child.IsVisible&&child.ActualWidth>0&&child.ActualHeight>0&&p.X>=-1&&p.Y>=-1&&
            p.X+child.ActualWidth<=root.ActualWidth+1&&p.Y+child.ActualHeight<=root.ActualHeight+1;
    }
    internal static async Task RunAsync(Controller source,string dir,Action<string,bool> check)
    {
        // OverlaySmoke already stopped a recording. Use a fresh, empty journal for the blank states.
        using var c=new Controller(demo:true,smoke:true);
        c.Counters.Restore(source.Counters.Snapshot());
        var savedModels=c.Settings with {JevModel="typesafe/jev-offline-example",AnswerModel="example/online-only"};
        c.Save(savedModels);
        var w=new DashboardWindow(c){ShowActivated=false};
        void Capture(string name,double dpi=96)=>UiSmoke.Capture(w,Path.Combine(dir,name+".png"),dpi);
        try
        {
            w.Show();await Idle();
            foreach(var (width,height) in new[]{(420,720),(340,450),(660,740),(840,620)})
            {
                w.Width=width;w.Height=height;w.ShowModePage("Respostas");await Idle();
                var tabs=Named<TabControl>(w,"Navegação do painel");
                check($"Dashboard navigation and controls fit {width}x{height}",w.ActualWidth==width&&w.ActualHeight==height&&
                    tabs.Items.Count==4&&tabs.Items.Cast<TabItem>().All(t=>Fits(w,t))&&Find<RadioButton>(w).All(b=>Fits(w,b))&&
                    Fits(w,Named<Button>(w,"Iniciar modo Perguntas"))&&Fits(w,Named<Button>(w,"Sobre"))&&Fits(w,Named<Button>(w,"Configurações")));
                Capture($"dashboard-{width}");
                w.ShowModePage("Falas");await Idle();
                check($"No empty speech picker at {width}",!Find<ComboBox>(w).Any(b=>b.IsVisible));
                w.ShowModePage("Transcrições");await Idle();
                check($"No empty recording picker at {width}",!Find<ComboBox>(w).Any(b=>b.IsVisible));
                if(width==340)Capture("transcripts-empty");
                w.ShowModePage("Uso");await Idle();
                check($"Session usage shows unknown cost and counted STT seconds at {width}",w.Usage.Cost.Text.Contains("desconhecido")&&w.Usage.Sent.Contains("14")&&w.Usage.Scroller.ExtentWidth<=w.Usage.Scroller.ViewportWidth+1);
                Capture($"usage-{width}");
                Click(Named<Button>(w,"Sobre"));await Idle();
                check($"About shows assembly version and guide at {width}",Find<TextBlock>(w.About).Any(b=>b.Text.Contains(AboutView.Version))&&w.About.Guide.IsVisible);
                Capture($"about-{width}");
                if(width==420)Capture("about-144dpi",144);
                w.About.Guide.IsExpanded=true;await Idle();
                w.About.Scroller.ScrollToBottom();await Idle();
                check($"Offline guide is readable and scrolls to end at {width}",Find<TextBlock>(w.About.Guide).Any(t=>new System.Windows.Documents.TextRange(t.ContentStart,t.ContentEnd).Text.Contains("Primeiros passos"))&&w.About.Scroller.ScrollableHeight>0&&w.About.Scroller.HorizontalOffset==0&&Math.Abs(w.About.Scroller.VerticalOffset-w.About.Scroller.ScrollableHeight)<1);
                w.About.Guide.IsExpanded=false;w.About.Scroller.ScrollToTop();
                Click(Named<Button>(w,"Voltar ao painel"));await Idle();
                check($"Back returns to usage at {width}",w.Usage.IsVisible);
                Click(Named<Button>(w,"Configurações"));await Idle();
                var settings=w.Settings;
                var scroll=settings.Scroller;
                scroll.ScrollToTop();await Idle();
                var save=Named<Button>(settings,"Salvar");
                var silence=Named<CheckBox>(settings,"Filtrar silêncio na transcrição");
                check($"Embedded settings and fixed actions fit at {width}",Fits(w,save)&&scroll.ExtentWidth<=scroll.ViewportWidth+1&&silence.IsChecked==true);
                Capture($"settings-{width}");
                if(width==340)
                {
                    var model=Named<ComboBox>(settings,"Modelo de áudio para os dois modos");
                    model.BringIntoView();await Idle();
                    model.IsDropDownOpen=true;await Idle();
                    check("STT selector opens at minimum width with the configured model",model.IsDropDownOpen&&model.SelectedValue as string==c.Settings.SttModel);
                    model.IsDropDownOpen=false;await Idle();
                    Capture("settings-models-340");
                }
                settings.Questions.IsExpanded=true;await Idle();
                var zdr=Named<CheckBox>(settings,"Exigir ZDR e negar a coleta de dados pelos modelos");
                var search=Named<CheckBox>(settings,"Permitir pesquisa online quando necessária");
                zdr.IsChecked=true;await Idle();
                check($"ZDR does not disable independently enabled Exa search at {width}",search.IsEnabled&&search.IsChecked==true);
                var searchNotice=Find<TextBlock>(settings).Single(t=>t.Text.Contains("cuja retenção não é coberta"));
                searchNotice.BringIntoView();await Idle();
                search.IsChecked=false;await Idle();
                check($"Search opt-out preserves ZDR and explains independent retention at {width}",zdr.IsChecked==true&&search.IsChecked==false&&searchNotice.Text.Contains("Exa"));
                search.IsChecked=true;
                scroll.ScrollToBottom();await Idle();
                check($"Settings scroll reaches limits and footer remains accessible at {width}",scroll.ScrollableHeight>0&&Math.Abs(scroll.VerticalOffset-scroll.ScrollableHeight)<1&&Fits(w,save));
                Capture($"settings-end-{width}");
                settings.Questions.IsExpanded=false;scroll.ScrollToTop();await Idle();
            }
            var option=Named<CheckBox>(w.Settings,"Filtrar silêncio na transcrição");
            option.IsChecked=false;Click(Named<Button>(w.Settings,"Salvar"));await Idle();
            check("Filter opt-out saves without altering question segmentation",!c.Settings.FilterRecordingSilence&&c.Settings.MaxAudioSeconds==15);
            option.IsChecked=true;Click(Named<Button>(w.Settings,"Salvar"));await Idle();
            check("Filter can be re-enabled",c.Settings.FilterRecordingSilence);
            check("Saving other options preserves models missing from the offline catalog",c.Settings==savedModels);
            await CheckReading(dir,check);
        }
        finally{w.Destroy();}

        c.Orb.Show();await Idle();c.ShowPanel();await Idle();
        var live=Application.Current.Windows.OfType<DashboardWindow>().Single(d=>d.IsVisible);
        Named<RadioButton>(live,"Transcrição").IsChecked=true;await Idle();
        var pages=Named<TabControl>(live,"Navegação do painel");
        check("Changing capture mode opens the corresponding page",c.SelectedMode==StudyMode.Transcription&&pages.SelectedIndex==2);
        Click(Named<Button>(live,"Iniciar transcrição"));await Idle();
        check("Recording indicator and dashboard do not overlap",live.Top>=c.Orb.Top+c.Orb.ActualHeight-1||live.Left+live.ActualWidth<=c.Orb.Left+1);
        check("Start locks mode without disabling stop",c.RecordingActive&&!Named<RadioButton>(live,"Perguntas").IsEnabled&&Named<Button>(live,"Parar transcrição").IsEnabled);
        UiSmoke.Capture(live,Path.Combine(dir,"dashboard-recording.png"));
        Click(Named<Button>(live,"Configurações"));await Idle();
        check("Recording disables save but keeps stop reachable in settings",!Named<Button>(live,"Salvar").IsEnabled&&Fits(live,Named<Button>(live,"Parar transcrição")));
        Click(Named<Button>(live,"Sobre"));await Idle();
        check("About preserves recording and the passive indicator",c.RecordingActive&&c.Orb.NoActivateVerified);
        await c.StopRecordingAsync();await Idle();
        check("Stopping from a detail page leaves controls usable",!c.Capturing&&live.About.IsVisible&&Named<Button>(live,"Iniciar transcrição").IsEnabled);
        live.Hide();
    }

    private static async Task CheckReading(string dir,Action<string,bool> check)
    {
        var items=new List<RecordedSegment>();
        void Append(string value)=>items.Add(new(items.Count,0,30,value,"",false));
        for(var i=0;i<60;i++)Append($"Linha {i} de uma aula simulada sobre as fases da Lua.");
        var loaded=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var start=new DateTimeOffset(2026,10,1,12,0,0,TimeSpan.Zero);
        IReadOnlyList<RecordingSnapshot> Sessions()
        {
            var active=new RecordingSnapshot("fixture",start,"demo",RecordingState.Recording,items.ToArray(),"");
            return loaded.Task.IsCompleted?[active,active with{Id="older",Started=start.AddHours(-1),State=RecordingState.Completed}]:[active];
        }
        var view=new TranscriptsView(Sessions,()=>loaded.Task);
        var host=new Window{Width=340,Height=450,Content=view,ShowActivated=false,ShowInTaskbar=false};
        Ui.Style(host);
        try
        {
            host.Show();view.Refresh();await Idle();
            var text=Named<TextBox>(view,"Transcrição");
            text.ScrollToVerticalOffset(100);text.Select(300,12);await Idle();
            var selected=text.SelectedText;var at=text.VerticalOffset;
            loaded.SetResult();await Idle();
            var sessions=Named<ComboBox>(view,"Transcrições salvas");
            check("A background history read preserves the live selection",sessions.Items.Count==2&&(sessions.SelectedItem as RecordingSnapshot)?.Id=="fixture");
            Append("Nova fala");view.Refresh();await Idle();
            check("Transcript updates preserve the selected text and reading offset",selected.Length==12&&text.SelectedText==selected&&Math.Abs(text.VerticalOffset-at)<1);
            var jump=Named<Button>(view,"Ir ao final da transcrição");
            check("Jump control is reachable away from the live edge",Fits(host,jump));
            Click(jump);await Idle();
            Append("Mais uma fala");view.Refresh();await Idle();
            check("Following a live transcript keeps new content visible",text.VerticalOffset>=text.ExtentHeight-text.ViewportHeight-2);
            UiSmoke.Capture(host,Path.Combine(dir,"transcripts-dense.png"));
        }
        finally{host.Close();}
    }
}
