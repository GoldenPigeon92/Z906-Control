using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Z906.Shared.ViewModels;
using Z906.Shared.Views;
using Z906.Web.Services;

namespace Z906.Web;

public partial class App : Application
{
    public static string BrowserUrl { get; set; } = "";

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var store = string.IsNullOrWhiteSpace(BrowserUrl) ? null : new WebServerUrlStore(BrowserUrl);
        var viewModel = new MainViewModel(store);
        viewModel.HostedView = new AboutView { DataContext = viewModel };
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
