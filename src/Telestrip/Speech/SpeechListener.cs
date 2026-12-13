using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using NAudio.Wave;
using Vosk;

namespace Telestrip.Speech;

/// <summary>
/// Offline speech recognition (Vosk) from the microphone, or from a WAV file for testing.
/// Events fire on a background thread; the caller marshals to the UI.
/// </summary>
public sealed class SpeechListener : IDisposable
{
    public const int SampleRate = 16000;

    private readonly Model _model;
    private VoskRecognizer _recognizer;
    private readonly object _gate = new();
    private WaveInEvent? _mic;
    private CancellationTokenSource? _fileFeed;
    private string _lastPartial = "";

    public event Action<string>? Final;
    public event Action<string>? Partial;
    /// <summary>Input loudness 0..1 per audio buffer.</summary>
    public event Action<float>? Level;

    /// <param name="vocabulary">
    /// Script words. Narrowing recognition to them (plus "[unk]" for everything else) is what keeps
    /// a small offline model accurate enough to follow a script.
    /// </param>
    public SpeechListener(string modelPath, IEnumerable<string> vocabulary)
    {
        Vosk.Vosk.SetLogLevel(-1);
        _model = new Model(modelPath);
        _recognizer = MakeRecognizer(vocabulary);
    }

    /// <summary>A new script: narrow recognition to its words. The model itself stays loaded.</summary>
    public void SetVocabulary(IEnumerable<string> vocabulary)
    {
        var next = MakeRecognizer(vocabulary);
        lock (_gate)
        {
            var old = _recognizer;
            _recognizer = next;
            _lastPartial = "";
            old.Dispose();
        }
    }

    private VoskRecognizer MakeRecognizer(IEnumerable<string> vocabulary)
    {
        var words = vocabulary
            .Select(w => Regex.Replace(w.ToLowerInvariant(), "[^a-z']", "").Trim('\''))
            .Where(w => w.Length > 0)
            .Distinct()
            .Append("[unk]");
        return new VoskRecognizer(_model, SampleRate, JsonSerializer.Serialize(words));
    }

    public bool IsListening => _mic is not null || _fileFeed is not null;

    public void StartMicrophone()
    {
        if (IsListening) return;
        _mic = new WaveInEvent { WaveFormat = new WaveFormat(SampleRate, 16, 1), BufferMilliseconds = 100 };
        _mic.DataAvailable += (_, e) => Feed(e.Buffer, e.BytesRecorded);
        _mic.StartRecording();
    }

    /// <summary>Plays a 16 kHz mono 16-bit WAV into the recogniser at real speed (dev/test only).</summary>
    public void StartFile(string wavPath)
    {
        if (IsListening) return;
        var cts = _fileFeed = new CancellationTokenSource();
        Task.Run(async () =>
        {
            using var reader = new WaveFileReader(wavPath);
            var f = reader.WaveFormat;
            if (f.SampleRate != SampleRate || f.Channels != 1 || f.BitsPerSample != 16)
                throw new InvalidDataException($"Need 16 kHz mono 16-bit WAV, got {f}");
            var buffer = new byte[SampleRate * 2 / 10];   // 100 ms
            int n;
            while (!cts.IsCancellationRequested && (n = reader.Read(buffer, 0, buffer.Length)) > 0)
            {
                Feed(buffer, n);
                await Task.Delay(100, cts.Token).ConfigureAwait(false);
            }
        });
    }

    public void Stop()
    {
        _mic?.StopRecording();
        _mic?.Dispose();
        _mic = null;
        _fileFeed?.Cancel();
        _fileFeed = null;
        Level?.Invoke(0);
    }

    private void Feed(byte[] buffer, int count)
    {
        Level?.Invoke(Rms(buffer, count));
        lock (_gate)
        {
            if (_recognizer.AcceptWaveform(buffer, count))
            {
                _lastPartial = "";
                var text = Field(_recognizer.Result(), "text");
                if (text.Length > 0) Final?.Invoke(text);
            }
            else
            {
                var partial = Field(_recognizer.PartialResult(), "partial");
                if (partial != _lastPartial) { _lastPartial = partial; Partial?.Invoke(partial); }
            }
        }
    }

    private static string Field(string json, string name)
    {
        using var doc = JsonDocument.Parse(json);
        var text = doc.RootElement.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";
        return text.Replace("[unk]", " ").Trim();
    }

    private static float Rms(byte[] buffer, int count)
    {
        double sum = 0;
        var samples = count / 2;
        for (var i = 0; i < samples; i++)
        {
            var s = BitConverter.ToInt16(buffer, i * 2) / 32768.0;
            sum += s * s;
        }
        return samples == 0 ? 0 : (float)Math.Min(1, Math.Sqrt(sum / samples) * 4);
    }

    public void Dispose()
    {
        Stop();
        _recognizer.Dispose();
        _model.Dispose();
    }

    /// <summary>The bundled model location, unless overridden.</summary>
    public static string? FindModel(string? overridePath)
    {
        var candidates = new[]
        {
            overridePath,
            Path.Combine(AppContext.BaseDirectory, "models", "vosk-model-small-en-us-0.15"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Telestrip", "models", "vosk-model-small-en-us-0.15"),
        };
        return candidates.FirstOrDefault(p => p is not null && Directory.Exists(Path.Combine(p, "am")));
    }
}
