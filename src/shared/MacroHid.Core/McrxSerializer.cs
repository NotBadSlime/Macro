using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace MacroHid.Core;

public static class McrxSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };

    public static string Serialize(MacroDocument document)
    {
        document = MacroStepNormalizer.Normalize(document);
        var root = new JsonObject
        {
            ["version"] = document.Version,
            ["name"] = document.Name,
            ["playback"] = SerializePlayback(document.Playback),
            ["steps"] = SerializeSteps(document.Steps)
        };

        if (document.Conditions is { Count: > 0 } conditions)
        {
            root["conditions"] = SerializeConditions(conditions);
        }

        if (!string.IsNullOrWhiteSpace(document.Id))
        {
            root["id"] = document.Id;
        }

        if (document.Kind != MacroKind.Normal)
        {
            root["kind"] = "condition";
        }

        return root.ToJsonString(Options);
    }

    private static JsonObject SerializePlayback(PlaybackSettings playback)
    {
        var result = new JsonObject
        {
            ["mode"] = playback.Mode switch
            {
                PlaybackMode.ToggleLoop => "toggleLoop",
                PlaybackMode.HoldLoop => "holdLoop",
                _ => "fixedCount"
            },
            ["count"] = playback.Count
        };

        if (playback.Precision != PlaybackSettings.Default.Precision)
        {
            result["precision"] = playback.Precision switch
            {
                PrecisionMode.Balanced => "balanced",
                PrecisionMode.UltraLowJitter => "ultraLowJitter",
                _ => "extremeDuringPlayback"
            };
        }

        if (playback.Trigger is not null)
        {
            result["trigger"] = playback.Trigger.ToString();
        }

        if (playback.StopTrigger is not null)
        {
            result["stopTrigger"] = playback.StopTrigger.ToString();
        }

        if (playback.RunAsDaemon)
        {
            result["runAsDaemon"] = true;
        }

        if (!string.IsNullOrWhiteSpace(playback.ProcessFilter))
        {
            result["processFilter"] = playback.ProcessFilter.Trim();
        }

        if (!string.IsNullOrWhiteSpace(playback.AffinityMask))
        {
            result["affinityMask"] = PlaybackAffinityMask.NormalizeOrThrow(playback.AffinityMask);
        }

        return result;
    }

    private static JsonArray SerializeSteps(IReadOnlyList<MacroStep> steps)
    {
        var result = new JsonArray();
        foreach (var step in steps)
        {
            result.Add(SerializeStep(step));
        }

        return result;
    }

    private static JsonObject SerializeStep(MacroStep step)
    {
        return step switch
        {
            KeyStep key => SerializeKey(key),
            TextStep text => new JsonObject
            {
                ["type"] = "key.text",
                ["text"] = text.Text
            },
            CommentStep comment => new JsonObject
            {
                ["type"] = "comment",
                ["text"] = comment.Text
            },
            MouseMoveStep move => SerializeMouseMove(move),
            MouseButtonStep button => SerializeMouseButton(button),
            MouseWheelStep wheel => SerializeMouseWheel(wheel),
            WindowActivateStep windowActivate => SerializeWindowActivate(windowActivate),
            OcrExtractTextStep ocrExtractText => SerializeOcrExtractText(ocrExtractText),
            OcrClickStep ocrClick => SerializeOcrClick(ocrClick),
            ConsumerStep consumer => SerializeConsumer(consumer),
            WaitStep wait => SerializeWait(wait),
            RepeatStep repeat => new JsonObject
            {
                ["type"] = "repeat",
                ["count"] = repeat.Count,
                ["steps"] = SerializeSteps(repeat.Steps)
            },
            MacroCallStep macro => new JsonObject
            {
                ["type"] = "macro.call",
                ["macro"] = macro.Macro
            },
            StopCurrentSequenceStep => new JsonObject
            {
                ["type"] = "sequence.stop-current"
            },
            StopCurrentIterationStep => new JsonObject
            {
                ["type"] = "sequence.stop-iteration"
            },
            StopAllSequencesStep => new JsonObject
            {
                ["type"] = "sequence.stop-all"
            },
            PixelWhenStep pixel => SerializePixelWhen(pixel),
            TextWhenStep textWhen => SerializeTextWhen(textWhen),
            WeakNetStep weakNet => SerializeWeakNet(weakNet),
            NetLimitStep netLimit => SerializeNetLimit(netLimit),
            ClockShiftStep clockShift => SerializeClockShift(clockShift),
            FrameLockStep frameLock => SerializeFrameLock(frameLock),
            YsrFpsToggleStep ysr => SerializeYsrFpsToggle(ysr),
            ParallelStep parallel => SerializeParallel(parallel),
            ParallelBranchStep branch => SerializeParallelBranch(branch),
            _ => throw new NotSupportedException($"Unsupported macro step '{step.GetType().Name}'.")
        };
    }

    private static JsonObject SerializeKey(KeyStep step)
    {
        var result = new JsonObject
        {
            ["type"] = step.Kind switch
            {
                KeyActionKind.Down => "key.down",
                KeyActionKind.Up => "key.up",
                _ => "key.tap"
            },
            ["key"] = step.Key.ToString()
        };

        if (step.Modifiers != HidModifier.None)
        {
            var modifiers = new JsonArray();
            foreach (var modifier in Enum.GetValues<HidModifier>())
            {
                if (modifier != HidModifier.None && (step.Modifiers & modifier) == modifier)
                {
                    modifiers.Add(modifier.ToString());
                }
            }

            result["modifiers"] = modifiers;
        }

        if (step.Hold > TimeSpan.Zero)
        {
            result["holdMs"] = ToMillisecondsValue(step.Hold);
        }

        return result;
    }

    private static JsonObject SerializeMouseMove(MouseMoveStep step)
    {
        var result = new JsonObject
        {
            ["type"] = "mouse.move",
            ["mode"] = step.Mode.ToString().ToLowerInvariant(),
            ["x"] = step.X,
            ["y"] = step.Y
        };

        if (step.Duration > TimeSpan.Zero)
        {
            result["durationMs"] = ToMillisecondsValue(step.Duration);
        }

        if (step.Mode == MouseMoveMode.Relative && step.CurveOffset is int curveOffset)
        {
            result["curveOffset"] = Math.Clamp(curveOffset, -MouseMoveSmoothing.MaxCurveOffset, MouseMoveSmoothing.MaxCurveOffset);
        }

        AddButtons(result, step.Buttons);
        return result;
    }

    private static JsonObject SerializeMouseButton(MouseButtonStep step)
    {
        var result = new JsonObject
        {
            ["type"] = step.Kind switch
            {
                ButtonActionKind.Down => "mouse.down",
                ButtonActionKind.Up => "mouse.up",
                _ => "mouse.click"
            },
            ["button"] = step.Button.ToString()
        };

        if (step.Hold > TimeSpan.Zero)
        {
            result["holdMs"] = ToMillisecondsValue(step.Hold);
        }

        if (step.HasCoordinate)
        {
            result["mode"] = (step.CoordinateMode ?? MouseMoveMode.Absolute).ToString().ToLowerInvariant();
            result["x"] = step.X!.Value;
            result["y"] = step.Y!.Value;
        }

        return result;
    }

    private static JsonObject SerializeMouseWheel(MouseWheelStep step)
    {
        var result = new JsonObject
        {
            ["type"] = "mouse.wheel",
            ["vertical"] = step.Vertical,
            ["horizontal"] = step.Horizontal
        };
        AddButtons(result, step.Buttons);
        return result;
    }

    private static JsonObject SerializeWindowActivate(WindowActivateStep step)
    {
        return new JsonObject
        {
            ["type"] = "window.activate",
            ["processName"] = step.ProcessName,
            ["windowTitle"] = step.WindowTitle,
            ["useTitleRegex"] = step.UseTitleRegex,
            ["matchIndex"] = step.MatchIndex,
            ["timeoutMs"] = ToMillisecondsValue(step.Timeout),
            ["restore"] = step.Restore,
            ["failIfNotFound"] = step.FailIfNotFound
        };
    }

    private static JsonObject SerializeOcrClick(OcrClickStep step)
    {
        return new JsonObject
        {
            ["type"] = "ocr.click",
            ["region"] = SerializeRegion(step.Region),
            ["expectedText"] = step.ExpectedText,
            ["contains"] = step.Contains,
            ["useRegex"] = step.UseRegex,
            ["language"] = step.Language,
            ["button"] = step.Button.ToString(),
            ["clickCount"] = step.ClickCount,
            ["matchIndex"] = step.MatchIndex,
            ["holdMs"] = ToMillisecondsValue(step.Hold),
            ["intervalMs"] = ToMillisecondsValue(step.Interval),
            ["offsetX"] = step.OffsetX,
            ["offsetY"] = step.OffsetY
        };
    }

    private static JsonObject SerializeOcrExtractText(OcrExtractTextStep step)
    {
        return new JsonObject
        {
            ["type"] = "ocr.extract-text",
            ["region"] = SerializeRegion(step.Region),
            ["pattern"] = step.Pattern,
            ["language"] = step.Language,
            ["useRegex"] = step.UseRegex,
            ["matchIndex"] = step.MatchIndex,
            ["captureGroup"] = step.CaptureGroup,
            ["filterTerms"] = step.FilterTerms,
            ["keepDigitsOnly"] = step.KeepDigitsOnly,
            ["normalizeWhitespace"] = step.NormalizeWhitespace,
            ["failIfNotFound"] = step.FailIfNotFound
        };
    }

    private static JsonObject SerializeConsumer(ConsumerStep step)
    {
        var result = new JsonObject
        {
            ["type"] = step.Kind switch
            {
                ButtonActionKind.Down => "consumer.down",
                ButtonActionKind.Up => "consumer.up",
                _ => "consumer.tap"
            },
            ["control"] = step.Control.ToString()
        };

        if (step.Hold > TimeSpan.Zero)
        {
            result["holdMs"] = ToMillisecondsValue(step.Hold);
        }

        return result;
    }

    private static JsonObject SerializeWait(WaitStep step)
    {
        var result = new JsonObject
        {
            ["type"] = "wait"
        };

        if (step.IsRandom && step.MaxDuration is { } max)
        {
            result["minMs"] = ToMillisecondsValue(step.MinDuration);
            result["maxMs"] = ToMillisecondsValue(max);
        }
        else
        {
            result["ms"] = ToMillisecondsValue(step.Duration);
        }

        return result;
    }

    private static JsonObject SerializePixelWhen(PixelWhenStep step)
    {
        var result = new JsonObject
        {
            ["type"] = "pixel.when",
            ["scope"] = step.Condition.Coordinate.Scope.ToString().ToLowerInvariant(),
            ["x"] = step.Condition.Coordinate.X,
            ["y"] = step.Condition.Coordinate.Y,
            ["windowTitle"] = step.Condition.Coordinate.WindowTitle,
            ["r"] = step.Condition.Expected.R,
            ["g"] = step.Condition.Expected.G,
            ["b"] = step.Condition.Expected.B,
            ["tolerance"] = step.Condition.Tolerance,
            ["then"] = SerializeSteps(step.ThenSteps)
        };

        if (step.WindowStart is { } windowStart)
        {
            result["windowStartMs"] = ToMillisecondsValue(windowStart);
        }

        if (step.WindowEnd is { } windowEnd)
        {
            result["windowEndMs"] = ToMillisecondsValue(windowEnd);
        }

        if (step.PollInterval is { } pollInterval)
        {
            result["pollIntervalMs"] = ToMillisecondsValue(pollInterval);
        }

        return result;
    }

    private static JsonObject SerializeTextWhen(TextWhenStep step)
    {
        var result = new JsonObject
        {
            ["type"] = "text.when",
            ["region"] = SerializeRegion(step.Region),
            ["expectedText"] = step.ExpectedText,
            ["contains"] = step.Contains,
            ["language"] = step.Language,
            ["useRegex"] = step.UseRegex,
            ["then"] = SerializeSteps(step.ThenSteps)
        };
        if (step.PollInterval is { } pollInterval)
        {
            result["pollIntervalMs"] = ToMillisecondsValue(pollInterval);
        }

        return result;
    }

    private static JsonObject SerializeWeakNet(WeakNetStep step)
    {
        return new JsonObject
        {
            ["type"] = "weak.net",
            ["processName"] = step.ProcessName,
            ["action"] = step.Action.ToString(),
            ["durationMs"] = ToMillisecondsValue(step.Duration > TimeSpan.Zero ? step.Duration : step.EffectiveDuration),
            ["timeShiftMinutes"] = (int)step.EffectiveTimeShift.TotalMinutes
        };
    }

    private static JsonObject SerializeNetLimit(NetLimitStep step)
    {
        return new JsonObject
        {
            ["type"] = "net.limit",
            ["processName"] = step.ProcessName,
            ["action"] = step.Action.ToString(),
            ["bytesPerSecond"] = step.EffectiveBytesPerSecond,
            ["engine"] = step.Engine.ToString()
        };
    }

    private static JsonObject SerializeClockShift(ClockShiftStep step)
    {
        return new JsonObject
        {
            ["type"] = "clock.shift",
            ["action"] = step.Action.ToString(),
            ["timeShiftMinutes"] = (int)step.EffectiveTimeShift.TotalMinutes
        };
    }

    private static JsonObject SerializeFrameLock(FrameLockStep step)
    {
        return new JsonObject
        {
            ["type"] = "frame.lock",
            ["processName"] = step.ProcessName,
            ["action"] = step.Action.ToString(),
            ["fps"] = step.EffectiveFps
        };
    }

    private static JsonObject SerializeYsrFpsToggle(YsrFpsToggleStep step)
    {
        return new JsonObject
        {
            ["type"] = (step.Backend switch { FpsBackend.Ky3 => "ky3", FpsBackend.Fufu => "fufu", _ => "ysr" }) + (step.Action switch { YsrFpsAction.Start => ".fps.start", YsrFpsAction.Stop => ".fps.stop", _ => ".fps.toggle" }),
            ["toggleFps"] = step.ToggleFps
        };
    }

    private static JsonObject SerializeParallel(ParallelStep step)
    {
        var result = new JsonObject
        {
            ["type"] = "parallel",
            ["branches"] = new JsonArray
            {
                SerializeParallelBranch(step.Left),
                SerializeParallelBranch(step.Right)
            }
        };
        if (step.Timeout is { } timeout)
        {
            result["timeoutMs"] = ToMillisecondsValue(timeout);
        }

        return result;
    }

    private static JsonObject SerializeParallelBranch(ParallelBranchStep step)
    {
        return new JsonObject
        {
            ["type"] = "parallel.branch",
            ["name"] = step.Name,
            ["steps"] = SerializeSteps(step.Steps)
        };
    }

    private static void AddButtons(JsonObject target, MouseButton buttons)
    {
        if (buttons == MouseButton.None)
        {
            return;
        }

        var array = new JsonArray();
        foreach (var button in Enum.GetValues<MouseButton>())
        {
            if (button != MouseButton.None && (buttons & button) == button)
            {
                array.Add(button.ToString());
            }
        }

        target["buttons"] = array;
    }

    private static JsonValue ToMillisecondsValue(TimeSpan duration)
    {
        var milliseconds = Math.Round(duration.TotalMilliseconds, 4, MidpointRounding.AwayFromZero);
        var wholeMilliseconds = Math.Round(milliseconds);
        return Math.Abs(milliseconds - wholeMilliseconds) < 0.000_1
            ? JsonValue.Create((int)wholeMilliseconds)!
            : JsonValue.Create(milliseconds)!;
    }

    private static JsonArray SerializeConditions(IReadOnlyList<ConditionalDirective> conditions)
    {
        var result = new JsonArray();
        foreach (var cond in conditions)
            result.Add(SerializeCondition(cond));
        return result;
    }

    private static JsonObject SerializeCondition(ConditionalDirective cond)
    {
        var obj = new JsonObject
        {
            ["id"] = cond.Id,
            ["name"] = cond.Name,
            ["type"] = cond.Condition.Type
        };

        if (cond.HasStepRange)
        {
            obj["startStep"] = cond.StartStepIndex;
            obj["endStep"] = cond.EndStepIndex;
            if (!string.IsNullOrWhiteSpace(cond.StartStepPathText))
                obj["startPath"] = cond.StartStepPathText;
            if (!string.IsNullOrWhiteSpace(cond.EndStepPathText))
                obj["endPath"] = cond.EndStepPathText;
        }
        else
        {
            obj["startStep"] = -1;
            obj["endStep"] = -1;
        }

        SerializeConditionMatcher(obj, cond.Condition);

        if (cond.WindowStart is { } windowStart)
            obj["windowStartMs"] = ToMillisecondsValue(windowStart);
        if (cond.WindowEnd is { } windowEnd)
            obj["windowEndMs"] = ToMillisecondsValue(windowEnd);
        if (cond.PollInterval is { } poll)
            obj["pollMs"] = ToMillisecondsValue(poll);
        if (cond.OnConflict != ConflictBehavior.Warn)
            obj["onConflict"] = cond.OnConflict.ToString();
        if (cond.ExecutionMode != ConditionExecutionMode.Parallel)
            obj["executionMode"] = cond.ExecutionMode.ToString();
        if (cond.TimeBase != ConditionTimeBase.PlaybackTrigger)
            obj["timeBase"] = cond.TimeBase.ToString();
        if (cond.ThenSteps.Count > 0)
            obj["then"] = SerializeSteps(cond.ThenSteps);

        return obj;
    }

    private static void SerializeConditionMatcher(JsonObject obj, IConditionMatcher matcher)
    {
        switch (matcher)
        {
            case PixelMatcher pixel:
                obj["region"] = SerializeRegion(pixel.Region);
                obj["r"] = pixel.Expected.R;
                obj["g"] = pixel.Expected.G;
                obj["b"] = pixel.Expected.B;
                obj["tolerance"] = pixel.Tolerance;
                break;
            case TemplateMatcher template:
                obj["region"] = SerializeRegion(template.Region);
                obj["templateData"] = Convert.ToBase64String(template.TemplateImageData);
                obj["threshold"] = template.Threshold;
                break;
            case PixelHashMatcher hash:
                obj["region"] = SerializeRegion(hash.Region);
                obj["referenceHash"] = Convert.ToBase64String(hash.ReferenceHash);
                obj["similarity"] = hash.SimilarityThreshold;
                break;
            case TextMatcher text:
                obj["region"] = SerializeRegion(text.Region);
                obj["expectedText"] = text.ExpectedText;
                obj["contains"] = text.Contains;
                obj["language"] = text.Language;
                obj["useRegex"] = text.UseRegex;
                break;
        }
    }

    private static JsonObject SerializeRegion(ScreenRegion region)
    {
        return new JsonObject
        {
            ["topLeft"] = SerializePoint(region.TopLeft),
            ["topRight"] = SerializePoint(region.TopRight),
            ["bottomRight"] = SerializePoint(region.BottomRight),
            ["bottomLeft"] = SerializePoint(region.BottomLeft)
        };
    }

    private static JsonObject SerializePoint(ScreenPoint point)
    {
        return new JsonObject { ["x"] = point.X, ["y"] = point.Y };
    }
}
