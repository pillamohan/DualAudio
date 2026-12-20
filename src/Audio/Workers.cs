using System;
using System.Threading;

namespace DualAudio.Audio
{
    // Every COM client and its service are created, used and released on
    // the same MTA thread. No enumeration, file I/O or UI work on that path.
    internal abstract class Worker : IDisposable
    {
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly Thread thread;
        internal readonly string Id;
        internal volatile string Fault;
        internal volatile bool Live;
        protected Worker(string id)
        {
            Id = id;
            thread = new Thread(Run) { IsBackground = true, Name = "DualAudio " + GetType().Name,
                                      Priority = ThreadPriority.AboveNormal };
            thread.SetApartmentState(ApartmentState.MTA);
        }
        internal void Start() { thread.Start(); }
        protected WaitHandle[] Events(StreamBase s) { return new WaitHandle[] { stop, s.Ready }; }
        protected bool Cancelled { get { return stop.WaitOne(0); } }
        void Run()
        {
            try { Pump(); }
            catch (Exception ex) { Fault = ex.Message + " (0x" + ex.HResult.ToString("X8") + ")"; }
            finally { Live = false; }
        }
        protected abstract void Pump();
        public void Dispose()
        {
            stop.Set();
            if (thread.Join(1500)) stop.Dispose();
        }
    }

    internal sealed class SourceWorker : Worker
    {
        readonly Timeline[] tracks;
        internal volatile int Rate, Peak;
        internal volatile int Packets;
        readonly Alignment sync;
        internal SourceWorker(string id, Alignment sync, params Timeline[] tracks) : base(id)
        { this.tracks = tracks; this.sync = sync; }

        protected override void Pump()
        {
            using (var input = new Loopback(Id))
            {
                foreach (var track in tracks) track.Reset(input.Rate);
                Rate = input.Rate;
                var meter = new LeadMeter();
                var events = Events(input);
                input.Start();
                Live = true;
                while (WaitHandle.WaitAny(events, 100) != 0)
                {
                    int frames;
                    float peak = 0;
                    while (!Cancelled && (frames = input.Read()) > 0)
                    {
                        Packets++;
                        double stamp = input.Timestamp;
                        double now = StreamBase.Now;
                        meter.Observe(stamp, frames, Rate, now);
                        sync.SourceLead = meter.Value;
                        stamp -= meter.Value * .001;
                        if (stamp > now + .03 || stamp < now - 1.0) stamp = now - frames / (double)Rate;
                        foreach (var track in tracks)
                            track.Push(input.Samples, frames, stamp, input.Discontinuity);
                        for (int j=0; j<frames*2; j++) peak = Math.Max(peak, Math.Abs(input.Samples[j]));
                    }
                    Peak = (int)(peak*1000);
                }
            }
        }
    }

    internal sealed class SinkWorker : Worker
    {
        internal readonly Timeline Track;
        readonly RouteFormat format;
        readonly Levels levels;
        readonly int rate;
        internal volatile int Blocks, Underruns;
        readonly Alignment sync;
        readonly int index, testDirect;
        internal SinkWorker(string id, Timeline track, int sourceRate, Levels controls, RouteFormat format,
                            Alignment sync, int index, int testDirect = -1) : base(id)
        {
            Track = track;
            this.sync = sync;
            this.index = index;
            this.testDirect = testDirect;
            levels = controls;
            this.format = format;
            rate = format.Rate == 0 ? sourceRate : format.Rate;
        }

        protected override void Pump()
        {
            // A temporary local loopback reads packet timing only. No monitor data
            // is sent back into either renderer. Unsupported taps fall back to zero.
            Loopback meterTap = null;
            var meter = new LeadMeter();
            if (format.Align)
            {
                try { meterTap = new Loopback(Id); meterTap.Start(); }
                catch (Exception) { if (meterTap != null) meterTap.Dispose(); meterTap = null; }
            }
            try
            {
                using (var output = new Output(Id, rate, format.Pcm16, format.Buffer))
                {
                    var events = Events(output);
                    double deadline = StreamBase.Now + 1.5;
                    double toneOffset = double.NaN;
                    int target = Math.Min(output.Capacity, rate * format.Buffer / 2000);
                    output.Write(target); // prime with silence
                    output.Start();
                    Live = true;
                    while (WaitHandle.WaitAny(events, 25) != 0)
                    {
                        if (meterTap != null)
                        {
                            try
                            {
                                int packet;
                                while (!meter.Complete && (packet = meterTap.Read()) > 0)
                                    meter.Observe(meterTap.Timestamp, packet, meterTap.Rate, StreamBase.Now);
                            }
                            catch (Exception) { deadline = 0; }
                            if (meter.Complete || StreamBase.Now > deadline)
                            {
                                if (index == 0) sync.FirstLead = meter.Value;
                                else sync.SecondLead = meter.Value;
                                meterTap.Dispose();
                                meterTap = null;
                            }
                        }
                        int padding = output.Padding;
                        int n = target - padding;
                        if (n <= 0) continue;
                        if (padding == 0) Underruns++;
                        double first = StreamBase.Now + padding / (double)rate;
                        int latency = format.Align ? sync.Latency(index, format.Buffer) : format.Buffer;
                        Track.Pull(output.Samples, n, rate, first, latency + levels.Delay,
                                   levels.Correct, levels.Volume / 100f);
                        long test = Interlocked.Read(ref levels.TestTime);
                        if (test != 0)
                        {
                            if (testDirect >= 0)
                            {
                                int delta = sync.FirstLead - sync.SecondLead;
                                latency = index == testDirect ? 0 : Math.Max(format.Buffer,
                                    !format.Align ? 0 : testDirect == 0 ? delta : -delta);
                            }
                            double offset = first - test / 10000000.0 - .001*(latency + levels.Delay);
                            if (double.IsNaN(toneOffset) && offset + n/(double)rate > 0) toneOffset = offset;
                            if (double.IsNaN(toneOffset)) offset = -1;
                            else { offset = toneOffset; toneOffset += n/(double)rate; }
                            for (int k=0; k<n; k++)
                                output.Samples[k*2] = output.Samples[k*2+1] =
                                    Signal.Beep(offset + k/(double)rate) * levels.Volume / 100f;
                        }
                        output.Write(n);
                        Blocks++;
                    }
                }
            }
            finally { if (meterTap != null) meterTap.Dispose(); }
        }
    }
}