using System.Windows.Automation;

namespace StudyWhisper.App;

internal static class PanelLayout
{
    public static readonly Brush Tint=new SolidColorBrush(Color.FromRgb(230,241,245));
    public static readonly Brush Recording=new SolidColorBrush(Color.FromRgb(157,54,59));
    public static TextBlock Label(string value, double size=12,Brush? color=null) => new()
    {
        Text=value,FontSize=size,Foreground=color??Ui.Ink,TextWrapping=TextWrapping.Wrap,
        VerticalAlignment=VerticalAlignment.Center,LineHeight=Math.Ceiling(1.45*size)
    };
    public static TextBlock Heading(string value)
    {
        var text=Label(value,14);
        text.FontWeight=FontWeights.SemiBold;
        text.Margin=new Thickness(0,0,0,6);
        return text;
    }
    public static TextBlock Note(string value)
    {
        var text=Label(value,12,Ui.Muted);
        text.Margin=new Thickness(0,0,0,8);
        return text;
    }
    public static Border Divider()=>new(){Background=Ui.Line,Height=1,Margin=new Thickness(0,12,0,12)};
    public static ScrollViewer Scroll(FrameworkElement content)=>new()
    {
        Content=content,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
        Padding=new Thickness(0,0,6,0),PanningMode=PanningMode.VerticalOnly
    };
    public static Expander Details(string label,FrameworkElement content,bool expanded=false,string? icon=null)
    {
        var heading=Label(label,13);
        heading.FontWeight=FontWeights.SemiBold;
        var header=new StackPanel{Orientation=Orientation.Horizontal};
        if(icon!=null){var symbol=PanelIcons.Icon(icon);symbol.Margin=new Thickness(0,0,6,0);header.Children.Add(symbol);}
        header.Children.Add(heading);
        var expander=new Expander{Header=header,Content=content,HorizontalContentAlignment=HorizontalAlignment.Stretch,
            BorderThickness=new Thickness(0),IsExpanded=expanded,Padding=new Thickness(0,8,0,0)};
        AutomationProperties.SetName(expander,label);
        return expander;
    }
    public static FrameworkElement Empty(string icon,string title,string hint)
    {
        var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,
            MaxWidth=284,Margin=new Thickness(12,16,12,28)};
        var symbol=PanelIcons.Icon(icon);
        symbol.Width=symbol.Height=24;
        stack.Children.Add(new Border{Background=Tint,Child=symbol,CornerRadius=new CornerRadius(14),
            Width=48,Height=48,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,12)});
        var header=Heading(title);header.TextAlignment=TextAlignment.Center;
        var text=Note(hint);text.TextAlignment=TextAlignment.Center;
        stack.Children.Add(header);stack.Children.Add(text);
        return stack;
    }
}
