using System;
using System.Threading;

namespace DualAudio.Audio
{
    internal sealed class Plan
    {
        internal string Source;
        internal readonly string[] Id = new string[2];
        internal readonly Levels[] Level = { new Levels(), new Levels() };
        internal RouteFormat Format;
        internal bool Run, Retry;
        internal int Revision;
        internal int Direct
        {
            get { return Source == null ? -1 : Source == Id[0] ? 0 : Source == Id[1] ? 1 : -1; }
        }
    }

    internal sealed class Report
    {
        internal string Fault;
        internal bool Capturing;
        internal int Rate, Lead, Peak;
        internal readonly bool[] Active = new bool[2];
        internal readonly int[] Corrections = new int[2], Xruns = new int[2], Leads = new int[2];
    }

    internal sealed class Router : IDisposable
    {
        readonly AutoResetEvent changed = new AutoResetEvent(false);
        readonly Thread controller;
        readonly Timeline[] tracks = { new Timeline(), new Timeline() };
        readonly SinkWorker[] sinks = new SinkWorker[2];
        readonly double[] backoff = new double[3];
        readonly string[] errors = new string[3];
        SourceWorker source;
        Alignment sync;
        volatile Plan requested;
        volatile bool closing;
        int testMask, revision = -1;
        internal volatile Report State = new Report();
        internal volatile string TestError;
        internal volatile bool Testing;
        internal Router()
        {
            controller = new Thread(Control) { IsBackground = true, Name = "DualAudio controller" };
            controller.Start();
        }
        internal void Request(Plan plan)
        {
            if (plan.Id[0] != null && plan.Id[0] == plan.Id[1])
                throw new ArgumentException("Choose different playback devices.");
            requested = plan;
            changed.Set();
        }
        internal void Test(int mask)
        {
            TestError = null;
            Testing = true;
            Interlocked.Exchange(ref testMask, mask);
            changed.Set();
        }
        void Drop(int i)
        {
            if (sinks[i] == null) return;
            sinks[i].Dispose();
            sinks[i] = null;
        }
        void Stop()
        {
            Drop(0); Drop(1);
            if (source != null) source.Dispose();
            source = null;
        }
        void Failure(int index, string error, bool retry)
        {
            errors[index] = (index == 2 ? "System audio" : "Output " + (index+1)) + " · " + error;
            backoff[index] = retry ? StreamBase.Now + 3 : Double.PositiveInfinity;
        }
        void Control()
        {
            try
            {
                while (!closing)
                {
                    try
                    {
                        Plan p = requested;
                        int mask = Interlocked.Exchange(ref testMask, 0);
                        if (p != null && mask != 0)
                        {
                            try { Stop(); State = new Report(); PlayTest(p, mask); }
                            catch (Exception ex) { TestError = ex.Message; }
                            finally { Testing = false; }
                            continue;
                        }
                        if (p != null) State = Reconcile(p);
                    }
                    catch (Exception ex)
                    {
                        Stop();
                        State = new Report { Fault = ex.Message };
                        changed.WaitOne(1500);
                    }
                    changed.WaitOne(150);
                }
            }
            finally { Stop(); }
        }
        Report Reconcile(Plan p)
        {
            var r = new Report();
            if (revision != p.Revision)
            {
                Stop();
                Array.Clear(errors, 0, 3);
                Array.Clear(backoff, 0, 3);
                revision = p.Revision;
            }
            if (!p.Run || p.Source == null || (p.Id[0] == null && p.Id[1] == null))
            {
                Stop();
                return r;
            }
            if (source != null && (source.Id != p.Source || sync.Direct != (p.Direct >= 0))) Stop();
            if (source != null && source.Fault != null)
            {
                Failure(2, source.Fault, p.Retry);
                Stop();
            }
            if (source == null && StreamBase.Now >= backoff[2])
            {
                sync = new Alignment(p.Direct >= 0);
                source = new SourceWorker(p.Source, sync, tracks);
                source.Start();
            }
            if (source == null || !source.Live)
            {
                r.Fault = errors[2];
                return r;
            }
            errors[2] = null;
            r.Capturing = true;
            r.Rate = source.Rate;
            r.Lead = sync.SourceLead;
            r.Peak = source.Peak;
            for (int i=0; i<2; i++)
            {
                string id = p.Id[i];
                if (sinks[i] != null && (id != sinks[i].Id || id == source.Id)) Drop(i);
                if (id == null || id == source.Id)
                {
                    r.Active[i] = id != null;
                    errors[i] = null;
                    if (i==0) sync.FirstLead=0; else sync.SecondLead=0;
                    continue;
                }
                if (sinks[i] != null && sinks[i].Fault != null)
                {
                    Failure(i, sinks[i].Fault, p.Retry);
                    Drop(i);
                }
                if (sinks[i] == null && StreamBase.Now >= backoff[i])
                {
                    sinks[i] = new SinkWorker(id, tracks[i], source.Rate, p.Level[i], p.Format, sync, i);
                    sinks[i].Start();
                }
                if (sinks[i] == null || !sinks[i].Live) continue;
                errors[i] = null;
                r.Active[i] = true;
                r.Corrections[i] = tracks[i].Ppm;
                r.Leads[i] = i==0 ? sync.FirstLead : sync.SecondLead;
                r.Xruns[i] = sinks[i].Underruns + tracks[i].Overruns;
            }
            r.Fault = errors[0] ?? errors[1];
            return r;
        }

        // Isolate the tests from loopback. Otherwise testing a direct output
        // would also ring its mirror. Reconcile restores the previous route.
        void PlayTest(Plan p, int mask)
        {
            var meter = new Alignment(false);
            var controls = new[] {new Levels(), new Levels()};
            try
            {
                for (int i=0; i<2; i++)
                {
                    if ((mask & (1<<i)) == 0) continue;
                    if (p.Id[i] == null) throw new InvalidOperationException("Reconnect output " + (i+1) + " to test.");
                    controls[i].Volume = p.Direct == i ? 100 : p.Level[i].Volume;
                    controls[i].Delay = p.Direct == i ? 0 : p.Level[i].Delay;
                    sinks[i] = new SinkWorker(p.Id[i], new Timeline(), 48000, controls[i],
                        p.Format, meter, i, p.Direct);
                    sinks[i].Start();
                }
                double deadline = StreamBase.Now+6;
                double stable = 0, done = 0;
                while (!closing)
                {
                    bool ready = true;
                    foreach (var sink in sinks)
                    {
                        if (sink == null) continue;
                        if (sink.Fault != null) throw new InvalidOperationException(sink.Fault);
                        if (!sink.Live) ready = false;
                    }
                    double now = StreamBase.Now;
                    if (now > deadline) throw new TimeoutException("Test output timed out.");
                    if (ready && stable == 0) stable = now;
                    if (stable != 0 && now-stable > .60 && done == 0)
                    {
                        long stamp = (long)((now+.15)*10000000);
                        foreach (var level in controls) Interlocked.Exchange(ref level.TestTime, stamp);
                        done = now+1.65;
                    }
                    if (done != 0 && now > done) break;
                    changed.WaitOne(20);
                }
            }
            finally { Stop(); }
        }
        public void Dispose()
        {
            closing = true;
            changed.Set();
            if (controller.Join(2500)) changed.Dispose();
        }
    }
}