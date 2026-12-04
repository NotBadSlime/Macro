using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using MacroHid.Core;

namespace MacroHid.Runtime;

internal sealed class OcrConditionTrace
{
    private static readonly JsonSerializerOptions LogJson = new()
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };
    private static int nextId;

    private readonly object gate = new();
    private readonly long started = Stopwatch.GetTimestamp();
    private readonly string label;
    private readonly Action<string> log;
    private (bool Success, bool Matched, string Backend, string Text, string? Error)? last;
    private long lastLogged;
    private long samples;

    internal OcrConditionTrace(TextMatcher matcher, string context, Action<string>? log = null)
    {
        this.log = log ?? (message => AppLog.Info("OCR", message));
        var region = matcher.Region;
        var mode = matcher.UseRegex ? "regex" : matcher.Contains ? "contains" : "exact";
        label = $"watch={Interlocked.Increment(ref nextId)}; {context}; expected={Quote(matcher.ExpectedText)}; " +
            $"matchMode={mode}; region=({region.TopLeft.X},{region.TopLeft.Y},{region.Width},{region.Height}); " +
            $"language={Quote(matcher.Language)}";
    }

    internal static OcrConditionTrace ForDirective(TextMatcher matcher, ConditionalDirective directive) =>
        new(matcher, $"conditionId={Quote(directive.Id)}; condition={Quote(directive.Name)}");

    internal void Sample(OcrRecognitionResult result, bool matched, long evaluationStarted)
    {
        lock (gate)
        {
            var sample = ++samples;
            var now = Stopwatch.GetTimestamp();
            var state = (result.Success, Matched: matched, Backend: result.BackendName,
                Text: Clip(result.Text), Error: result.Error is null ? null : Clip(result.Error));
            // Keep each changed reading and match. Repeated misses get a one-second heartbeat.
            if (!matched && state == last && Stopwatch.GetElapsedTime(lastLogged, now) < TimeSpan.FromSeconds(1))
                return;

            last = state;
            lastLogged = now;
            log($"{label}; event=sample; sample={sample}; elapsedMs={Stopwatch.GetElapsedTime(started, evaluationStarted).TotalMilliseconds:F0}; " +
                $"ocrMs={Stopwatch.GetElapsedTime(evaluationStarted, now).TotalMilliseconds:F0}; backend={Quote(result.BackendName)}; " +
                $"success={result.Success}; recognized={Quote(state.Text)}; matched={matched}; error={Quote(state.Error)}");
        }
    }

    internal void Record(string eventName, string detail = "")
    {
        var suffix = detail.Length == 0 ? "" : $"; {detail}";
        log($"{label}; event={eventName}; elapsedMs={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0}{suffix}");
    }

    internal long Samples => Interlocked.Read(ref samples);

    internal static string Quote(string? value) => value is null ? "null" : JsonSerializer.Serialize(Clip(value), LogJson);

    private static string Clip(string value) => value.Length <= 160 ? value : value[..160] + "…";
}
