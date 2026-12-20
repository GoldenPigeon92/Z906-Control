using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using Z906.Web;

internal sealed partial class Program
{
    private static Task Main(string[] args)
    {
        App.BrowserUrl = args.Length > 0 ? args[0] : "";
        return BuildAvaloniaApp()
            .WithInterFont()
            .StartBrowserAppAsync("out");
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>();
}
