using System.Windows.Threading;

namespace StudyWhisper.App;

internal sealed class UsageView : DockPanel
{
    private readonly Controller controller;
    private readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(1)};
    private readonly StackPanel stack=new(){Margin=new Thickness(2,6,2,4)};
    private readonly TextBlock monitored,detected,sent,filtered,skipped,stt,jev,answers;
    internal TextBlock Cost {get;}=PanelLayout.Note("");
    internal TextBlock Details {get;}=PanelLayout.Note("");
    internal string Sent=>sent.Text;
    internal ScrollViewer Scroller {get;}

    public UsageView(Controller controller)
    {
        this.controller=controller;
        Scroller=PanelLayout.Scroll(stack);Children.Add(Scroller);
        stack.Children.Add(PanelLayout.Heading("Áudio desta sessão"));
        monitored=Row("Tempo monitorado");sent=Row("Enviado para transcrição");
        filtered=Row("Silêncio retirado dos envios");skipped=Row("Blocos sem envio");
        detected=Row("Fala detectada");
        stack.Children.Add(PanelLayout.Note("O filtro estima a presença de voz. Os tempos de envio e de silêncio retirado incluem as bordas dos blocos."));
        stack.Children.Add(PanelLayout.Divider());
        stack.Children.Add(PanelLayout.Heading("Chamadas e custos"));
        stt=Row("Transcrição");jev=Row("Classificação");answers=Row("Resposta");
        stack.Children.Add(Cost);
        stack.Children.Add(PanelLayout.Note("As tentativas que falharam também entram na contagem. Não há teto interno de gasto."));
        stack.Children.Add(PanelLayout.Details("Diagnóstico da captura",Details));
        timer.Tick+=(_,_)=>Update();
        IsVisibleChanged+=(_,_)=>
        {
            if(IsVisible){Update();timer.Start();}
            else timer.Stop();
        };
    }
    private TextBlock Row(string label)
    {
        var row=new DockPanel{Margin=new Thickness(0,3,0,7)};
        var value=PanelLayout.Label("",13,Ui.Accent);value.FontWeight=FontWeights.SemiBold;
        value.Margin=new Thickness(10,0,0,0);
        SetDock(value,Dock.Right);row.Children.Add(value);row.Children.Add(PanelLayout.Label(label));
        stack.Children.Add(row);return value;
    }
    private void Update()
    {
        var s=controller.Counters.Snapshot();
        monitored.Text=$"{s.MonitoredSeconds:N1} s";sent.Text=$"{s.SttSeconds:N1} s";
        filtered.Text=$"{s.FilteredSeconds:N1} s";skipped.Text=s.SilentWindows.ToString();
        detected.Text=$"{s.DetectedSpeechSeconds:N1} s";
        stt.Text=s.SttCalls.ToString();jev.Text=s.JevCalls.ToString();answers.Text=s.AnswerCalls.ToString();
        Cost.Text=s.CostText;
        Details.Text=$"Cortes com sobreposição · {s.Boundaries}\n"+
            $"Perguntas na fila · {s.QueueDepth}/2\nDescartes locais · {s.LocalRejected}\n"+
            $"Excesso · {s.QueueOverflow}   Expiração · {s.QueueExpired}   Cancelamento · {s.QueuedCancelled}\n"+
            $"Buffers cancelados · {s.BufferedDiscarded}\n{controller.UsageDiagnostic}\n{controller.CaptureDiagnostic}";
    }
}
