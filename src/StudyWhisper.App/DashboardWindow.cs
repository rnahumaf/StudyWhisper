using System.Windows.Automation;
using System.Windows.Input;

namespace StudyWhisper.App;

public sealed record SessionTranscript(string Id,DateTimeOffset At,string Text,string State,bool Active=false)
{
    public string Label=>$"{At.LocalDateTime:T} · {State}";
}

public sealed class DashboardWindow : Window
{
    private readonly Controller controller;
    private readonly CaptureControls controls;
    private readonly TextBlock activity=PanelLayout.Label("",13);
    private readonly Border lamp=new(){Width=8,Height=8,CornerRadius=new CornerRadius(4),Margin=new Thickness(1,0,8,0)};
    private readonly TabControl pages=new(){BorderThickness=new Thickness(0),Padding=new Thickness(0,10,0,0)};
    private readonly DockPanel secondary=new(){Visibility=Visibility.Collapsed};
    private readonly ContentControl detail=new(){HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
    private readonly TextBlock pageTitle=PanelLayout.Heading("");
    private readonly Button back,settingsButton,aboutButton;
    private readonly StackPanel conversation=new();
    private readonly ScrollViewer answers;
    private readonly FrameworkElement noAnswers=PanelLayout.Empty("messages-square","Nenhuma resposta ainda","Inicie o modo Perguntas e faça uma pergunta de estudo.");
    private readonly FrameworkElement noSpeech=PanelLayout.Empty("audio-lines","Nenhuma fala nesta sessão","As falas reconhecidas no modo Perguntas aparecem aqui.");
    private readonly ComboBox speech=new(){DisplayMemberPath=nameof(SessionTranscript.Label),MinHeight=34,VerticalContentAlignment=VerticalAlignment.Center,FontSize=12};
    private readonly DockPanel speechContent=new();
    private readonly TextBox heard=new(){IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,FontSize=13,BorderThickness=new Thickness(0),Padding=new Thickness(2,6,4,4)};
    private readonly TextBlock copyNotice=PanelLayout.Note("");
    private readonly Button copySpeech;
    private readonly TranscriptsView transcripts;
    internal SettingsView Settings {get;}
    internal AboutView About {get;}=new();
    internal UsageView Usage {get;}
    private IReadOnlyList<Turn> previousTurns=Array.Empty<Turn>();
    private IReadOnlyList<SessionTranscript> previousSpeech=Array.Empty<SessionTranscript>();
    private bool destroying;
    public bool DisplaysContent=>IsVisible&&WindowState!=WindowState.Minimized;

    public DashboardWindow(Controller controller)
    {
        this.controller=controller;
        Title="StudyWhisper";Width=420;Height=720;MinWidth=340;MinHeight=450;MaxWidth=840;
        WindowStartupLocation=WindowStartupLocation.Manual;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.CanResize;
        ShowInTaskbar=true;Topmost=true;UseLayoutRounding=true;Ui.Style(this);FontSize=12;
        System.Windows.Shell.WindowChrome.SetWindowChrome(this,new System.Windows.Shell.WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(4),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(8)});
        PanelIcons.StyleNavigation(this);
        var shell=new DockPanel{Margin=new Thickness(12,5,12,10)};
        Content=new Border{BorderBrush=Ui.Line,BorderThickness=new Thickness(1),Background=Brushes.White,Child=shell};

        var header=new DockPanel();
        settingsButton=PanelIcons.Button("settings-2","Configurações",()=>ShowModePage("Configurações"));
        aboutButton=PanelIcons.Button("info","Sobre",()=>ShowModePage("Sobre"));
        foreach(var button in new[]{PanelIcons.Button("x","Fechar painel",Hide),aboutButton,settingsButton})
        {
            DockPanel.SetDock(button,Dock.Right);header.Children.Add(button);
        }
        header.Children.Add(lamp);
        AutomationProperties.SetLiveSetting(activity,AutomationLiveSetting.Polite);
        var status=PanelLayout.Scroll(activity);status.VerticalAlignment=VerticalAlignment.Center;status.MaxHeight=80;
        header.Children.Add(status);
        DockPanel.SetDock(header,Dock.Top);shell.Children.Add(header);
        if(controller.HistoryNotice.Length>0)
        {
            var storageNotice=PanelLayout.Note(controller.HistoryNotice);DockPanel.SetDock(storageNotice,Dock.Top);shell.Children.Add(storageNotice);
        }
        controls=new CaptureControls(controller,compact:false){Margin=new Thickness(0,4,0,9)};
        DockPanel.SetDock(controls,Dock.Top);shell.Children.Add(controls);
        copyNotice.Visibility=Visibility.Collapsed;DockPanel.SetDock(copyNotice,Dock.Bottom);shell.Children.Add(copyNotice);

        answers=PanelLayout.Scroll(conversation);
        var answerPage=new Grid();answerPage.Children.Add(noAnswers);answerPage.Children.Add(answers);
        var heardPage=new Grid();heardPage.Children.Add(noSpeech);heardPage.Children.Add(speechContent);
        var heardToolbar=new DockPanel();
        copySpeech=PanelIcons.Button("copy","Copiar fala",()=>Copy(heard.Text));DockPanel.SetDock(copySpeech,Dock.Right);heardToolbar.Children.Add(copySpeech);heardToolbar.Children.Add(speech);
        DockPanel.SetDock(heardToolbar,Dock.Top);speechContent.Children.Add(heardToolbar);speechContent.Children.Add(heard);
        AutomationProperties.SetName(speech,"Falas desta sessão");AutomationProperties.SetName(heard,"Fala transcrita no modo Perguntas");
        speech.SelectionChanged+=(_,_)=>RenderSpeech();

        transcripts=new TranscriptsView(()=>controller.Recordings,controller.ConfirmClearRecordings,controller.LoadSavedRecordingsAsync);
        Settings=new SettingsView(controller);Usage=new UsageView(controller);
        pages.Items.Add(new TabItem{Header="Respostas",Content=answerPage});
        pages.Items.Add(new TabItem{Header="Falas",Content=heardPage});
        pages.Items.Add(new TabItem{Header="Transcrições",Content=transcripts});
        pages.Items.Add(new TabItem{Header="Uso",Content=Usage});
        AutomationProperties.SetName(pages,"Navegação do painel");
        var container=new Grid();
        shell.Children.Add(container);container.Children.Add(pages);container.Children.Add(secondary);
        var bar=new DockPanel{Margin=new Thickness(0,0,0,8)};
        back=PanelIcons.Button("arrow-left","Voltar ao painel",Back);
        pageTitle.Margin=new Thickness(4,0,0,0);
        bar.Children.Add(back);bar.Children.Add(pageTitle);
        var rule=new Border{Child=bar,BorderBrush=Ui.Line,BorderThickness=new Thickness(0,0,0,1),Margin=new Thickness(0,0,0,10)};
        DockPanel.SetDock(rule,Dock.Top);secondary.Children.Add(rule);secondary.Children.Add(detail);
        pages.SelectionChanged+=(_,e)=>{if(e.Source==pages){copyNotice.Visibility=Visibility.Collapsed;RefreshData(selectLatest:true);}};
        IsVisibleChanged+=(_,_)=>{if(DisplaysContent){controller.Popover.Hide();RefreshData(selectLatest:true);}};
        StateChanged+=(_,_)=>{if(DisplaysContent){controller.Popover.Hide();RefreshData(selectLatest:true);}};
        Closing+=(_,e)=>{if(!destroying){e.Cancel=true;Hide();}};
        KeyDown+=(_,e)=>
        {
            if(e.Key!=Key.Escape||e.Handled)return;
            if(detail.Content!=null)Back();else Hide();
            e.Handled=true;
        };
        controller.Orb.LocationChanged+=AnchorChanged;controller.Orb.SizeChanged+=AnchorResized;
    }

    public void Open(string page)
    {
        ShowModePage(page);
        Place();Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();
        RefreshControls();
    }

    private void Back()
    {
        var focus=detail.Content==Settings?settingsButton:aboutButton;
        SetDetail(null,"");RefreshData(selectLatest:true);focus.Focus();
    }
    private void SetDetail(FrameworkElement? view,string title)
    {
        pageTitle.Text=title;detail.Content=view;
        pages.Visibility=view is null?Visibility.Visible:Visibility.Collapsed;
        secondary.Visibility=view is null?Visibility.Collapsed:Visibility.Visible;
        settingsButton.Background=view==Settings?PanelLayout.Tint:Brushes.Transparent;
        aboutButton.Background=view==About?PanelLayout.Tint:Brushes.Transparent;
        copyNotice.Visibility=Visibility.Collapsed;
        if(view!=null&&IsVisible)back.Focus();
    }
    public void ShowModePage(string page)
    {
        if(page=="Configurações"){SetDetail(Settings,page);Settings.RefreshActions();return;}
        if(page=="Sobre"){SetDetail(About,page);return;}
        SetDetail(null,"");
        pages.SelectedItem=pages.Items.Cast<TabItem>().First(item=>Equals(item.Header,page));
        RefreshData(selectLatest:true);
    }

    private void Place()
    {
        var space=controller.Orb.AvailablePanelSpace(340,450);
        MaxWidth=Math.Min(840,space.Width);MinWidth=Math.Min(340,MaxWidth);Width=Math.Clamp(Width,MinWidth,MaxWidth);
        MaxHeight=space.Height;MinHeight=Math.Min(450,MaxHeight);Height=Math.Clamp(Height,MinHeight,MaxHeight);
        Left=space.Right-Width;Top=space.Top;
    }
    private void AnchorChanged(object? sender,EventArgs e){if(IsVisible)Place();}
    private void AnchorResized(object sender,SizeChangedEventArgs e)=>AnchorChanged(sender,e);
    public void RefreshControls()
    {
        if(!DisplaysContent)return;
        controls.Refresh();activity.Text=controller.CurrentActivity;
        lamp.Background=controller.Capturing?PanelLayout.Recording:Ui.Muted;
        if(detail.Content==Settings)Settings.RefreshActions();
    }

    internal void RecordingsChanged(bool cleared)=>transcripts.HistoryChanged(cleared);

    public void RefreshData(bool selectLatest=false)
    {
        if(!DisplaysContent)return;
        RefreshControls();
        if(detail.Content!=null)return;
        switch(pages.SelectedIndex)
        {
            case 0:RenderAnswers();break;
            case 1:RefreshSpeech();break;
            case 2:transcripts.Refresh(selectLatest);break;
        }
    }
    private void RenderAnswers()
    {
        var turns=controller.History;
        noAnswers.Visibility=turns.Count==0?Visibility.Visible:Visibility.Collapsed;
        answers.Visibility=turns.Count>0?Visibility.Visible:Visibility.Collapsed;
        if(previousTurns.SequenceEqual(turns))return;
        var reading=answers.VerticalOffset>1;
        var first=conversation.Children.OfType<FrameworkElement>().FirstOrDefault();
        var offset=answers.VerticalOffset;
        // Retain the existing Markdown rows when a new response arrives.
        var keep=Math.Min(previousTurns.Count,turns.Count);
        while(keep>0&&!previousTurns.TakeLast(keep).SequenceEqual(turns.Take(keep)))keep--;
        while(conversation.Children.Count>keep)conversation.Children.RemoveAt(conversation.Children.Count-1);
        foreach(var turn in turns.Skip(keep))conversation.Children.Insert(0,Answer(turn));
        previousTurns=turns.ToArray();
        if(reading&&first!=null&&conversation.Children.Contains(first))
        {
            answers.UpdateLayout();
            answers.ScrollToVerticalOffset(offset+first.TranslatePoint(new Point(),conversation).Y);
        }
        else answers.ScrollToTop();
    }
    private FrameworkElement Answer(Turn turn)
    {
        var row=new StackPanel{Margin=new Thickness(0,4,0,14)};
        var tools=new DockPanel();
        var copy=PanelIcons.Button("copy","Copiar resposta",()=>Copy(MarkdownContent.PlainText(turn.Answer)));
        DockPanel.SetDock(copy,Dock.Right);tools.Children.Add(copy);
        var question=Ui.Text(turn.Question,15);question.FontWeight=FontWeights.SemiBold;question.VerticalAlignment=VerticalAlignment.Center;
        question.Margin=new Thickness(0);tools.Children.Add(question);row.Children.Add(tools);
        row.Children.Add(MarkdownView.Render(turn.Answer));
        if(turn.Sources.Count>0)
        {
            var sources=Ui.Text("Fontes  ",12,Ui.Muted);
            foreach(var source in turn.Sources.Take(3))
            {
                if(!SafeLinks.TryParse(source.Url,out var uri))continue;
                var link=MarkdownView.Link(uri.Host,source.Url,MarkdownView.Open);
                link.ToolTip=source.Title+"\n"+uri.AbsoluteUri;sources.Inlines.Add(link);
                sources.Inlines.Add(new System.Windows.Documents.Run("  "));
            }
            row.Children.Add(sources);
        }
        return row;
    }
    private void RefreshSpeech()
    {
        var items=controller.SessionTranscripts;
        if(speech.ItemsSource is null||!previousSpeech.SequenceEqual(items))
        {
            previousSpeech=items;
            var id=(speech.SelectedItem as SessionTranscript)?.Id;
            speech.ItemsSource=items;speech.SelectedItem=items.FirstOrDefault(t=>t.Id==id)??items.FirstOrDefault();
            RenderSpeech();
        }
    }

    private void RenderSpeech()
    {
        heard.Text=(speech.SelectedItem as SessionTranscript)?.Text??"";
        speech.IsEnabled=speech.Items.Count>0;copySpeech.IsEnabled=heard.Text.Length>0;
        speechContent.Visibility=speech.Items.Count==0?Visibility.Collapsed:Visibility.Visible;
        noSpeech.Visibility=speech.Items.Count==0?Visibility.Visible:Visibility.Collapsed;
    }
    private void Copy(string value)
    {
        try{Clipboard.SetText(value);copyNotice.Visibility=Visibility.Collapsed;}
        catch(System.Runtime.InteropServices.COMException){copyNotice.Text="Área de transferência ocupada. Tente copiar novamente.";copyNotice.Visibility=Visibility.Visible;}
    }

    public void Destroy()
    {
        destroying=true;
        controller.Orb.LocationChanged-=AnchorChanged;controller.Orb.SizeChanged-=AnchorResized;
        Settings.Dispose();Close();
    }
}
