using System;
using UnityEngine;

namespace StockSim.Unity
{
    /// <summary>
    /// 现代金融终端程序化音效引擎：通过谐波叠加、软包络、机械按键瞬态噪声与 FM 钟琴合成，
    /// 告别老式正弦波蜂鸣器，自动兼容无头测试环境。
    /// </summary>
    public sealed class SoundDesk : MonoBehaviour
    {
        static SoundDesk _instance;
        AudioSource _source;
        AudioClip _click;
        AudioClip _buy;
        AudioClip _sell;
        AudioClip _profit;
        AudioClip _news;
        AudioClip _alert;
        AudioClip _fanfare;
        AudioClip _error;
        AudioClip _delivery;

        public static bool Enabled { get; set; } = true;
        public static float Volume { get; set; } = 0.65f;

        public static void Apply(TerminalPrefs prefs)
        {
            if (prefs == null)
                return;
            Enabled = prefs.SoundEnabled;
            Volume = Mathf.Clamp01(prefs.SoundVolume / 100f);
        }

        public static void PlayClick() => Emit(s => s._click, 0.34f);
        public static void PlayBuy() => Emit(s => s._buy, 0.70f);
        public static void PlaySell() => Emit(s => s._sell, 0.70f);
        public static void PlayProfit() => Emit(s => s._profit, 0.82f);
        public static void PlayNews() => Emit(s => s._news, 0.66f);
        public static void PlayAlert() => Emit(s => s._alert, 0.84f);
        public static void PlayFanfare() => Emit(s => s._fanfare, 0.84f);
        public static void PlayError() => Emit(s => s._error, 0.58f);
        public static void PlayDelivery() => Emit(s => s._delivery, 0.72f);

        static void Emit(Func<SoundDesk, AudioClip> pick, float gain)
        {
            if (!Enabled || Volume <= 0.001f || Application.isBatchMode)
                return;
            SoundDesk desk = Ensure();
            if (desk == null || desk._source == null)
                return;
            AudioClip clip = pick(desk);
            if (clip != null)
                desk._source.PlayOneShot(clip, Mathf.Clamp01(Volume * gain));
        }

        static SoundDesk Ensure()
        {
            if (_instance != null)
                return _instance;
            if (Application.isBatchMode)
                return null;
            var host = new GameObject("SoundDesk");
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<SoundDesk>();
            return _instance;
        }

        void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            if (FindAnyObjectByType<AudioListener>() == null)
                gameObject.AddComponent<AudioListener>();
            BuildClips();
        }

        void BuildClips()
        {
            _click = MechanicalClick("sfx_click");
            _buy = RhodesChord("sfx_buy", 0.19f, new[]
            {
                (523.25f, 0f, 0.12f, 0.55f),
                (783.99f, 0.045f, 0.14f, 0.72f)
            });
            _sell = RhodesChord("sfx_sell", 0.19f, new[]
            {
                (659.25f, 0f, 0.11f, 0.55f),
                (493.88f, 0.045f, 0.14f, 0.68f)
            });
            _profit = RhodesChord("sfx_profit", 0.36f, new[]
            {
                (587.33f, 0f, 0.14f, 0.52f),
                (880.00f, 0.05f, 0.18f, 0.62f),
                (1174.66f, 0.10f, 0.25f, 0.75f)
            });
            _news = FmBell("sfx_news", 0.24f, new[]
            {
                (1174.66f, 0f, 0.11f, 0.52f),
                (1567.98f, 0.09f, 0.14f, 0.62f)
            });
            _alert = SubWarning("sfx_alert");
            _fanfare = RhodesChord("sfx_fanfare", 0.52f, new[]
            {
                (523.25f, 0f, 0.20f, 0.50f),
                (659.25f, 0.07f, 0.22f, 0.58f),
                (783.99f, 0.14f, 0.24f, 0.65f),
                (1046.50f, 0.21f, 0.30f, 0.78f)
            });
            _error = SoftThud("sfx_error");
            _delivery = FmBell("sfx_delivery", 0.24f, new[]
            {
                (783.99f, 0f, 0.10f, 0.55f),
                (1174.66f, 0.06f, 0.17f, 0.72f)
            });
        }

        const int SampleRate = 44100;

        static AudioClip MechanicalClick(string name)
        {
            int n = SampleRate / 32; // ~31ms
            var data = new float[n];
            uint state = 0x517CC1B7u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float u = i / (float)n;
                state = state * 1664525u + 1013904223u;
                float white = ((state >> 9) / 4194304f) - 1f;
                lp = lp * 0.65f + white * 0.35f;
                float transient = (white - lp) * Mathf.Exp(-u * 14f) * 0.55f;
                float body = Mathf.Sin(2f * Mathf.PI * 1650f * t) * Mathf.Exp(-u * 18f) * 0.28f;
                data[i] = Mathf.Clamp(transient + body, -0.9f, 0.9f);
            }
            return Pack(name, data);
        }

        static AudioClip RhodesChord(string name, float duration, (float freq, float start, float length, float amp)[] notes)
        {
            int total = Mathf.Max(1, Mathf.CeilToInt(duration * SampleRate));
            var data = new float[total];
            for (int k = 0; k < notes.Length; k++)
            {
                var note = notes[k];
                int s0 = Mathf.Max(0, Mathf.FloorToInt(note.start * SampleRate));
                int len = Mathf.Max(1, Mathf.CeilToInt(note.length * SampleRate));
                int s1 = Mathf.Min(total, s0 + len);
                for (int i = s0; i < s1; i++)
                {
                    float t = (i - s0) / (float)SampleRate;
                    float u = (i - s0) / (float)len;
                    float attack = Mathf.Min(1f, t / 0.004f);
                    float decay = Mathf.Exp(-u * 4.2f) * (1f - u * 0.25f);
                    float bell = Mathf.Exp(-u * 14f) * 0.22f * Mathf.Sin(2f * Mathf.PI * note.freq * 3.0f * t);
                    float warm = Mathf.Sin(2f * Mathf.PI * note.freq * t)
                        + 0.28f * Mathf.Sin(2f * Mathf.PI * note.freq * 2.0f * t)
                        + 0.08f * Mathf.Sin(2f * Mathf.PI * note.freq * 1.003f * t);
                    data[i] = Mathf.Clamp(data[i] + (warm * 0.52f + bell) * attack * decay * note.amp, -0.95f, 0.95f);
                }
            }
            return Pack(name, data);
        }

        static AudioClip FmBell(string name, float duration, (float freq, float start, float length, float amp)[] notes)
        {
            int total = Mathf.Max(1, Mathf.CeilToInt(duration * SampleRate));
            var data = new float[total];
            for (int k = 0; k < notes.Length; k++)
            {
                var note = notes[k];
                int s0 = Mathf.Max(0, Mathf.FloorToInt(note.start * SampleRate));
                int len = Mathf.Max(1, Mathf.CeilToInt(note.length * SampleRate));
                int s1 = Mathf.Min(total, s0 + len);
                for (int i = s0; i < s1; i++)
                {
                    float t = (i - s0) / (float)SampleRate;
                    float u = (i - s0) / (float)len;
                    float attack = Mathf.Min(1f, t / 0.0025f);
                    float env = Mathf.Exp(-u * 5.5f);
                    float modIndex = 1.6f * Mathf.Exp(-u * 9f);
                    float mod = modIndex * Mathf.Sin(2f * Mathf.PI * note.freq * 2.756f * t);
                    float carrier = Mathf.Sin(2f * Mathf.PI * note.freq * t + mod);
                    data[i] = Mathf.Clamp(data[i] + carrier * attack * env * note.amp * 0.55f, -0.95f, 0.95f);
                }
            }
            return Pack(name, data);
        }

        static AudioClip SubWarning(string name)
        {
            int total = Mathf.CeilToInt(0.36f * SampleRate);
            var data = new float[total];
            for (int pulse = 0; pulse < 2; pulse++)
            {
                int s0 = Mathf.FloorToInt(pulse * 0.175f * SampleRate);
                int len = Mathf.FloorToInt(0.145f * SampleRate);
                float f0 = pulse == 0 ? 195f : 162f;
                for (int i = 0; i < len && s0 + i < total; i++)
                {
                    float t = i / (float)SampleRate;
                    float u = i / (float)len;
                    float env = Mathf.Min(1f, t / 0.008f) * Mathf.Exp(-u * 3.4f);
                    float sub = Mathf.Sin(2f * Mathf.PI * f0 * t)
                        + 0.35f * Mathf.Sin(2f * Mathf.PI * f0 * 1.5f * t)
                        + 0.18f * Mathf.Sin(2f * Mathf.PI * f0 * 2.0f * t);
                    data[s0 + i] = Mathf.Clamp(data[s0 + i] + sub * env * 0.42f, -0.95f, 0.95f);
                }
            }
            return Pack(name, data);
        }

        static AudioClip SoftThud(string name)
        {
            int total = Mathf.CeilToInt(0.13f * SampleRate);
            var data = new float[total];
            for (int i = 0; i < total; i++)
            {
                float t = i / (float)SampleRate;
                float u = i / (float)total;
                float freq = Mathf.Lerp(175f, 95f, u);
                float env = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-u * 7.5f);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.55f;
            }
            return Pack(name, data);
        }

        static AudioClip Pack(string name, float[] data)
        {
            AudioClip clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
