using Microsoft.Extensions.Logging;

namespace StreetFighterML.Components.Services;

public sealed record VersusMatch(string LeftCharacter, string RightCharacter);

public sealed record WatcherTelemetry(
    int Tick,
    VersusFrame Frame,
    int Hits,
    int Misses,
    bool Armed,
    string? Candidate);

public sealed class VersusWatcher
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(500);
    private const int HitsToConfirm = 2;   // consecutive identical frames
    private const int MissesToReset = 4;   // frames without Versus before we re-arm

    private readonly IScreenCapture _capture;
    private readonly VersusDetector _detector;
    private readonly ILogger<VersusWatcher> _logger;

    private CancellationTokenSource? _cts;
    private Task? _loop;

    public bool IsRunning => _loop is { IsCompleted: false };
    public bool IsSupported => _capture.IsSupported;

    public event Action<VersusMatch>? MatchDetected;
    public event Action<string>? Error;
    public event Action<WatcherTelemetry>? FrameEvaluated;

    public VersusWatcher(IScreenCapture capture, VersusDetector detector, ILogger<VersusWatcher> logger)
    {
        _capture = capture;
        _detector = detector;
        _logger = logger;
    }

    public async Task StartAsync()
    {
        if (IsRunning || !_capture.IsSupported) return;

        await _detector.EnsureLoadedAsync();

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _loop = Task.Run(() => RunAsync(ct), ct);
    }

    public async Task StopAsync()
    {
        if (_cts == null) return;

        _cts.Cancel();
        try { if (_loop != null) await _loop; } catch (OperationCanceledException) { }
        _cts.Dispose();
        _cts = null;
        _loop = null;
    }

    private async Task RunAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(Interval);

        int tick = 0;
        string? candidate = null;
        int hits = 0, misses = 0;
        bool armed = true;   // false right after announcing, until the Versus screen is gone

        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                VersusFrame frame;
                try
                {
                    var crops = _capture.Capture();
                    if (crops == null) continue;
                    frame = _detector.Detect(crops);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "[Watcher] Capture or detection failed.");
                    Error?.Invoke(ex.Message);
                    return;
                }

                if (!frame.IsVersus)
                {
                    hits = 0;
                    candidate = null;
                    if (++misses >= MissesToReset) armed = true;

                    FrameEvaluated?.Invoke(new WatcherTelemetry(++tick, frame, hits, misses, armed, candidate));
                    continue;
                }

                misses = 0;
                string pair = frame.Left.Label + "|" + frame.Right.Label;
                hits = pair == candidate ? hits + 1 : 1;
                candidate = pair;

                FrameEvaluated?.Invoke(new WatcherTelemetry(++tick, frame, hits, misses, armed, candidate));

                if (armed && hits >= HitsToConfirm)
                {
                    armed = false;
                    _logger.LogInformation("[Watcher] Versus: {Left} ({LC:P0}) vs {Right} ({RC:P0})",
                        frame.Left.Label, frame.Left.Confidence, frame.Right.Label, frame.Right.Confidence);

                    MatchDetected?.Invoke(new VersusMatch(
                        CharacterNames.ToDisplay(frame.Left.Label),
                        CharacterNames.ToDisplay(frame.Right.Label)));
                }
            }
        }
        catch (OperationCanceledException) { }
    }
}