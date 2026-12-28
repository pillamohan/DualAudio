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
        readonly Channel[] channel=new Channel[Plan.MaxOutputs];
        readonly ComboBox source;
        readonly DispatcherTimer tick=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(180)};
        readonly bool preview;
        Endpoint[] devices=new Endpoint[0];
        readonly bool[] hold=new bool[Plan.MaxOutputs], available=new bool[Plan.MaxOutputs];
        Endpoint input;
        string message="", signature=null, masterId="", pendingId, routeHint="";
        int master=-1, pendingValue, revision, volumeGeneration;
        bool working, writing, running, paused, busy, holdSource, closed, heardAudio;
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
            channel[2]=new Channel(Get<Border>("Third"),2);
            var third=Get<CheckBox>("ThirdEnabled");
            third.IsChecked=!String.IsNullOrEmpty(options.Id[2]);
            third.Click+=delegate {
                if(!ThirdEnabled)
                {
                    options.Id[2]=options.Name[2]="";
                    hold[2]=false;
                }
                LayoutCards();
                ChangeOutputs();
                if(ThirdEnabled) SelectDevice(2);
            };
            Get<Grid>("Cards").SizeChanged+=delegate { LayoutCards(); };
            LayoutCards();
            for(int i=0;i<channel.Length;i++) Bind(i);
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
                Array.Clear(hold,0,hold.Length); holdSource=false; message=""; router.TestError=null;
                Changed(); nextScan=0;
            };
            Get<Button>("Change").Click+=delegate {
                if(input==null) source.IsDropDownOpen=true;
                else
                {
                    int index=Array.FindIndex(available,0,VisibleCount,v=>!v);
                    if(index<0 && running) index=Array.FindIndex(router.State.Active,0,VisibleCount,v=>!v);
                    SelectDevice(index<0?0:index);
                }
            };
            Get<Button>("Both").Click+=delegate {Test(ActiveMask);};
            var link=Get<CheckBox>("Link");
            link.IsChecked=options.Link;
            link.Click+=delegate {
                options.Link=link.IsChecked==true;
                if(options.Link)
                {
                    int origin=Array.FindIndex(channel,c=>c.Direct && c.Volume.IsEnabled);
                    if(origin<0) origin=Array.FindIndex(channel,c=>c.Volume.IsEnabled);
                    if(origin>=0) VolumeChanged(origin);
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

        bool ThirdEnabled { get { return Get<CheckBox>("ThirdEnabled").IsChecked==true; } }
        int VisibleCount { get { return ThirdEnabled ? Plan.MaxOutputs : Plan.MinimumOutputs; } }
        int ActiveCount { get { return available.Count(v=>v); } }
        int ActiveMask
        {
            get
            {
                int mask=0;
                for(int i=0;i<available.Length;i++) if(available[i]) mask|=1<<i;
                return mask;
            }
        }
        void SelectDevice(int index)
        {
            var box=channel[index].Pick;
            box.BringIntoView();
            box.Focus();
            box.IsDropDownOpen=true;
        }
        void LayoutCards()
        {
            var grid=Get<Grid>("Cards");
            var third=Get<Border>("Third");
            bool wide=ThirdEnabled && grid.ActualWidth>=830;
            grid.ColumnDefinitions[2].Width=wide?new GridLength(1,GridUnitType.Star):new GridLength(0);
            Get<Border>("Second").Margin=new Thickness(7,0,wide?7:0,0);
            third.Visibility=ThirdEnabled?Visibility.Visible:Visibility.Collapsed;
            Grid.SetColumn(third,wide?2:0);
            Grid.SetColumnSpan(third,wide?1:2);
            Grid.SetRow(third,wide?0:1);
            third.Margin=wide?new Thickness(7,0,0,0):new Thickness(0,14,0,0);
        }

        void Bind(int i)
        {
            var c=channel[i];
            c.Pick.SelectionChanged+=delegate {
                if(busy || c.Pick.SelectedIndex<0) return;
                var choice=(ComboBoxItem)c.Pick.SelectedItem;
                options.Id[i]=choice.Uid;
                var endpoint=Find(choice.Uid);
                options.Name[i]=endpoint==null?(string)choice.Tag:endpoint.Name;
                hold[i]=false;
                if(options.Link)
                {
                    int other=Array.FindIndex(channel,peer=>peer!=c && peer.Volume.IsEnabled);
                    if(other>=0) options.Volume[i]=(int)channel[other].Volume.Value;
                }
                ChangeOutputs();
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
                for(int i=0;i<channel.Length;i++)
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
            revision++;
            ChangeOutputs();
        }
        void ChangeOutputs()
        {
            message="";
            router.TestError=null;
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
                    for(int i=0;i<channel.Length;i++) if(channel[i].Direct)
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
                for(int i=0;i<channel.Length;i++)
                    if(available[i] && !devices.Any(d=>d.Active && d.Id==options.Id[i])) hold[i]=true;
                if(input!=null && !devices.Any(d=>d.Active && d.Id==input.Id) && options.Source!="") holdSource=true;
            }
            // Never route audio to an unsolicited third device on connection.
            for(int i=0;i<Plan.MinimumOutputs;i++)
            {
                if(!String.IsNullOrEmpty(options.Id[i])) continue;
                var best=devices.FirstOrDefault(d=>d.Active && !UsedElsewhere(d,i) &&
                    (d.Bus=="Bluetooth" || d.Default || d.Bus=="USB" || d.Bus=="Wired"));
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
        bool UsedElsewhere(Endpoint item,int slot)
        {
            for(int j=0;j<VisibleCount;j++)
                if(j!=slot && item.Same(Find(options.Id[j]))) return true;
            return false;
        }

        static string ShortName(string name)
        {
            // Windows prepends the type, e.g. "Headphones (realme Buds Air6)".
            // Keep the model visible in narrow cards and the full name in the list.
            if(name!=null && name.EndsWith(")") && (name.StartsWith("Headphones (") ||
                name.StartsWith("Headset (") || name.StartsWith("Speakers (")))
            {
                int start=name.IndexOf('(')+1;
                string model=name.Substring(start,name.Length-start-1).Trim();
                if(model.Length>0) return model;
            }
            return name;
        }

        void Fill(ComboBox box,string id,string name,int slot)
        {
            box.Items.Clear();
            if(slot<0)
            {
                var primary=devices.FirstOrDefault(d=>d.Default);
                box.Items.Add(Entry("","Windows default"+(primary==null?"":" · "+primary.Name),"Follow Windows when the default changes",true));
            }
            foreach(var item in devices)
            {
                bool used=slot>=0 && UsedElsewhere(item,slot);
                var entry=Entry(item.Id,item.Name,item.Details+"  ·  "+(used?"Already selected":item.Status),item.Active&&!used);
                if(slot>=0 && item.Bus=="Bluetooth") entry.Tag=ShortName(item.Name);
                box.Items.Add(entry);
            }
            if(!String.IsNullOrEmpty(id) && Find(id)==null) box.Items.Add(Entry(id,name,"Disconnected",false));
            box.SelectedItem=box.Items.Cast<ComboBoxItem>().FirstOrDefault(c=>c.Uid==id);
            box.ToolTip=box.SelectedItem==null?"Select an endpoint":slot>=0?name:((ComboBoxItem)box.SelectedItem).Tag;
        }

        void Populate()
        {
            if(busy) { Window.Dispatcher.BeginInvoke(new Action(Populate)); return; }
            busy=true;
            try
            {
                input=devices.FirstOrDefault(d=>d.Active && !holdSource && (String.IsNullOrEmpty(options.Source)?d.Default:d.Id==options.Source));
                Fill(source,options.Source,options.SourceName,-1);
                for(int i=0;i<channel.Length;i++)
                {
                    var item=Find(options.Id[i]);
                    var c=channel[i];
                    Fill(c.Pick,options.Id[i],options.Name[i],i);
                    available[i]=i<VisibleCount && item!=null && item.Active && !hold[i] && !UsedElsewhere(item,i);
                    bool direct=input!=null && input==item;
                    c.Describe(item,!String.IsNullOrEmpty(options.Id[i]),direct,available[i],masterId==options.Id[i] && master>=0,
                        direct?Math.Max(0,master):options.Volume[i],options.Delay[i]);
                }
                int index=Array.FindIndex(channel,c=>c.Direct);
                routeHint=input==null?"Choose an active playback source or reconnect the selected one.":
                    ActiveCount<Plan.MinimumOutputs?"Select at least two different outputs. A third device is optional.":
                    index<0?"The source stays audible. Choose one of your outputs as the source to avoid extra speaker sound.":
                    "Windows plays output "+(index+1)+" directly. DualAudio copies it to the other connected "+(ActiveCount==3?"outputs.":"output.");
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
            for(int i=0;i<channel.Length;i++)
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
            if(start && (input==null || ActiveCount<Plan.MinimumOutputs)) return;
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
            int count=ActiveCount;
            int playing=0;
            for(int i=0;i<available.Length;i++) if(available[i] && report.Active[i]) playing++;
            bool testing=router.Testing, multiple=count>=Plan.MinimumOutputs;
            bool ready=multiple && input!=null, live=running && !paused && report.Capturing && playing>0;
            string warning=router.TestError ?? report.Fault ?? message;
            for(int i=0;i<channel.Length;i++)
            {
                channel[i].Pick.IsEnabled=!testing;
                channel[i].Test.IsEnabled=!testing && available[i];
                if(!available[i] && !String.IsNullOrEmpty(options.Id[i]) && warning=="")
                    warning="Output "+(i+1)+" disconnected. "+options.Name[i]+(hold[i]?" · Click Reconnect when ready.":" is unavailable.");
            }
            if(input==null && signature!=null && warning=="") warning="The selected audio source is unavailable.";
            if(testing) warning="";
            Get<Border>("Notice").Visibility=warning==""?Visibility.Collapsed:Visibility.Visible;
            Get<TextBlock>("Message").Text=warning;
            source.IsEnabled=!testing;
            Get<CheckBox>("ThirdEnabled").IsEnabled=!testing;
            Get<Button>("Both").IsEnabled=!testing && multiple;
            Get<TextBlock>("GroupTestText").Text=count==3?"Test all three":"Test both";
            Get<Button>("Start").IsEnabled=!testing && (running||ready);
            Get<TextBlock>("StartText").Text=running?"Stop Dual Audio":"Start Dual Audio";
            Get<TextBlock>("StartIcon").Text=running?"\uE71A":"\uE768";
            string status=testing?"Testing outputs":paused?"Paused":live && playing>=Plan.MinimumOutputs?"Running · "+playing+" outputs":
                live?"Running · 1 output":
                running ? (warning!=""?"Waiting for device":"Starting…"):ready?"Ready":"Select two outputs";
            string detail=testing?(running?"Routing resumes automatically after the tone.":"Listen for a short tone."):paused?"Resume from the system tray.":
                live?(report.Peak>0?"Audio detected":"Listening for audio")+"  ·  "+(report.Rate/1000.0)+" kHz  ·  "+options.Buffer+" ms buffer":
                ready?count+" outputs connected":"Connect two different playback devices.";
            // Windows owns the direct stream, so a late mirror cannot catch
            // up by adding delay. Offer the user a better source when possible.
            string hint=routeHint;
            if(live && options.Align && report.Peak>0) heardAudio=true;
            if(!live) heardAudio=false;
            if(live && heardAudio && options.Align && channel.Any(c=>c.Direct))
            {
                int slowest=Array.IndexOf(report.Leads,report.Leads.Max());
                if(report.Active[slowest] && report.Leads[slowest]>report.Lead+20)
                    hint="For closer sync, try output "+(slowest+1)+" as the Windows default"+
                        (String.IsNullOrEmpty(options.Source)?".":" and select Windows default above.")+
                        " Windows controls the timing of direct playback.";
            }
            Get<TextBlock>("Hint").Text=hint;
            Get<TextBlock>("Status").Text=status;
            Get<TextBlock>("Substatus").Text=detail;
            Get<System.Windows.Shapes.Ellipse>("Dot").Fill=Brush(live?"#14A569":testing?"#3659DE":ready?"#359B76":"#99A6BC");
            diagnostic.Text=live?"Source lead "+report.Lead+" ms  ·  "+String.Join("  ·  ",
                Enumerable.Range(0,VisibleCount).Where(i=>report.Active[i] && !channel[i].Direct).Select(i=>
                    "Output "+(i+1)+" lead "+report.Leads[i]+" ms, "+report.Corrections[i]+" ppm, "+report.Xruns[i]+" buffer faults")):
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