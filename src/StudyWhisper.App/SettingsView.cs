namespace StudyWhisper.App;

internal sealed class SettingsView : DockPanel, IDisposable
{
    private sealed record SttOption(string Id, string Label, string? Benchmark = null)
    {
        public override string ToString() => Label;
    }

    private const string VoiceArena = "Voice Arena, conjunto privado de fala espontânea em PT-BR. Taxa de erro semântica (sWER).";
    private const string ArtificialAnalysis = "Artificial Analysis, índice geral de taxa de erro por palavra (AA-WER).";
    private static readonly SttOption[] RecommendedStt =
    [
        new("elevenlabs/scribe-v2-medical", "Scribe v2 Medical · 4,9% WER clínico (EN/FR/DE)",
            "MedDictate, avaliado pela ElevenLabs em ditado clínico em inglês, francês e alemão. Sem WER publicado para PT-BR."),
        new("microsoft/mai-transcribe-2", "MAI-Transcribe 2 · 5,89% sWER PT-BR", VoiceArena),
        new("mistralai/voxtral-mini-transcribe-3-0", "Voxtral Mini Transcribe 3 · 2,2% AA-WER geral", ArtificialAnalysis),
        new("mistralai/voxtral-small-transcribe-3-0", "Voxtral Small Transcribe 3 · 2,1% AA-WER geral", ArtificialAnalysis),
        new("elevenlabs/scribe-v2", "Scribe v2 · 6,43% sWER PT-BR", VoiceArena),
        new("google/gemini-3.5-transcribe", "Gemini 3.5 Transcribe · 6,18% sWER PT-BR", VoiceArena),
        new("openai/gpt-4o-transcribe", "GPT-4o Transcribe · 2,40% WER PT-BR", "Koedesk, fala lida do FLEURS PT-BR."),
        new("openai/whisper-large-v3-turbo", "Whisper Large V3 Turbo · 3,9% WER PT-BR", "Vozbench, fala lida do FLEURS PT-BR, com o provedor Groq."),
    ];

    private readonly Controller controller;
    private readonly ComboBox stt = new() { SelectedValuePath = nameof(SttOption.Id) };
    private readonly ComboBox jev=new(),answer=new();
    private readonly CheckBox memory=Option("Usar as dez últimas perguntas e respostas como contexto");
    private readonly CheckBox startup=Option("Iniciar com o Windows, com o microfone desligado");
    private readonly CheckBox zdr=Option("Exigir ZDR e negar a coleta de dados pelos modelos");
    private readonly CheckBox search=Option("Permitir pesquisa online quando necessária");
    private readonly CheckBox reduceMotion=Option("Reduzir movimento do indicador");
    private readonly CheckBox filter=Option("Filtrar silêncio na transcrição");
    private readonly TextBox close=new(),vad=new(),maxAudio=new();
    private readonly PasswordBox secret=new(){MinHeight=34,Padding=new Thickness(8),MaxLength=256};
    private readonly TextBlock notice=PanelLayout.Label("",12,Ui.Muted);
    private readonly TextBlock keyStatus=PanelLayout.Note("");
    private readonly CancellationTokenSource lifetime=new();
    private readonly Button save,validate,remove,refresh;
    private bool networking,hasKey,hasCandidate;
    private Model[] models=OpenRouter.BundledModels();
    internal ScrollViewer Scroller {get;}
    internal Expander Questions {get;}

    public SettingsView(Controller controller)
    {
        this.controller=controller;
        var footer=new DockPanel{Margin=new Thickness(0,6,0,0)};
        save=Ui.Button("Salvar",Save);save.Margin=new Thickness(6,0,0,0);save.MinWidth=84;
        save.FontSize=12;save.FontWeight=FontWeights.SemiBold;save.Background=PanelLayout.Tint;
        SetDock(save,Dock.Right);footer.Children.Add(save);footer.Children.Add(notice);
        SetDock(footer,Dock.Bottom);Children.Add(footer);
        var stack=new StackPanel{Margin=new Thickness(2,2,2,6)};
        Scroller=PanelLayout.Scroll(stack);Children.Add(Scroller);
        if(controller.Demo)stack.Children.Add(PanelLayout.Note("Demonstração offline com áudio e respostas simulados."));
        if(!controller.DependencyStatus.Available)
        {
            var dependencyNotice=PanelLayout.Note(controller.DependencyStatus.Message);
            stack.Children.Add(dependencyNotice);
            stack.Children.Add(Ui.Button("Verificar filtro local",()=>
            {
                if(!controller.CanChangeSettings){dependencyNotice.Text="Pare a transcrição antes de verificar o filtro.";return;}
                controller.CheckDependencies();
                dependencyNotice.Text=controller.DependencyStatus.Available?"Filtro disponível. Microfone desligado.":controller.DependencyStatus.Message;
            }));
        }

        hasKey=!controller.Demo&&controller.Store.HasKey;
        var keyPanel=new StackPanel();
        keyStatus.Text=hasKey?"Chave protegida pelo Windows neste usuário.":"Cole sua chave individual. A validação não gera uma resposta.";
        keyPanel.Children.Add(keyStatus);
        System.Windows.Automation.AutomationProperties.SetName(secret,"Chave individual do OpenRouter");
        keyPanel.Children.Add(secret);
        var keyButtons=new WrapPanel();
        validate=Ui.Button("Validar e salvar",()=>_=ValidateKey());keyButtons.Children.Add(validate);
        remove=Ui.Button("Remover chave",()=>
        {
            if(controller.Demo||!controller.CanChangeSettings)return;
            controller.Pause();controller.Store.RemoveKey();hasKey=false;secret.Clear();keyStatus.Text="Chave removida.";
            RefreshActions();
        });
        keyButtons.Children.Add(remove);keyPanel.Children.Add(keyButtons);
        stack.Children.Add(PanelLayout.Details("Chave do OpenRouter",keyPanel,!hasKey));
        stack.Children.Add(PanelLayout.Divider());
        var transcribe=new DockPanel();
        refresh=PanelIcons.Button("refresh-cw","Atualizar catálogo de modelos",()=>_=Refresh());
        SetDock(refresh,Dock.Right);transcribe.Children.Add(refresh);
        var heading=PanelLayout.Heading("Transcrição");heading.Margin=new Thickness(0);
        transcribe.Children.Add(heading);stack.Children.Add(transcribe);
        Field(stack,"Modelo de áudio para os dois modos",stt);
        stack.Children.Add(filter);
        stack.Children.Add(PanelLayout.Note("O Silero corta pausas longas no computador. Vozes muito baixas podem passar despercebidas. Desative para enviar todo o áudio."));
        stack.Children.Add(zdr);
        stack.Children.Add(PanelLayout.Note("A política vale para os dois modos e exige um provedor compatível."));
        stack.Children.Add(PanelLayout.Divider());

        var questions=new StackPanel();
        Questions=PanelLayout.Details("Opções de Perguntas",questions);
        stack.Children.Add(Questions);
        Field(questions,"Classificador de perguntas (JEV)",jev);
        Field(questions,"Modelo de resposta",answer);
        questions.Children.Add(memory);questions.Children.Add(search);
        questions.Children.Add(PanelLayout.Note("Cada resposta pode incluir uma busca paga na Exa, cuja retenção não é coberta pelo ZDR do modelo."));
        Field(questions,"Fechar o balão após 5 a 300 segundos",close);
        Field(questions,"Duração máxima da fala em Perguntas (3 a 30 s)",maxAudio);
        Field(questions,"Limiar de voz em Perguntas (0,3 a 0,8)",vad);
        questions.Children.Add(PanelLayout.Note("Valores mais baixos detectam vozes mais fracas e podem incluir mais ruído."));
        stack.Children.Add(PanelLayout.Divider());
        stack.Children.Add(PanelLayout.Heading("Aplicativo"));
        stack.Children.Add(reduceMotion);stack.Children.Add(startup);

        var s=controller.Settings;
        memory.IsChecked=s.Memory;search.IsChecked=s.EnableWebSearch;startup.IsChecked=s.StartWithWindows;
        zdr.IsChecked=s.RequireZdr;reduceMotion.IsChecked=s.ReduceMotion;filter.IsChecked=s.FilterRecordingSilence;
        close.Text=s.CloseSeconds.ToString();vad.Text=s.SpeechProbability.ToString(System.Globalization.CultureInfo.CurrentCulture);maxAudio.Text=s.MaxAudioSeconds.ToString();
        secret.PasswordChanged+=(_,_)=>{using var value=secret.SecurePassword;hasCandidate=value.Length>0;RefreshActions();};
        Populate(s.SttModel,s.JevModel,s.AnswerModel,includeSaved:true);RefreshActions();
        stt.ItemTemplate=ModelTemplate(nameof(SttOption.Label),nameof(SttOption.Benchmark));
        jev.ItemTemplate=answer.ItemTemplate=ModelTemplate(".");
        stt.DropDownOpened += (_, _) => _ = stt.Dispatcher.InvokeAsync(() =>
        {
            // WPF brings the current selection to the top when the popup opens.
            if (stt.IsDropDownOpen && stt.Template.FindName("DropDownScrollViewer", stt) is ScrollViewer dropdown)
                dropdown.ScrollToTop();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }
    public void RefreshActions()
    {
        var available=controller.CanChangeSettings&&!networking;
        save.IsEnabled=available;
        save.Content=controller.MonitoringEnabled?"Salvar e pausar":"Salvar";
        secret.IsEnabled=available&&!controller.Demo;
        remove.Visibility=hasKey?Visibility.Visible:Visibility.Collapsed;
        save.ToolTip=controller.RecordingActive?"Pare a transcrição para salvar as configurações.":"Salvar as alterações e desligar o microfone";
        ToolTipService.SetShowOnDisabled(save,true);
        validate.IsEnabled=available&&!controller.Demo&&hasCandidate;
        remove.IsEnabled=available&&!controller.Demo&&hasKey;
        refresh.IsEnabled=available&&!controller.Demo;
    }
    public void Dispose(){lifetime.Cancel();lifetime.Dispose();secret.Clear();}
    private static CheckBox Option(string label)
    {
        var box=new CheckBox{Content=PanelLayout.Label(label),HorizontalContentAlignment=HorizontalAlignment.Stretch,
            VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,5,0,6)};
        System.Windows.Automation.AutomationProperties.SetName(box,label);
        return box;
    }
    private static void Field(Panel panel,string label,Control control)
    {
        var caption=PanelLayout.Label(label,12,Ui.Muted);caption.Margin=new Thickness(0,0,0,4);
        panel.Children.Add(caption);
        control.MinHeight=34;control.FontSize=12;control.Margin=new Thickness(0,0,0,9);control.Padding=new Thickness(8,5,8,5);
        System.Windows.Automation.AutomationProperties.SetName(control,label);
        panel.Children.Add(control);
    }
    private static DataTemplate ModelTemplate(string labelPath,string? benchmarkPath=null)
    {
        var label=new FrameworkElementFactory(typeof(TextBlock));
        label.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding(labelPath));
        label.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);
        label.SetValue(MaxWidthProperty,440d);
        if(benchmarkPath is not null)label.SetBinding(ToolTipProperty,new System.Windows.Data.Binding(benchmarkPath));
        return new DataTemplate{VisualTree=label};
    }
    private void Populate(string sttId, string jevId, string answerId, bool includeSaved=false)
    {
        // The offline list is only a subset of the public catalog. Keep saved choices until an explicit refresh.
        HashSet<string> Options(Func<Model,bool> accepts,string saved)
        {
            var ids=models.Where(accepts).Select(m=>m.Id).ToHashSet();
            if(includeSaved&&!string.IsNullOrWhiteSpace(saved))ids.Add(saved);
            return ids;
        }
        var availableStt = Options(m=>m.IsStt,sttId);
        var recommended = RecommendedStt.Where(option => availableStt.Contains(option.Id));
        var remaining = availableStt.Except(RecommendedStt.Select(option => option.Id))
            .OrderBy(id => id).Select(id => new SttOption(id, id));
        stt.ItemsSource = recommended.Concat(remaining).ToArray();
        stt.SelectedValue = sttId;

        jev.ItemsSource=Options(m=>m.IsJev,jevId).Order().ToArray();
        jev.SelectedItem=jevId;
        answer.ItemsSource=Options(m=>m.IsChat,answerId).Order().ToArray();
        answer.SelectedItem=answerId;
    }
    private async Task Refresh()
    {
        if(networking||controller.Demo||!controller.CanChangeSettings)return;networking=true;RefreshActions();notice.Text="Atualizando catálogo público…";
        try
        {
            var api=controller.ManagementApi();var all=await Task.WhenAll(api.ModelsAsync("transcription",lifetime.Token),api.ModelsAsync("decisions",lifetime.Token),api.ModelsAsync("text",lifetime.Token));
            var s=stt.SelectedValue as string??controller.Settings.SttModel;var j=jev.SelectedItem as string??controller.Settings.JevModel;var a=answer.SelectedItem as string??controller.Settings.AnswerModel;
            models=all.SelectMany(x=>x).DistinctBy(x=>x.Id).ToArray();Populate(s,j,a);notice.Text="Catálogo atualizado. Modelos retirados ficam sem seleção.";
        }
        catch(OperationCanceledException) {} catch(Exception ex) {notice.Text=ex is ApiException?ex.Message:"Não foi possível atualizar o catálogo. Verifique a conexão.";} finally {networking=false;RefreshActions();}
    }
    private async Task ValidateKey()
    {
        if(networking||controller.Demo)return;if(!controller.CanChangeSettings){notice.Text="Pare a transcrição antes de alterar a chave.";return;}networking=true;RefreshActions();controller.Pause();var candidate=secret.Password.Trim();secret.Clear();keyStatus.Text="Validando…";
        try
        {await controller.ManagementApi().ValidateKeyAsync(candidate,lifetime.Token);lifetime.Token.ThrowIfCancellationRequested();controller.Store.SaveKey(candidate);hasKey=true;keyStatus.Text="Chave validada e protegida pelo Windows. Monitoramento pausado.";}
        catch(OperationCanceledException) {} catch(Exception ex) {keyStatus.Text=ex is ApiException?ex.Message:"Não foi possível validar ou guardar a chave.";} finally {candidate="";networking=false;RefreshActions();}
    }
    private void Save()
    {
        if(!controller.CanChangeSettings){notice.Text="Pare a transcrição antes de salvar as configurações.";return;}
        try
        {
            var s=controller.Settings with {SttModel=stt.SelectedValue as string??"",JevModel=jev.SelectedItem as string??"",AnswerModel=answer.SelectedItem as string??"",Memory=memory.IsChecked==true,StartWithWindows=startup.IsChecked==true,RequireZdr=zdr.IsChecked==true,EnableWebSearch=search.IsChecked==true,
                FilterRecordingSilence=filter.IsChecked==true,ReduceMotion=reduceMotion.IsChecked==true,CloseSeconds=int.Parse(close.Text),SpeechProbability=double.Parse(vad.Text,System.Globalization.CultureInfo.CurrentCulture),MaxAudioSeconds=int.Parse(maxAudio.Text)};
            s.Validate();if(s.SttModel.Length==0)throw new ArgumentException("Selecione um modelo de transcrição.");
            controller.Save(s);notice.Text="Configurações salvas. Monitoramento pausado.";
        }
        catch(Exception ex) when(ex is FormatException or OverflowException or ArgumentException) {notice.Text=ex is ArgumentException?ex.Message:"Confira os valores numéricos.";}
        catch {notice.Text="Não foi possível salvar as configurações ou a inicialização com Windows.";}
    }
}
