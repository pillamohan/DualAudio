using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Threading;
using DualAudio.Audio;
using System.IO;

namespace DualAudio
{
    class Preview
    {
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                var app=new Application();
                var view=new MainView(true);
                Window w=view.Window;
                w.ShowActivated=false;
                w.ShowInTaskbar=false;
                w.Left=-12000; w.Top=-12000;
                w.WindowStartupLocation=WindowStartupLocation.Manual;
                w.Show();
                var content=(FrameworkElement)w.Content;
                Action<string> save=delegate(string name)
                {
                    w.UpdateLayout();
                    w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
                    var bitmap=new RenderTargetBitmap((int)content.ActualWidth,(int)content.ActualHeight,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(content);
                    var png=new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    using(var file=File.Create("build\\"+name+".png")) png.Save(file);
                    var scroll=(ScrollViewer)w.FindName("Scroll");
                    Console.WriteLine("{0} {1} x {2}, scroll {3}",name,content.ActualWidth,content.ActualHeight,scroll.ScrollableHeight);
                };
                save("Main");
                ((Button)w.FindName("Settings")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                save("Settings");
                ((ScrollViewer)w.FindName("Scroll")).ScrollToBottom();
                save("Options");
                ((Button)w.FindName("Settings")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var c=(StackPanel)((Border)w.FindName("Second")).Child;
                var selector=(ComboBox)c.FindName("Pick");
                int index=selector.SelectedIndex;
                if(index>=0)
                {
                    for(int i=0;i<selector.Items.Count;i++)
                        if (i!=index && ((ComboBoxItem)selector.Items[i]).IsEnabled)
                        {
                            selector.SelectedIndex=i;
                            break;
                        }
                    selector.SelectedIndex=index;
                    if(selector.SelectedIndex!=index) throw new Exception("Selection lost");
                    var delay=(Slider)c.FindName("Delay");
                    delay.Value=120;
                    if(((TextBlock)c.FindName("Milliseconds")).Text!="120 ms" && delay.IsEnabled)
                        throw new Exception("Delay display");
                    delay.Value=0;
                    Console.WriteLine("Selector and delay control passed.");
                }
                if (args.Length>0) view.Smoke();
                w.Close();
                return 0;
            }
            catch(Exception e) {Console.Error.WriteLine(e);return 1;}
        }
    }
}
namespace DualAudio
{
    internal partial class MainView
    {
        internal void Smoke()
        {
            if(!available[0] || !available[1] || input==null) throw new Exception("Connect two outputs");
            Action<int> wait=delegate(int ms)
            {
                double end=StreamBase.Now+ms*.001;
                while(StreamBase.Now<end)
                {
                    Window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
                    Thread.Sleep(20);
                }
                Status();
                if(router.State.Fault!=null || router.TestError!=null) throw new Exception(router.State.Fault ?? router.TestError);
            };
            Run(true);
            wait(1650);
            if(!router.State.Active[0] || !router.State.Active[1]) throw new Exception("Start failed");
            Console.WriteLine("WPF start and both real endpoints passed.");
            int i=channel[0].Direct?1:0;
            var old=devices;
            Snapshot(new ScanData{Devices=Array.FindAll(old,d=>d.Id!=options.Id[i]),Master=master,Id=masterId},volumeGeneration);
            wait(520);
            if(!router.State.Active[1-i] || router.State.Active[i]) throw new Exception("Lost remaining endpoint");
            Snapshot(new ScanData{Devices=old,Master=master,Id=masterId},volumeGeneration);
            wait(1450);
            if(!router.State.Active[i]) throw new Exception("Reconnect failed");
            Console.WriteLine("Simulated loss and recovery using live endpoints passed.");
            Test(3);
            wait(4000);
            if(router.Testing || !router.State.Active[i]) throw new Exception("Test restoration failed");
            Console.WriteLine("Test Both and automatic route restoration passed.");
            Run(false); wait(500);
            if(router.State.Capturing) throw new Exception("Stop failed");
            Console.WriteLine("Stop passed.");
        }
    }
}