using System.Collections.Generic;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting;
using UnityEngine;

// Always-on voice chat. Clients stream microphone frames to the server, which relays them to every
// other client. The server never trusts the client-supplied sender and only forwards well-formed,
// rate-limited frames. Voice is purely cosmetic and never touches gameplay state.
public sealed class VoiceChat : MonoBehaviour
{
    public struct Frame : IBroadcast
    {
        public int SenderId;
        public ushort Sequence;
        public byte[] Pcm;
    }

    private static VoiceChat _instance;
    private const double FramesPerSecond = 1000d / 20d;
    private readonly Dictionary<NetworkConnection, ServerGameplayValidation.RequestBudget> _budgets = new(ConnectionReferenceComparer.Instance);
    private NetworkManager _manager;
    private float _nextBind;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => _instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (_instance != null) return;
        var root = new GameObject("Voice Chat");
        _instance = root.AddComponent<VoiceChat>();
        DontDestroyOnLoad(root);
    }

    private void Update()
    {
        // Reading InstanceFinder logs every call while no manager exists, so poll the static list instead.
        if (Time.unscaledTime >= _nextBind || _manager == null)
        {
            _nextBind = Time.unscaledTime + 1f;
            NetworkManager current = NetworkManager.Instances.Count > 0 ? NetworkManager.Instances[0] : null;
            if (current != _manager) Bind(current);
        }
#if !UNITY_SERVER
        UpdateClient();
#endif
    }

    private void Bind(NetworkManager manager)
    {
        Unbind();
        _manager = manager;
        if (_manager == null) return;
        _manager.ServerManager.RegisterBroadcast<Frame>(OnServerFrame, true);
        _manager.ServerManager.OnRemoteConnectionState += OnRemoteState;
        _manager.ServerManager.OnServerConnectionState += OnServerState;
#if !UNITY_SERVER
        BindClient();
#endif
    }

    private void Unbind()
    {
        _budgets.Clear();
        if (_manager != null)
        {
            _manager.ServerManager.UnregisterBroadcast<Frame>(OnServerFrame);
            _manager.ServerManager.OnRemoteConnectionState -= OnRemoteState;
            _manager.ServerManager.OnServerConnectionState -= OnServerState;
        }
#if !UNITY_SERVER
        UnbindClient();
#endif
        _manager = null;
    }

    private void OnDestroy()
    {
        Unbind();
        if (_instance == this) _instance = null;
    }

    private void OnRemoteState(NetworkConnection connection, RemoteConnectionStateArgs args)
    {
        if (args.ConnectionState == RemoteConnectionState.Stopped) _budgets.Remove(connection);
    }

    private void OnServerState(ServerConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Stopped) _budgets.Clear();
    }

    private void OnServerFrame(NetworkConnection sender, Frame frame, Channel channel)
    {
        if (_manager == null || sender == null || !sender.IsActive || !sender.IsAuthenticated ||
            !VoiceChatCodec.IsValidFrame(frame.Pcm)) return;
        if (!_budgets.TryGetValue(sender, out var budget))
            _budgets[sender] = budget = new ServerGameplayValidation.RequestBudget(FramesPerSecond * 1.2d, 100d);
        if (!budget.TryConsume(Time.realtimeSinceStartupAsDouble)) return;
        frame.SenderId = sender.ClientId; // Never trust a client-supplied identity.
        _manager.ServerManager.BroadcastExcept(sender, frame, true, Channel.Unreliable);
    }

#if !UNITY_SERVER
    private AudioClip _mic;
    private string _micDevice;
    private int _micPosition, _micRate;
    private float _nextMicStart, _resamplePhase;
    private ushort _sequence;
    private bool _micLogged;
    private readonly VoiceActivityDetector _vad = new VoiceActivityDetector();
    private readonly float[] _frame = new float[VoiceChatCodec.FrameSamples];
    private int _frameFill;
    private readonly Dictionary<int, Speaker> _speakers = new();
    private float _nextSweep;

    private sealed class Speaker
    {
        public readonly GameObject Object;
        public readonly AudioSource Source;
        public readonly VoiceJitterBuffer Buffer = new VoiceJitterBuffer();
        public ushort LastSequence;
        public float LastHeard;
        public bool HasSequence;

        public Speaker(Transform parent, int id)
        {
            Object = new GameObject("Voice " + id);
            Object.transform.SetParent(parent, false);
            Source = Object.AddComponent<AudioSource>();
            Source.clip = AudioClip.Create("Voice " + id, VoiceChatCodec.SampleRate, 1, VoiceChatCodec.SampleRate, true, Buffer.Read);
            Source.loop = true;
            Source.spatialBlend = 0f;
            Source.dopplerLevel = 0f;
            Source.volume = GameAudioSettings.VoiceVolume;
            Source.Play();
        }

        public void Destroy()
        {
            if (Source != null) Source.Stop();
            if (Object != null) UnityEngine.Object.Destroy(Object);
        }
    }

    private bool ClientReady => _manager != null && _manager.IsClientStarted && _manager.ClientManager.Connection != null &&
        _manager.ClientManager.Connection.IsAuthenticated;

    private void BindClient()
    {
        _manager.ClientManager.RegisterBroadcast<Frame>(OnClientFrame);
        GameAudioSettings.Changed += ApplyVoiceVolume;
    }

    private void UnbindClient()
    {
        GameAudioSettings.Changed -= ApplyVoiceVolume;
        if (_manager != null) _manager.ClientManager.UnregisterBroadcast<Frame>(OnClientFrame);
        StopMic();
        ClearSpeakers();
    }

    private void ApplyVoiceVolume()
    {
        float volume = GameAudioSettings.VoiceVolume;
        foreach (Speaker speaker in _speakers.Values) speaker.Source.volume = volume;
    }

    private void ClearSpeakers()
    {
        foreach (Speaker speaker in _speakers.Values) speaker.Destroy();
        _speakers.Clear();
    }

    private void OnClientFrame(Frame frame, Channel channel)
    {
        if (!ClientReady || !VoiceChatCodec.IsValidFrame(frame.Pcm) || GameAudioSettings.VoiceVolume <= 0f ||
            frame.SenderId == _manager.ClientManager.Connection.ClientId) return;
        if (!_speakers.TryGetValue(frame.SenderId, out Speaker speaker))
            _speakers[frame.SenderId] = speaker = new Speaker(transform, frame.SenderId);
        float now = Time.unscaledTime;
        // After a long gap the sender's counter may have restarted, so accept the next frame as new.
        if (now - speaker.LastHeard > 1f) speaker.HasSequence = false;
        if (speaker.HasSequence && !VoiceChatCodec.IsNewer(speaker.LastSequence, frame.Sequence)) return;
        speaker.HasSequence = true;
        speaker.LastSequence = frame.Sequence;
        speaker.LastHeard = now;
        var samples = new float[VoiceChatCodec.FrameSamples];
        VoiceChatCodec.Decode(frame.Pcm, samples);
        speaker.Buffer.Write(samples, samples.Length);
    }

    private void UpdateClient()
    {
        if (!ClientReady)
        {
            if (_mic != null) StopMic();
            if (_speakers.Count > 0) ClearSpeakers();
            return;
        }
        if (Time.unscaledTime >= _nextSweep)
        {
            _nextSweep = Time.unscaledTime + 2f;
            var expired = new List<int>();
            foreach (var pair in _speakers)
                if (Time.unscaledTime - pair.Value.LastHeard > 10f) expired.Add(pair.Key);
            foreach (int id in expired) { _speakers[id].Destroy(); _speakers.Remove(id); }
        }
        if (_mic == null || !Microphone.IsRecording(_micDevice))
        {
            if (Time.unscaledTime < _nextMicStart) return;
            _nextMicStart = Time.unscaledTime + 3f;
            StartMic();
            if (_mic == null) return;
        }
        CaptureMic();
    }

    private void StartMic()
    {
        if (Microphone.devices.Length == 0) return;
        _micDevice = null; // Default device.
        _mic = Microphone.Start(_micDevice, true, 2, VoiceChatCodec.SampleRate);
        if (_mic == null) return;
        _micRate = _mic.frequency;
        _micPosition = 0;
        _resamplePhase = 0f;
        _frameFill = 0;
        if (!_micLogged) { _micLogged = true; Debug.Log("[Voice] Microphone live at " + _micRate + " Hz."); }
    }

    private void StopMic()
    {
        if (_mic != null && Microphone.IsRecording(_micDevice)) Microphone.End(_micDevice);
        _mic = null;
        _frameFill = 0;
    }

    private void CaptureMic()
    {
        int length = _mic.samples;
        int position = Microphone.GetPosition(_micDevice);
        if (position < 0 || position >= length) return;
        int available = position - _micPosition;
        if (available < 0) available += length;
        if (available > length / 2) { _micPosition = position; return; } // Fell behind; resync.
        if (available == 0) return;
        int channels = Mathf.Max(1, _mic.channels);
        int floats = available * channels;
        var block = new float[floats];
        int first = Mathf.Min(available, length - _micPosition);
        var part = new float[first * channels];
        _mic.GetData(part, _micPosition);
        System.Array.Copy(part, 0, block, 0, part.Length);
        if (first < available)
        {
            var rest = new float[(available - first) * channels];
            _mic.GetData(rest, 0);
            System.Array.Copy(rest, 0, block, part.Length, rest.Length);
        }
        _micPosition = position;

        // Linear resample channel 0 to 16 kHz, carrying the fractional phase between blocks.
        float step = (float)_micRate / VoiceChatCodec.SampleRate;
        float pos = _resamplePhase;
        while (pos < available)
        {
            int index = (int)pos;
            float frac = pos - index;
            float a = block[index * channels];
            float b = index + 1 < available ? block[(index + 1) * channels] : a;
            PushSample(a + (b - a) * frac);
            pos += step;
        }
        _resamplePhase = pos - available;
    }

    private void PushSample(float sample)
    {
        _frame[_frameFill++] = sample;
        if (_frameFill < VoiceChatCodec.FrameSamples) return;
        _frameFill = 0;
        if (!_vad.Process(VoiceChatCodec.Rms(_frame, VoiceChatCodec.FrameSamples))) return;
        var pcm = new byte[VoiceChatCodec.FrameBytes];
        VoiceChatCodec.Encode(_frame, pcm);
        _manager.ClientManager.Broadcast(new Frame { SenderId = 0, Sequence = _sequence++, Pcm = pcm }, Channel.Unreliable);
    }
#endif
}
