using System;
using System.Linq;
using System.Threading;
using DualAudio.Audio;

class Probe
{
    static int Main(string[] args)
    {
        try
        {
            var devices = Devices.Scan();
            foreach (var d in devices) Console.WriteLine(d);
            var pair = devices.Where(d => d.Active && (args.Length == 0 || args[0] != "bt" || d.Bus == "Bluetooth"))
                .Where(d => !d.Name.ToLowerInvariant().Contains("hands-free")).Take(2).ToArray();
            if (args.Length == 0) return 0;
            if (pair.Length < 2 || pair[0].Same(pair[1])) return 2;
            foreach (var d in pair) Console.WriteLine("{0}, master {1}%", d.Name, Devices.Master(d.Id, null));
            using (var a = new Output(pair[0].Id, 48000, false, 60))
            using (var b = new Output(pair[1].Id, 48000, false, 60))
            using (var x = new Loopback(pair[0].Id))
            using (var y = new Loopback(pair[1].Id))
            {
                var sinks = new[] {a,b};
                var sources = new[] {x,y};
                int[] cursor = new int[2];
                double[] real = new double[2], imag = new double[2];
                x.Start(); y.Start(); a.Start(); b.Start();
                double end = StreamBase.Now + 1.7;
                while (StreamBase.Now < end)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        var sink = sinks[i];
                        int n = sink.Capacity - sink.Padding;
                        for (int k = 0; k < n; k++)
                            sink.Samples[k*2] = sink.Samples[k*2+1] = Signal.Beep(cursor[i]++ / 48000.0 - .8) * .35f;
                        sink.Write(n);
                        var source = sources[i];
                        while ((n = source.Read()) > 0)
                            for (int k = 0; k < n; k++)
                            {
                                double phase = 2*Math.PI*733*(source.Timestamp + k/(double)source.Rate);
                                real[i] += Math.Cos(phase)*source.Samples[k*2];
                                imag[i] += Math.Sin(phase)*source.Samples[k*2];
                            }
                    }
                    a.Ready.WaitOne(5);
                }
                int status = 0;
                for (int i=0; i<2; i++)
                {
                    double level = Math.Sqrt(real[i]*real[i] + imag[i]*imag[i]) / sources[i].Rate;
                    Console.WriteLine("{0}: {1} frames rendered, loopback {2} Hz, 733 Hz projection {3:F7}",
                        pair[i].Name, cursor[i], sources[i].Rate, level);
                    if (level < 0.000002) status = 3;
                }
                return status;
            }
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}