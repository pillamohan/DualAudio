using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Reflection;

[assembly: AssemblyTitle("DualAudio")]
[assembly: AssemblyProduct("DualAudio")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace DualAudio
{
    internal static class App
    {
        [STAThread]
        static int Main(string[] args)
        {
            bool created;
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\DualAudio.Open.64",out created))
            {
                if(!created) { signal.Set(); return 0; }
                try
                {
                    var app=new Application { ShutdownMode=ShutdownMode.OnMainWindowClose };
                    var view=new MainView(false);
                    app.MainWindow=view.Window;
                    var registration=ThreadPool.RegisterWaitForSingleObject(signal,delegate {
                        app.Dispatcher.BeginInvoke(new Action(view.Restore));
                    },null,Timeout.Infinite,false);
                    if(Array.IndexOf(args,"--tray")<0) view.Window.Show();
                    int result=app.Run();
                    registration.Unregister(null);
                    return result;
                }
                catch(Exception e)
                {
                    MessageBox.Show(e.GetBaseException().Message,"DualAudio",MessageBoxButton.OK,MessageBoxImage.Error);
                    return 1;
                }
            }
        }
    }
}