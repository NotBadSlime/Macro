using MacroHid.Core;

namespace MacroHid.Runtime;

public sealed class CompiledPlaybackPlan
{
    private readonly MacroDocument document;
    private readonly Func<PixelCondition, bool>? pixelEvaluator;
    private readonly Func<string, MacroDocument?>? macroResolver;
    private readonly Dictionary<ActionBatchKey, PreparedInputBatch> preparedCache;
    private readonly InputPressFloor pressFloor;

    private CompiledPlaybackPlan(
        MacroDocument document,
        long qpcFrequency,
        Func<PixelCondition, bool>? pixelEvaluator,
        Func<string, MacroDocument?>? macroResolver,
        IReadOnlyList<CompiledInputBatch> batches,
        long durationTicks,
        long loopPeriodTicks,
        bool requiresResampling,
        Dictionary<ActionBatchKey, PreparedInputBatch> preparedCache,
        InputPressFloor pressFloor)
    {
        this.document = document;
        this.pixelEvaluator = pixelEvaluator;
        this.macroResolver = macroResolver;
        this.preparedCache = preparedCache;
        this.pressFloor = pressFloor;
        QpcFrequency = qpcFrequency;
        Batches = batches;
        DurationTicks = durationTicks;
        LoopPeriodTicks = loopPeriodTicks;
        RequiresResampling = requiresResampling;
    }

    public long QpcFrequency { get; }

    public IReadOnlyList<CompiledInputBatch> Batches { get; }

    public long DurationTicks { get; }

    /// <summary>
    /// How long one loop iteration lasts: the total the user wrote (trailing wait included), but never less than the span from
    /// the first action to the last, so the next iteration cannot start before this one has released its keys. Differs from
    /// <see cref="DurationTicks"/>, which also counts the press floor's delay of a final release.
    /// </summary>
    public long LoopPeriodTicks { get; }

    public bool RequiresResampling { get; }

    internal NativePlaybackTimeline ExportNativeTimeline()
    {
        var nativeInputCount = 0;
        foreach (var batch in Batches)
        {
            nativeInputCount += batch.PreparedBatch.NativeInputCount;
        }

        var nativeInputs = new NativeInput[nativeInputCount];
        var nativeBatches = new MhpBatch[Batches.Count];
        var offset = 0;

        for (var i = 0; i < Batches.Count; i++)
        {
            var batch = Batches[i];
            var batchInputs = batch.PreparedBatch.NativeInputs;
            Array.Copy(batchInputs, 0, nativeInputs, offset, batchInputs.Length);
            nativeBatches[i] = new MhpBatch(
                batch.DueTick,
                checked((uint)offset),
                checked((uint)batchInputs.Length),
                checked((uint)batch.PreparedBatch.ActionCount));
            offset += batchInputs.Length;
        }

        return new NativePlaybackTimeline(nativeInputs, nativeBatches, DurationTicks);
    }

    public static CompiledPlaybackPlan Create(
        MacroDocument document,
        long qpcFrequency,
        Func<PixelCondition, bool>? pixelEvaluator = null,
        Func<string, MacroDocument?>? macroResolver = null,
        Func<WaitStep, TimeSpan>? waitDurationSampler = null,
        InputPressFloor? pressFloor = null)
    {
        return Create(document, qpcFrequency, pixelEvaluator, macroResolver, waitDurationSampler, null, pressFloor ?? InputPressFloor.Factory);
    }

    private static CompiledPlaybackPlan Create(
        MacroDocument document,
        long qpcFrequency,
        Func<PixelCondition, bool>? pixelEvaluator,
        Func<string, MacroDocument?>? macroResolver,
        Func<WaitStep, TimeSpan>? waitDurationSampler,
        Dictionary<ActionBatchKey, PreparedInputBatch>? existingCache,
        InputPressFloor pressFloor)
    {
        var compiled = InputActionCompiler.CompileWithTimeline(
            document,
            startTick: 0,
            qpcFrequency,
            pixelEvaluator,
            macroResolver,
            waitDurationSampler,
            pressFloor);
        var cache = existingCache ?? new Dictionary<ActionBatchKey, PreparedInputBatch>();
        var batches = BuildBatches(compiled.Actions, cache);
        var lastBatchTick = batches.Count == 0 ? 0 : Math.Max(0, batches[^1].DueTick);
        var durationTicks = Math.Max(compiled.DurationTicks, lastBatchTick);
        var firstBatchTick = batches.Count == 0 ? 0 : Math.Max(0, batches[0].DueTick);
        var loopPeriodTicks = Math.Max(compiled.WrittenTicks, lastBatchTick - firstBatchTick);
        return new CompiledPlaybackPlan(
            document,
            qpcFrequency,
            pixelEvaluator,
            macroResolver,
            batches,
            durationTicks,
            loopPeriodTicks,
            ContainsRandomWait(document.Steps) || document.EffectiveConditions.Any(c => ContainsRandomWait(c.ThenSteps)),
            cache,
            pressFloor);
    }

    public CompiledPlaybackPlan Resample(Func<WaitStep, TimeSpan>? waitDurationSampler = null)
    {
        return Create(document, QpcFrequency, pixelEvaluator, macroResolver, waitDurationSampler, preparedCache, pressFloor);
    }

    private static IReadOnlyList<CompiledInputBatch> BuildBatches(
        IReadOnlyList<ScheduledInputAction> actions,
        Dictionary<ActionBatchKey, PreparedInputBatch> cache)
    {
        var batches = new List<CompiledInputBatch>();
        var i = 0;
        while (i < actions.Count)
        {
            var dueTick = actions[i].DueTick;
            var batchActions = new List<InputAction>();
            do
            {
                batchActions.Add(actions[i].Action);
                i++;
            }
            while (i < actions.Count
                && actions[i].DueTick == dueTick
                && CanBatchWith(batchActions, actions[i].Action));

            var key = new ActionBatchKey(batchActions);
            if (!cache.TryGetValue(key, out var prepared))
            {
                prepared = PreparedInputBatch.FromActions(batchActions);
                cache[key] = prepared;
            }

            batches.Add(new CompiledInputBatch(dueTick, prepared));
        }

        return batches;
    }

    private static bool CanBatchWith(IReadOnlyList<InputAction> batchActions, InputAction next)
    {
        // Keep the final path sample on time even if a key release at the same deadline is deferred.
        if (next is MouseMoveInputAction { PreservePath: true }
            || batchActions[0] is MouseMoveInputAction { PreservePath: true })
        {
            return false;
        }

        if (next is MouseMoveInputAction && batchActions.Any(action => action is MouseMoveInputAction))
        {
            return false;
        }

        if (!PressIdentity.TryGet(next, out var nextIdentity, out var nextIsDown))
        {
            return true;
        }

        foreach (var existing in batchActions)
        {
            if (!PressIdentity.TryGet(existing, out var existingIdentity, out var existingIsDown))
            {
                continue;
            }

            if (existingIdentity == nextIdentity && existingIsDown != nextIsDown)
            {
                return false;
            }
        }

        return true;
    }

    private static bool ContainsRandomWait(IReadOnlyList<MacroStep> steps)
    {
        foreach (var step in steps)
        {
            switch (step)
            {
                case WaitStep { IsRandom: true }:
                    return true;
                case RepeatStep repeat when ContainsRandomWait(repeat.Steps):
                    return true;
                case PixelWhenStep pixel when ContainsRandomWait(pixel.ThenSteps):
                    return true;
                case ParallelStep parallel when ContainsRandomWait(parallel.Branches):
                    return true;
                case ParallelBranchStep branch when ContainsRandomWait(branch.Steps):
                    return true;
                case TextWhenStep text when ContainsRandomWait(text.ThenSteps):
                    return true;
            }
        }

        return false;
    }

    private sealed class ActionBatchKey : IEquatable<ActionBatchKey>
    {
        private readonly InputAction[] actions;
        private readonly int hashCode;

        public ActionBatchKey(IReadOnlyList<InputAction> actions)
        {
            this.actions = actions.ToArray();
            var hash = new HashCode();
            foreach (var action in this.actions)
            {
                hash.Add(action);
            }

            hashCode = hash.ToHashCode();
        }

        public bool Equals(ActionBatchKey? other)
        {
            return other is not null && actions.SequenceEqual(other.actions);
        }

        public override bool Equals(object? obj) => Equals(obj as ActionBatchKey);

        public override int GetHashCode() => hashCode;
    }
}

public sealed record CompiledInputBatch(long DueTick, PreparedInputBatch PreparedBatch);

internal sealed record NativePlaybackTimeline(
    NativeInput[] Inputs,
    MhpBatch[] Batches,
    long DurationTicks,
    int LoopStepCount = 0);
