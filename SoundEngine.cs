using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Threading;

namespace FlappyDoom
{
    public sealed class SoundEngine : IDisposable
    {
        private readonly Dictionary<string, byte[]> _buffers = new Dictionary<string, byte[]>();
        private readonly object _lock = new object();
        private bool _muted = false;

        public bool Muted
        {
            get { return _muted; }
            set { _muted = value; }
        }

        public SoundEngine()
        {
            _buffers["jump"] = BuildTone(1, 190.0, 360.0, 0.11, 0.22);
            _buffers["blast"] = BuildTone(2, 560.0, 140.0, 0.16, 0.24);
            _buffers["empty"] = BuildTone(3, 130.0, 95.0, 0.09, 0.18);
            _buffers["shatter"] = BuildDualTone(780.0, 1240.0, 320.0, 110.0, 0.17, 0.24);
            _buffers["score"] = BuildTone(0, 520.0, 780.0, 0.09, 0.18);
            _buffers["zone"] = BuildDualTone(330.0, 660.0, 495.0, 990.0, 0.26, 0.24);
            _buffers["crash"] = BuildTone(2, 170.0, 42.0, 0.34, 0.32);
            _buffers["win"] = BuildDualTone(440.0, 880.0, 554.37, 1108.73, 0.36, 0.26);
            _buffers["snap"] = BuildSnapSound();
            _buffers["gauntlet_err"] = BuildTone(3, 110.0, 75.0, 0.22, 0.24);
        }

        public bool ToggleMute()
        {
            _muted = !_muted;
            return _muted;
        }

        public void Play(string name)
        {
            if (_muted) return;
            byte[] data;
            if (!_buffers.TryGetValue(name, out data) || data == null) return;

            ThreadPool.QueueUserWorkItem(delegate
            {
                lock (_lock)
                {
                    try
                    {
                        using (MemoryStream ms = new MemoryStream(data))
                        using (SoundPlayer sp = new SoundPlayer(ms))
                        {
                            sp.PlaySync();
                        }
                    }
                    catch
                    {
                    }
                }
            });
        }

        // waveType: 0 = sine, 1 = triangle, 2 = sawtooth, 3 = square
        private static byte[] BuildTone(int waveType, double f1, double f2, double durationSec, double volume)
        {
            int sampleRate = 22050;
            int samples = Math.Max(1, (int)(sampleRate * durationSec));
            byte[] wav = new byte[44 + samples * 2];
            WriteWavHeader(wav, sampleRate, samples);

            double phase = 0.0;
            for (int i = 0; i < samples; i++)
            {
                double t = (double)i / samples;
                double freq = f1 * Math.Pow(Math.Max(20.0, f2) / Math.Max(20.0, f1), t);
                phase += freq / sampleRate;
                double frac = phase - Math.Floor(phase);

                double sample;
                if (waveType == 1)
                    sample = 1.0 - 4.0 * Math.Abs(frac - 0.5);
                else if (waveType == 2)
                    sample = 2.0 * frac - 1.0;
                else if (waveType == 3)
                    sample = frac < 0.5 ? 1.0 : -1.0;
                else
                    sample = Math.Sin(2.0 * Math.PI * phase);

                double env = Math.Pow(1.0 - t, 1.5);
                short val = (short)(Math.Max(-1.0, Math.Min(1.0, sample * volume * env)) * 32767.0);
                wav[44 + i * 2] = (byte)(val & 0xFF);
                wav[44 + i * 2 + 1] = (byte)((val >> 8) & 0xFF);
            }
            return wav;
        }

        private static byte[] BuildDualTone(double a1, double a2, double b1, double b2, double durationSec, double volume)
        {
            int sampleRate = 22050;
            int samples = Math.Max(1, (int)(sampleRate * durationSec));
            byte[] wav = new byte[44 + samples * 2];
            WriteWavHeader(wav, sampleRate, samples);

            double p1 = 0.0;
            double p2 = 0.0;
            for (int i = 0; i < samples; i++)
            {
                double t = (double)i / samples;
                double fA = a1 * Math.Pow(a2 / a1, t);
                double fB = b1 * Math.Pow(b2 / b1, t);
                p1 += fA / sampleRate;
                p2 += fB / sampleRate;

                double s = 0.5 * Math.Sin(2.0 * Math.PI * p1) + 0.5 * (1.0 - 4.0 * Math.Abs((p2 - Math.Floor(p2)) - 0.5));
                double env = Math.Pow(1.0 - t, 1.4);
                short val = (short)(Math.Max(-1.0, Math.Min(1.0, s * volume * env)) * 32767.0);
                wav[44 + i * 2] = (byte)(val & 0xFF);
                wav[44 + i * 2 + 1] = (byte)((val >> 8) & 0xFF);
            }
            return wav;
        }

        private static byte[] BuildSnapSound()
        {
            int sampleRate = 22050;
            double durationSec = 0.42;
            int samples = (int)(sampleRate * durationSec);
            byte[] wav = new byte[44 + samples * 2];
            WriteWavHeader(wav, sampleRate, samples);

            Random rng = new Random(42);
            double phase = 0.0;
            for (int i = 0; i < samples; i++)
            {
                double t = (double)i / samples;
                double freq = 950.0 * Math.Pow(55.0 / 950.0, t);
                phase += freq / sampleRate;

                double crack = (t < 0.14) ? (rng.NextDouble() * 2.0 - 1.0) * Math.Pow(1.0 - t / 0.14, 1.2) : 0.0;
                double boom = Math.Sin(2.0 * Math.PI * phase) * Math.Pow(1.0 - t, 1.3);
                double mixed = (crack * 0.65 + boom * 0.55) * 0.34;

                short val = (short)(Math.Max(-1.0, Math.Min(1.0, mixed)) * 32767.0);
                wav[44 + i * 2] = (byte)(val & 0xFF);
                wav[44 + i * 2 + 1] = (byte)((val >> 8) & 0xFF);
            }
            return wav;
        }

        private static void WriteWavHeader(byte[] wav, int sampleRate, int sampleCount)
        {
            int byteRate = sampleRate * 2;
            int dataSize = sampleCount * 2;
            int riffSize = 36 + dataSize;

            wav[0] = (byte)'R'; wav[1] = (byte)'I'; wav[2] = (byte)'F'; wav[3] = (byte)'F';
            WriteInt32(wav, 4, riffSize);
            wav[8] = (byte)'W'; wav[9] = (byte)'A'; wav[10] = (byte)'V'; wav[11] = (byte)'E';
            wav[12] = (byte)'f'; wav[13] = (byte)'m'; wav[14] = (byte)'t'; wav[15] = (byte)' ';
            WriteInt32(wav, 16, 16);
            WriteInt16(wav, 20, 1); // PCM
            WriteInt16(wav, 22, 1); // Mono
            WriteInt32(wav, 24, sampleRate);
            WriteInt32(wav, 28, byteRate);
            WriteInt16(wav, 32, 2); // BlockAlign
            WriteInt16(wav, 34, 16); // BitsPerSample
            wav[36] = (byte)'d'; wav[37] = (byte)'a'; wav[38] = (byte)'t'; wav[39] = (byte)'a';
            WriteInt32(wav, 40, dataSize);
        }

        private static void WriteInt32(byte[] buf, int offset, int val)
        {
            buf[offset] = (byte)(val & 0xFF);
            buf[offset + 1] = (byte)((val >> 8) & 0xFF);
            buf[offset + 2] = (byte)((val >> 16) & 0xFF);
            buf[offset + 3] = (byte)((val >> 24) & 0xFF);
        }

        private static void WriteInt16(byte[] buf, int offset, short val)
        {
            buf[offset] = (byte)(val & 0xFF);
            buf[offset + 1] = (byte)((val >> 8) & 0xFF);
        }

        public void Dispose()
        {
            _buffers.Clear();
        }
    }
}
