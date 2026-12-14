using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Z906.Shared.ViewModels;
using Z906.Shared.Views;

namespace Z906.Web;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var viewModel = new MainViewModel();
        var view = new MainView
        {
            DataContext = viewModel,
        };
        viewModel.Start();

        if (ApplicationLifetime is IActivityApplicationLifetime activity)
            activity.MainViewFactory = () => view;
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
            singleView.MainView = view;

        base.OnFrameworkInitializationCompleted();
    }
}
