using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Z906.Shared.Views;

public partial class AboutView : UserControl
{
    public AboutView()
    {
        InitializeComponent();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}
