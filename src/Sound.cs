using System.Runtime.InteropServices;

namespace LadybugGame;

public enum Sfx { Start, Step, Pick, PickRare, Spray, Hurt, ExtraLife, Screen, Victory, Defeat, Firework }

/// <summary>
/// Звуки игры. Все эффекты синтезируются при запуске (звуковых файлов нет) и смешиваются
/// в фоновом потоке, поэтому могут накладываться друг на друга. Без звукового устройства игра просто молчит.
/// </summary>
public static class Sound
{
    private const int Rate = 44100;
    private const int BufferSamples = Rate / 50;   // 20 мс
    private const int BufferCount = 4;
    private const int MaxVoices = 24;

    private sealed class Voice
    {
        public required float[] Data;
        public double Pos;
        public double Pitch;
        public float Volume;
    }

    private static readonly object Gate = new();
    private static readonly List<Voice> Voices = new();
    private static Dictionary<Sfx, float[]>? _effects;
    private static bool _muted;

    /// <summary>Звук выключен: уже звучащие эффекты обрываются, новые не запускаются.</summary>
    public static bool Muted
    {
        get => _muted;
        set
        {
            _muted = value;
            if (value) StopAll();
        }
    }

    public static void Init()
    {
        new Thread(Run) { IsBackground = true, Name = "Sound", Priority = ThreadPriority.AboveNormal }.Start();
    }

    /// <param name="pitch">Высота тона: 1 — как записано, 2 — на октаву выше.</param>
    public static void Play(Sfx sfx, double volume = 1, double pitch = 1)
    {
        lock (Gate)
        {
            if (_muted || _effects == null || Voices.Count >= MaxVoices) return;
            Voices.Add(new Voice { Data = _effects[sfx], Volume = (float)volume, Pitch = pitch });
        }
    }

    public static void StopAll()
    {
        lock (Gate) Voices.Clear();
    }

    // ---------- Синтез ----------

    public static Dictionary<Sfx, float[]> Synthesize()
    {
        var rnd = new Random(7);
        var fx = new Dictionary<Sfx, float[]>();

        fx[Sfx.Start] = New(0.6);
        Melody(fx[Sfx.Start], 0.09, 0.22, 0.28, 523, 659, 784);

        fx[Sfx.Step] = New(0.05);
        Noise(fx[Sfx.Step], rnd, 0, 0.04, 0.5, _ => 1800, 90);

        // Сочный «хруп» и короткая восходящая нота.
        fx[Sfx.Pick] = New(0.22);
        Noise(fx[Sfx.Pick], rnd, 0, 0.07, 0.35, _ => 3500, 45);
        Tone(fx[Sfx.Pick], 0.02, 0.18, 0.3, k => 600 + 350 * k, 14);

        fx[Sfx.PickRare] = New(0.55);
        Noise(fx[Sfx.PickRare], rnd, 0, 0.07, 0.3, _ => 3500, 45);
        Melody(fx[Sfx.PickRare], 0.06, 0.3, 0.25, 988, 1319, 1568);

        fx[Sfx.Spray] = New(0.6);
        Noise(fx[Sfx.Spray], rnd, 0, 0.55, 0.4, k => 9000 - 5000 * k, 4);

        fx[Sfx.Hurt] = New(0.45);
        Tone(fx[Sfx.Hurt], 0, 0.4, 0.45, k => 420 - 300 * k, 6, harmonics: 4);
        Noise(fx[Sfx.Hurt], rnd, 0, 0.1, 0.3, _ => 1200, 30);

        fx[Sfx.ExtraLife] = New(0.9);
        Melody(fx[Sfx.ExtraLife], 0.08, 0.4, 0.25, 659, 784, 1047, 1319);

        fx[Sfx.Screen] = New(0.35);
        Noise(fx[Sfx.Screen], rnd, 0, 0.33, 0.45, k => 500 + 2500 * Math.Sin(Math.PI * k), 3);

        fx[Sfx.Victory] = New(2.4);
        Melody(fx[Sfx.Victory], 0.15, 0.35, 0.28, 523, 523, 523, 659, 784, 659, 784);
        foreach (double f in new[] { 523.0, 659, 784, 1047 })
            Tone(fx[Sfx.Victory], 1.05, 1.3, 0.16, _ => f, 2.5, harmonics: 3);

        // Начинается с паузы, чтобы не сливаться со звуком потери жизни.
        fx[Sfx.Defeat] = New(2.4);
        double[] sad = { 392, 370, 349, 262 };
        for (int i = 0; i < sad.Length; i++)
        {
            double f = sad[i], len = i == 3 ? 1.1 : 0.38;
            Tone(fx[Sfx.Defeat], 0.35 + i * 0.3, len, 0.3, k => f * (1 + 0.012 * Math.Sin(k * len * 34)), 3, harmonics: 3);
        }

        fx[Sfx.Firework] = New(0.9);
        Noise(fx[Sfx.Firework], rnd, 0, 0.85, 0.9, k => 900 - 650 * k, 6);
        Tone(fx[Sfx.Firework], 0, 0.3, 0.5, k => 110 - 60 * k, 12);

        return fx;
    }

    private static float[] New(double seconds) => new float[(int)(seconds * Rate)];

    /// <summary>Ноты одна за другой; каждая может звучать дольше шага и накладываться на следующую.</summary>
    private static void Melody(float[] buf, double step, double length, double volume, params double[] notes)
    {
        for (int i = 0; i < notes.Length; i++)
        {
            double f = notes[i];
            Tone(buf, i * step, length, volume, _ => f, 9, harmonics: 3);
        }
    }

    /// <param name="freq">Частота в зависимости от доли прошедшего времени (0…1).</param>
    private static void Tone(float[] buf, double start, double length, double volume,
        Func<double, double> freq, double decay, int harmonics = 2)
    {
        int from = (int)(start * Rate), n = Math.Min((int)(length * Rate), buf.Length - from);
        double phase = 0;
        for (int i = 0; i < n; i++)
        {
            phase += 2 * Math.PI * freq((double)i / n) / Rate;
            double s = 0;
            for (int h = 1; h <= harmonics; h++)
                s += Math.Sin(phase * h) / (h * h);
            buf[from + i] += (float)(s * volume * Envelope(i, n, decay));
        }
    }

    /// <summary>Шум через фильтр низких частот с меняющейся частотой среза.</summary>
    private static void Noise(float[] buf, Random rnd, double start, double length, double volume,
        Func<double, double> cutoff, double decay)
    {
        int from = (int)(start * Rate), n = Math.Min((int)(length * Rate), buf.Length - from);
        double low = 0;
        for (int i = 0; i < n; i++)
        {
            double a = 1 - Math.Exp(-2 * Math.PI * cutoff((double)i / n) / Rate);
            low += a * (rnd.NextDouble() * 2 - 1 - low);
            // Чем ниже срез, тем тише остаток шума — выравниваем громкость.
            buf[from + i] += (float)(low / Math.Sqrt(a) * volume * Envelope(i, n, decay));
        }
    }

    /// <summary>Мягкое начало и конец (без щелчков) и экспоненциальное затухание.</summary>
    private static double Envelope(int i, int n, double decay)
    {
        const double edge = 0.004 * Rate;
        return Math.Min(1, i / edge) * Math.Min(1, (n - i) / edge) * Math.Exp(-decay * i / Rate);
    }

    // ---------- Микшер ----------

    private static void Mix(float[] mix, short[] output)
    {
        Array.Clear(mix);
        lock (Gate)
        {
            for (int v = Voices.Count - 1; v >= 0; v--)
            {
                var voice = Voices[v];
                for (int i = 0; i < mix.Length; i++)
                {
                    int p = (int)voice.Pos;
                    if (p >= voice.Data.Length - 1)
                    {
                        Voices.RemoveAt(v);
                        break;
                    }
                    float t = (float)(voice.Pos - p);
                    mix[i] += (voice.Data[p] * (1 - t) + voice.Data[p + 1] * t) * voice.Volume;
                    voice.Pos += voice.Pitch;
                }
            }
        }
        // tanh мягко ограничивает пики, когда звучит сразу много эффектов.
        for (int i = 0; i < mix.Length; i++)
            output[i] = (short)(Math.Tanh(mix[i]) * 32000);
    }

    private static void Run()
    {
        var effects = Synthesize();
        lock (Gate) _effects = effects;

        while (true)
        {
            try
            {
                PlayUntilError();
            }
            catch (DllNotFoundException)
            {
                return;   // в системе нет звуковой подсистемы
            }
            // Устройства нет или его отключили — забываем накопленное и пробуем снова.
            StopAll();
            Thread.Sleep(2000);
        }
    }

    /// <summary>Открывает устройство и непрерывно подаёт звук; возвращается при ошибке устройства.</summary>
    private static void PlayUntilError()
    {
        var format = new WaveFormat
        {
            FormatTag = 1, Channels = 1, SamplesPerSec = Rate, AvgBytesPerSec = Rate * 2, BlockAlign = 2, BitsPerSample = 16,
        };
        using var ready = new AutoResetEvent(false);
        if (waveOutOpen(out IntPtr device, WaveMapper, ref format,
                ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CallbackEvent) != 0)
            return;

        int headerSize = Marshal.SizeOf<WaveHeader>();
        int flagsOffset = (int)Marshal.OffsetOf<WaveHeader>(nameof(WaveHeader.Flags));
        var headers = new IntPtr[BufferCount];
        var data = new IntPtr[BufferCount];
        var mix = new float[BufferSamples];
        var samples = new short[BufferSamples];
        try
        {
            for (int i = 0; i < BufferCount; i++)
            {
                data[i] = Marshal.AllocHGlobal(BufferSamples * 2);
                headers[i] = Marshal.AllocHGlobal(headerSize);
                Marshal.StructureToPtr(new WaveHeader { Data = data[i], BufferLength = BufferSamples * 2 }, headers[i], false);
                if (waveOutPrepareHeader(device, headers[i], headerSize) != 0)
                    return;
            }

            for (int i = 0; ; i = (i + 1) % BufferCount)
            {
                // Ждём, пока устройство доиграет этот буфер.
                while ((Marshal.ReadInt32(headers[i], flagsOffset) & HeaderInQueue) != 0)
                    if (!ready.WaitOne(1000))
                        return;

                Mix(mix, samples);
                Marshal.Copy(samples, 0, data[i], samples.Length);
                if (waveOutWrite(device, headers[i], headerSize) != 0)
                    return;
            }
        }
        finally
        {
            waveOutReset(device);
            for (int i = 0; i < BufferCount; i++)
            {
                if (headers[i] != IntPtr.Zero)
                {
                    waveOutUnprepareHeader(device, headers[i], headerSize);
                    Marshal.FreeHGlobal(headers[i]);
                }
                Marshal.FreeHGlobal(data[i]);
            }
            waveOutClose(device);
        }
    }

    // ---------- WinMM ----------

    private const int WaveMapper = -1;           // устройство по умолчанию
    private const int CallbackEvent = 0x50000;
    private const int HeaderInQueue = 0x10;

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        public short FormatTag, Channels;
        public int SamplesPerSec, AvgBytesPerSec;
        public short BlockAlign, BitsPerSample, ExtraSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHeader
    {
        public IntPtr Data;
        public int BufferLength, BytesRecorded;
        public IntPtr User;
        public int Flags, Loops;
        public IntPtr Next, Reserved;
    }

    [DllImport("winmm.dll")]
    private static extern int waveOutOpen(out IntPtr device, int id, ref WaveFormat format, IntPtr callback, IntPtr instance, int flags);
    [DllImport("winmm.dll")]
    private static extern int waveOutPrepareHeader(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")]
    private static extern int waveOutUnprepareHeader(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")]
    private static extern int waveOutWrite(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")]
    private static extern int waveOutReset(IntPtr device);
    [DllImport("winmm.dll")]
    private static extern int waveOutClose(IntPtr device);
}
