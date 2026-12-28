using System;
using System.IO;
using System.Text;
using DualAudio;
using DualAudio.Audio;

class Tests
{
    static int passed;
    static void Check(bool condition,string label)
    {
        if(!condition) throw new Exception("FAILED: "+label);
        Console.WriteLine("PASS "+label);
        passed++;
    }

    static int Main()
    {
        try
        {
            var first=new Timeline();
            var second=new Timeline();
            first.Reset(48000); second.Reset(48000);
            float[] input=new float[96000];
            for(int k=0;k<input.Length;k+=2) { input[k]=k/96000f; input[k+1]=-input[k]; }
            first.Push(input,48000,0,false);
            second.Push(input,48000,0,false);
            float[] a=new float[960],b=new float[960];
            first.Pull(a,480,48000,.75,70,true,.5f);
            second.Pull(b,480,48000,.75,190,true,1f);
            Check(Math.Abs(a[0]-.34)<.0001 && Math.Abs(a[1]+.34)<.0001,"Stereo gain");
            Check(Math.Abs(b[0]-.56)<.0001,"Independent 120 ms offset");
            first.Pull(a,480,44100,.9,570,true,1f);
            Check(Math.Abs(a[0]-.33)<.0001 && Math.Abs(a[882]-.34)<.0001,"500 ms delay and 48 to 44.1 kHz conversion");
            second.Pull(b,480,48000,1.4,70,true,1f);
            Check(Array.TrueForAll(b,x=>x==0),"Missing input fills silence");
            first.Push(input,48000,1,false);
            first.Push(input,48000,2,false);
            Check(first.Overruns>0,"Slow reader overrun");
            first.Pull(a,480,48000,3,70,true,1f);
            Check(Math.Abs(a[0]-.93)<.0001,"Re-lock to newest data");
            first.Push(input,480,6,true);
            first.Pull(a,480,48000,5.9,70,true,1);
            Check(Array.TrueForAll(a,x=>x==0) && first.Gaps>0,"Discontinuity clears stale samples");
            var timeline=new Timeline();
            timeline.Reset(48000);
            for(int n=0;n<2000;n++)
            {
                timeline.Push(input,480,n*.01,false);
                timeline.Pull(a,480,48000,n*.010003,70,true,1);
            }
            Check(timeline.Ppm>=175 && timeline.Ppm<=420 && timeline.Relocks==0,"Track a simulated 300 ppm clock offset for 20 seconds");
            timeline.Pull(a,480,48000,20.006,70,false,1);
            Check(timeline.Ppm==0,"Drift switch");
            var meter=new LeadMeter();
            for(int i=0;i<31;i++) meter.Observe(10.27,480,48000,10+(i%4==0?.05:0));
            Check(meter.Complete && meter.Value==280,"Reject timestamp outliers");
            for(int i=0;i<31;i++) meter.Observe(10.19,480,48000,10);
            Check(meter.Value==200,"Recalibrate after a Bluetooth startup latency change");
            var calibration=new ToneMeter{ExpectedCenter=1.055};
            float[] packet=new float[960];
            for(int n=0;n<11;n++)
            {
                for(int i=0;i<480;i++) packet[2*i]=Signal.Beep(n*.01+i/48000.0);
                calibration.Observe(packet,480,48000,1.043+n*.01);
            }
            Check(calibration.Extra.HasValue && Math.Abs(calibration.Extra.Value-43)<=1,"Learn a 43 ms endpoint effect delay from the test tone");
            Check(new ToneMeter().Extra==null,"No spurious compensation without a tone");
            var two=new Alignment(false);
            two.SetLead(0,280); two.SetLead(1,180);
            Check(two.Latency(0,70)==70 && two.Latency(1,70)==170,"Compensate different device latencies");
            two.SetLead(2,330);
            Check(two.Latency(0,70)==120 && two.Latency(1,70)==220 && two.Latency(2,70)==70,"Align all three to the slowest mirror");
            two.SetLead(2,0);
            Check(two.Latency(0,70)==70 && two.Latency(1,70)==170,"A removed third mirror no longer sets group latency");
            var direct=new Alignment(true){SourceLead=280};
            direct.SetLead(1,180);
            Check(direct.Latency(1,70)==100,"Direct output compensation");
            direct.SetLead(2,300);
            Check(direct.Latency(1,70)==190 && direct.Latency(2,70)==70,"Two mirrors share one target when direct playback is earlier");
            two.SetLead(2,380);
            Check(two.Latency(2,70,2)==0 && two.Latency(0,70,2)==100 && two.Latency(1,70,2)==200,"Test tones with the third device direct");
            var triple=new Plan {Source="C"};
            triple.Id[0]="A"; triple.Id[2]="C";
            Check(triple.Direct==2 && triple.Id[1]==null,"Sparse route supports output 3 as the Windows source");
            triple.Level[2].Delay=450;
            Check(triple.Level[0].Delay==0 && triple.Level[1].Delay==0,"Third level controls are independent");
            using (var saved=new MemoryStream(Encoding.UTF8.GetBytes(
                "<Settings><Id><string>A</string><string>B</string></Id><Name><string>First</string><string>Second</string></Name>"+
                "<Volume><int>20</int><int>80</int></Volume><Delay><int>30</int><int>400</int></Delay><Buffer>110</Buffer></Settings>")))
            {
                var migrated=Settings.Read(saved);
                Check(migrated.Id[1]=="B" && migrated.Name[0]=="First" && migrated.Id[2]=="" &&
                    migrated.Volume[0]==20 && migrated.Volume[1]==80 && migrated.Volume[2]==75 &&
                    migrated.Delay[1]==400 && migrated.Delay[2]==0 && migrated.Buffer==110,"Keep v1 settings and leave output 3 off");
                migrated.Id[2]="C"; migrated.Name[2]="Third"; migrated.Volume[2]=41; migrated.Delay[2]=500;
                using(var stream=new MemoryStream())
                {
                    migrated.Write(stream); stream.Position=0;
                    var restored=Settings.Read(stream);
                    Check(restored.Id[2]=="C" && restored.Volume[2]==41 && restored.Delay[2]==500,"Persist all three slots");
                    restored.Remember=false;
                    stream.SetLength(0); restored.Write(stream); stream.Position=0;
                    var forgotten=Settings.Read(stream);
                    Check(Array.TrueForAll(forgotten.Id,String.IsNullOrEmpty) && Array.TrueForAll(forgotten.Name,String.IsNullOrEmpty) &&
                        restored.Id[2]=="C","Forget all device identities without mutating the current session");
                }
            }
            var device=new Endpoint{Bus="Bluetooth",Id="a",Container="x"};
            Check(device.Same(new Endpoint{Bus="Bluetooth",Id="b",Container="x"}),"Reject duplicate Bluetooth profiles");
            using(var router=new Router())
            {
                var plan=new Plan();
                plan.Id[0]=plan.Id[1]="same";
                bool threw=false;
                try {router.Request(plan);} catch(ArgumentException) {threw=true;}
                Check(threw,"Reject duplicate endpoint IDs");
                for (int i=0;i<2;i++)
                {
                    plan=new Plan();
                    plan.Id[2]=plan.Id[i]="same";
                    threw=false;
                    try {router.Request(plan);} catch(ArgumentException) {threw=true;}
                    Check(threw,"Reject output 3 duplicate of slot "+(i+1));
                }
            }
            Console.WriteLine("Passed "+passed+" checks.");
            return 0;
        }
        catch(Exception ex) {Console.Error.WriteLine(ex);return 1;}
    }
}