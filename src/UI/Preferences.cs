using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;

namespace DualAudio
{
    internal partial class MainView
    {
        CheckBox virtualOption;
        TextBlock diagnostic, virtualInfo;

        void Preferences()
        {
            var general=Get<StackPanel>("General");
            Heading(general,"Application");
            Toggle(general,"Start with Windows",Settings.Startup, v=>Settings.Startup=v);
            Toggle(general,"Minimize to system tray",options.Tray, v=>options.Tray=v);
            Toggle(general,"Automatically reconnect devices",options.Reconnect, v=>{
                options.Reconnect=v;
                if(v) { Array.Clear(hold,0,hold.Length); holdSource=false; }
                revision++;
                Populate();
            });
            Toggle(general,"Remember selected devices",options.Remember, v=>options.Remember=v);
            var audio=Get<StackPanel>("Audio");
            Heading(audio,"Audio & synchronization");
            Choice(audio,"Buffer size", new[]{"45 ms","70 ms","110 ms","160 ms"},
                Array.IndexOf(new[]{45,70,110,160}, options.Buffer), n=>options.Buffer=new[]{45,70,110,160}[n]);
            Choice(audio,"Sample rate",new[]{"Match source","44,100 Hz","48,000 Hz"},
                Array.IndexOf(new[]{0,44100,48000},options.Rate), n=>options.Rate=new[]{0,44100,48000}[n]);
            Choice(audio,"Audio format",new[]{"32-bit float · stereo","16-bit PCM · stereo"},options.Pcm?1:0, n=>options.Pcm=n==1);
            Toggle(audio,"Align outputs using device timestamps",options.Align, v=>{ options.Align=v; revision++; Submit(); });
            Toggle(audio,"Automatic drift correction",options.Drift, v=>{ options.Drift=v; Submit(); });
            Note(audio,"With alignment on, test your outputs to measure extra device delay for this session. For dropouts, increase the buffer. Add delay to a mirror that plays early. Windows controls direct playback.");
            Button reset=new Button{Content="Reset all delays",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,12,0,0)};
            reset.Click+=delegate { Array.Clear(options.Delay,0,options.Delay.Length); Populate(); Dirty(); };
            audio.Children.Add(reset);
            var win=Get<StackPanel>("WindowsOptions");
            Heading(win,"Windows audio");
            virtualOption=new CheckBox{Content="Use DualAudio as Windows default output",IsEnabled=false,Margin=new Thickness(0,12,0,0)};
            virtualOption.Click+=delegate {
                virtualOption.IsChecked=false;
                options.Source=""; Populate(); Dirty(); Open("ms-settings:sound");
            };
            win.Children.Add(virtualOption);
            virtualInfo=Note(win,"");
            var links=new StackPanel { Orientation=Orientation.Horizontal, Margin=new Thickness(0,12,0,8) };
            foreach (string caption in new[]{"Sound settings","Bluetooth settings","Open log folder"})
            {
                var b=new Button{Content=caption,Margin=new Thickness(0,0,8,0)};
                b.Click+=delegate {
                    if(caption=="Open log folder") { System.IO.Directory.CreateDirectory(Settings.Folder); Open(Settings.Folder); }
                    else Open(caption=="Sound settings"?"ms-settings:sound":"ms-settings:bluetooth");
                };
                links.Children.Add(b);
            }
            win.Children.Add(links);
            Toggle(win,"Diagnostic logging",options.Debug,v=>{ options.Debug=v; options.Log("Logging enabled"); });
            diagnostic=Note(win,"");
        }

        void Open(string target)
        {
            try { Process.Start(new ProcessStartInfo(target){UseShellExecute=true}); }
            catch(Exception e) { Alert(e.Message); }
        }

        void Heading(StackPanel panel,string text)
        {
            panel.Children.Add(new TextBlock{ Text=text,FontSize=17,FontWeight=FontWeights.SemiBold });
        }

        TextBlock Note(StackPanel panel,string text)
        {
            var label=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,0),
                Foreground=Brush("#586781"),FontSize=13};
            panel.Children.Add(label);
            return label;
        }

        void Toggle(StackPanel panel,string text,bool value,Action<bool> apply)
        {
            var box=new CheckBox{Content=text,IsChecked=value,Margin=new Thickness(0,14,0,1)};
            box.Click+=delegate {
                try { apply(box.IsChecked==true); Dirty(); }
                catch(Exception e) { box.IsChecked=box.IsChecked!=true; Alert(e.Message); }
            };
            panel.Children.Add(box);
        }

        void Choice(StackPanel panel,string title,string[] labels,int index,Action<int> apply)
        {
            var row=new DockPanel {Margin=new Thickness(0,12,0,0)};
            var box=new ComboBox{Width=240,Height=37};
            foreach (string label in labels) box.Items.Add(new ComboBoxItem {Tag=label,Content=label});
            box.SelectedIndex=index;
            box.SelectionChanged+=delegate { apply(box.SelectedIndex); revision++; Submit(); Dirty(); };
            DockPanel.SetDock(box,Dock.Right);
            row.Children.Add(box);
            row.Children.Add(new TextBlock{Text=title,VerticalAlignment=VerticalAlignment.Center});
            panel.Children.Add(row);
        }

        void Navigate()
        {
            bool show=Get<StackPanel>("Routing").IsVisible;
            Get<StackPanel>("Routing").Visibility=show?Visibility.Collapsed:Visibility.Visible;
            Get<StackPanel>("Preferences").Visibility=show?Visibility.Visible:Visibility.Collapsed;
            Get<TextBlock>("NavCaption").Text=show?"Back to audio":"Settings";
            Get<ScrollViewer>("Scroll").ScrollToHome();
        }
    }
}