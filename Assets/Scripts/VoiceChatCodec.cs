using System;

// Pure voice math (no UnityEngine/FishNet) so deterministic checks can compile it standalone.
public static class VoiceChatCodec
{
    public const int SampleRate = 16000;
    public const int FrameSamples = 320; // 20 ms, small enough for one unreliable packet.
    public const int FrameBytes = FrameSamples * 2; // 16-bit little-endian mono.

    public static bool IsValidFrame(byte[] pcm) => pcm != null && pcm.Length == FrameBytes;

    // Unreliable packets can reorder; wraps correctly across ushort rollover.
    public static bool IsNewer(ushort last, ushort next) => (short)(next - last) > 0;

    public static void Encode(float[] samples, byte[] pcm)
    {
        for (int i = 0; i < FrameSamples; i++)
        {
            float sample = samples[i];
            if (float.IsNaN(sample)) sample = 0f;
            short value = (short)(Math.Max(-1f, Math.Min(1f, sample)) * 32767f);
            pcm[i * 2] = (byte)value;
            pcm[i * 2 + 1] = (byte)(value >> 8);
        }
    }

    public static void Decode(byte[] pcm, float[] samples)
    {
        for (int i = 0; i < FrameSamples; i++)
            samples[i] = (short)(pcm[i * 2] | (pcm[i * 2 + 1] << 8)) / 32768f;
    }

    public static float Rms(float[] samples, int count)
    {
        if (count <= 0) return 0f;
        double sum = 0;
        for (int i = 0; i < count; i++)
        {
            float sample = float.IsNaN(samples[i]) ? 0f : samples[i];
            sum += sample * sample;
        }
        return (float)Math.Sqrt(sum / count);
    }
}

// Open-mic silence detection: transmits speech plus a short tail, nothing during silence.
public sealed class VoiceActivityDetector
{
    public const int HangoverFrames = 15; // 300 ms
    public const float MinThreshold = 0.01f, MaxThreshold = 0.08f;
    private float _noise;
    private int _hang;

    public bool Process(float rms)
    {
        if (float.IsNaN(rms) || rms < 0f) rms = 0f;
        float threshold = Math.Max(MinThreshold, Math.Min(MaxThreshold, _noise * 3f));
        // The floor adapts slowly on every frame so steady noise stops transmitting; the cap keeps speech above it.
        _noise = _noise == 0f ? rms : _noise + (rms - _noise) * 0.02f;
        if (rms > threshold) { _hang = HangoverFrames; return true; }
        if (_hang > 0) { _hang--; return true; }
        return false;
    }
}

// Receiver FIFO. Written on the main thread, drained by Unity's audio thread.
public sealed class VoiceJitterBuffer
{
    public const int Capacity = 8000;
    public const int PrebufferSamples = 1280; // 80 ms before playback starts or resumes.
    public const int MaxBufferedSamples = 4800; // Beyond 300 ms the oldest audio is discarded.
    private readonly float[] _ring = new float[Capacity];
    private readonly object _gate = new object();
    private int _head, _count;
    private bool _playing;

    public int Buffered { get { lock (_gate) return _count; } }

    public void Write(float[] samples, int count)
    {
        lock (_gate)
        {
            int incoming = Math.Min(count, MaxBufferedSamples);
            int excess = _count + incoming - MaxBufferedSamples;
            if (excess > 0) { _head = (_head + excess) % Capacity; _count -= excess; }
            for (int i = count - incoming; i < count; i++)
                _ring[(_head + _count++) % Capacity] = samples[i];
        }
    }

    public void Read(float[] destination)
    {
        lock (_gate)
        {
            if (!_playing && _count >= PrebufferSamples) _playing = true;
            int read = 0;
            if (_playing)
            {
                read = Math.Min(_count, destination.Length);
                for (int i = 0; i < read; i++) destination[i] = _ring[(_head + i) % Capacity];
                _head = (_head + read) % Capacity;
                _count -= read;
                if (read < destination.Length) _playing = false;
            }
            for (int i = read; i < destination.Length; i++) destination[i] = 0f;
        }
    }
}
