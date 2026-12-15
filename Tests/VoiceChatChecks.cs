using System;

public static class VoiceChatChecks
{
    private static int checks;
    private static void Check(bool value, string label) { if (!value) throw new Exception(label); checks++; }
    private static float[] Const(int count, float value) { var data = new float[count]; for (int i = 0; i < count; i++) data[i] = value; return data; }

    public static void Main()
    {
        const int N = VoiceChatCodec.FrameSamples;
        Check(N * 1000 / VoiceChatCodec.SampleRate == 20 && VoiceChatCodec.FrameBytes == 640, "20 ms frames fit one unreliable packet");
        Check(!VoiceChatCodec.IsValidFrame(null) && !VoiceChatCodec.IsValidFrame(new byte[639]) &&
            !VoiceChatCodec.IsValidFrame(new byte[641]) && VoiceChatCodec.IsValidFrame(new byte[640]), "only exact frame size is accepted");

        var samples = new float[N];
        for (int i = 0; i < N; i++) samples[i] = (float)Math.Sin(i * .1) * .8f;
        var pcm = new byte[VoiceChatCodec.FrameBytes];
        var decoded = new float[N];
        VoiceChatCodec.Encode(samples, pcm); VoiceChatCodec.Decode(pcm, decoded);
        float worst = 0;
        for (int i = 0; i < N; i++) worst = Math.Max(worst, Math.Abs(samples[i] - decoded[i]));
        Check(worst < 1f / 16384f, "PCM16 round trip is within quantization error");

        var extreme = new float[N];
        extreme[0] = 5f; extreme[1] = -5f; extreme[2] = float.NaN; extreme[3] = float.PositiveInfinity; extreme[4] = float.NegativeInfinity;
        VoiceChatCodec.Encode(extreme, pcm); VoiceChatCodec.Decode(pcm, decoded);
        Check(decoded[0] > .999f && decoded[1] < -.999f && decoded[2] == 0f && decoded[3] > .999f && decoded[4] < -.999f,
            "out-of-range and non-finite samples are bounded");
        Check(Math.Abs(VoiceChatCodec.Rms(Const(N, .5f), N) - .5f) < 1e-5f && VoiceChatCodec.Rms(Const(N, 0f), N) == 0f &&
            VoiceChatCodec.Rms(extreme, 0) == 0f, "RMS level");

        Check(VoiceChatCodec.IsNewer(1, 2) && !VoiceChatCodec.IsNewer(2, 2) && !VoiceChatCodec.IsNewer(3, 2) &&
            VoiceChatCodec.IsNewer(65535, 0) && VoiceChatCodec.IsNewer(65530, 3) && !VoiceChatCodec.IsNewer(0, 65535), "sequence order across rollover");

        var vad = new VoiceActivityDetector();
        for (int i = 0; i < 100; i++) Check(!vad.Process(.002f), "quiet background is not transmitted");
        Check(vad.Process(.2f), "speech is transmitted");
        int tail = 0;
        while (vad.Process(.002f)) { tail++; if (tail > 100) break; }
        Check(tail == VoiceActivityDetector.HangoverFrames, "speech keeps a bounded 300 ms tail");
        Check(!vad.Process(.002f) && !vad.Process(float.NaN) && !vad.Process(-1f), "silence and invalid levels stop transmission");
        var loud = new VoiceActivityDetector();
        for (int i = 0; i < 2000; i++) Check(loud.Process(.15f), "sustained speech is never cut off by noise adaptation");
        var noisy = new VoiceActivityDetector();
        for (int i = 0; i < 500; i++) noisy.Process(.03f);
        Check(!noisy.Process(.03f) && noisy.Process(.2f), "steady noise floor adapts without hiding speech");

        var buffer = new VoiceJitterBuffer();
        var output = new float[320];
        buffer.Write(Const(N, .25f), N);
        buffer.Read(output);
        Check(output[0] == 0f && buffer.Buffered == N, "playback waits for the prebuffer");
        for (int i = 0; i < 3; i++) buffer.Write(Const(N, .25f), N);
        buffer.Read(output);
        Check(output[0] == .25f && output[319] == .25f && buffer.Buffered == 4 * N - 320, "playback starts once prebuffered");
        var ordered = new float[N]; for (int i = 0; i < N; i++) ordered[i] = i;
        var fifo = new VoiceJitterBuffer();
        for (int i = 0; i < 4; i++) fifo.Write(ordered, N);
        var drained = new float[N];
        fifo.Read(drained);
        bool inOrder = true; for (int i = 0; i < N; i++) inOrder &= drained[i] == i;
        Check(inOrder, "samples play in FIFO order");
        fifo.Read(new float[N * 3]);
        var after = new float[N]; fifo.Read(after);
        Check(after[0] == 0f && fifo.Buffered == 0, "underrun outputs silence");
        fifo.Write(Const(N, .5f), N); fifo.Read(after);
        Check(after[0] == 0f && fifo.Buffered == N, "playback re-buffers after an underrun");

        var flood = new VoiceJitterBuffer();
        for (int i = 0; i < 40; i++) flood.Write(Const(N, i), N);
        Check(flood.Buffered == VoiceJitterBuffer.MaxBufferedSamples, "latency is bounded by dropping the oldest audio");
        var all = new float[VoiceJitterBuffer.MaxBufferedSamples]; flood.Read(all);
        Check(all[all.Length - 1] == 39f && all[0] == 25f, "newest audio survives overflow");
        var huge = new VoiceJitterBuffer(); huge.Write(Const(20000, 1f), 20000);
        Check(huge.Buffered == VoiceJitterBuffer.MaxBufferedSamples, "oversized write cannot corrupt the ring");

        Console.WriteLine($"[Voice CHECK] PASS checks={checks}");
    }
}
