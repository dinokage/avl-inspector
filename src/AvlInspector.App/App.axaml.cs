using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using AvlInspector.App.Views;

namespace AvlInspector.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        // Any arguments are treated as a packet in hex: `AvlInspector 000000000000...`
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow(string.Join("", desktop.Args ?? []));

        base.OnFrameworkInitializationCompleted();
    }
}
