using System.Runtime.InteropServices;
using System.Windows;

namespace Stanex;

/// <summary>Stanex, the startup animations executor. For now: plays the build of the desktop once, then ends (also with --try).</summary>
static class App
{
    [STAThread]
    static void Main(string[] arguments)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            double scale = GetDpiForSystem() / 96.0;
            // The picture first, before anything of Stanex is on the screen.
            var screen = Screen.Main;
            var picture = Screen.Picture();
            var layers = Plan.Of(Screen.Read(scale));
            var tour = new Tour(picture, screen, scale, layers);
            tour.Show();
            tour.Activate(); // for Esc
            await tour.Finished;
            app.Shutdown();
        };
        app.Run();
    }

    [DllImport("user32")] static extern uint GetDpiForSystem();
}
