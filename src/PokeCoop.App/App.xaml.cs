using System.Windows;
using PokeCoop.App.Services;
using PokeCoop.App.Views;
using PokeCoop.Core.Net;
namespace PokeCoop.App;

public partial class App : Application
{
    [STAThread]
    static void Main()
    {
        // Doit rester la première ligne : pendant une installation, le programme est relancé juste pour ça.
        // Une mise à jour ne s'installe que si le joueur la demande.
        Velopack.VelopackApp.Build().SetAutoApplyOnStartup(false).Run();
        var app = new App(); app.InitializeComponent(); app.Run();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AppDomain.CurrentDomain.UnhandledException += (_, x) => AppState.Log("[arrêt] " + x.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, x) => { AppState.Log("[tâche] " + x.Exception); x.SetObserved(); };
        DispatcherUnhandledException += (_, x) =>
        {
            AppState.Log("[interface] " + x.Exception); x.Handled = true;
            if (MainWindow is MainWindow w) w.Toast("Quelque chose a échoué : " + x.Exception.Message, NoticeKind.Bad); else { MessageBox.Show(x.Exception.Message, "PokeCoop"); Shutdown(1); }
        };
        try { AppState.Load(); }
        catch (Exception x) { MessageBox.Show("PokeCoop ne peut pas écrire dans son dossier de données :\n" + AppState.DataDir + "\n\n" + x.Message, "PokeCoop"); Shutdown(1); return; }
        CoopSession.FallbackAvatars = PixelArt.Avatar;
        MainWindow = new MainWindow(); MainWindow.Show();
    }
}
