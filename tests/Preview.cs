using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Threading;
using DualAudio.Audio;
using System.IO;
using System.Linq;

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
                if (view.EnableThird())
                {
                    save("Three");
                    double width=w.Width;
                    w.Width=715;
                    save("Compact");
                    w.Width=width;
                    w.UpdateLayout();
                    view.SetThird(false);
                }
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
                if (args.Length>0) view.Smoke(args.Contains("three"));
                else view.AvailabilityChecks();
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
        internal void SetThird(bool enabled)
        {
            var toggle=Get<CheckBox>("ThirdEnabled");
            if(toggle.IsChecked==enabled) return;
            toggle.IsChecked=enabled;
            toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            channel[2].Pick.IsDropDownOpen=false;
            Window.UpdateLayout();
        }

        internal bool EnableThird()
        {
            if(ActiveCount!=2) return false;
            SetThird(true);
            if(ActiveCount!=2 || !Get<Button>("Start").IsEnabled || ActiveMask!=3)
                throw new Exception("An empty third output blocked two-device mode.");
            var pick=channel[2].Pick;
            foreach(var item in pick.Items.Cast<ComboBoxItem>())
                if(options.Id.Contains(item.Uid) && item.IsEnabled) throw new Exception("Duplicate selection offered");
            var third=devices.FirstOrDefault(d=>d.Active && d.Bus=="Bluetooth" && !UsedElsewhere(d,2) &&
                d.Name.IndexOf("hands-free",StringComparison.OrdinalIgnoreCase)<0);
            if(third==null) { SetThird(false); return false; }
            pick.SelectedItem=pick.Items.Cast<ComboBoxItem>().First(x=>x.Uid==third.Id);
            if(ActiveMask!=7 || !channel[2].Test.IsEnabled || Get<TextBlock>("GroupTestText").Text!="Test all three")
                throw new Exception("Third selection failed");
            if(!channel[2].Direct)
            {
                channel[2].Delay.Value=125;
                if(channel[2].Levels.Delay!=125) throw new Exception("Third delay");
                channel[2].Delay.Value=0;
            }
            Console.WriteLine("Optional third output, duplicate exclusion and test group passed.");
            return true;
        }

        // Synthetic selectors only. Never start audio or change Windows volume here.
        internal void AvailabilityChecks()
        {
            var list=new[] {
                new Endpoint {Id="A",Name="A",Bus="Bluetooth",Container="1",State=1,Default=true},
                new Endpoint {Id="B",Name="B",Bus="Bluetooth",Container="2",State=1},
                new Endpoint {Id="C",Name="C",Bus="Bluetooth",Container="3",State=1},
                new Endpoint {Id="B2",Name="Other B profile",Bus="Bluetooth",Container="2",State=1}
            };
            options.Id=new[]{"A","B",""};
            options.Name=new[]{"A","B",""};
            Action<Endpoint[]> scan=entries=>Snapshot(new ScanData{Devices=entries,Master=60,Id="A"},volumeGeneration);
            scan(list);
            if(!EnableThird()) throw new Exception("Cannot enable a third output");
            if(channel[2].Pick.Items.Cast<ComboBoxItem>().Any(c=>c.Uid=="B2" && c.IsEnabled))
                throw new Exception("Other Bluetooth profile selectable");
            scan(list.Take(2).ToArray());
            if(ActiveMask!=3 || !Get<Button>("Start").IsEnabled) throw new Exception("Saved offline output 3 blocked start");
            scan(new[]{list[0],list[2]});
            if(ActiveMask!=5 || !Get<Button>("Start").IsEnabled) throw new Exception("Outputs 1 and 3 blocked");
            scan(new[]{list[0]});
            if(ActiveMask!=1 || Get<Button>("Start").IsEnabled) throw new Exception("One device should not be sufficient");
            scan(list);
            if(ActiveMask!=7) throw new Exception("Third output not restored");
            options.Reconnect=false;
            scan(list.Take(2).ToArray()); scan(list);
            if(ActiveMask!=3) throw new Exception("Unexpected auto-reconnect");
            Get<Button>("Retry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(ActiveMask!=7) throw new Exception("Manual reconnect failed");
            list[2].Default=true; list[0].Default=false;
            Snapshot(new ScanData{Devices=list,Id="C",Master=55},volumeGeneration);
            if(!channel[2].Direct || channel[2].Delay.IsEnabled || !channel[0].Delay.IsEnabled)
                throw new Exception("Direct output 3 was not recognized");
            // Remove the source from the selection to test linked gain without touching system volume.
            list[2].Default=false;
            scan(list);
            options.Link=true;
            channel[2].Volume.Value=31;
            if(channel.Any(c=>c.Levels.Volume!=31)) throw new Exception("Link volumes did not reach every slot");
            SetThird(false);
            if(ActiveMask!=3 || options.Id[2]!="") throw new Exception("Third selection not cleared");
            Console.WriteLine("Offline settings, two-of-three readiness, link, profile exclusion, manual recovery and direct slot 3 passed.");
        }

        internal void Smoke(bool three)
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
            if(three && !EnableThird()) throw new Exception("Connect three Bluetooth outputs");
            Run(true);
            wait(3000);
            if(!router.State.Active[0] || !router.State.Active[1]) throw new Exception("Start failed");
            if(three)
            {
                if(!router.State.Active[2]) throw new Exception("Missing third stream");
                Console.WriteLine("WPF start on three live endpoints passed.");
                var saved=devices;
                Action<int> exclude=delegate(int removed) {
                    Snapshot(new ScanData{Devices=saved.Where(d=>removed<0 || d.Id!=options.Id[removed]).ToArray(),
                        Master=master,Id=masterId},volumeGeneration);
                };
                for(int slot=2;slot>=0;slot--)
                {
                    if(channel[slot].Direct) continue;
                    exclude(slot);
                    wait(850);
                    if(router.State.Active[slot] || router.State.Active.Count(v=>v)!=2 ||
                        ActiveCount!=2 || ActiveMask!=(7 ^ (1<<slot)) ||
                        Get<TextBlock>("GroupTestText").Text!="Test both")
                        throw new Exception("Loss of output "+(slot+1)+" interrupted another output");
                    exclude(-1);
                    wait(2300);
                    if(!router.State.Active.All(v=>v)) throw new Exception("Third-mode reconnect failed");
                }
                Console.WriteLine("3 to 2 to 3 with simulated removals on live streams passed.");
                SetThird(false); wait(800);
                if(router.State.Active[2] || !router.State.Active[0] || !router.State.Active[1] ||
                    !String.IsNullOrEmpty(options.Id[2])) throw new Exception("Removing optional output failed");
                Run(false); wait(600);
                if(router.State.Capturing) throw new Exception("Stop failed");
                Console.WriteLine("Live switch back to two and stop passed.");
                return;
            }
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
            wait(6000);
            if(router.Testing || !router.State.Active[i]) throw new Exception("Test restoration failed");
            Console.WriteLine("Test Both and automatic route restoration passed.");
            Run(false); wait(500);
            if(router.State.Capturing) throw new Exception("Stop failed");
            Console.WriteLine("Stop passed.");
        }
    }
}