using System;
using System.Linq;
using System.Threading;
using DualAudio.Audio;

// Each detector looks for the same short 733 Hz probe. Only summary
// measurements leave memory. No microphone input or audio files.
class RouteTest
{
    class Detector
    {
        public double Weight, Moment, Offset;
        public void Poll(Loopback tap, double origin)
        {
            int count;
            while ((count = tap.Read()) > 0)
            {
                Offset = .95*Offset+.05*(tap.Timestamp + count/(double)tap.Rate-StreamBase.Now);
                double re=0, im=0;
                for (int i=0;i<count;i++)
                {
                    double angle=2*Math.PI*733*i/tap.Rate;
                    re += Math.Cos(angle)*tap.Samples[2*i];
                    im += Math.Sin(angle)*tap.Samples[2*i];
                }
                double amplitude = Math.Sqrt(re*re + im*im) / count;
                if (amplitude < .0001) continue;
                double w = amplitude*amplitude*count/tap.Rate;
                Weight += w;
                Moment += w*(tap.Timestamp - origin + .5*count/tap.Rate);
            }
        }
        public double Time { get { return 1000 * Moment / Weight; } }
    }

    static int Main(string[] args)
    {
        try
        {
            int count=args.Contains("three") ? 3 : 2;
            var devices=Devices.Scan().Where(d=>d.Active).ToArray();
            var targets=new System.Collections.Generic.List<Endpoint>();
            foreach (var item in devices)
            {
                if (item.Bus!="Bluetooth" || item.Name.ToLowerInvariant().Contains("hands-free") ||
                    targets.Any(d=>item.Same(d))) continue;
                targets.Add(item);
                if (targets.Count==count) break;
            }
            if (targets.Count<count)
            {
                Console.WriteLine("Connect {0} distinct Bluetooth outputs first.",count);
                return 2;
            }
            bool separate=args.Contains("dual");
            var input=separate ? devices.First(d=>d.Bus=="Internal") : targets[args.Contains("last")?count-1:0];
            var plan=new Plan { Run=true, Retry=false, Revision=1, Source=input.Id, Format=new RouteFormat {
                Buffer=70, Rate=args.Contains("44100") ? 44100 : 0, Pcm16=args.Contains("pcm") } };
            var taps=new Loopback[count];
            var detectors=new Detector[count];
            for (int i=0;i<count;i++)
            {
                plan.Id[i]=targets[i].Id;
                plan.Level[i].Volume=100;
                if (args.Contains("delay") && plan.Id[i]!=input.Id)
                    plan.Level[i].Delay=(i+1)*60;
                Console.WriteLine("Output {0}: {1} ({2})",i+1,targets[i].Name,plan.Id[i]==input.Id?"direct":"mirror");
            }
            Console.WriteLine("Sending one quiet probe only to "+input.Name);
            using (var router=new Router())
            {
                if (args.Contains("calibrate"))
                {
                    plan.Run=false;
                    router.Request(plan);
                    router.Test((1<<count)-1);
                    double deadline=StreamBase.Now+13;
                    while(router.Testing && StreamBase.Now<deadline) Thread.Sleep(20);
                    if(router.Testing || router.TestError!=null) throw new Exception(router.TestError ?? "Test group timeout");
                    plan.Run=true;
                }
                router.Request(plan);
                double timeout=StreamBase.Now+8;
                while (!router.State.Active.Take(count).All(v=>v) && StreamBase.Now<timeout)
                {
                    if (router.State.Fault!=null) throw new Exception(router.State.Fault);
                    Thread.Sleep(25);
                }
                if (!router.State.Active.Take(count).All(v=>v)) throw new TimeoutException("Router did not start");
                try
                {
                    for(int i=0;i<count;i++)
                    {
                        detectors[i]=new Detector();
                        taps[i]=new Loopback(plan.Id[i]);
                        taps[i].Start();
                    }
                    using (var generator=new Output(input.Id,48000,false,60))
                    {
                        // Starting a sleeping Bluetooth endpoint can itself take seconds.
                        generator.Start();
                        double begin=StreamBase.Now;
                        int cursor=0, polls=1;
                        while (StreamBase.Now < begin + 5.2)
                        {
                            int n=generator.Capacity-generator.Padding;
                            for (int i=0;i<n;i++)
                                generator.Samples[2*i]=generator.Samples[2*i+1]=Signal.Beep(cursor++/48000.0-3.2)*.35f;
                            generator.Write(n);
                            for(int i=0;i<count;i++) detectors[i].Poll(taps[i],begin);
                            if (args.Contains("verbose") && StreamBase.Now-begin > polls*.3)
                            {
                                polls++;
                                Console.WriteLine("{0:F2}s t={1}ms loopbacks {2} | {3} / {4}",StreamBase.Now-begin,cursor/48,
                                    String.Join(" / ",detectors.Select(det=>(det.Offset*1000).ToString("F1"))),router.State.Lead,String.Join(" / ",router.State.Leads));
                            }
                            generator.Ready.WaitOne(4);
                        }
                    }
                }
                finally { foreach (var tap in taps) if (tap!=null) tap.Dispose(); }
                var report=router.State;
                if (report.Fault!=null || !report.Capturing || !report.Active.Take(count).All(v=>v))
                    throw new Exception(report.Fault ?? "Worker stopped");
                int target=plan.Format.Buffer+report.Leads.Max();
                int anchor=separate ? 0 : plan.Direct;
                bool passed=true;
                Console.WriteLine("Source lead {0} ms",report.Lead);
                for(int i=0;i<count;i++)
                {
                    var d=detectors[i];
                    double expected=plan.Level[i].Delay-plan.Level[anchor].Delay;
                    if (!separate && i!=anchor) expected+=Math.Max(0,target-report.Lead);
                    double delta=d.Time-detectors[anchor].Time;
                    Console.WriteLine("Output {0}: energy {1:E3}, time {2:F1} ms, delta {3:F1} ms (expected ~{4}), lead {5}, correction {6} ppm, xruns {7}",
                        i+1,d.Weight,d.Time,delta,expected,i==plan.Direct?report.Lead:report.Leads[i],report.Corrections[i],report.Xruns[i]);
                    passed &= d.Weight>1E-9 && Math.Abs(d.Time-3255)<1100 && Math.Abs(delta-expected)<35;
                }
                return passed ? 0 : 4;
            }
        }
        catch (Exception ex) {Console.Error.WriteLine(ex);return 1;}
    }
}