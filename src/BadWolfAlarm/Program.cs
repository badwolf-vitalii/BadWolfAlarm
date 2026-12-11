using System;
using System.Threading;
using System.Windows;

namespace BadWolfAlarm;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        using var mutex = new Mutex(true, "Local\\BadWolfAlarm", out bool first);
        if (!first)
        {
            MessageBox.Show("BadWolfAlarm is already running. Open it from the system tray.");
            return;
        }
        try
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var window = new MainWindow(Storage.Load());
            app.MainWindow = window;
            if (!window.StartMinimized && !Array.Exists(args, x => x == "--tray")) window.Show();
            app.Run();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "BadWolfAlarm", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
}
