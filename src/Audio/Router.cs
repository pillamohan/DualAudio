using System;
using System.Threading;

namespace DualAudio.Audio
{
    internal sealed class Plan
    {
        internal const int MaxOutputs = 3;
        internal const int MinimumOutputs = 2;
        internal string Source;
        internal readonly string[] Id = new string[MaxOutputs];
        internal readonly Levels[] Level = new Levels[MaxOutputs];
        internal Plan()
        {
            for (int i = 0; i < MaxOutputs; i++) Level[i] = new Levels();
        }
        internal RouteFormat Format;
        internal bool Run, Retry;
        internal int Revision;
        internal int Direct
        {
            get { return Source == null ? -1 : Array.IndexOf(Id, Source); }
        }
    }

    internal sealed class Report
    {
        internal string Fault;
        internal bool Capturing;
        internal int Rate, Lead, Peak;
        internal readonly bool[] Active = new bool[Plan.MaxOutputs];
        internal readonly int[] Corrections = new int[Plan.MaxOutputs], Xruns = new int[Plan.MaxOutputs], Leads = new int[Plan.MaxOutputs];
    }

    internal sealed class Router : IDisposable
    {
        readonly AutoResetEvent changed = new AutoResetEvent(false);
        readonly Thread controller;
        const int SourceSlot = Plan.MaxOutputs;
        readonly SinkWorker[] sinks = new SinkWorker[Plan.MaxOutputs];
        // Calibration is per endpoint and session. Do not transfer a measured
        // processing delay to another device when selectors change.
        readonly System.Collections.Generic.Dictionary<string,int> calibration =
            new System.Collections.Generic.Dictionary<string,int>();
        int Extra(string id)
        {
            int value;
            return calibration.TryGetValue(id,out value) ? value : 0;
        }
        readonly string[] assigned = new string[SourceSlot+1];
        readonly double[] backoff = new double[SourceSlot+1];
        readonly string[] errors = new string[SourceSlot+1];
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
            for (int i = 0; i < plan.Id.Length; i++)
                if (plan.Id[i] != null && Array.IndexOf(plan.Id, plan.Id[i]) != i)
                    throw new ArgumentException("Choose different playback devices.");
            requested = plan;
            changed.Set();
        }
        internal void Test(int mask)
        {
            if (mask <= 0 || mask >= (1 << Plan.MaxOutputs) || requested == null)
                throw new ArgumentOutOfRangeException("mask");
            TestError = null;
            Testing = true;
            Interlocked.Exchange(ref testMask, mask);
            changed.Set();
        }
        void Drop(int i)
        {
            if (sinks[i] == null) return;
            if (source != null) source.Attach(i, null);
            sinks[i].Dispose();
            sinks[i] = null;
            if (sync != null) sync.SetLead(i, 0);
        }
        void Stop()
        {
            for (int i = 0; i < sinks.Length; i++) Drop(i);
            if (source != null) source.Dispose();
            source = null;
        }
        void Failure(int index, string error, bool retry)
        {
            errors[index] = (index == SourceSlot ? "System audio" : "Output " + (index+1)) + " · " + error;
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
                        int mask = Interlocked.Exchange(ref testMask, 0);
                        Plan p = requested;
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
                Array.Clear(errors, 0, errors.Length);
                Array.Clear(backoff, 0, backoff.Length);
                revision = p.Revision;
            }
            for (int i = 0; i < assigned.Length; i++)
            {
                string next = i == SourceSlot ? p.Source : p.Id[i];
                if (assigned[i] == next) continue;
                assigned[i] = next;
                errors[i] = null;
                backoff[i] = 0;
                if (i != SourceSlot) Drop(i);
            }
            if (!p.Run || p.Source == null || !Array.Exists(p.Id, id => id != null))
            {
                Stop();
                return r;
            }
            if (source != null && (source.Id != p.Source || sync.Direct != (p.Direct >= 0))) Stop();
            if (source != null && source.Fault != null)
            {
                Failure(SourceSlot, source.Fault, p.Retry);
                Stop();
            }
            if (source == null && StreamBase.Now >= backoff[SourceSlot])
            {
                sync = new Alignment(p.Direct >= 0);
                source = new SourceWorker(p.Source, sync);
                source.Start();
            }
            if (source == null || !source.Live)
            {
                r.Fault = errors[SourceSlot];
                return r;
            }
            errors[SourceSlot] = null;
            r.Capturing = true;
            r.Rate = source.Rate;
            r.Lead = sync.SourceLead;
            r.Peak = source.Peak;
            for (int i=0; i<sinks.Length; i++)
            {
                string id = p.Id[i];
                if (sinks[i] != null && (id != sinks[i].Id || id == source.Id)) Drop(i);
                if (id == null || id == source.Id)
                {
                    r.Active[i] = id != null;
                    errors[i] = null;
                    sync.SetLead(i, 0);
                    continue;
                }
                if (sinks[i] != null && sinks[i].Fault != null)
                {
                    Failure(i, sinks[i].Fault, p.Retry);
                    Drop(i);
                }
                if (sinks[i] == null && StreamBase.Now >= backoff[i])
                {
                    var track = new Timeline();
                    source.Attach(i, track);
                    sinks[i] = new SinkWorker(id, track, source.Rate, p.Level[i], p.Format, sync, i, Extra(id));
                    sinks[i].Start();
                }
                if (sinks[i] == null || !sinks[i].Live) continue;
                errors[i] = null;
                r.Active[i] = true;
                r.Corrections[i] = sinks[i].Track.Ppm;
                r.Leads[i] = sync.Lead(i);
                r.Xruns[i] = sinks[i].Underruns + sinks[i].Track.Overruns;
            }
            r.Fault = Array.Find(errors, error => error != null);
            return r;
        }

        // Isolate the tests from loopback. Otherwise testing a direct output
        // would also ring its mirror. Reconcile restores the previous route.
        void PlayTest(Plan p, int mask)
        {
            var meter = new Alignment(false);
            var controls = new Levels[Plan.MaxOutputs];
            try
            {
                for (int i=0; i<sinks.Length; i++)
                {
                    if ((mask & (1<<i)) == 0) continue;
                    if (p.Id[i] == null) throw new InvalidOperationException("Reconnect output " + (i+1) + " to test.");
                    controls[i] = new Levels();
                    controls[i].Volume = p.Direct == i ? 100 : p.Level[i].Volume;
                    controls[i].Delay = p.Direct == i ? 0 : p.Level[i].Delay;
                    sinks[i] = new SinkWorker(p.Id[i], new Timeline(), 48000, controls[i],
                        p.Format, meter, i, Extra(p.Id[i]), p.Direct);
                    sinks[i].Start();
                }
                double deadline = StreamBase.Now+10;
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
                    if (stable != 0 && now-stable > 1.20 && done == 0)
                    {
                        long stamp = (long)((now+.15)*10000000);
                        foreach (var level in controls) if (level != null) Interlocked.Exchange(ref level.TestTime, stamp);
                        done = now+1.65;
                    }
                    if (done != 0 && now > done) break;
                    changed.WaitOne(20);
                }
                var measured=(SinkWorker[])sinks.Clone();
                Stop(); // Join render threads before consuming their measurements.
                foreach (var sink in measured)
                {
                    if (sink==null || sink.Live || sink.Calibration==null || sink.Fault!=null) continue;
                    int? value=sink.Calibration.Extra;
                    if(value.HasValue) calibration[sink.Id]=value.Value;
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