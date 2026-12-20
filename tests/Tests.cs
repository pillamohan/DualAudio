using System;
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
            var two=new Alignment(false){FirstLead=280,SecondLead=180};
            Check(two.Latency(0,70)==70 && two.Latency(1,70)==170,"Compensate different device latencies");
            var direct=new Alignment(true){SourceLead=280,SecondLead=180};
            Check(direct.Latency(1,70)==100,"Direct output compensation");
            var device=new Endpoint{Bus="Bluetooth",Id="a",Container="x"};
            Check(device.Same(new Endpoint{Bus="Bluetooth",Id="b",Container="x"}),"Reject duplicate Bluetooth profiles");
            using(var router=new Router())
            {
                var plan=new Plan();
                plan.Id[0]=plan.Id[1]="same";
                bool threw=false;
                try {router.Request(plan);} catch(ArgumentException) {threw=true;}
                Check(threw,"Reject duplicate endpoint IDs");
            }
            Console.WriteLine("Passed "+passed+" checks.");
            return 0;
        }
        catch(Exception ex) {Console.Error.WriteLine(ex);return 1;}
    }
}