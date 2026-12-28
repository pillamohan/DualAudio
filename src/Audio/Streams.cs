using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace DualAudio.Audio
{
    internal abstract class StreamBase : IDisposable
    {
        protected IClient Client;
        protected object Service;
        internal readonly AutoResetEvent Ready = new AutoResetEvent(false);
        internal int Rate, Capacity;
        internal float[] Samples;
        internal static double Now { get { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; } }

        protected void Configure(IntPtr wave, uint flags, int bufferMs)
        {
            Client.Initialize(0, flags | 0x40000u, bufferMs * 10000L, 0, wave, IntPtr.Zero);
            Client.SetEventHandle(Ready.SafeWaitHandle.DangerousGetHandle());
            Client.GetBufferSize(out Capacity);
            Samples = new float[2 * Capacity];
        }
        internal void Start() { Client.Start(); }
        public virtual void Dispose()
        {
            if (Client != null) try { Client.Stop(); } catch (COMException) { }
            Com.Release(Service);
            Com.Release(Client);
            Service = Client = null;
            Ready.Dispose();
        }
    }

    internal sealed class Output : StreamBase
    {
        readonly IRender render;
        readonly short[] pcm;
        IClock clock;
        long frequency, written;
        internal Output(string id, int rate, bool pcm16, int bufferMs)
        {
            IntPtr wave = Marshal.AllocCoTaskMem(18);
            try
            {
                Rate = rate;
                Client = Com.Open<IClient>(id);
                int bytes = pcm16 ? 4 : 8;
                Marshal.WriteInt16(wave, 0, (short)(pcm16 ? 1 : 3));
                Marshal.WriteInt16(wave, 2, 2);
                Marshal.WriteInt32(wave, 4, rate);
                Marshal.WriteInt32(wave, 8, rate * bytes);
                Marshal.WriteInt16(wave, 12, (short)bytes);
                Marshal.WriteInt16(wave, 14, (short)(bytes * 4));
                Marshal.WriteInt16(wave, 16, 0);
                // Shared-mode AUTOCONVERTPCM and SRC_DEFAULT_QUALITY.
                Configure(wave, 0x88000000u, bufferMs);
                if (pcm16) pcm = new short[Samples.Length];
                render = Com.Service<IRender>(Client);
                Service = render;
                try
                {
                    clock = Com.Service<IClock>(Client);
                    clock.GetFrequency(out frequency);
                }
                catch (COMException) { frequency = 0; }
                catch (InvalidCastException) { frequency = 0; }
            }
            catch { Dispose(); throw; }
            finally { Marshal.FreeCoTaskMem(wave); }
        }
        public override void Dispose()
        {
            Com.Release(clock);
            clock = null;
            base.Dispose();
        }
        // Position units differ across drivers. Convert using the stream clock's
        // own frequency and use its QPC timestamp as the common reference.
        internal bool NextTimestamp(out double stamp)
        {
            stamp = 0;
            long pos, qpc;
            if (frequency <= 0 || clock.GetPosition(out pos, out qpc) != 0 || pos <= 0 || qpc <= 0)
                return false;
            stamp = qpc / 10000000.0 + written / (double)Rate - pos / (double)frequency;
            return true;
        }
        internal int Padding { get { int n; Client.GetCurrentPadding(out n); return n; } }
        internal void Write(int frames)
        {
            if (frames < 1) return;
            if (pcm != null)
                for (int i = 0; i < frames * 2; i++)
                    pcm[i] = (short)(Math.Max(-1f, Math.Min(1f, Samples[i])) * 32767);
            IntPtr data;
            render.GetBuffer(frames, out data);
            try
            {
                if (pcm != null) Marshal.Copy(pcm, 0, data, frames * 2);
                else Marshal.Copy(Samples, 0, data, frames * 2);
            }
            finally { render.ReleaseBuffer(frames, 0); }
            written += frames;
        }
    }

    internal sealed class Loopback : StreamBase
    {
        readonly ICapture capture;
        readonly int channels, width;
        readonly bool floating;
        internal double Timestamp;
        internal bool Discontinuity;

        internal Loopback(string id)
        {
            IntPtr wave = IntPtr.Zero;
            try
            {
                Client = Com.Open<IClient>(id);
                Client.GetMixFormat(out wave);
                Rate = Marshal.ReadInt32(wave, 4);
                int tag = (ushort)Marshal.ReadInt16(wave, 0);
                if (tag == 65534) tag = Marshal.ReadInt32(wave, 24);
                channels = Marshal.ReadInt16(wave, 2);
                width = Marshal.ReadInt16(wave, 14) / 8;
                floating = tag == 3;
                if ((floating ? width != 4 : tag != 1 || width < 2 || width > 4) ||
                    channels < 1 || channels > 32 || Rate < 8000 || Rate > 384000 ||
                    Marshal.ReadInt16(wave, 12) != channels * width)
                    throw new NotSupportedException("Choose a PCM or float Windows playback format.");
                Configure(wave, 0x20000, 100);
                capture = Com.Service<ICapture>(Client);
                Service = capture;
            }
            catch { Dispose(); throw; }
            finally { Marshal.FreeCoTaskMem(wave); }
        }

        unsafe float Decode(byte* p)
        {
            if (floating) return *(float*)p;
            if (width == 2) return *(short*)p / 32768f;
            if (width == 3) return ((p[0] << 8) | (p[1] << 16) | (p[2] << 24)) / 2147483648f;
            return *(int*)p / 2147483648f;
        }

        internal unsafe int Read()
        {
            int count, flags;
            capture.GetNextPacketSize(out count);
            if (count == 0) return 0;
            IntPtr data;
            long pos, qpc;
            int hr = capture.GetBuffer(out data, out count, out flags, out pos, out qpc);
            if (hr < 0) Marshal.ThrowExceptionForHR(hr);
            if (count == 0) return 0;
            try
            {
                Timestamp = (flags & 4) == 0 && qpc > 0 ? qpc / 10000000.0 : Now - count / (double)Rate;
                Discontinuity = (flags & 1) != 0;
                if (count > Capacity) throw new InvalidOperationException("Unexpected WASAPI packet size.");
                if ((flags & 2) != 0) Array.Clear(Samples, 0, count * 2);
                else if (floating && channels == 2) Marshal.Copy(data, Samples, 0, count * 2);
                else
                {
                    byte* p = (byte*)data;
                    for (int i = 0; i < count; i++, p += width * channels)
                    {
                        float left = Decode(p), right = channels == 1 ? left : Decode(p + width);
                        for (int c = 2; c < channels; c++)
                        {
                            float part = Decode(p + c * width) * (c == 3 ? .25f : .7071f);
                            if (c <= 3 || c % 2 == 0) left += part;
                            if (c <= 3 || c % 2 == 1) right += part;
                        }
                        Samples[2*i] = left;
                        Samples[2*i+1] = right;
                    }
                }
                return count;
            }
            finally { capture.ReleaseBuffer(count); }
        }
    }

    internal static class Signal
    {
        // A single non-musical diagnostic burst with a raised edge to avoid clicks.
        internal const double Duration=.110, Frequency=733;
        internal static float Beep(double seconds)
        {
            if (seconds < 0 || seconds >= Duration) return 0;
            double edge = Math.Min(1, Math.Min(seconds, .110 - seconds) / .006);
            return (float)(.055 * edge * Math.Sin(2 * Math.PI * Frequency * seconds));
        }
    }
}