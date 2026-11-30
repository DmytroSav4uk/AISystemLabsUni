using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace StreetFighterML.Components.Services;

public sealed record Prediction(string Label, float Confidence);
public sealed record VersusFrame(Prediction Left, Prediction Right, bool IsVersus);

public sealed class VersusDetector : IDisposable
{
    private const int Size = 224;
    private const int PerImage = Size * Size * 3;
    private const string NotVersusClass = "not_vs_screen";

    public float Threshold { get; set; } = 0.30f;

    private readonly SemaphoreSlim _initLock = new(1, 1);
    private InferenceSession? _session;
    private string[] _classes = Array.Empty<string>();
    private string _inputName = "input";

    public async Task EnsureLoadedAsync()
    {
        if (_session != null) return;

        await _initLock.WaitAsync();
        try
        {
            if (_session != null) return;

            using (var classStream = await FileSystem.OpenAppPackageFileAsync("sf6_classes.txt"))
            using (var reader = new StreamReader(classStream))
            {
                _classes = (await reader.ReadToEndAsync())
                    .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            }

            using var modelStream = await FileSystem.OpenAppPackageFileAsync("sf6_vs_classifier.onnx");
            using var ms = new MemoryStream();
            await modelStream.CopyToAsync(ms);

            var session = new InferenceSession(ms.ToArray());
            _inputName = session.InputMetadata.Keys.First();
            _session = session;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public VersusFrame Detect(ScreenCrops crops)
    {
        var session = _session ?? throw new InvalidOperationException("Detector is not loaded.");

        var batch = new DenseTensor<float>(new[] { 2, Size, Size, 3 });
        crops.Left.AsSpan().CopyTo(batch.Buffer.Span[..PerImage]);
        crops.Right.AsSpan().CopyTo(batch.Buffer.Span[PerImage..]);

        using var results = session.Run(new[] { NamedOnnxValue.CreateFromTensor(_inputName, batch) });
        var probs = results.First().AsTensor<float>();

        var left = Best(probs, 0);
        var right = Best(probs, 1);

        bool isVersus =
            left.Label != NotVersusClass && right.Label != NotVersusClass &&
            left.Confidence >= Threshold && right.Confidence >= Threshold;

        return new VersusFrame(left, right, isVersus);
    }

    private Prediction Best(Tensor<float> probs, int row)
    {
        int best = 0;
        float bestValue = float.MinValue;
        for (int i = 0; i < _classes.Length; i++)
        {
            float v = probs[row, i];
            if (v > bestValue) { bestValue = v; best = i; }
        }
        return new Prediction(_classes[best], bestValue);
    }

    public void Dispose() => _session?.Dispose();
}