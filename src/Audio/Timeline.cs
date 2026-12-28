using System;
using System.Threading;

namespace DualAudio.Audio
{
    // One timeline per output. Tags identify exact source frames, so a wrap, a
    // capture gap or silence can never replay sound from a previous revolution.
    internal sealed class Timeline
    {
        readonly object gate = new object();
        float[] data;
        long[] tag;
        int rate;
        long end, lastRead;
        double epoch, cursor, phase;
        bool primed;
        int previousDelay;
        internal int Gaps, Starvations, Overruns, Relocks;
        internal volatile int Ppm;
        internal volatile int Peak;

        internal void Reset(int sampleRate)
        {
            lock (gate)
            {
                rate = sampleRate;
                data = new float[rate * 4];
                tag = new long[rate * 2];
                end = lastRead = 0;
                epoch = phase = 0;
                primed = false;
                Peak = Ppm = 0;
            }
        }

        internal void Push(float[] samples, int frames, double timestamp, bool discontinuity)
        {
            lock (gate)
            {
                if (rate == 0 || frames == 0) return;
                if (end == 0) epoch = timestamp;
                double error = (timestamp - epoch) * rate - end;
                if (end > 0 && (Math.Abs(error) > rate * .020 ||
                                (discontinuity && Math.Abs(error) > rate * .003)))
                {
                    Gaps++;
                    if (error > 0 && error < tag.Length)
                        end += (long)Math.Round(error);
                    else
                    {
                        // Clock reset or an extended pause. Invalidate all previous slots.
                        epoch = timestamp;
                        end = lastRead = 0;
                        primed = false;
                        Array.Clear(tag, 0, tag.Length);
                    }
                }
                else epoch += error * .015 / rate; // track source clock, reject packet jitter

                if (primed && end + frames - lastRead >= tag.Length)
                {
                    Overruns++;
                    primed = false;
                }
                for (int n = 0; n < frames; n++, end++)
                {
                    int p = (int)(end % tag.Length);
                    tag[p] = end + 1;
                    data[p * 2] = samples[n * 2];
                    data[p * 2 + 1] = samples[n * 2 + 1];
                }
            }
        }

        static float Limit(float value)
        {
            return value < -1 ? -1 : value > 1 ? 1 : float.IsNaN(value) ? 0 : value;
        }

        // 'at' is the QPC time of the next unqueued output frame, estimated
        // from WASAPI padding. Adjust sampling speed gently, independently per DAC.
        internal void Pull(float[] dest, int count, int outRate, double at, int latencyMs,
                           bool correct, float gain)
        {
            lock (gate)
            {
                if (end == 0)
                {
                    Array.Clear(dest, 0, 2 * count);
                    return;
                }
                double want = (at - epoch - latencyMs * .001) * rate;
                double error = want - cursor;
                if (!primed || latencyMs != previousDelay || Math.Abs(error) > rate * .040)
                {
                    if (primed) Relocks++;
                    cursor = want;
                    phase = 0;
                    primed = true;
                    previousDelay = latencyMs;
                }
                else phase += (error - phase) * .035;

                int adjust = correct ? (int)Math.Max(-1800, Math.Min(1800, phase * 400000 / rate)) : 0;
                Ppm = adjust;
                double step = rate / (double)outRate * (1 + adjust * .000001);
                bool missing = false;
                float peak = 0;
                for (int n = 0; n < count; n++, cursor += step)
                {
                    long frame = (long)Math.Floor(cursor);
                    int p = (int)(frame % tag.Length);
                    int next = p + 1 == tag.Length ? 0 : p + 1;
                    if (frame < 0 || frame >= end || tag[p] != frame + 1)
                    {
                        dest[2*n] = dest[2*n+1] = 0;
                        if (frame >= 0 && frame < end + rate / 20) missing = true;
                        continue;
                    }
                    float blend = tag[next] == frame + 2 ? (float)(cursor - frame) : 0;
                    for (int c = 0; c < 2; c++)
                    {
                        float a = data[2*p + c];
                        float sample = Limit(gain * (a + (data[2*next + c] - a) * blend));
                        dest[2*n + c] = sample;
                        peak = Math.Max(peak, Math.Abs(sample));
                    }
                }
                lastRead = (long)cursor;
                if (missing) Starvations++;
                Peak = (int)(peak * 1000);
            }
        }
    }

    // A Bluetooth driver can timestamp a packet hundreds of ms in the future.
    // Estimate that lead with a median, ignoring individual scheduling stalls.
    internal sealed class LeadMeter
    {
        readonly double[] observed = new double[31];
        int count;
        internal bool Complete { get; private set; }
        internal int Value { get; private set; }
        internal void Observe(double first, int frames, int rate, double now)
        {
            double lead = (first + frames / (double)rate - now)*1000;
            observed[count++] = Math.Max(0, Math.Min(600, lead));
            if (count == observed.Length)
            {
                Array.Sort(observed);
                int median = (int)Math.Round(observed[count / 2]);
                // Bluetooth may settle on a different latency after the first packets.
                // Ignore small clock fluctuations to avoid constantly re-priming readers.
                if (!Complete || Math.Abs(median-Value) >= 6) Value = median;
                count = 0;
                Complete = true;
            }
        }
    }

    internal sealed class Alignment
    {
        internal volatile int SourceLead;
        readonly int[] leads = new int[Plan.MaxOutputs];
        internal readonly bool Direct;
        internal Alignment(bool direct) { Direct = direct; }
        internal int Lead(int index) { return Volatile.Read(ref leads[index]); }
        internal void SetLead(int index, int value) { Volatile.Write(ref leads[index], value); }

        // One presentation target for every mirror. A slow device can limit how
        // closely the group follows Windows, whose direct path cannot be delayed.
        internal int Latency(int index, int buffer, int testDirect = -1)
        {
            if (index == testDirect) return 0;
            int target = testDirect >= 0 ? Lead(testDirect) : Direct ? SourceLead : 0;
            for (int i = 0; i < leads.Length; i++)
                if (i != testDirect) target = Math.Max(target, buffer + Lead(i));
            return Math.Max(buffer, target - Lead(index));
        }
    }

    // Learn delays in the playback mix which the render clock cannot see
    // (e.g. an endpoint effect). Only the explicit diagnostic tone is measured.
    internal sealed class ToneMeter
    {
        double weight, moment, first, last;
        internal double ExpectedCenter;
        internal void Observe(float[] samples, int frames, int rate, double start)
        {
            if (ExpectedCenter==0 || start<ExpectedCenter-.100 || start>ExpectedCenter+.200) return;
            double x=0, y=0, energy=0;
            for (int i=0; i<frames; i++)
            {
                double a=2*Math.PI*Signal.Frequency*i/rate;
                double v=samples[2*i];
                x+=v*Math.Cos(a);
                y+=v*Math.Sin(a);
                energy+=v*v;
            }
            double power=(x*x+y*y)/frames;
            // Reject silence, speech, and unrelated broadband sound.
            if (power < frames*1e-9 || 2*power < .65*energy) return;
            double mid=start+.5*frames/rate;
            if (weight==0) first=mid;
            last=mid;
            moment+=power*(mid-ExpectedCenter);
            weight+=power;
        }
        internal int? Extra
        {
            get
            {
                if (weight<=0 || last-first<.060 || last-first>.140) return null;
                int ms=(int)Math.Round(1000*moment/weight);
                if (ms < -12 || ms > 120) return null;
                return Math.Max(0,ms);
            }
        }
    }

    internal sealed class Levels
    {
        internal volatile int Delay, Volume = 75;
        internal long TestTime;
        internal volatile bool Correct = true;
    }

    internal sealed class RouteFormat
    {
        internal int Rate, Buffer = 70;
        internal bool Pcm16, Align = true;
    }
}