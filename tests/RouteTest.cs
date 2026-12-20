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
            var devices = Devices.Scan().Where(d=>d.Active).ToArray();
            var bt = devices.Where(d=>d.Bus=="Bluetooth" && !d.Name.ToLowerInvariant().Contains("hands-free")).ToArray();
            if (bt.Length<2 || bt[0].Same(bt[1])) { Console.WriteLine("Two Bluetooth devices required."); return 2; }
            bool dual = args.Contains("dual");
            var input = dual ? devices.First(d=>d.Bus=="Internal") : bt[0];
            Console.WriteLine("Signal sent only to {0}. Monitoring {1} and {2}.",input.Name,bt[0].Name,bt[1].Name);
            var ta = new Timeline();
            var tb = new Timeline();
            var fmt = new RouteFormat { Buffer=70, Rate=args.Contains("44100") ? 44100 : 0, Pcm16=args.Contains("pcm") };
            int delay = args.Contains("delay") ? 120 : 0;
            var ca = new Levels {Volume=100,Delay=0};
            var cb = new Levels {Volume=100,Delay=delay};
            var sync = new Alignment(!dual);
            using (var source=new SourceWorker(input.Id,sync,ta,tb))
            {
                source.Start();
                double timeout=StreamBase.Now+5;
                while (!source.Live && source.Fault==null && StreamBase.Now<timeout) Thread.Sleep(10);
                if (!source.Live) throw new Exception(source.Fault ?? "Source timed out");
                var a = dual ? new SinkWorker(bt[0].Id,ta,source.Rate,ca,fmt,sync,0) : null;
                var b = new SinkWorker(bt[1].Id,tb,source.Rate,cb,fmt,sync,1);
                if (dual) a.Start();
                b.Start();
                using (a)
                using (b)
                using (var tap1=new Loopback(bt[0].Id))
                using (var tap2=new Loopback(bt[1].Id))
                using (var generator=new Output(input.Id,48000,false,60))
                {
                    var x=new Detector(); var y=new Detector();
                    tap1.Start(); tap2.Start();
                    double begin=StreamBase.Now;
                    generator.Start();
                    int cursor=0;
                    while (StreamBase.Now < begin + 2.1)
                    {
                        int n=generator.Capacity-generator.Padding;
                        for (int i=0;i<n;i++)
                            generator.Samples[2*i]=generator.Samples[2*i+1]=Signal.Beep(cursor++/48000.0-1.0)*.35f;
                        generator.Write(n);
                        x.Poll(tap1,begin); y.Poll(tap2,begin);
                        generator.Ready.WaitOne(4);
                    }
                    if (!source.Live || !b.Live || (dual && !a.Live))
                        throw new Exception(source.Fault ?? b.Fault ?? (dual ? a.Fault : "Worker stopped"));
                    Console.WriteLine("Live timestamp leads {0:F2} / {1:F2} ms",1000*x.Offset,1000*y.Offset);
                    Console.WriteLine("Estimated leads {0}, {1}, {2} ms",sync.SourceLead,sync.FirstLead,sync.SecondLead);
                    int expected=delay+(dual?0:Math.Max(0,fmt.Buffer+sync.SecondLead-sync.SourceLead));
                    Console.WriteLine("Packets {0}, blocks {1}, xruns {2}, gaps {3}, re-locks {4}, speed correction {5} ppm",
                        source.Packets,b.Blocks,b.Underruns,tb.Gaps,tb.Relocks,tb.Ppm);
                    Console.WriteLine("Signal energy {0:E3} / {1:E3}. Time {2:F1} / {3:F1} ms. Delta {4:F1} ms, expected approx {5} ms.",
                        x.Weight,y.Weight,x.Time,y.Time,y.Time-x.Time,expected);
                    return x.Weight>1E-9 && y.Weight>1E-9 && Math.Abs(y.Time-x.Time-expected)<35 &&
                        Math.Abs(x.Time-1055)<800 ? 0 : 4;
                }
            }
        }
        catch (Exception ex) {Console.Error.WriteLine(ex);return 1;}
    }
}