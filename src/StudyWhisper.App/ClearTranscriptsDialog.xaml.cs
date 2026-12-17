namespace StudyWhisper.App;

internal partial class ClearTranscriptsDialog : Window
{
    private readonly Controller controller;
    private bool deleting;

    internal ClearTranscriptsDialog(Controller controller)
    {
        this.controller=controller;
        InitializeComponent();
        if(!controller.CanClearRecordings)ShowBusy();
        Loaded+=(_,_)=>Cancel.Focus();
        Closing+=(_,e)=>e.Cancel=deleting;
        Delete.Click+=DeleteClicked;
    }

    private void ShowBusy()
    {
        Explanation.Text="Pare a transcrição e aguarde a conclusão antes de limpar o histórico.";
        Delete.IsEnabled=false;
    }

    private async void DeleteClicked(object sender,RoutedEventArgs e)
    {
        if(deleting)return;
        if(!controller.CanClearRecordings){ShowBusy();return;}
        deleting=true;
        Cancel.IsEnabled=Delete.IsEnabled=false;
        Explanation.Text="Apagando transcrições…";
        try
        {
            await controller.ClearRecordingsAsync();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            Explanation.Text="Não foi possível apagar todas as transcrições. Confira as permissões da pasta e tente novamente.";
            Cancel.IsEnabled=Delete.IsEnabled=true;
            Cancel.Focus();
            return;
        }
        finally{deleting=false;}
        Close();
    }
}
