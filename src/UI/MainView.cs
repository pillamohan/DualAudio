using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading.Tasks;
using DualAudio.Audio;

namespace DualAudio
{
    internal partial class MainView
    {
        internal readonly Window Window;
        readonly Router router=new Router();
        readonly Settings options;
        readonly Channel[] channel=new Channel[2];
        readonly ComboBox source;
        readonly DispatcherTimer tick=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(180)};
        readonly bool preview;
        Endpoint[] devices=new Endpoint[0];
        readonly bool[] hold=new bool[2], available=new bool[2];
        Endpoint input;
        string message="", signature=null, masterId="", pendingId;
        int master=-1, pendingValue, revision, volumeGeneration;
        bool working, writing, running, paused, busy, holdSource, closed;
        double nextScan, saveAt, nextLog;
        T Get<T>(string name) where T:class {return Window.FindName(name) as T;}
        internal static Brush Brush(string color)
        {
            var brush=(SolidColorBrush)new BrushConverter().ConvertFromString(color);
            brush.Freeze();
            return brush;
        }
        internal static object Load(string name)
        {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                return System.Windows.Markup.XamlReader.Load(stream);
        }

        internal MainView(bool preview)
        {
            this.preview=preview;
            options=preview ? new Settings() : Settings.Load();
            Window=(Window)Load("Main.xaml");
            Window.Height=Math.Min(Window.Height,SystemParameters.WorkArea.Height-8);
            Window.Width=Math.Min(Window.Width,SystemParameters.WorkArea.Width-8);
            source=Get<ComboBox>("Source");
            channel[0]=new Channel(Get<Border>("First"),0);
            channel[1]=new Channel(Get<Border>("Second"),1);
            for(int i=0;i<2;i++) Bind(i);
            source.SelectionChanged+=delegate {
                if(busy || source.SelectedIndex<0) return;
                var selected=(ComboBoxItem)source.SelectedItem;
                options.Source=selected.Uid;
                options.SourceName=(string)selected.Tag;
                holdSource=false;
                Changed();
                nextScan=0;
            };
            Get<Button>("Settings").Click+=delegate {Navigate();};
            Get<Button>("Start").Click+=delegate {Run(!running);};
            Get<Button>("Refresh").Click+=delegate {signature=null; nextScan=0;};
            Get<Button>("Retry").Click+=delegate {
                hold[0]=hold[1]=holdSource=false; message=""; router.TestError=null;
                Changed(); nextScan=0;
            };
            Get<Button>("Change").Click+=delegate {
                if(input==null) source.IsDropDownOpen=true;
                else channel[available[0]?1:0].Pick.IsDropDownOpen=true;
            };
            Get<Button>("Both").Click+=delegate {Test(3);};
            var link=Get<CheckBox>("Link");
            link.IsChecked=options.Link;
            link.Click+=delegate {
                options.Link=link.IsChecked==true;
                if(options.Link)
                {
                    int origin=channel[1].Direct?1:0;
                    if(channel[origin].Volume.IsEnabled) VolumeChanged(origin);
                }
                Dirty();
            };
            Preferences();
            if (!preview) TraySetup();
            Window.Closed+=delegate {
                closed=true; tick.Stop();
                if(saveAt!=0) Save();
                if(tray!=null) {tray.Visible=false;tray.Dispose();}
                router.Dispose();
            };
            if(preview) Snapshot(Scan(""),0);
            else
            {
                tick.Tick+=delegate {Tick();};
                tick.Start();
                Tick();
            }
        }

        void Bind(int i)
        {
            var c=channel[i];
            c.Pick.SelectionChanged+=delegate {
                if(busy || c.Pick.SelectedIndex<0) return;
                var choice=(ComboBoxItem)c.Pick.SelectedItem;
                options.Id[i]=choice.Uid;
                options.Name[i]=(string)choice.Tag;
                hold[i]=false;
                Changed();
            };
            c.Test.Click+=delegate {Test(1<<i);};
            c.Volume.ValueChanged+=delegate {if(!busy) VolumeChanged(i);};
            c.Delay.ValueChanged+=delegate {
                if(busy || c.Direct) return;
                c.Levels.Delay=options.Delay[i]=(int)c.Delay.Value;
                c.Readouts(); Dirty();
            };
        }

        void VolumeChanged(int origin)
        {
            int value=(int)channel[origin].Volume.Value;
            busy=true;
            try
            {
                for(int i=0;i<2;i++)
                {
                    if(i!=origin && !options.Link) continue;
                    var c=channel[i];
                    if(!c.Volume.IsEnabled) continue;
                    if(c.Direct)
                    {
                        pendingId=options.Id[i];
                        master=pendingValue=value;
                        volumeGeneration++;
                        WriteVolume();
                    }
                    else c.Levels.Volume=options.Volume[i]=value;
                    c.Volume.Value=value;
                    c.Readouts();
                }
                Dirty();
            }
            finally {busy=false;}
        }

        async void WriteVolume()
        {
            if(writing) return;
            writing=true;
            try
            {
                while(pendingId!=null)
                {
                    string id=pendingId;
                    int value=pendingValue;
                    pendingId=null;
                    await Task.Run(()=>Devices.Master(id,value));
                    volumeGeneration++;
                }
            }
            catch(Exception ex) {message=ex.Message; nextScan=0;}
            finally {writing=false;}
        }

        void Dirty() { if(!preview) saveAt=StreamBase.Now+.65; }
        void Save()
        {
            saveAt=0;
            try {options.Save();}
            catch(Exception e) {message="Settings could not be saved. "+e.Message;}
        }
        void Changed()
        {
            message="";
            router.TestError=null;
            revision++;
            Populate(); Dirty();
        }
        void Alert(string info) {MessageBox.Show(Window,info,"DualAudio",MessageBoxButton.OK,MessageBoxImage.Information);}
        Endpoint Find(string id) { return devices.FirstOrDefault(d=>d.Id==id); }

        sealed class ScanData
        {
            internal Endpoint[] Devices;
            internal int Master=-1;
            internal string Id;
        }

        static ScanData Scan(string selected)
        {
            var data=new ScanData {Devices=Devices.Scan()};
            var item=data.Devices.FirstOrDefault(d=>d.Active && (String.IsNullOrEmpty(selected)?d.Default:d.Id==selected));
            if(item!=null)
            {
                data.Id=item.Id;
                try { data.Master=Devices.Master(item.Id,null); } catch(Exception) { }
            }
            return data;
        }

        async void Refresh()
        {
            working=true;
            int generation=volumeGeneration;
            string id=options.Source;
            try
            {
                var result=await Task.Run(()=>Scan(id));
                if(!closed && options.Source==id) Snapshot(result,generation);
            }
            catch(Exception ex) {message="Could not refresh devices. "+ex.Message; options.Log(message);}
            finally {working=false;}
        }
        void Snapshot(ScanData data,int generation)
        {
            bool changeMaster=!writing && generation==volumeGeneration && (master!=data.Master || masterId!=data.Id);
            if(changeMaster) {master=data.Master;masterId=data.Id;}
            string key=String.Join("\n",data.Devices.Select(d=>d.Id+d.ToString()));
            if(key==signature)
            {
                if(changeMaster)
                    for(int i=0;i<2;i++) if(channel[i].Direct)
                    {
                        busy=true;
                        channel[i].Volume.IsEnabled=master>=0;
                        channel[i].Volume.Value=Math.Max(0,master);
                        channel[i].Readouts();
                        busy=false;
                    }
                return;
            }
            devices=data.Devices; signature=key;
            if(!options.Reconnect)
            {
                for(int i=0;i<2;i++)
                    if(available[i] && !devices.Any(d=>d.Active && d.Id==options.Id[i])) hold[i]=true;
                if(input!=null && !devices.Any(d=>d.Active && d.Id==input.Id) && options.Source!="") holdSource=true;
            }
            for(int i=0;i<2;i++)
            {
                if(!String.IsNullOrEmpty(options.Id[i])) continue;
                var other=Find(options.Id[1-i]);
                var best=devices.FirstOrDefault(d=>d.Active && !d.Same(other) && (d.Bus=="Bluetooth" || d.Default));
                if(best==null) continue;
                options.Id[i]=best.Id;
                options.Name[i]=best.Name;
                Dirty();
            }
            Populate();
            options.Log("Playback endpoints changed. Active count "+devices.Count(d=>d.Active));
        }

        ComboBoxItem Entry(string id,string name,string info,bool enabled)
        {
            var lines=new StackPanel {MaxWidth=460};
            lines.Children.Add(new TextBlock {Text=name,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis});
            if(info!="") lines.Children.Add(new TextBlock {Text=info,FontSize=12,Foreground=Brush("#566883"),Margin=new Thickness(0,2,0,0)});
            return new ComboBoxItem {Tag=name,Uid=id,Content=lines,IsEnabled=enabled};
        }
        void Fill(ComboBox box,string id,string name,Endpoint excluded,bool system)
        {
            box.Items.Clear();
            if(system)
            {
                var primary=devices.FirstOrDefault(d=>d.Default);
                box.Items.Add(Entry("","Windows default"+(primary==null?"":" · "+primary.Name),"Follow Windows when the default changes",true));
            }
            foreach(var item in devices)
            {
                bool used=item.Same(excluded);
                box.Items.Add(Entry(item.Id,item.Name,item.Details+"  ·  "+(used?"Already selected":item.Status),item.Active&&!used));
            }
            if(!String.IsNullOrEmpty(id) && Find(id)==null) box.Items.Add(Entry(id,name,"Disconnected",false));
            box.SelectedItem=box.Items.Cast<ComboBoxItem>().FirstOrDefault(c=>c.Uid==id);
            box.ToolTip=box.SelectedItem==null?"Select an endpoint":((ComboBoxItem)box.SelectedItem).Tag;
        }

        void Populate()
        {
            if(busy) { Window.Dispatcher.BeginInvoke(new Action(Populate)); return; }
            busy=true;
            try
            {
                input=devices.FirstOrDefault(d=>d.Active && !holdSource && (String.IsNullOrEmpty(options.Source)?d.Default:d.Id==options.Source));
                Fill(source,options.Source,options.SourceName,null,true);
                var selected=new[]{Find(options.Id[0]),Find(options.Id[1])};
                for(int i=0;i<2;i++)
                {
                    var item=selected[i];
                    var c=channel[i];
                    Fill(c.Pick,options.Id[i],options.Name[i],selected[1-i],false);
                    available[i]=item!=null && item.Active && !hold[i] && !item.Same(selected[1-i]);
                    bool direct=input!=null && input==item;
                    c.Describe(item,direct,available[i],masterId==options.Id[i] && master>=0,
                        direct?Math.Max(0,master):options.Volume[i],options.Delay[i]);
                }
                int index=channel[0].Direct?0:channel[1].Direct?1:-1;
                Get<TextBlock>("Hint").Text=input==null?"Choose an active playback source or reconnect the selected one.":
                    index<0?"Both outputs receive a copy. The source also stays audible unless it is a silent virtual endpoint.":
                    "Windows plays output "+(index+1)+" directly. DualAudio mirrors it to output "+(2-index)+" without echo.";
                var endpoint=devices.FirstOrDefault(d=>d.Active && d.Name.IndexOf("DualAudio Virtual Output",StringComparison.OrdinalIgnoreCase)>=0);
                virtualOption.IsEnabled=endpoint!=null;
                virtualOption.IsChecked=endpoint!=null && endpoint.Default && options.Source=="";
                virtualInfo.Text=endpoint==null?"Requires a separate signed DualAudio virtual audio driver. This edition uses the existing Windows playback mix and does not install a driver.":
                    "Choose DualAudio Virtual Output in Windows Sound settings. DualAudio will follow the Windows default.";
            }
            finally {busy=false;}
            Submit();
            Status();
        }

        void Submit()
        {
            var p=new Plan { Run=running && !paused, Source=input==null?null:input.Id, Retry=options.Reconnect,
                Revision=revision,Format=new RouteFormat{Buffer=options.Buffer,Rate=options.Rate,Pcm16=options.Pcm,Align=options.Align} };
            for(int i=0;i<2;i++)
            {
                p.Id[i]=available[i]?options.Id[i]:null;
                p.Level[i]=channel[i].Levels;
                p.Level[i].Volume=options.Volume[i];
                p.Level[i].Delay=options.Delay[i];
                p.Level[i].Correct=options.Drift;
            }
            router.Request(p);
        }
        void Run(bool start)
        {
            if(start && (input==null || !available[0] || !available[1])) return;
            running=start; paused=false; revision++;
            message=""; router.TestError=null;
            options.Log(start?"Start requested":"Stopped");
            Submit(); Status();
        }
        void Test(int mask)
        {
            message="";
            router.Test(mask);
            options.Log("Test mask "+mask);
            Status();
        }

        void Tick()
        {
            double now=StreamBase.Now;
            if(!working && now>=nextScan) {nextScan=now+2;Refresh();}
            if(saveAt>0 && now>=saveAt) Save();
            Status();
        }

        void Status()
        {
            var report=router.State;
            bool testing=router.Testing, both=available[0] && available[1];
            bool ready=both && input!=null, live=running && !paused && report.Capturing;
            string warning=router.TestError ?? report.Fault ?? message;
            for(int i=0;i<2;i++)
            {
                channel[i].Test.IsEnabled=!testing && available[i];
                if(!available[i] && !String.IsNullOrEmpty(options.Id[i]) && warning=="")
                    warning="Output "+(i+1)+" disconnected. "+options.Name[i]+(hold[i]?" · Click Reconnect when ready.":" is unavailable.");
            }
            if(input==null && signature!=null && warning=="") warning="The selected audio source is unavailable.";
            if(testing) warning="";
            Get<Border>("Notice").Visibility=warning==""?Visibility.Collapsed:Visibility.Visible;
            Get<TextBlock>("Message").Text=warning;
            Get<Button>("Both").IsEnabled=!testing && both;
            Get<Button>("Start").IsEnabled=!testing && (running||ready);
            Get<TextBlock>("StartText").Text=running?"Stop Dual Audio":"Start Dual Audio";
            Get<TextBlock>("StartIcon").Text=running?"\uE71A":"\uE768";
            string status=testing?"Testing outputs":paused?"Paused":live && report.Active[0] && report.Active[1]?"Running":
                running ? (warning!=""?"Waiting for device":"Starting…"):ready?"Ready":"Select two outputs";
            string detail=testing?(running?"Routing resumes automatically after the tone.":"Listen for a short tone."):paused?"Resume from the system tray.":
                live?(report.Peak>0?"Audio detected":"Listening for audio")+"  ·  "+(report.Rate/1000.0)+" kHz  ·  "+options.Buffer+" ms buffer":
                ready?"Two outputs connected":"Connect two different playback devices.";
            Get<TextBlock>("Status").Text=status;
            Get<TextBlock>("Substatus").Text=detail;
            Get<System.Windows.Shapes.Ellipse>("Dot").Fill=Brush(live?"#14A569":testing?"#3659DE":ready?"#359B76":"#99A6BC");
            diagnostic.Text=live?String.Format("Source lead {0} ms   ·   Mirror leads {1} / {2} ms   ·   Correction {3} / {4} ppm   ·   Buffer faults {5} / {6}",
                report.Lead,report.Leads[0],report.Leads[1],report.Corrections[0],report.Corrections[1],report.Xruns[0],report.Xruns[1]):
                "Diagnostics are stored in %LOCALAPPDATA%\\DualAudio. Audio is never saved.";
            if(options.Debug && StreamBase.Now>=nextLog)
            {
                nextLog=StreamBase.Now+5;
                options.Log(status+" "+warning+" "+diagnostic.Text);
            }
            TrayStatus(status);
        }
    }
}