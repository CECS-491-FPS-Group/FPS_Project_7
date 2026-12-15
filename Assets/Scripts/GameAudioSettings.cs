using System;
using UnityEngine;

// Adapted from Audio_Management@11c62b6. Local preferences, never network state.
public static class GameAudioSettings
{
    private const string MusicKey = "audio.music";
    private const string SfxKey = "audio.sfx";
    private const string GainKey = "audio.gain";
    private const string VoiceKey = "audio.voice";

    public static event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSubscriptions() => Changed = null;

    public static float Normalize(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 1f : Mathf.Clamp01(value);
    public static void Save() => PlayerPrefs.Save();

    public static float MusicVolume
    {
        get => Normalize(PlayerPrefs.GetFloat(MusicKey, 1f));
        set
        {
            value = Normalize(value);
            if (MusicVolume == value) return;
            PlayerPrefs.SetFloat(MusicKey, value);
            Changed?.Invoke();
        }
    }

    public static float SfxVolume
    {
        get => Normalize(PlayerPrefs.GetFloat(SfxKey, 1f));
        set
        {
            value = Normalize(value);
            if (SfxVolume == value) return;
            PlayerPrefs.SetFloat(SfxKey, value);
            Changed?.Invoke();
        }
    }

    public static float VoiceVolume
    {
        get => Normalize(PlayerPrefs.GetFloat(VoiceKey, 1f));
        set
        {
            value = Normalize(value);
            if (VoiceVolume == value) return;
            PlayerPrefs.SetFloat(VoiceKey, value);
            Changed?.Invoke();
        }
    }

    public static float Gain
    {
        get => Normalize(PlayerPrefs.GetFloat(GainKey, 1f));
        set
        {
            value = Normalize(value);
            if (Gain == value) return;
            PlayerPrefs.SetFloat(GainKey, value);
            Changed?.Invoke();
        }
    }
}
