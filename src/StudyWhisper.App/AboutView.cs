using System.Windows.Documents;

namespace StudyWhisper.App;

internal sealed class AboutView : DockPanel
{
    internal static string Version=>typeof(AboutView).Assembly.GetName().Version!.ToString(3);
    internal Expander Guide {get;}
    internal ScrollViewer Scroller {get;}

    public AboutView()
    {
        var stack=new StackPanel{Margin=new Thickness(2,6,2,4)};
        Scroller=PanelLayout.Scroll(stack);
        Children.Add(Scroller);
        var brand=new DockPanel{Margin=new Thickness(0,0,0,6)};
        var logo=PanelIcons.Icon("audio-lines");logo.Width=logo.Height=28;
        brand.Children.Add(new Border{Width=52,Height=52,CornerRadius=new CornerRadius(14),
            Background=PanelLayout.Tint,Child=logo,Margin=new Thickness(0,0,12,0)});
        var identity=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        var title=PanelLayout.Label("StudyWhisper",19);title.FontWeight=FontWeights.SemiBold;
        identity.Children.Add(title);
        identity.Children.Add(PanelLayout.Label($"Versão {Version} · Windows x64",12,Ui.Muted));
        brand.Children.Add(identity);stack.Children.Add(brand);
        stack.Children.Add(PanelLayout.Divider());
        Feature("file-text","Transcrição","Converte a fala em texto e salva o histórico neste computador. O filtro local reduz os envios de silêncio.");
        Feature("messages-square","Perguntas","Identifica perguntas de estudo e exibe as respostas no painel ou no balão.");
        Feature("audio-lines","Uso da sessão","Mostra o áudio captado, as pausas filtradas e os custos informados pelo serviço.");
        stack.Children.Add(PanelLayout.Divider());
        stack.Children.Add(PanelLayout.Heading("Documentação"));
        var guideContent=new StackPanel();
        Guide=PanelLayout.Details("Guia de uso offline",guideContent,icon:"book-open");
        Guide.Expanded+=(_,_)=>
        {
            if(guideContent.Children.Count!=0)return;
            using var stream=typeof(AboutView).Assembly.GetManifestResourceStream("StudyWhisper.GUIA.md")!;
            using var reader=new StreamReader(stream);
            guideContent.Children.Add(MarkdownView.Render(reader.ReadToEnd()));
        };
        stack.Children.Add(Guide);
        var links=PanelLayout.Label("");
        links.Margin=new Thickness(0,12,0,0);
        Hyperlink Link(string label,string path)
        {
            var link=MarkdownView.Link(label,"https://github.com/rnahumaf/StudyWhisper"+path,MarkdownView.Open);
            link.Focusable=true;
            return link;
        }
        links.Inlines.Add(Link("Projeto no GitHub",""));
        links.Inlines.Add(new Run("   ·   "));
        links.Inlines.Add(Link("Licença MIT","/blob/main/LICENSE"));
        stack.Children.Add(links);

        void Feature(string icon,string name,string detail)
        {
            var row=new DockPanel{Margin=new Thickness(0,4,0,6)};
            var image=PanelIcons.Icon(icon);
            image.VerticalAlignment=VerticalAlignment.Top;image.Margin=new Thickness(0,1,10,0);
            row.Children.Add(image);
            var body=new StackPanel();
            var caption=PanelLayout.Label(name,13);caption.FontWeight=FontWeights.SemiBold;
            body.Children.Add(caption);body.Children.Add(PanelLayout.Label(detail,12,Ui.Muted));
            row.Children.Add(body);stack.Children.Add(row);
        }
    }
}
