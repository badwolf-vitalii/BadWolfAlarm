using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using BadWolfAlarm.Core;

namespace BadWolfAlarm;

internal sealed class AlarmAudio : IDisposable
{
    private WaveOutEvent? _output;
    private WaveStream? _source;
    private VolumeSampleProvider? _volume;
    private readonly AlarmDefinition _alarm;
    private readonly DateTimeOffset _started;
    private DateTimeOffset _nextFallback;
    public bool IsFallback { get; private set; }
    public static IReadOnlyList<string> Devices()
    {
        var devices = new List<string> { "" };
        try
        {
            for (int i = 0; i < WaveOut.DeviceCount; i++)
                devices.Add(WaveOut.GetCapabilities(i).ProductName);
        }
        catch { }
        return devices.Distinct().ToArray();
    }
    public AlarmAudio(AlarmDefinition alarm, DateTimeOffset now)
    {
        _alarm = alarm;
        _started = now;
        int device = -1;
        try
        {
            if (!string.IsNullOrEmpty(alarm.OutputDevice))
                for (int i = 0; i < WaveOut.DeviceCount; i++)
                    if (WaveOut.GetCapabilities(i).ProductName == alarm.OutputDevice) { device = i; break; }
        }
        catch { }
        // Fall back to the generated tone and the default device.
        if (!TryStart(alarm.SoundPath, device) && !TryStart("", device) && !TryStart("", -1))
        {
            IsFallback = true;
            Tick(now);
        }
    }
    private bool TryStart(string path, int device)
    {
        try
        {
            _source = string.IsNullOrWhiteSpace(path) ? new WaveFileReader(DefaultTone()) : new AudioFileReader(path);
            if (_source.Length == 0) throw new InvalidDataException("Empty sound.");
            var samples = _source is AudioFileReader reader ? (ISampleProvider)reader : _source.ToSampleProvider();
            _volume = new VolumeSampleProvider(new LoopSamples(_source, samples))
            {
                Volume = _alarm.FadeIn ? Math.Min(0.05f, _alarm.Volume / 100f) : _alarm.Volume / 100f
            };
            _output = new WaveOutEvent { DeviceNumber = device, DesiredLatency = 100 };
            _output.Init(_volume.ToWaveProvider());
            _output.Play();
            return true;
        }
        catch { Release(); return false; }
    }
    public void Tick(DateTimeOffset now)
    {
        if (_output != null && _output.PlaybackState != PlaybackState.Playing)
        {
            Release();
            if (!TryStart("", -1)) IsFallback = true;
        }
        if (_volume != null)
        {
            float target = Math.Clamp(_alarm.Volume, 0, 100) / 100f;
            float fraction = _alarm.FadeIn ? (float)Math.Clamp((now - _started).TotalSeconds / 20, 0.05, 1) : 1;
            _volume.Volume = target * fraction;
        }
        if (IsFallback && now >= _nextFallback)
        {
            if (_alarm.Volume > 0) try { System.Media.SystemSounds.Exclamation.Play(); } catch { }
            _nextFallback = now.AddSeconds(2);
        }
    }
    private static Stream DefaultTone()
    {
        const int rate = 22050, length = rate * 2;
        var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.ASCII, true))
        {
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + length * 2);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16); writer.Write((short)1); writer.Write((short)1);
            writer.Write(rate); writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            writer.Write(length * 2);
            for (int i = 0; i < length; i++)
            {
                double t = (double)i / rate;
                double phase = t % 0.5;
                double envelope = phase < 0.32 ? Math.Min(1, Math.Min(phase, 0.32 - phase) * 70) : 0;
                double hz = t < 1 ? 880 : 1100;
                writer.Write((short)(Math.Sin(t * hz * 2 * Math.PI) * envelope * 14000));
            }
        }
        stream.Position = 0;
        return stream;
    }
    private void Release()
    {
        try { _output?.Stop(); } catch { }
        try { _output?.Dispose(); } catch { }
        try { _source?.Dispose(); } catch { }
        _output = null; _source = null; _volume = null;
    }
    public void Dispose() => Release();

    private sealed class LoopSamples(WaveStream stream, ISampleProvider provider) : ISampleProvider
    {
        public WaveFormat WaveFormat => provider.WaveFormat;
        public int Read(float[] buffer, int offset, int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = provider.Read(buffer, offset + read, count - read);
                if (n == 0)
                {
                    stream.Position = 0;
                    n = provider.Read(buffer, offset + read, count - read);
                    if (n == 0) break;
                }
                read += n;
            }
            return read;
        }
    }
}
