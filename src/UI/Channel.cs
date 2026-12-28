using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Media;
using System.Windows.Automation;
using DualAudio.Audio;

namespace DualAudio
{
    internal sealed class Channel
    {
        readonly StackPanel root;
        internal readonly Slider Volume, Delay;
        internal readonly ComboBox Pick;
        internal readonly Button Test;
        internal bool Direct;
        internal readonly Levels Levels = new Levels();
        T Part<T>(string name) where T:class { return root.FindName(name) as T; }

        internal Channel(Border frame,int i)
        {
            root=(StackPanel)MainView.Load("Output.xaml");
            frame.Child=root;
            string label="Output "+(i+1);
            Part<TextBlock>("Title").Text=label;
            Part<TextBlock>("TestText").Text="Test output "+(i+1);
            if (i==1)
            {
                Part<Border>("Tile").Background=MainView.Brush("#F1ECFF");
                Part<Path>("DeviceIcon").Stroke=MainView.Brush("#7751CF");
            }
            else if (i==2)
            {
                Part<Border>("Tile").Background=MainView.Brush("#DDF6F5");
                Part<Path>("DeviceIcon").Stroke=MainView.Brush("#087E83");
            }
            Volume=Part<Slider>("Volume"); Delay=Part<Slider>("Delay");
            Pick=Part<ComboBox>("Pick"); Test=Part<Button>("Test");
            AutomationProperties.SetName(Pick,label);
            AutomationProperties.SetName(Volume,label+" volume");
            AutomationProperties.SetName(Delay,label+" delay");
        }

        internal void Describe(Endpoint item,bool selected,bool direct,bool active,bool hasMaster,int vol,int delay)
        {
            Direct=direct;
            Part<TextBlock>("Connection").Text=active?"Connected":selected?"Offline":"Select";
            Part<TextBlock>("Connection").Foreground=MainView.Brush(active?"#08734A":"#596782");
            Part<Ellipse>("Dot").Fill=MainView.Brush(active?"#12945E":"#8393AE");
            Part<Border>("Badge").Background=MainView.Brush(active?"#E5F7EE":"#EFF2F7");
            Part<TextBlock>("Details").Text=item==null?(selected?"Device unavailable":"Select a playback device"):item.Details;
            Part<TextBlock>("VolumeTitle").Text=direct?"Windows volume":"Volume";
            Volume.ToolTip=direct?"Changes the Windows master volume for this device":"Volume of the mirrored stream";
            Volume.IsEnabled=active && (!direct || hasMaster);
            Delay.IsEnabled=active && !direct;
            Delay.ToolTip=direct?"This output plays directly from Windows. Choose a separate source to delay it.":"Delay this output from 0 to 500 ms";
            Volume.Value=vol;
            Delay.Value=direct?0:delay;
            Readouts();
        }

        internal void Readouts()
        {
            Part<TextBlock>("Percent").Text=Direct && !Volume.IsEnabled?"—":((int)Volume.Value)+"%";
            Part<TextBlock>("Milliseconds").Text=Direct?"Windows direct":((int)Delay.Value)+" ms";
        }
    }
}