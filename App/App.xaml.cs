using System.IO;
using System.Windows;

namespace Ars;

public partial class App : Application
{
    Mutex? instance;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        instance = new Mutex(true, "Local\\ArtistReferenceStudio.Window", out bool primary);
        if (!primary)
        {
            MessageBox.Show("Artist Reference Studio is already running.", "Artist Reference Studio");
            Shutdown();
            return;
        }
        string baseDir = AppContext.BaseDirectory;
        string folder = File.Exists(Path.Combine(baseDir, "portable.flag"))
            ? Path.Combine(baseDir, "Data")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArtistReferenceStudio");
        var main = new MainWindow(folder, e.Args.FirstOrDefault());
        MainWindow = main;
        main.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        instance?.Dispose();
        base.OnExit(e);
    }
}
