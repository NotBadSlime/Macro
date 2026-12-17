using MacroStudio.Services;
using MacroHid.Core;
using MacroHid.Converter;
using MacroHid.Runtime;
using MacroStudio;
using MacroStudio.Controls;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

if (Environment.GetEnvironmentVariable("MACROHID_GIMACROS_FIXTURE") is { Length: > 0 } fixture)
{
    GIMacrosReleaseTests.VerifyFile(fixture);
    return 0;
}

if (Environment.GetEnvironmentVariable("MACROHID_RENAME_UI_AUDIT") == "1")
{
    SubmacroRenameTests.LibraryRename();
    SubmacroRenameTests.LibraryRenameRollback();
    ListeningUiAudit.RunOnDispatcher(SubmacroRenameTests.RunAsync);
    return 0;
}

if (Environment.GetEnvironmentVariable("MACROHID_LISTENING_UI_AUDIT") == "1")
{
    ListeningUiAudit.Run();
    return 0;
}

if (Environment.GetEnvironmentVariable("MACROHID_PALETTE_LAYOUT_AUDIT") == "1")
{
    ActionPaletteLayoutTests.Run();
    return 0;
}

if (Environment.GetEnvironmentVariable("MACROHID_FPS_LOCATOR_FILE") is { Length: > 0 } fpsFile)
{
    var location = GameFpsLocator.Locate(fpsFile);
    Console.WriteLine($"FPS variable RVA=0x{location.FpsRva:X}; setter body RVA=0x{location.SetterBodyRva:X}; image size=0x{location.ImageSize:X}");
    return 0;
}

if (Environment.GetEnvironmentVariable("MACROHID_JSON_REFLECTION_DISABLED_PROBE") == "1")
{
    AppContext.SetSwitch("System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault", false);
    var probe = new MacroDocument(
        1,
        "json-probe",
        PlaybackSettings.Default,
        [new WaitStep(TimeSpan.FromMilliseconds(0.5))]);
    Console.WriteLine(McrxSerializer.Serialize(probe));
    return 0;
}

if (Environment.GetEnvironmentVariable("MACROHID_UI_SCHEDULING_AUDIT") == "1")
{
    SchedulingUiTests.Run();
    return 0;
}

// Copy once before any P/Invoke can load the DLL; every native probe uses this instance.
var nativeSource = Path.GetFullPath("src/native/MacroHid.NativePlayback/x64/Release/MacroHid.NativePlayback.dll");
if (File.Exists(nativeSource)) File.Copy(nativeSource, Path.Combine(AppContext.BaseDirectory, "MacroHid.NativePlayback.dll"), true);

var tests = new (string Name, Action Body)[]
{
    ("Legacy calls bind to the selected child in loops and conditions", SubmacroRenameTests.NestedCalls),
    ("Library rename binds all affected callers across groups", SubmacroRenameTests.LibraryRename),
    ("Library rename rolls back if the catalog is busy", SubmacroRenameTests.LibraryRenameRollback),
    ("Mouse pixels round-trip at negative origins and common desktop sizes", MousePrecisionTests.AbsolutePixels),
    ("Short curves sample their actual midpoint and finish on time", MousePrecisionTests.CurvedMoves),
    ("Unlocker config formatting, conflicts, leases, crash recovery and KY3 patch", UnlockerConfigTests.Run),
    ("Playback listening follows the editor when library selection is cleared or changed", PlaybackListeningSelectionTests.Run),
    ("Condition-only playback runs fixed and continuous modes", ConditionOnlyPlaybackTests.Run),
    ("Daemon macros share foreground playback and stop independently", DaemonPlaybackTests.Run),
    ("Compact BGRA frames retain leases and reduce conversion allocation", PerformanceProfileTests.CompactPixels),
    ("Integral NCC preserves threshold decisions and winning coordinates", PerformanceProfileTests.MatchingBoundaries),
    ("Playback trace retains raw QPC timestamps and run identity", PerformanceProfileTests.TraceEvents),
    ("Foreground process name is cached per window and process id and never serves failures", PerformanceProfileTests.ForegroundNameCache),
    ("Precision warm lease keeps shared scopes across runs without touching thread state", PerformanceProfileTests.PrecisionWarmLease),
    ("Short precise macros play inside a no-GC region renewed only between iterations", PerformanceProfileTests.PlaybackGcPauseLifecycle),
    ("Controller exposes the precision of its current definition", PerformanceProfileTests.ControllerExposesPrecision),
    ("Prepared executors reuse the safety plan and still release held keys on cancel", PerformanceProfileTests.PreparedSafetyPlanIsReused),
    ("Path warm-up completes without touching reported runtime status", PerformanceProfileTests.PathWarmupLeavesRuntimeStatusAlone),
    ("Hook self-time ring is allocation-free and reports nearest-rank percentiles", PerformanceProfileTests.HookSelfTime),
    ("Scheduling lifecycle preserves running definitions and awaits disposal", SchedulingOptimizationTests.Lifecycle),
    ("Scheduling workers isolate contexts and cancellation wakes waits", SchedulingOptimizationTests.CancellationAndWorkers),
    ("Editor counting and log backpressure remain bounded", SchedulingOptimizationTests.CountingAndLogBackpressure),
    ("Application logs rotate, preserve concurrent records, and tolerate write failures", ApplicationLogsAreResilient),
    ("FPS errors preserve the failing operation and native error code", FpsErrorsPreserveContext),
    ("FPS process access scopes restore privileges on failure and concurrent opens", FpsProcessAccessTests.PrivilegeLifetime),
    ("Unlocker target channels preserve adjacent data and restore config", UnlockerChannels),
    ("Fufu cards restore on playback completion", FufuCardsCleanup),
    ("Memory FPS cards round trip and preserve YSR defaults", Ky3CardsRoundTrip),
    ("Memory FPS session restores on completion and rejects conflicting ownership", Ky3SessionCleanup),
    ("Memory FPS uses process read/write and restores only four bytes", MemoryFpsReadWrite),
    ("Memory FPS locator validates setter/getter agreement", MemoryFpsLocator),
    ("YSR cards default to 117 and round trip all actions", YsrCardsRoundTrip),
    ("YSR restores the original FPS after repeated starts", YsrRestoresOriginalFps),
    ("YSR shared memory uses byte 8 and refreshes the target", YsrSharedMemoryProtocol),
    ("YSR playback executes cards and restores on completion", YsrPlaybackRestoresOnCompletion),
    ("YSR missing connection reports actionable failure", YsrMissingConnectionFails),
    ("YSR ownership isolates simultaneous macros", YsrOwnershipIsolatesMacros),
    ("YSR restore failure retains its backup for retry", YsrRestoreFailureCanRetry),
    ("YSR cancellation restores the FPS", YsrCancellationRestoresFps),
    ("Calling a condition-only macro runs its conditions", CallingConditionOnlyMacroRunsConditions),
    ("Nested condition stop current only stops the child", NestedConditionStopCurrentOnlyStopsChild),
    ("Nested condition stop iteration propagates to the parent", NestedConditionStopIterationPropagates),
    ("Nested condition stop all propagates to the parent", NestedConditionStopAllPropagates),
    ("PNG templates decode actual colors and match their pixels", PngTemplatesDecodeAndMatchActualPixels),
    ("Nested condition startup gates run before the child body", NestedConditionGatesRunBeforeBody),
    ("Playback dependency snapshots resolve once and stay stable", PlaybackDependencySnapshotsStayStable),
    ("Recent recognition cache coalesces concurrent work", RecentRecognitionCacheCoalescesWork),
    ("Parallel worker limits reject overload and release leases", ParallelWorkerLimitsReleaseLeases),
    ("Condition action plans cache static steps but not random waits", ConditionActionPlansCacheOnlyStaticSteps),
    ("Condition-only calls remain cancellable while waiting", ConditionOnlyCallsRemainCancellable),
    ("Image searches honour cancellation before expensive matching", ImageSearchesHonourCancellation),
    ("Condition worker failures are reported without escaping threads", ConditionWorkerFailuresAreReported),
    ("Condition disposal waits for the evaluator to finish", ConditionDisposalWaitsForEvaluator),
    ("Process precision state restores after the final lease", ProcessPrecisionRestoresAfterFinalLease),
    ("MCRX parser skips comments without changing string contents", McrxParserSkipsComments),
    ("MCRX parser covers keyboard, mouse, wait, repeat, and pixel steps", McrxParserCoversBaselineSteps),
    ("MCRX round trips weak net, parallel, and text conditions", McrxRoundTripsWeakNetParallelAndTextConditions),
    ("Parallel branches accept inserts and reject deleting the branch header", ParallelBranchesAcceptInsertsAndRejectDeletingBranchHeader),
    ("Parallel branches start together and a longer wait does not run sequentially", ParallelBranchesStartTogether),
    ("Cancelling playback stops both parallel branches", CancellingPlaybackStopsBothParallelBranches),
    ("Pixel condition inside a parallel branch waits until it matches", PixelConditionInsideParallelBranchWaitsUntilItMatches),
    ("Weak net rejects system processes and stop is idempotent", WeakNetRejectsSystemProcessesAndStopIsIdempotent),
    ("Weak net shifts the system clock forward one hour and restores it", WeakNetShiftsSystemClockForwardOneHourAndRestoresIt),
    ("Clock restore ignores external clock changes and retries failures", ClockRestoreIgnoresExternalChanges),
    ("Frame lock backups once, updates fps, and restores on stop", FrameLockBacksUpOnceUpdatesFpsAndRestoresOnStop),
    ("Playback effect ownership isolates other macros", PlaybackEffectOwnershipIsolatesOtherMacros),
    ("Frame lock retains backup after apply and restore failures", FrameLockRetainsBackupAfterFailures),
    ("Net limit keeps the edited byte rate and defaults to 695", NetLimitKeepsEditedByteRateAndDefaultsTo695),
    ("Ky3 fps card accepts targets below 30", Ky3FpsCardAcceptsTargetsBelowThirty),
    ("Weak net limits upload only", WeakNetLimitsUploadOnly),
    ("Background window posts input, captures that window, and asks for a process in the global database", BackgroundWindowPostsInputAndCapturesThatWindow),
    ("MCRX parser covers wheel and consumer control steps", McrxParserCoversWheelAndConsumerSteps),
    ("MCRX parser covers key text steps", McrxParserCoversKeyTextSteps),
    ("MCRX parser covers mouse button coordinates", McrxParserCoversMouseButtonCoordinates),
    ("MCRX parser round trips OCR click and regex text conditions", McrxParserRoundTripsOcrClickAndRegexTextConditions),
    ("MCRX parser round trips OCR text extraction", McrxParserRoundTripsOcrTextExtraction),
    ("MCRX parser round trips target window activation", McrxParserRoundTripsTargetWindowActivation),
    ("MCRX parser preserves fractional millisecond timing", McrxParserPreservesFractionalMillisecondTiming),
    ("MCRX parser expands tap and click steps into press release steps", McrxParserExpandsTapAndClickStepsIntoPressReleaseSteps),
    ("MCRX serializer works when JSON reflection defaults are disabled", McrxSerializerWorksWhenJsonReflectionDefaultsAreDisabled),
    ("MCRX parser covers macro call and pixel time windows", McrxParserCoversMacroCallAndPixelTimeWindows),
    ("MCRX parser covers conditional directive time windows", McrxParserCoversConditionalDirectiveTimeWindows),
    ("MCRX parser round trips condition time base", McrxParserRoundTripsConditionTimeBase),
    ("MCRX parser round trips empty condition step range", McrxParserRoundTripsEmptyConditionStepRange),
    ("Condition activation schedule ORs step and time intervals", ConditionActivationScheduleOrsStepAndTimeIntervals),
    ("MacroStudio condition range supports unlimited steps and emphasized inputs", MacroStudioConditionRangeSupportsUnlimitedStepsAndEmphasizedInputs),
    ("Step sequence panel shows execution step numbers", StepSequencePanelShowsExecutionStepNumbers),
    ("MacroStudio condition region supports manual coordinates", MacroStudioConditionRegionSupportsManualCoordinates),
    ("Condition timeline resolves after-previous and first-condition fallback", ConditionTimelineResolvesAfterPreviousAndFirstConditionFallback),
    ("MacroStudio exposes condition time base controls", MacroStudioExposesConditionTimeBaseControls),
    ("MCRX parser covers random waits and conditional directive paths", McrxParserCoversRandomWaitsAndConditionalDirectivePaths),
    ("MCRX parser covers sequence stop controls and condition execution mode", McrxParserCoversSequenceStopsAndConditionExecutionMode),
    ("Playback executor waits for startup gate conditions before main sequence", PlaybackExecutorWaitsForStartupGateConditionsBeforeMainSequence),
    ("Playback executor waits for startup gates sequentially in list order", PlaybackExecutorWaitsForStartupGatesSequentiallyInListOrder),
    ("Studio startup gate wait reports the blocking condition and clears on change or stop", ConditionOnlyPlaybackTests.ReportsActualStartupGateWait),
    ("MacroStudio exposes startup gate condition execution mode", MacroStudioExposesStartupGateConditionExecutionMode),
    ("MCRX parser covers playback hotkey settings", McrxParserCoversPlaybackHotkeySettings),
    ("MCRX parser covers playback precision mode", McrxParserCoversPlaybackPrecisionMode),
    ("Precision mode profiles expose target jitter budgets", PrecisionModeProfilesExposeTargetJitterBudgets),
    ("MCRX parser covers ultra low jitter precision mode", McrxParserCoversUltraLowJitterPrecisionMode),
    ("MCRX parser covers playback affinity mask", McrxParserCoversPlaybackAffinityMask),
    ("Color sample text copies coordinates and hex color", ColorSampleTextCopiesCoordinatesAndHexColor),
    ("Macro library path formats explorer breadcrumbs and resolves macros", MacroLibraryPathFormatsExplorerBreadcrumbsAndResolvesMacros),
    ("Playback process filter matches foreground process names", PlaybackProcessFilterMatchesForegroundProcessNames),
    ("Global keyboard hook separates duplicate Tab bindings by foreground process", GlobalKeyboardHookSeparatesDuplicateTabBindingsByForegroundProcess),
    ("MCRX parser covers modifier-only and mouse side button triggers", McrxParserCoversModifierOnlyAndMouseSideButtonTriggers),
    ("MCRX parser covers multi-key and mouse combo triggers", McrxParserCoversMultiKeyAndMouseComboTriggers),
    ("MCRX parser covers numpad symbol and mouse trigger aliases", McrxParserCoversNumpadSymbolAndMouseTriggerAliases),
    ("Global keyboard hook maps numpad OEM and lock keys", GlobalKeyboardHookMapsNumpadOemAndLockKeys),
    ("Global keyboard hook distinguishes physical numpad keys", GlobalKeyboardHookDistinguishesPhysicalNumpadKeys),
    ("Global mouse hook maps all five standard buttons", GlobalMouseHookMapsAllFiveStandardButtons),
    ("Macro recording session preserves keyboard mouse and delays", MacroRecordingSessionPreservesKeyboardMouseAndDelays),
    ("Macro recording session samples movement and safely releases held inputs", MacroRecordingSessionSamplesMovementAndReleasesHeldInputs),
    ("Macro recording session removes the stop hotkey", MacroRecordingSessionRemovesStopHotkey),
    ("Macro recording session ignores mouse move by default", MacroRecordingSessionIgnoresMouseMoveByDefault),
    ("Macro recording session uses a fixed delay between inputs", MacroRecordingSessionUsesFixedDelayBetweenInputs),
    ("Macro recording session can omit delays", MacroRecordingSessionCanOmitDelays),
    ("MCRX parser defaults missing playback settings", McrxParserDefaultsMissingPlaybackSettings),
    ("MCRX parser rejects invalid playback settings", McrxParserRejectsInvalidPlaybackSettings),
    ("Sample baseline macro remains parseable", SampleBaselineMacroRemainsParseable),
    ("Scheduler expands repeats and applies waits with QPC ticks", SchedulerExpandsRepeatsAndAppliesWaits),
    ("Playback delay strategy uses high precision short wait path", PlaybackDelayStrategyUsesHighPrecisionShortWaitPath),
    ("Playback delay strategy supports precision profiles", PlaybackDelayStrategySupportsPrecisionProfiles),
    ("Playback runtime exposes precision context compiled plans and jitter stats", PlaybackRuntimeExposesPrecisionContextCompiledPlansAndJitterStats),
    ("Playback runtime phase locks loop iterations", PlaybackRuntimePhaseLocksLoopIterations),
    ("Compiled playback plan preserves trailing step duration", CompiledPlaybackPlanPreservesTrailingStepDuration),
    ("Loop period includes a trailing wait (press hold + wait, was only the hold)", LoopPeriodHonoursTrailingWait),
    ("Loop period with a leading wait equals the written wait", LoopPeriodWithLeadingWaitKnownLimit),
    ("Click, wait, click is exactly the written wait apart", WaitBetweenPressAndReleaseIsExactAndClickWaitClickKnownLimit),
    ("Press floor delays only its own release", PressFloorDelaysOnlyItsOwnRelease),
    ("Press floor keeps each key's own order", PressFloorKeepsEachKeysOwnOrder),
    ("Press floor does not extend a trailing-wait total", PressFloorTotalDoesNotGrowWithTrailingWait),
    ("Precision generation defaults to the latest", PrecisionGenerationDefaultsToLatest),
    ("Precision generation 1.6.0 uses the 1.6.0 wait profile", V1_6GenerationUsesThe16WaitProfile),
    ("Precision dialog offers every generation, saves the choice and describes it", PrecisionDialogOffersEveryGeneration),
    ("Earlier releases are snapshots of their own sources", LegacySnapshotsAreTheReleasesSources),
    ("Card support follows each earlier release", LegacyCardSupportFollowsEachRelease),
    ("Earlier releases run through the current controller and engine host", LegacyEnginesRunThroughTheCurrentController),
    ("Every precision generation is wired from settings to warm-up and to the engine", PrecisionGenerationIsWiredEndToEnd),
    ("Precision generation strings exist in every language", PrecisionGenerationStringsExistInEveryLanguage),
    ("Settings without a generation load as the latest and keep every other setting", SettingsWithoutGenerationLoadAsLatest),
    ("Settings round trip a chosen generation and hand it to the engine", SettingsRoundTripAGeneration),
    ("An unknown generation in the settings file keeps the other settings", UnknownGenerationKeepsTheOtherSettings),
    ("Earlier generations keep the old total duration for every macro shape", EarlierGenerationsKeepTheOldTotalDuration),
    ("Earlier generations repeat a trailing-wait loop at the old period, the latest at the written one", EarlierGenerationsKeepTheOldLoopPeriod),
    ("Earlier precision generations keep the old press-floor timeline", EarlierGenerationsKeepTheOldPressFloorTimeline),
    ("Precision generation never changes a press below the floor into a shorter hold", EarlierGenerationsStillHonourTheHoldFloor),
    ("Relative mouse moves spread across their duration", RelativeMouseMovesSpreadAcrossTheirDuration),
    ("Fast relative mouse moves bound simultaneous input without shifting the next action", FastRelativeMouseMovesBoundInputBursts),
    ("Smooth relative paths preserve trajectory, timing and settings across playback paths", SmoothRelativePathsPreserveTrajectory),
    ("Playback executor keeps conditions active until iteration end", PlaybackExecutorKeepsConditionsActiveUntilIterationEnd),
    ("Playback executor runs condition then actions during long single step", PlaybackExecutorRunsConditionThenActionsDuringLongSingleStep),
    ("Playback executor waits for slow condition evaluation started inside window", PlaybackExecutorWaitsForSlowConditionEvaluationStartedInsideWindow),
    ("Playback executor lets triggered condition actions finish after window", PlaybackExecutorLetsTriggeredConditionActionsFinishAfterWindow),
    ("Input action compiler expands hold actions into timed actions", InputActionCompilerExpandsHoldActions),
    ("Input action compiler keeps a hold gap for zero-delay key down and up", InputActionCompilerKeepsHoldGapForZeroDelayKeyDownAndUp),
    ("Input action compiler applies key down hold before matching key up", InputActionCompilerAppliesKeyDownHoldBeforeMatchingKeyUp),
    ("Input action compiler keeps simultaneous distinct key downs on the same tick", InputActionCompilerKeepsSimultaneousDistinctKeyDownsOnTheSameTick),
    ("Modifier chord hold keeps a short copy shortcut down for 30ms", ModifierChordHoldKeepsShortCopyShortcutDownAndPreservesLongerHolds),
    ("Standalone modifier taps keep their recorded delay in compiled and managed playback", StandaloneModifierTapsKeepRecordedDelay),
    ("SendInput chord clock waits for a new partner press", ModifierChordClockWaitsForPartnerPress),
    ("Input action compiler uses configured press floors", InputActionCompilerUsesConfiguredPressFloors),
    ("Compiled playback plan does not batch zero-delay key down and up", CompiledPlaybackPlanDoesNotBatchZeroDelayKeyDownAndUp),
    ("Input action compiler emits text actions", InputActionCompilerEmitsTextActions),
    ("Input action compiler expands macro calls and pixel windows", InputActionCompilerExpandsMacroCallsAndPixelWindows),
    ("Input action compiler evaluates pixel branches before emitting actions", InputActionCompilerEvaluatesPixelBranches),
    ("Input action compiler samples random waits for each compilation", InputActionCompilerSamplesRandomWaitsForEachCompilation),
    ("SendInput encoder covers keyboard, mouse, wheel, and consumer input", SendInputEncoderCoversInputActions),
    ("SendInput encoder maps function keys and navigation keys distinctly", SendInputEncoderMapsFunctionAndNavigationKeysDistinctly),
    ("Global keyboard hook maps F1-F24 without colliding with PrintScreen", GlobalKeyboardHookMapsFunctionKeysWithoutPrintScreenCollision),
    ("SendInput encoder covers Unicode text actions", SendInputEncoderCoversUnicodeTextActions),
    ("Text playback uses clipboard paste for focused fields", TextPlaybackUsesClipboardPasteForFocusedFields),
    ("Comment steps round trip and do not emit input", CommentStepsRoundTripAndDoNotEmitInput),
    ("Native playback waits long delays without a 60s spin fallback", NativePlaybackWaitsLongDelaysWithoutSpinFallback),
    ("MacroStudio confirms before clearing the sequence", MacroStudioConfirmsBeforeClearingTheSequence),
    ("Prepared SendInput batches preserve encoder output", PreparedSendInputBatchesPreserveEncoderOutput),
    ("Pixel conditions match expected colors within tolerance", PixelConditionsMatchWithinTolerance),
    ("Composite condition evaluator handles all supported matcher types", CompositeConditionEvaluatorHandlesAllSupportedMatcherTypes),
    ("OCR text matching tolerates short Chinese recognition misses", OcrTextMatchingToleratesShortChineseRecognitionMisses),
    ("Numeric OCR gate requires the full expected digits before running its actions", NumericOcrGateRequiresFullTarget),
    ("OCR condition logs keep changed readings and matches while suppressing repeated misses", OcrConditionTraceRecordsReadings),
    ("OCR reports a one-pixel region without starting recognition", OcrRejectsSinglePixelRegion),
    ("OCR text matching supports safe regex and text box coordinates", OcrTextMatchingSupportsSafeRegexAndTextBoxCoordinates),
    ("OCR text extraction handles mixed and nonnumeric UIDs", OcrTextExtractionHandlesMixedAndNonnumericUids),
    ("Window activation matcher normalizes process names and title regex", WindowActivationMatcherNormalizesProcessNamesAndTitleRegex),
    ("Latency histogram computes p50 p95 p99 from microsecond samples", LatencyHistogramComputesPercentiles),
    ("Playback controller starts and stops toggle loop on trigger press", PlaybackControllerStopsToggleLoopOnTriggerPress),
    ("Playback controller runs fixed count once by default", PlaybackControllerRunsFixedCountOnceByDefault),
    ("Playback controller stops fixed count on a second trigger press", PlaybackControllerStopsFixedCountOnSecondTriggerPress),
    ("Playback controller cancels hold loop when trigger is released", PlaybackControllerCancelsHoldLoopWhenTriggerIsReleased),
    ("Playback controller contains executor failures instead of faulting the UI task", PlaybackControllerContainsExecutorFailures),
    ("Playback executor checks cancellation before submitting delayed actions", PlaybackExecutorChecksCancellationBeforeDelayedActions),
    ("Playback executor releases an ordinary KD key after an input failure", PlaybackExecutorReleasesOrdinaryKeyAfterInputFailure),
    ("Toggle loop seals an unmatched KD before starting the next round", ToggleLoopSealsUnmatchedKeyBeforeNextRound),
    ("Playback executor resolves macro call steps", PlaybackExecutorResolvesMacroCallSteps),
    ("Playback executor stops only the current nested macro sequence", PlaybackExecutorStopsOnlyCurrentNestedSequence),
    ("Stop current macro layer advances root playback iterations", StopCurrentMacroLayerAdvancesRootPlaybackIterations),
    ("Playback executor stops all fixed count iterations", PlaybackExecutorStopsAllFixedCountIterations),
    ("Playback executor allows cancellable tail self calls", PlaybackExecutorAllowsCancellableTailSelfCalls),
    ("Playback executor duration estimate stops cyclic macro calls", PlaybackExecutorDurationEstimateStopsCyclicMacroCalls),
    ("Condition stop all cancels the main timeline", ConditionStopAllCancelsMainTimeline),
    ("Condition stop-iteration skips remaining main sequence on batch path", ConditionStopIterationSkipsRemainingMainSequenceOnBatchPath),
    ("Startup gate then stop-iteration skips main sequence", StartupGateThenStopIterationSkipsMainSequence),
    ("Toggle loop gate then stop-iteration continues next round", ToggleLoopGateThenStopIterationContinuesNextRound),
    ("Pause condition mode shifts the remaining main timeline", PauseConditionModeShiftsRemainingMainTimeline),
    ("Condition actions call nested macros and stop only the current child", ConditionActionsCallNestedMacrosAndStopOnlyCurrentChild),
    ("Condition stop-current layer keeps the main iteration running", ConditionStopCurrentLayerKeepsMainIterationRunning),
    ("Nested condition stop all cancels the main timeline", NestedConditionStopAllCancelsMainTimeline),
    ("Toggle loop rearms visual conditions after stop-iteration then actions", ToggleLoopRearmsVisualConditionsAfterStopIterationThenActions),
    ("Fixed count rearms startup gates and step-range conditions each iteration", FixedCountRearmsStartupGatesAndStepRangeConditionsEachIteration),
    ("Condition self calls do not recursively rearm condition monitors", ConditionSelfCallsDoNotRecursivelyRearmConditionMonitors),
    ("Localization normalizes supported cultures", LocalizationNormalizesSupportedCultures),
    ("Localization resources cover playback label in three languages", LocalizationResourcesCoverPlaybackLabelInThreeLanguages),
    ("Localization resources cover macro workbench labels in three languages", LocalizationResourcesCoverMacroWorkbenchLabelsInThreeLanguages),
    ("MacroStudio manifest requests administrator by default", MacroStudioManifestRequestsAdministratorByDefault),
    ("MacroHID Studio release version is 2.4.0", MacroHidReleaseVersionIsTwoFourZero),
    ("MacroStudio uses borderless custom window chrome", MacroStudioUsesBorderlessCustomWindowChrome),
    ("MacroStudio maximized borderless window respects taskbar work area", MacroStudioMaximizedBorderlessWindowRespectsTaskbarWorkArea),
    ("Switching screens does not minimize MacroStudio to the tray", SwitchingScreensDoesNotMinimizeMacroStudioToTheTray),
    ("MacroStudio uses launcher style soft workbench shell", MacroStudioUsesLauncherStyleSoftWorkbenchShell),
    ("MacroStudio lays out base and conditional sequences side by side", MacroStudioLaysOutBaseAndConditionalSequencesSideBySide),
    ("MacroStudio opens condition then-action editor", MacroStudioOpensConditionThenActionEditor),
    ("MacroStudio exposes inline step editing and condition range controls", MacroStudioExposesInlineStepEditingAndConditionRangeControls),
    ("MacroStudio validates condition time windows and persists path ranges", MacroStudioValidatesConditionTimeWindowsAndPersistsPathRanges),
    ("MacroStudio suppresses condition range events while refreshing step choices", MacroStudioSuppressesConditionRangeEventsWhileRefreshingStepChoices),
    ("MacroStudio lets condition sequence pick pixel colors", MacroStudioLetsConditionSequencePickPixelColors),
    ("MacroStudio condition editor persists matcher type and fields", MacroStudioConditionEditorPersistsMatcherTypeAndFields),
    ("MacroStudio condition type picker only offers pixel and OCR", MacroStudioConditionTypePickerOnlyOffersPixelAndOcr),
    ("MacroStudio packages Windows OCR fallback for text conditions", MacroStudioPackagesWindowsOcrFallbackForTextConditions),
    ("OCR bridge exposes diagnostic recognition results", OcrBridgeExposesDiagnosticRecognitionResults),
    ("MacroStudio condition editor guards stale selection while editing OCR", MacroStudioConditionEditorGuardsStaleSelectionWhileEditingOcr),
    ("MacroStudio condition then-actions expose local add menu", MacroStudioConditionThenActionsExposeLocalAddMenu),
    ("MacroStudio condition then-actions use action palette popup", MacroStudioConditionThenActionsUseActionPalettePopup),
    ("MacroStudio exposes mouse button coordinate editor", MacroStudioExposesMouseButtonCoordinateEditor),
    ("MacroStudio exposes OCR regex condition and text click editor", MacroStudioExposesOcrRegexConditionAndTextClickEditor),
    ("MacroStudio exposes target window foreground action", MacroStudioExposesTargetWindowForegroundAction),
    ("MacroStudio exposes keyboard and mouse input recording", MacroStudioExposesKeyboardAndMouseInputRecording),
    ("MacroStudio records input into selected condition actions", MacroStudioRecordsInputIntoSelectedConditionActions),
    ("MacroStudio recording buttons choose a delay mode first", MacroStudioRecordingButtonsChooseADelayModeFirst),
    ("MacroStudio can pause listening without clearing triggers", MacroStudioCanPauseListeningWithoutClearingTriggers),
    ("MacroStudio keeps step editor combo box values selectable", MacroStudioKeepsStepEditorComboBoxValuesSelectable),
    ("MacroStudio step editor hides hold timing and captures modifier keys", MacroStudioStepEditorHidesHoldTimingAndCapturesModifierKeys),
    ("MacroStudio exposes undo for the last sequence edit", MacroStudioExposesUndoForLastSequenceEdit),
    ("MacroStudio supports Ctrl+Y redo history", MacroStudioSupportsCtrlYRedoHistory),
    ("MacroStudio gives every sequence row inline actions and styled menus", MacroStudioGivesEverySequenceRowInlineActionsAndStyledMenus),
    ("MacroStudio supports undo shortcut and clearing the whole sequence", MacroStudioSupportsUndoShortcutAndClearingWholeSequence),
    ("MacroStudio supports macro call selection and playback autosave", MacroStudioSupportsMacroCallSelectionAndPlaybackAutosave),
    ("MacroStudio exposes global precision selector in macro library", MacroStudioExposesGlobalPrecisionSelectorInMacroLibrary),
    ("MacroStudio exposes ultra affinity mask control", MacroStudioExposesUltraAffinityMaskControl),
    ("Core selection keeps workers on distinct physical cores", CoreSelectionKeepsWorkersOnDistinctPhysicalCores),
    ("Core selection defaults exclude logical processor zero", CoreSelectionDefaultsExcludeLogicalProcessorZero),
    ("Core selection measures a process once per appearance", CoreSelectionMeasuresAProcessOncePerAppearance),
    ("Core selection skips scanning while playback is active", CoreSelectionSkipsScanningWhilePlaybackIsActive),
    ("Core picker can test the checked cores before confirming", CorePickerCanTestCheckedCoresBeforeConfirming),
    ("Core selection auto-picks the lowest latency distinct cores", CoreSelectionAutoPicksLowestLatencyDistinctCores),
    ("Delay batch adjustment shifts every delay card and keeps undo", DelayBatchAdjustmentShiftsEveryDelayCardAndKeepsUndo),
    ("MacroStudio exposes core color sample hotkey and library path navigation", MacroStudioExposesCoreColorSampleHotkeyAndLibraryPathNavigation),
    ("MacroStudio keeps precision as a global runtime setting", MacroStudioKeepsPrecisionAsGlobalRuntimeSetting),
    ("MacroStudio basic control confirm keeps every dialog field", MacroStudioBasicControlConfirmKeepsEveryDialogField),
    ("Startup path warm-up also runs the native branch for the selected profile", StartupPathWarmupRunsTheNativeBranch),
    ("Hold times are edited in milliseconds and stored in microseconds", HoldTimesAreEditedInMilliseconds),
    ("Light and dark themes define the same brushes and every language has every string", ThemesAndLanguagesStayInStep),
    ("Hotkey runs can start a fixed lead after the key and compensate the SendInput cost", HotkeyStartAlignmentAndSendCompensation),
    ("Raw Input hotkeys map keys like the low-level hook and fall back when the swallow key is unavailable", RawInputHotkeysMatchTheLowLevelHook),
    ("System latency check finds noisy cores and avoids only those confirmed by repeated checks", SystemLatencyCheckAvoidsConfirmedNoisyCores),
    ("MacroStudio trigger capture is read-only and supports multi-key capture", MacroStudioTriggerCaptureIsReadOnlyAndSupportsMultiKeyCapture),
    ("MacroStudio supports multiple hotkey listeners and library trigger summaries", MacroStudioSupportsMultipleHotkeyListenersAndLibraryTriggerSummaries),
    ("MacroStudio exposes library listen-all controls and conflict status", MacroStudioExposesLibraryListenAllControlsAndConflictStatus),
    ("MacroStudio reports trigger conflicts only for simultaneous listeners", MacroStudioReportsTriggerConflictsOnlyForSimultaneousListeners),
    ("Listening trigger resolver lets preferred macros override earlier conflicts", ListeningTriggerResolverLetsPreferredMacrosOverrideEarlierConflicts),
    ("MacroStudio listening overrides previous conflicting triggers", MacroStudioListeningOverridesPreviousConflictingTriggers),
    ("MacroStudio separates library batch listening from playback current listening", MacroStudioSeparatesLibraryBatchListeningFromPlaybackCurrentListening),
    ("MacroStudio supports selected database batch listening", MacroStudioSupportsSelectedDatabaseBatchListening),
    ("MacroStudio uses compact database selection indicators", MacroStudioUsesCompactDatabaseSelectionIndicators),
    ("MacroStudio keeps playback listening buttons below mode controls", MacroStudioKeepsPlaybackListeningButtonsBelowModeControls),
    ("MacroStudio autosaves sequence conditions and rebuilds listeners", MacroStudioAutosavesSequenceConditionsAndRebuildsListeners),
    ("MacroStudio drop insertion uses target row and suppresses drag click duplication", MacroStudioDropInsertionUsesTargetRowAndSuppressesDragClickDuplication),
    ("MacroStudio supports multi-select drag feedback and sequence condition cards", MacroStudioSupportsMultiSelectDragFeedbackAndConditionOnlyPixel),
    ("MacroStudio docks step properties and retains inline editing", MacroStudioDocksStepPropertiesAndRetainsInlineEditing),
    ("MacroStudio closes inline editor after apply and returns focus to sequence", MacroStudioClosesInlineEditorAfterApplyAndReturnsFocusToSequence),
    ("MacroStudio closes inline editor on outside click but keeps coordinate picker open", MacroStudioClosesInlineEditorOnOutsideClickButKeepsCoordinatePickerOpen),
    ("MacroStudio closes inline editor when focus moves to sibling panels", MacroStudioClosesInlineEditorWhenFocusMovesToSiblingPanels),
    ("MacroStudio uses shared step sequence panel for base and condition actions", MacroStudioUsesSharedStepSequencePanelForBaseAndConditionActions),
    ("MacroStudio condition actions support explorer sequence interactions", MacroStudioConditionActionsSupportExplorerSequenceInteractions),
    ("MacroStudio condition list supports explorer operations", MacroStudioConditionListSupportsExplorerOperations),
    ("MacroStudio provides workspace window menu", MacroStudioProvidesWorkspaceWindowMenu),
    ("MacroStudio provides IDEA style tool window stripe", MacroStudioKeepsWorkspaceToolsDiscoverable),
    ("MacroStudio detaches MCRX JSON into a tool panel", MacroStudioDetachesMcrxJsonIntoToolPanel),
    ("MacroStudio uses IDE dock regions for workspace panels", MacroStudioUsesIdeDockRegionsForWorkspacePanels),
    ("MacroStudio workspace layout migrates old floating bounds", MacroStudioWorkspaceLayoutMigratesOldFloatingBounds),
    ("MacroStudio repairs pre IDE workspace layouts", MacroStudioRepairsPreIdeWorkspaceLayouts),
    ("MacroStudio defaults to a clean Codex style workspace", MacroStudioDefaultsToCleanCodexStyleWorkspace),
    ("MacroStudio tool windows use a unified chrome", MacroStudioToolWindowsUseUnifiedChrome),
    ("MacroStudio floating tool windows use custom chrome", MacroStudioFloatingToolWindowsUseCustomChrome),
    ("MacroStudio action palette uses icon command cards", MacroStudioActionPaletteUsesIconCommandCards),
    ("MacroStudio exposes persistent action colors in shared sequences", MacroStudioExposesPersistentActionColorsInSharedSequences),
    ("MacroStudio uses stronger action hover and a dimmed light theme", MacroStudioUsesStrongerActionHoverAndDimmedLightTheme),
    ("MacroStudio sequence toolbar uses soft command buttons", MacroStudioSequenceToolbarUsesSoftCommandButtons),
    ("MacroStudio sequence toolbar uses compact icon command group", MacroStudioSequenceToolbarUsesCompactIconCommandGroup),
    ("MacroStudio uses a real dock host without stacked right scroll clipping", MacroStudioUsesRealDockHostWithoutStackedRightScrollClipping),
    ("MacroStudio persists dock region sizes with bottom clamp", MacroStudioPersistsDockRegionSizesWithBottomClamp),
    ("MacroStudio right dock uses selectable tool groups", MacroStudioRightDockUsesSelectableToolGroups),
    ("MacroStudio dock regions stretch and expose vertical resize handles", MacroStudioDockRegionsStretchAndExposeVerticalResizeHandles),
    ("MacroStudio right tool content scrolls instead of clipping", MacroStudioRightToolContentScrollsInsteadOfClipping),
    ("MacroStudio uses safe dialog ownership and deferred floating restore", MacroStudioUsesSafeDialogOwnershipAndDeferredFloatingRestore),
    ("MacroStudio keeps bottom splitter hit target stable at runtime", MacroStudioKeepsBottomSplitterHitTargetStableAtRuntime),
    ("MacroStudio condition editor content scrolls without clipping then actions", MacroStudioConditionEditorContentScrollsWithoutClippingThenActions),
    ("MacroStudio refreshes JSON content before showing tool window", MacroStudioRefreshesJsonContentBeforeShowingToolWindow),
    ("MacroStudio JSON panel avoids duplicate title", MacroStudioJsonPanelAvoidsDuplicateTitle),
    ("MacroStudio macro library panel avoids duplicate tool title", MacroStudioMacroLibraryPanelAvoidsDuplicateToolTitle),
    ("MacroStudio theme toggle replaces existing theme dictionaries", MacroStudioThemeToggleReplacesExistingThemeDictionaries),
    ("MacroStudio keeps bottom resize handle available when bottom panel is hidden", MacroStudioKeepsBottomResizeHandleAvailableWhenBottomPanelIsHidden),
    ("MacroStudio floating tool windows expose manual resize handles", MacroStudioFloatingToolWindowsExposeManualResizeHandles),
    ("MacroStudio exposes high feedback workspace motion styles", MacroStudioExposesHighFeedbackWorkspaceMotionStyles),
    ("MacroStudio moves conversion into macro library and removes diagnostics controls", MacroStudioMovesConversionIntoMacroLibraryAndRemovesDiagnosticsControls),
    ("MacroStudio preserves Razer module calls when importing main macros", MacroStudioPreservesRazerModuleCallsWhenImportingMainMacros),
    ("MacroStudio supports multi-select toolbar move operations", MacroStudioSupportsMultiSelectToolbarMoveOperations),
    ("MacroStudio supports explorer style box selection in sequence panels", MacroStudioSupportsExplorerStyleBoxSelectionInSequencePanels),
    ("MacroStudio supports explorer shortcuts autoscroll and stable multi-drag", MacroStudioSupportsExplorerShortcutsAutoscrollAndStableMultiDrag),
    ("MacroStudio action template gate rejects duplicate gesture inserts", MacroStudioActionTemplateGateRejectsDuplicateGestureInserts),
    ("Macro step tree editor inserts and deletes inside loops by path", MacroStepTreeEditorInsertsAndDeletesInsideLoopsByPath),
    ("Macro step tree editor moves multiple selected steps into loops by path", MacroStepTreeEditorMovesMultipleSelectedStepsIntoLoopsByPath),
    ("Macro step tree editor edits linked press release pairs", MacroStepTreeEditorEditsLinkedPressReleasePairs),
    ("Step display labels use press release wording", StepDisplayLabelsUsePressReleaseWording),
    ("Step display finds loop end when preferring container end", StepDisplayFindsLoopEndWhenPreferringContainerEnd),
    ("MacroStudio drop indicator uses loop end when inserting after a loop", MacroStudioDropIndicatorUsesLoopEndWhenInsertingAfterALoop),
    ("MacroStudio displays random delay and total duration ranges", MacroStudioDisplaysRandomDelayAndTotalDurationRanges),
    ("Macro duration estimator includes nested macro calls", MacroDurationEstimatorIncludesNestedMacroCalls),
    ("Studio table shows planned starts after macro calls", StudioTableShowsPlannedStartsAfterMacroCalls),
    ("OCR display text filters noise and collapses whitespace", OcrDisplayTextFiltersNoiseAndCollapsesWhitespace),
    ("Step display labels resolve macro call ids to names", StepDisplayLabelsResolveMacroCallIdsToNames),
    ("MacroStudio resolves macro call aliases for display and playback", MacroStudioResolvesMacroCallAliasesForDisplayAndPlayback),
    ("MacroStudio merges condition panel changes before playback", MacroStudioMergesConditionPanelChangesBeforePlayback),
    ("Runtime diagnostics report SendInput availability from stats", RuntimeDiagnosticsReportSendInputAvailabilityFromStats),
    ("Condition monitor uses precision thread and prepared then actions", ConditionMonitorUsesPrecisionThreadAndPreparedThenActions),
    ("Playback executor activates condition monitors by time windows", PlaybackExecutorActivatesConditionMonitorsByTimeWindows),
    ("Playback executor defaults condition end window to iteration end", PlaybackExecutorDefaultsConditionEndWindowToIterationEnd),
    ("LatencyProbe reports precision histograms", LatencyProbeReportsPrecisionHistograms),
    ("LatencyProbe reports loop outliers and profiles", LatencyProbeReportsLoopOutliersAndProfiles),
    ("LatencyProbe uses precision target thresholds", LatencyProbeUsesPrecisionTargetThresholds),
    ("Native playback project exposes stable C ABI", NativePlaybackProjectExposesStableCAbi),
    ("Runtime exports native playback timeline and fallback bridge", RuntimeExportsNativePlaybackTimelineAndFallbackBridge),
    ("Runtime uses native lite for high performance precision", RuntimeUsesNativeLiteForHighPerformancePrecision),
    ("Runtime keeps external condition directives on native timeline", RuntimeKeepsExternalConditionDirectivesOnNativeTimeline),
    ("LatencyProbe exposes native backend and outlier tracing", LatencyProbeExposesNativeBackendAndOutlierTracing),
        ("Native playback exports per-outlier trace events", NativePlaybackExportsPerOutlierTraceEvents),
    ("Native playback uses delayed rescue fast lane for dense ultra timelines", NativePlaybackUsesDelayedRescueFastLaneForDenseUltraTimelines),
        ("Native playback scores all eligible cores instead of hard skipping CPU ranges", NativePlaybackScoresAllEligibleCoresInsteadOfHardSkippingCpuRanges),
    ("Native playback avoids blind CPU pinning and reports startup costs", NativePlaybackAvoidsBlindCpuPinningAndReportsStartupCosts),
    ("Native playback reports applied scheduler priority state", NativePlaybackReportsAppliedSchedulerPriorityState),
    ("Native playback exposes standby engine ABI and ordering gates", NativePlaybackExposesStandbyEngineAbiAndOrderingGates),
    ("Native playback pause control shifts a running timeline", NativePlaybackPauseControlShiftsRunningTimeline),
    ("Pause condition keeps the main timeline on native playback", PauseConditionKeepsMainTimelineOnNativePlayback),
        ("Runtime uses warmed standby native engine by default and keeps inline fallback", RuntimeUsesWarmedStandbyNativeEngineByDefaultAndKeepsInlineFallback),
    ("LatencyProbe exposes native engine mode selection", LatencyProbeExposesNativeEngineModeSelection),
    ("MacroStudio warms native playback before first trigger", MacroStudioWarmsNativePlaybackBeforeFirstTrigger),
    ("Playback controller uses supplied execution options", PlaybackControllerUsesSuppliedExecutionOptions),
    ("Run Now plays loop modes once and Esc can stop it", RunNowPlaysLoopModesOnceAndEscCanStopIt),
    ("Native warmup keeps the first trigger fast", NativeWarmupKeepsTheFirstTriggerFast),
    ("Runtime precreates native playback plans off the trigger hot path", RuntimePrecreatesNativePlaybackPlansOffTriggerHotPath),
    ("Runtime applies configured ultra affinity mask", RuntimeAppliesConfiguredUltraAffinityMask),
    ("Latency ETW trace script captures DPC ISR context", LatencyEtwTraceScriptCapturesDpcIsrContext),
    ("Latency affinity tuner scans CPU masks without admin", LatencyAffinityTunerScansCpuMasksWithoutAdmin),
    ("Latency affinity tuner confirms masks across multiple passes", LatencyAffinityTunerConfirmsMasksAcrossMultiplePasses),
    ("Latency affinity tuner includes edge drop mask variants", LatencyAffinityTunerIncludesEdgeDropMaskVariants),
    ("Precision profile benchmark script validates all target tiers", PrecisionProfileBenchmarkScriptValidatesAllTargetTiers),
    ("Build scripts package native playback engine", BuildScriptsPackageNativePlaybackEngine),
    ("Installer preserves user data unless uninstall explicitly confirms deletion", InstallerPreservesUserDataUnlessExplicitlyConfirmed),
    ("Razer sample XML separates direct import macros from module references", RazerSampleXmlSeparatesDirectImportMacrosFromModuleReferences),
    ("Hardware event probe captures Raw Input startup and cadence metrics", HardwareEventProbeCapturesRawInputStartupAndCadenceMetrics),
    ("Embedded converter imports MacroConverter formats", EmbeddedConverterImportsMacroConverterFormats),
    ("Embedded converter preserves Razer sub-millisecond timing", EmbeddedConverterPreservesRazerSubMillisecondTiming),
    ("Embedded converter preserves Razer overlapping press release order", EmbeddedConverterPreservesRazerOverlappingPressReleaseOrder),
    ("Embedded converter imports Razer module references as macro calls", EmbeddedConverterImportsRazerModuleReferencesAsMacroCalls),
    ("Embedded converter preserves supplied Razer modules as nested calls", EmbeddedConverterPreservesSuppliedRazerModulesAsNestedCalls),
    ("Embedded converter imports GIMacros JSON", EmbeddedConverterImportsGIMacrosJson),
    ("GIMacros diagnoses duplicate downs and preserves explicit releases", GIMacrosReleaseTests.Run),
    ("Embedded converter exports GIMacros JSON", EmbeddedConverterExportsGIMacrosJson),
    ("Embedded converter imports GengDiJi scripts", EmbeddedConverterImportsGengDiJiScripts),
    ("Embedded converter exports GengDiJi scripts", EmbeddedConverterExportsGengDiJiScripts),
    ("Embedded converter exports MacroConverter formats", EmbeddedConverterExportsMacroConverterFormats),
    ("Embedded converter exports Razer key down and up without doubling", EmbeddedConverterExportsRazerKeyDownAndUpWithoutDoubling),
    ("MacroStudio condition list supports wheel scroll while dragging", MacroStudioConditionListSupportsWheelScrollWhileDragging),
    ("Embedded converter reports warnings for unsupported external features", EmbeddedConverterReportsWarningsForUnsupportedExternalFeatures),
    ("Embedded converter reports syntax import failures with source lines", EmbeddedConverterReportsSyntaxImportFailuresWithSourceLines),
    ("Embedded converter locates semantic MCRX failures", EmbeddedConverterLocatesSemanticMcrxFailures),
    ("Imported conditional macros execute then actions", ImportedConditionalMacrosExecuteThenActions),
    ("Macro library store persists and duplicates macros", MacroLibraryStorePersistsAndDuplicatesMacros),
    ("Macro library store persists condition macros and clones packs", MacroLibraryStorePersistsConditionMacrosAndClonesPacks),
    ("Macro library store persists edit locks", MacroLibraryStorePersistsEditLocks),
    ("Macro library store resolves external aliases", MacroLibraryStoreResolvesExternalAliases),
    ("Studio shared macro library uses the formal edition directory", SharedMacroLibraryTests.UsesFormalLibraryDirectory),
    ("Studio shared macro library shows both editions' changes", SharedMacroLibraryTests.MutationsAreVisibleAcrossEditions),
    ("Studio shared macro library keeps the formal edition selection", SharedMacroLibraryTests.KeepsFormalSelection),
    ("Studio shared macro library reads the old catalogue without rewriting it", SharedMacroLibraryTests.SharedReadsDoNotRewriteLegacyIndex),
    ("Studio shared macro library rejects a stale editor save", SharedMacroLibraryTests.DetectsStaleStudioSave),
    ("Macro library import preserves nested macro call identity", MacroLibraryImportPreservesNestedMacroCallIdentity),
    ("Macro library import remaps nested calls onto existing aliases", MacroLibraryImportRemapsNestedCallsOntoExistingAliases),
    ("Macro library import remaps nested calls onto existing names from extra map", MacroLibraryImportRemapsNestedCallsOntoExistingNamesFromExtraMap),
    ("Macro library duplicate preserves external aliases", MacroLibraryDuplicatePreservesExternalAliases),
    ("Macro library MCRX export import round trips nested alias calls", MacroLibraryMcrxExportImportRoundTripsNestedAliasCalls),
    ("Razer export preserves nested macro calls and stable guid", RazerExportPreservesNestedMacroCallsAndStableGuid),
    ("Razer export import round trips nested module calls", RazerExportImportRoundTripsNestedModuleCalls),
    ("Embedded converter collects neighbor MCRX dependencies", EmbeddedConverterCollectsNeighborMcrxDependencies),
    ("Macro call reference collector walks nested structures", MacroCallReferenceCollectorWalksNestedStructures),
    ("Macro library export bundle separates folder macros from dependencies", MacroLibraryExportBundleSeparatesFolderMacrosFromDependencies),
    ("Macro library export bundle collects dependencies for a single primary macro", MacroLibraryExportBundleCollectsDependenciesForSinglePrimaryMacro),
    ("MacroStudio export wizard has format and packaging steps", MacroStudioExportWizardHasFormatAndPackagingSteps),
    ("MacroStudio export uses wizard instead of format combo", MacroStudioExportUsesWizardInsteadOfFormatCombo),
    ("MacroStudio can open referenced submacros from sequence steps", MacroStudioCanOpenReferencedSubmacrosFromSequenceSteps),
    ("Macro library export writer materializes two-folder layout", MacroLibraryExportWriterMaterializesTwoFolderLayout),
    ("Embedded converter round trips macro call steps", EmbeddedConverterRoundTripsMacroCallSteps),
    ("Macro library store persists empty folders and moves macros like files", MacroLibraryStorePersistsEmptyFoldersAndMovesMacrosLikeFiles),
    ("Macro library store reorders macros within folders", MacroLibraryStoreReordersMacrosWithinFolders),
    ("Macro library store renames macros and folders", MacroLibraryStoreRenamesMacrosAndFolders),
    ("Macro library store migrates legacy macros into global process group", MacroLibraryStoreMigratesLegacyMacrosIntoGlobalProcessGroup),
    ("Macro library store repairs duplicate index entries", MacroLibraryStoreRepairsDuplicateIndexEntries),
    ("Macro library store creates edits and deletes process groups", MacroLibraryStoreCreatesEditsAndDeletesProcessGroups),
    ("Macro library store moves macros across process groups", MacroLibraryStoreMovesMacrosAcrossProcessGroups),
    ("Macro library activation filter uses process group filters", MacroLibraryActivationFilterUsesProcessGroupFilters),
    ("MacroStudio macro library uses a folder tree", MacroStudioMacroLibraryUsesFolderTree),
    ("MacroStudio macro library presents database manager hierarchy", MacroStudioMacroLibraryPresentsDatabaseManagerHierarchy),
    ("MacroStudio macro library uses progressive database views", MacroStudioMacroLibraryUsesProgressiveDatabaseViews),
    ("MacroStudio macro library exposes process group controls", MacroStudioMacroLibraryExposesProcessGroupControls),
    ("MacroStudio macro library can pick running processes and executable files for groups", MacroStudioMacroLibraryCanPickRunningProcessesAndExecutableFilesForGroups),
    ("MacroStudio macro library supports batch macro import", MacroStudioMacroLibrarySupportsBatchMacroImport),
    ("MacroStudio imports dropped files into the selected database and folder", FileImportUiTests.Run),
    ("MacroStudio remaps nested macro calls when importing MCRX files", MacroStudioRemapsNestedMacroCallsWhenImportingMcrxFiles),
    ("MacroStudio listeners apply process group filters", MacroStudioListenersApplyProcessGroupFilters),
    ("MacroStudio macro library right click delete keeps its target and reports failures", MacroStudioMacroLibraryRightClickDeleteKeepsItsTargetAndReportsFailures),
    ("MacroStudio macro library defers listening refresh while renaming", MacroStudioMacroLibraryDefersListeningRefreshWhileRenaming),
    ("MacroStudio macro library supports Explorer rename copy and paste", MacroStudioMacroLibrarySupportsExplorerRenameCopyAndPaste),
    ("MacroStudio macro library toolbar uses new dropdown only", MacroStudioMacroLibraryToolbarUsesNewDropdownOnly),
    ("MacroStudio explorer context menu switches by target kind", MacroStudioExplorerContextMenuSwitchesByTargetKind),
    ("MacroStudio rename uses themed inline text box", MacroStudioRenameUsesThemedInlineTextBox),
    ("MacroStudio polishes input chrome menus and empty states", MacroStudioPolishesInputChromeMenusAndEmptyStates),
    ("MacroStudio uses fluent window chrome and themed dialogs", MacroStudioUsesFluentWindowChromeAndThemedDialogs),
    ("MacroStudio macro library supports Explorer multi-select and view modes", MacroStudioMacroLibrarySupportsExplorerMultiSelectAndViewModes),
    ("MacroStudio locks every macro editing surface", MacroStudioLocksEveryMacroEditingSurface),
    ("MacroStudio scopes Delete shortcuts and preserves imported conditions", MacroStudioScopesDeleteShortcutsAndPreservesImportedConditions),
    ("MacroStudio macro library uses dynamic theme text colors", MacroStudioMacroLibraryUsesDynamicThemeTextColors),
    ("MacroStudio macro library scrollbar drag is not captured as macro drag", MacroStudioMacroLibraryScrollbarDragIsNotCapturedAsMacroDrag),
    ("MacroStudio macro library keeps viewport stable while refreshing and dragging", MacroStudioMacroLibraryKeepsViewportStableWhileRefreshingAndDragging),
    ("MacroStudio macro library accepts drag drops after wheel scrolling", MacroStudioMacroLibraryAcceptsDragDropsAfterWheelScrolling),
    ("MacroStudio macro library ignores blank drag drop targets", MacroStudioMacroLibraryIgnoresBlankDragDropTargets),
    ("MacroStudio macro library throttles edge autoscroll while dragging", MacroStudioMacroLibraryThrottlesEdgeAutoscrollWhileDragging),
    ("MacroStudio macro library shows drag drop target indicators", MacroStudioMacroLibraryShowsDragDropTargetIndicators),
    ("Macro action templates create playable press release steps", MacroActionTemplatesCreatePlayablePressReleaseSteps),
};

var failed = 0;
// MACROHID_TEST_FILTER=<substring> runs only the matching tests (default: all).
var testFilter = Environment.GetEnvironmentVariable("MACROHID_TEST_FILTER");
foreach (var test in tests)
{
    if (!string.IsNullOrEmpty(testFilter) && !test.Name.Contains(testFilter, StringComparison.OrdinalIgnoreCase)) continue;
    try
    {
        test.Body();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.Error.WriteLine($"FAIL {test.Name}");
        Console.Error.WriteLine(ex);
    }
}

if (failed > 0)
{
    Console.Error.WriteLine($"{failed} test(s) failed.");
    return 1;
}

Console.WriteLine($"{tests.Length} test(s) passed.");
return 0;

static void McrxParserSkipsComments()
{
    const string json = """
    // 宏说明
    {
      "name": "https://example.com/\"//宏", // 行尾说明
      "steps": [
        // { "type": "unknown.disabled.action" },
        { "type": "wait", "ms": 12 }, // 保留这个动作
        {
          "type": "repeat", "count": 2,
          "steps": [
            // 缩进的注释同样跳过
            { "type": "wait", "ms": 3 }
          ]
        }
      ]
    }
    // 文件末尾注释
    """;

    foreach (var newline in new[] { "\n", "\r\n" })
    {
        var document = McrxParser.Parse(json.ReplaceLineEndings(newline));
        Assert.Equal("https://example.com/\"//宏", document.Name);
        Assert.Equal(2, document.Steps.Count);
        Assert.Equal(TimeSpan.FromMilliseconds(12), Assert.IsType<WaitStep>(document.Steps[0]).Duration);
        var repeat = Assert.IsType<RepeatStep>(document.Steps[1]);
        Assert.Equal(2, repeat.Count);
        Assert.Equal(TimeSpan.FromMilliseconds(3), Assert.IsType<WaitStep>(repeat.Steps.Single()).Duration);
    }

    // Comments must not hide malformed, uncommented JSON.
    Assert.Throws<JsonException>(() => McrxParser.Parse("{\"steps\": [ // 注释\n invalid ]}"));
}

static void McrxParserCoversBaselineSteps()
{
    const string json = """
    {
      "version": 1,
      "name": "baseline",
      "steps": [
        { "type": "key.tap", "key": "A", "modifiers": ["LeftCtrl"], "holdMs": 5 },
        { "type": "mouse.move", "mode": "relative", "x": 25, "y": -10, "durationMs": 0 },
        { "type": "wait", "ms": 12 },
        {
          "type": "repeat",
          "count": 2,
          "steps": [
            { "type": "mouse.click", "button": "X1" }
          ]
        },
        {
          "type": "pixel.when",
          "scope": "screen",
          "x": 100,
          "y": 200,
          "r": 10,
          "g": 20,
          "b": 30,
          "tolerance": 4,
          "then": [
            { "type": "key.down", "key": "Enter" }
          ]
        }
      ]
    }
    """;

    var document = McrxParser.Parse(json);

    Assert.Equal("baseline", document.Name);
    Assert.Equal(1, document.Version);
    Assert.Equal(7, document.Steps.Count);
    Assert.Equal(KeyActionKind.Down, Assert.IsType<KeyStep>(document.Steps[0]).Kind);
    Assert.Equal(TimeSpan.FromMilliseconds(5), Assert.IsType<WaitStep>(document.Steps[1]).Duration);
    Assert.Equal(KeyActionKind.Up, Assert.IsType<KeyStep>(document.Steps[2]).Kind);
    Assert.IsType<MouseMoveStep>(document.Steps[3]);
    Assert.IsType<WaitStep>(document.Steps[4]);
    var repeat = Assert.IsType<RepeatStep>(document.Steps[5]);
    Assert.Equal(ButtonActionKind.Down, Assert.IsType<MouseButtonStep>(repeat.Steps[0]).Kind);
    Assert.Equal(ButtonActionKind.Up, Assert.IsType<MouseButtonStep>(repeat.Steps[1]).Kind);
    Assert.IsType<PixelWhenStep>(document.Steps[6]);

    var key = (KeyStep)document.Steps[0];
    Assert.Equal(HidKey.A, key.Key);
    Assert.Equal(HidModifier.LeftCtrl, key.Modifiers);
    Assert.Equal(TimeSpan.Zero, key.Hold);

    var pixel = (PixelWhenStep)document.Steps[6];
    Assert.Equal(CoordinateScope.Screen, pixel.Condition.Coordinate.Scope);
    Assert.Equal(new RgbColor(10, 20, 30), pixel.Condition.Expected);
    Assert.Equal(4, pixel.Condition.Tolerance);
    Assert.IsType<KeyStep>(pixel.ThenSteps[0]);
}

static void SchedulerExpandsRepeatsAndAppliesWaits()
{
    var document = new MacroDocument(
        Version: 1,
        Name: "schedule",
        Steps:
        [
            new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero),
            new WaitStep(TimeSpan.FromMilliseconds(2)),
            new RepeatStep(2,
            [
                new KeyStep(KeyActionKind.Tap, HidKey.B, HidModifier.None, TimeSpan.FromMilliseconds(1)),
                new WaitStep(TimeSpan.FromMilliseconds(3))
            ])
        ]);

    var scheduled = MacroScheduler.Compile(document, startTick: 1_000, qpcFrequency: 1_000_000);

    Assert.Equal(3, scheduled.Count);
    Assert.Equal(1_000, scheduled[0].DueTick);
    Assert.Equal(3_000, scheduled[1].DueTick);
    Assert.Equal(6_000, scheduled[2].DueTick);
    Assert.Equal(HidKey.B, ((KeyStep)scheduled[2].Step).Key);
}

static void PlaybackDelayStrategyUsesHighPrecisionShortWaitPath()
{
    var playbackCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackExecutor.cs"));

    Assert.Contains("PlaybackDelayProfile", playbackCode);
    Assert.Contains("PrecisionMode.UltraLowJitter", playbackCode);
    Assert.Contains("NoSleepForSubTwoMillisecond", playbackCode);
    Assert.Contains("Thread.SpinWait(calibratedSpinIterations * 4)", playbackCode);
    Assert.Contains("ThreadPriority.Highest", File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "PrecisionPlaybackContext.cs")));
}

static void PlaybackDelayStrategySupportsPrecisionProfiles()
{
    var playbackCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackExecutor.cs"));
    var nativeCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "RuntimeNativeMethods.cs"));

    Assert.Contains("PlaybackDelayProfile.ForPrecisionMode", playbackCode);
    Assert.Contains("UseHighResolutionWaitableTimer", playbackCode);
    Assert.Contains("CancellationPollChunkUs", playbackCode);
    Assert.Contains("CreateWaitableTimerExW", nativeCode);
    Assert.Contains("CREATE_WAITABLE_TIMER_HIGH_RESOLUTION", nativeCode);
    Assert.Contains("SetWaitableTimerEx", nativeCode);
}

static void PlaybackRuntimeExposesPrecisionContextCompiledPlansAndJitterStats()
{
    var runtimeDir = Path.Combine("src", "shared", "MacroHid.Runtime");
    var playbackCode = File.ReadAllText(Path.Combine(runtimeDir, "MacroPlaybackExecutor.cs"));
    var nativeCode = File.ReadAllText(Path.Combine(runtimeDir, "RuntimeNativeMethods.cs"));
    var optionsCode = File.ReadAllText(Path.Combine(runtimeDir, "MacroPlaybackController.cs"));
    var planPath = Path.Combine(runtimeDir, "CompiledPlaybackPlan.cs");
    var precisionPath = Path.Combine(runtimeDir, "PrecisionPlaybackContext.cs");
    var clockPath = Path.Combine(runtimeDir, "HighResolutionClock.cs");

    Assert.True(File.Exists(planPath));
    Assert.True(File.Exists(precisionPath));
    Assert.True(File.Exists(clockPath));

    var planCode = File.ReadAllText(planPath);
    var precisionCode = File.ReadAllText(precisionPath);
    var clockCode = File.ReadAllText(clockPath);

    Assert.Contains("PrecisionMode Precision", optionsCode);
    Assert.Contains("PrecisionMode.ExtremeDuringPlayback", optionsCode);
    Assert.Contains("PrecisionPlaybackContext.Enter(options.Precision, generation)", playbackCode);
    Assert.Contains("CompiledPlaybackPlan.Create", playbackCode);
    Assert.Contains("plan.RequiresResampling", playbackCode);
    Assert.Contains("PlaybackTimingStats", playbackCode);
    Assert.Contains("RecordJitter", playbackCode);

    Assert.Contains("sealed class CompiledPlaybackPlan", planCode);
    Assert.Contains("PreparedInputBatch", planCode);
    Assert.Contains("RequiresResampling", planCode);
    Assert.Contains("Resample", planCode);

    // Time-critical priority, High/RealTime process class and the no-GC region exist only in the 1.6.0 generation's path.
    var v16Start = precisionCode.IndexOf("private void ApplyV1_6()", StringComparison.Ordinal);
    var v16End = precisionCode.IndexOf("private void RevertV1_6()", StringComparison.Ordinal);
    Assert.True(v16Start > 0 && v16End > v16Start);
    var outsideV16 = precisionCode[..v16Start] + precisionCode[v16End..];
    Assert.Contains("ThreadPriorityTimeCritical", precisionCode[v16Start..v16End]);
    // Outside 1.6.0, time-critical only for Max (2.1), the opt-in preemption profile.
    Assert.Equal(1, outsideV16.Split("ThreadPriorityTimeCritical").Length - 1);
    Assert.Contains("mode == PrecisionMode.UltraLowJitter && MaxPreemption.Live ? RuntimeNativeMethods.ThreadPriorityTimeCritical", outsideV16);
    Assert.Contains("SetThreadPriority", precisionCode);
    Assert.Contains("SetThreadPriorityBoost", nativeCode);
    Assert.Contains("GetThreadPriorityBoost", nativeCode);
    Assert.Contains("SetThreadPriorityBoost(RuntimeNativeMethods.GetCurrentThread(), true)", precisionCode);
    Assert.Contains("previousThreadPriorityBoostDisabled", precisionCode);
    Assert.DoesNotContain("ProcessPriorityClass.High", outsideV16);
    Assert.Contains("PrecisionMode.UltraLowJitter", precisionCode);
    Assert.DoesNotContain("ProcessPriorityClass.RealTime", outsideV16);
    Assert.DoesNotContain("GC.TryStartNoGCRegion", outsideV16);
    Assert.Contains("SelectLowestJitterProcessorMask", precisionCode);
    Assert.DoesNotContain("new UIntPtr(2)", precisionCode);
    Assert.Contains("ProcessPowerThrottling", precisionCode);
    Assert.Contains("AvSetMmThreadCharacteristicsW", precisionCode);

    Assert.Contains("interface IHighResolutionClock", clockCode);
    Assert.Contains("QueryPerformanceCounter", clockCode);
    Assert.Contains("QueryPerformanceFrequency", clockCode);
}

static void PlaybackRuntimePhaseLocksLoopIterations()
{
    var playbackCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackExecutor.cs"));

    Assert.Contains("plannedIterationStartTick", playbackCode);
    Assert.Contains("iterationDurationTicks", playbackCode);
    // The next iteration is anchored to previous start + written duration (not to "now"), so waits and overhead do not accumulate.
    // This used to be "plannedIterationStartTick += iterationDurationTicks", which the loop head then overwrote with the clock.
    Assert.Contains("phaseLockedNextStartTick = iterationStartTick + iterationDurationTicks", playbackCode);
    // ...and the phase is kept only while the next iteration's first action is still in the future (otherwise: start from now,
    // never a burst of missed time).
    Assert.Contains("phaseLockedNextStartTick + phaseLockedFirstActionOffset > nowTick", playbackCode);
}

// Loop timing, measured with a recording sink on the real clock. The macro is "A down, A up, wait" in three orders; every
// order must repeat at the total duration the user wrote (the 10 ms zero-gap hold may delay one release, never the period).
static List<double> LoopStartIntervalsMs(string shape, int waitMs, int iterations, PrecisionMode precision, PrecisionGeneration generation = PrecisionGeneration.Latest)
{
    string steps = shape switch
    {
        "tail" => $"{{\"type\":\"key.down\",\"key\":\"A\"}},{{\"type\":\"key.up\",\"key\":\"A\"}},{{\"type\":\"wait\",\"ms\":{waitMs}}}",
        "lead" => $"{{\"type\":\"wait\",\"ms\":{waitMs}}},{{\"type\":\"key.down\",\"key\":\"A\"}},{{\"type\":\"key.up\",\"key\":\"A\"}}",
        "gap" => $"{{\"type\":\"key.down\",\"key\":\"A\"}},{{\"type\":\"wait\",\"ms\":{waitMs}}},{{\"type\":\"key.up\",\"key\":\"A\"}}",
        _ => throw new ArgumentException(shape)
    };
    var document = McrxParser.Parse($"{{\"steps\":[{steps}]}}");
    var sink = new TimestampedInputSink();
    var executor = new MacroPlaybackExecutor(sink);
    executor.RunAsync(document, new PlaybackExecutionOptions(PlaybackMode.FixedCount, iterations, PixelEvaluationMode.Skip, false, precision)
        { PressFloor = InputPressFloor.Factory with { Generation = generation } },
        CancellationToken.None).GetAwaiter().GetResult();
    var downs = sink.Downs;
    if (downs.Count != iterations) throw new InvalidOperationException($"expected {iterations} key-downs, got {downs.Count}");
    var intervals = new List<double>();
    for (var i = 1; i < downs.Count; i++) intervals.Add((downs[i] - downs[i - 1]) * 1000.0 / Stopwatch.Frequency);
    return intervals;
}

static void AssertMeanInterval(List<double> intervals, double expectedMs, double toleranceMs, string what)
{
    var mean = intervals.Average();
    if (Math.Abs(mean - expectedMs) > toleranceMs) throw new InvalidOperationException($"{what}: mean loop period {mean:F2} ms, expected {expectedMs} +/- {toleranceMs} ms");
}

static void LoopPeriodHonoursTrailingWait()
{
    // "down, up, wait 40": the 10 ms zero-gap hold sits before the wait, so one loop is 10 + 40 = 50 ms. Before this fix the wait
    // was dropped when no conditions were active and the loop repeated every ~10 ms (the Low precision tier and the managed
    // path did this; the native path with conditions did not). The extra 10 ms is the press floor, a known limit tracked with
    // the leading-wait case.
    foreach (var precision in new[] { PrecisionMode.Balanced, PrecisionMode.UltraLowJitter })
        AssertMeanInterval(LoopStartIntervalsMs("tail", 40, 12, precision), expectedMs: 40, toleranceMs: 3, $"tail wait, {precision}");
}

static void LoopPeriodWithLeadingWaitKnownLimit()
{
    // KNOWN LIMIT, not a goal: with the wait first, a 40 ms loop still repeats every ~50 ms. The press floor delays the final
    // release by 10 ms and iterations run one after another on one thread, so the next iteration's leading wait cannot
    // overlap it. Fixing this means letting iteration k+1's wait start while k's last release is pending; that changes the
    // loop structure and is tracked separately. This test pins the current value so an accidental change shows up, and so
    // that whoever fixes it must update the expectation to 40.
    foreach (var precision in new[] { PrecisionMode.Balanced, PrecisionMode.UltraLowJitter })
        AssertMeanInterval(LoopStartIntervalsMs("lead", 40, 12, precision), expectedMs: 40, toleranceMs: 3, $"leading wait, {precision}");
}

static void WaitBetweenPressAndReleaseIsExactAndClickWaitClickKnownLimit()
{
    // The case that was already right must stay right: the wait sits between press and release.
    AssertMeanInterval(LoopStartIntervalsMs("gap", 40, 12, PrecisionMode.Balanced), expectedMs: 40, toleranceMs: 3, "gap wait");
    // KNOWN LIMIT: a click, a 50 ms wait, a click (the XMouse {LMB}{WAITMS:50}{LMB} shape) is 60 ms apart. The press floor
    // delays the first release by 10 ms and the timeline moves with it. A first attempt to move only the release broke
    // the hold times written after it (press and release collapsed onto one tick), so it was reverted; see the notes in
    // the commit message. When this is fixed the expected value becomes 50.
    var document = McrxParser.Parse("{\"steps\":[{\"type\":\"key.down\",\"key\":\"A\"},{\"type\":\"key.up\",\"key\":\"A\"},{\"type\":\"wait\",\"ms\":50},{\"type\":\"key.down\",\"key\":\"A\"},{\"type\":\"key.up\",\"key\":\"A\"}]}");
    var sink = new TimestampedInputSink();
    new MacroPlaybackExecutor(sink).RunAsync(document, new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.Skip, false, PrecisionMode.Balanced),
        CancellationToken.None).GetAwaiter().GetResult();
    Assert.Equal(2, sink.Downs.Count);
    var between = (sink.Downs[1] - sink.Downs[0]) * 1000.0 / Stopwatch.Frequency;
    if (Math.Abs(between - 50) > 3) throw new InvalidOperationException($"click to click was {between:F2} ms, expected 50");
}

// Timeline contract of the press floor, asserted on compiled ticks (1 tick = 1 us). The floor may delay one release; it must
// not move what the user wrote after it, and it must keep each key's own order.
static List<(long Due, string What)> CompileDues(string json)
{
    var actions = InputActionCompiler.Compile(McrxParser.Parse(json), startTick: 0, qpcFrequency: 1_000_000);
    return actions.Select(a => (a.DueTick, a.Action switch
    {
        KeyInputAction k => $"{k.Key}.{k.Kind}",
        MouseButtonInputAction m => $"{m.Button}.{m.Kind}",
        _ => a.Action.GetType().Name
    })).ToList();
}

static void PressFloorDelaysOnlyItsOwnRelease()
{
    // Click, 50 ms wait, click: the second press stays at the written 50 ms; only releases are delayed by the 10 ms floor.
    var a = CompileDues("{\"steps\":[{\"type\":\"key.down\",\"key\":\"A\"},{\"type\":\"key.up\",\"key\":\"A\"},{\"type\":\"wait\",\"ms\":50},{\"type\":\"key.down\",\"key\":\"A\"},{\"type\":\"key.up\",\"key\":\"A\"}]}");
    Assert.Equal(new (long, string)[] { (0, "A.Down"), (10_000, "A.Up"), (50_000, "A.Down"), (60_000, "A.Up") }.Length, a.Count);
    Assert.Equal(0L, a[0].Due); Assert.Equal(10_000L, a[1].Due); Assert.Equal(50_000L, a[2].Due); Assert.Equal(60_000L, a[3].Due);
    // A different key written after a zero-gap tap keeps its written time (0), it is not pushed behind A's delayed release.
    var b = CompileDues("{\"steps\":[{\"type\":\"key.down\",\"key\":\"A\"},{\"type\":\"key.up\",\"key\":\"A\"},{\"type\":\"key.down\",\"key\":\"B\"},{\"type\":\"key.up\",\"key\":\"B\"}]}");
    Assert.Equal(0L, b[2].Due);
    Assert.Equal(10_000L, b[3].Due);
}

static void PrecisionGenerationDefaultsToLatest()
{
    Assert.Equal(PrecisionGeneration.Latest, default(PrecisionGeneration));
    Assert.Equal(PrecisionGeneration.Latest, InputPressFloor.Factory.Generation);
    Assert.Equal(PrecisionGeneration.Latest, InputPressFloor.FromMicroseconds(10_000, 30_000).Generation);
    // A stored value this build does not know falls back to the latest, not to an arbitrary old behaviour.
    Assert.Equal(PrecisionGeneration.Latest, PrecisionGenerations.Normalize((PrecisionGeneration)99));
    Assert.Equal(PrecisionGeneration.V1_6, PrecisionGenerations.Normalize(PrecisionGeneration.V1_6));
    Assert.True(!PrecisionGenerations.UsesEarlierTimeline(PrecisionGeneration.Latest));
    Assert.True(PrecisionGenerations.UsesEarlierTimeline(PrecisionGeneration.V2_0));
    Assert.True(PrecisionGenerations.UsesEarlierTimeline(PrecisionGeneration.V1_6));
    Assert.True(PrecisionGenerations.UsesLegacyNativeEngine(PrecisionGeneration.V1_6));
    Assert.True(!PrecisionGenerations.UsesLegacyNativeEngine(PrecisionGeneration.V2_0));
    // The full table. 2.0.2 has the timeline fixes but still counts a hold from SendInput's return; only the latest counts from the start.
    var table = new (PrecisionGeneration G, bool EarlierTimeline, bool LegacyEngine, bool HoldFromStart)[]
    {
        (PrecisionGeneration.Latest, false, false, true),
        (PrecisionGeneration.V2_0_2, false, false, false),
        (PrecisionGeneration.V2_0,   true,  false, false),
        (PrecisionGeneration.V1_6,   true,  true,  false),
    };
    Assert.Equal(Enum.GetValues<PrecisionGeneration>().Length, table.Length);
    foreach (var row in table)
    {
        Assert.Equal(row.EarlierTimeline, PrecisionGenerations.UsesEarlierTimeline(row.G));
        Assert.Equal(row.LegacyEngine, PrecisionGenerations.UsesLegacyNativeEngine(row.G));
        Assert.Equal(row.HoldFromStart, PrecisionGenerations.CountsHoldFromSendStart(row.G));
    }
    // The numbers cross into native code and the settings file; they must never change.
    Assert.Equal(0, (int)PrecisionGeneration.Latest); Assert.Equal(1, (int)PrecisionGeneration.V2_0);
    Assert.Equal(2, (int)PrecisionGeneration.V1_6); Assert.Equal(3, (int)PrecisionGeneration.V2_0_2);
}

static void V1_6GenerationUsesThe16WaitProfile()
{
    // 1.6.0's managed waits: final spin 250/800/2000 us, timer only while more than spin + 750 us remain, 极致 spins the
    // last 2 ms. Selecting 1.6.0 must give exactly those, every other generation keeps the current profile.
    var expected = new (PrecisionMode Mode, long FinalSpin, bool NoSleepUnder2Ms)[]
    {
        (PrecisionMode.Balanced, 250, false),
        (PrecisionMode.ExtremeDuringPlayback, 800, false),
        (PrecisionMode.UltraLowJitter, 2_000, true),
    };
    foreach (var row in expected)
    {
        var v16 = PlaybackDelayProfile.ForPrecisionMode(row.Mode, PrecisionGeneration.V1_6);
        Assert.Equal(row.FinalSpin, v16.FinalSpinWindowUs);
        Assert.Equal(750L, v16.TimerGuardUs);
        Assert.Equal(row.NoSleepUnder2Ms, v16.NoSleepForSubTwoMillisecond);
        Assert.True(v16.CalibrateOnCreate);
        foreach (var generation in new[] { PrecisionGeneration.Latest, PrecisionGeneration.V2_0_2, PrecisionGeneration.V2_0 })
            Assert.Equal(PlaybackDelayProfile.ForPrecisionMode(row.Mode), PlaybackDelayProfile.ForPrecisionMode(row.Mode, generation));
    }
}

static void EarlierGenerationsKeepTheOldLoopPeriod()
{
    // "A down, A up, wait 100", 4 iterations. Latest repeats every ~100 ms (the written period). The earlier generations dropped
    // the trailing wait when no condition monitor existed, so they repeated at about the 10 ms press floor.
    var latest = LoopStartIntervalsMs("tail", 100, 4, PrecisionMode.UltraLowJitter, PrecisionGeneration.Latest);
    Assert.True(latest.All(ms => ms > 95 && ms < 110));
    var shipped = LoopStartIntervalsMs("tail", 100, 4, PrecisionMode.UltraLowJitter, PrecisionGeneration.V2_0_2);
    Assert.True(shipped.All(ms => ms > 95 && ms < 110));
    foreach (var generation in new[] { PrecisionGeneration.V2_0, PrecisionGeneration.V1_6 })
    {
        var old = LoopStartIntervalsMs("tail", 100, 4, PrecisionMode.UltraLowJitter, generation);
        Assert.True(old.All(ms => ms >= 9 && ms < 40));
    }
}

static void EarlierGenerationsKeepTheOldTotalDuration()
{
    // The old total was the cursor after the press floor had moved it. For each shape the earlier generations must give exactly
    // that, and must never be shorter than the last action (the latest rule guards the same thing separately).
    var shapes = new[]
    {
        "{\"steps\":[{\"type\":\"key.down\",\"key\":\"A\"},{\"type\":\"key.up\",\"key\":\"A\"}]}",                                              // bare tap
        "{\"steps\":[{\"type\":\"key.down\",\"key\":\"A\"},{\"type\":\"key.up\",\"key\":\"A\"},{\"type\":\"wait\",\"ms\":40}]}",                 // tap + trailing wait
        "{\"steps\":[{\"type\":\"wait\",\"ms\":30},{\"type\":\"key.down\",\"key\":\"A\"},{\"type\":\"key.up\",\"key\":\"A\"}]}",                 // leading wait
        "{\"steps\":[{\"type\":\"key.down\",\"key\":\"A\"},{\"type\":\"wait\",\"ms\":5},{\"type\":\"key.up\",\"key\":\"A\"}]}",                  // hold shorter than the floor
    };
    foreach (var json in shapes)
    {
        foreach (var generation in new[] { PrecisionGeneration.V2_0, PrecisionGeneration.V1_6 })
        {
            var floor = InputPressFloor.Factory with { Generation = generation };
            var timeline = InputActionCompiler.CompileWithTimeline(McrxParser.Parse(json), 0, 1_000_000, pressFloor: floor);
            var lastDue = timeline.Actions.Count == 0 ? 0 : timeline.Actions.Max(a => a.DueTick);
            Assert.True(timeline.DurationTicks >= lastDue);
            // With the cursor following every delayed release, the written total and the compiled total are the same number.
            Assert.Equal(timeline.WrittenTicks, timeline.DurationTicks);
        }
    }
}

static string SettingsTempPath() => Path.Combine(Path.GetTempPath(), "macrohid-settings-" + Guid.NewGuid().ToString("N") + ".json");

// The UI's engine calls (warm-up, mask re-warm, prepare) live in one place so the version switcher can route them.
static string EngineHostSource() => File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Services", "PlaybackEngineHost.cs"));

static void SettingsWithoutGenerationLoadAsLatest()
{
    // A settings file written before this feature has no "generation". It must load as the latest, with everything else intact.
    var path = SettingsTempPath();
    try
    {
        File.WriteAllText(path, "{\"Precision\":\"ultraLowJitter\",\"AffinityMask\":\"0xF\",\"ZeroGapHoldMicroseconds\":8000}");
        var loaded = RuntimePrecisionSettingsStore.Load(path);
        Assert.Equal(PrecisionGeneration.Latest, loaded.Generation);
        Assert.Equal(PrecisionMode.UltraLowJitter, loaded.Precision);
        Assert.Equal(8000L, loaded.ZeroGapHoldMicroseconds);
        Assert.Equal(PrecisionGeneration.Latest, loaded.PressFloor.Generation);
    }
    finally { File.Delete(path); }
    // No file at all: the default is the latest.
    Assert.Equal(PrecisionGeneration.Latest, RuntimePrecisionSettingsStore.Load(SettingsTempPath()).Generation);
    Assert.Equal(PrecisionGeneration.Latest, RuntimePrecisionSettings.Default.Generation);
    // No-GC playback (高级设置): an old file gets the defaults; edited rules round-trip; out-of-range values are clamped.
    Assert.Equal(PlaybackGcOptions.Default, RuntimePrecisionSettings.Default.NoGc);
    path = SettingsTempPath();
    try
    {
        var rules = new PlaybackGcOptions(45, 64, 1.5, 75, RenewAfterLoss: false, RenewWhileConditionsRun: true);
        RuntimePrecisionSettingsStore.Save(RuntimePrecisionSettings.Default with { NoGcPlayback = rules }, path);
        Assert.Equal(rules, RuntimePrecisionSettingsStore.Load(path).NoGc);
        File.WriteAllText(path, "{\"NoGcPlayback\":{\"MaxIterationSeconds\":99999,\"BudgetMegabytes\":1}}");
        var clamped = RuntimePrecisionSettingsStore.Load(path).NoGc;
        Assert.Equal(PlaybackGcOptions.UpperMaxIterationSeconds, clamped.MaxIterationSeconds);
        Assert.Equal(PlaybackGcOptions.MinBudgetMegabytes, clamped.BudgetMegabytes);
        Assert.Equal(PlaybackGcOptions.DefaultRenewAtBudgetPercent, clamped.RenewAtBudgetPercent);
    }
    finally { File.Delete(path); }
}

static void SettingsRoundTripAGeneration()
{
    // The switcher replaced generations: a file from before it maps its generation to the matching release, then the current
    // engine runs its own (latest) timing. A chosen version round-trips.
    var path = SettingsTempPath();
    try
    {
        foreach (var (generation, version) in new[] { (PrecisionGeneration.Latest, PlaybackVersions.Current), (PrecisionGeneration.V2_0_2, "2.0.2"),
                     (PrecisionGeneration.V2_0, "2.0.1"), (PrecisionGeneration.V1_6, "1.6.0") })
        {
            File.WriteAllText(path, $"{{\"Generation\":\"{char.ToLowerInvariant(generation.ToString()[0]) + generation.ToString()[1..]}\",\"ZeroGapHoldMicroseconds\":7000}}");
            var migrated = RuntimePrecisionSettingsStore.Load(path);
            Assert.Equal(version, migrated.PlaybackVersion);
            Assert.Equal(PrecisionGeneration.Latest, migrated.Generation);
            Assert.Equal(7000L, migrated.ZeroGapHoldMicroseconds);
        }
        foreach (var version in PlaybackVersions.All)
        {
            RuntimePrecisionSettingsStore.Save(RuntimePrecisionSettings.Default with { PlaybackVersion = version.Id, ZeroGapHoldMicroseconds = 7000 }, path);
            var loaded = RuntimePrecisionSettingsStore.Load(path);
            Assert.Equal(version.Id, loaded.PlaybackVersion);
            Assert.True(ReferenceEquals(version, loaded.Version));
            Assert.Equal(7000L, (long)loaded.PressFloor.ZeroGapHold.TotalMicroseconds);
        }
        // An id this build does not know (saved by a newer one) falls back to the current engine, nothing else changes.
        File.WriteAllText(path, "{\"PlaybackVersion\":\"9.9.9\",\"Precision\":\"balanced\"}");
        var unknown = RuntimePrecisionSettingsStore.Load(path);
        Assert.Equal(PlaybackVersions.Current, unknown.PlaybackVersion);
        Assert.Equal(PrecisionMode.Balanced, unknown.Precision);
        File.WriteAllText(path, "{\"PlaybackVersion\":\"2.1.0\",\"ZeroGapHoldMicroseconds\":7000}");
        var upgraded = RuntimePrecisionSettingsStore.Load(path);
        Assert.Equal(PlaybackVersions.Current, upgraded.PlaybackVersion);
        Assert.Equal(7000L, upgraded.ZeroGapHoldMicroseconds);
        // 1.3.0 and 1.4.0 share one engine.
        Assert.True(ReferenceEquals(PlaybackVersions.Resolve("1.4.0"), PlaybackVersions.Resolve("1.3.0")));
    }
    finally { File.Delete(path); }
}

static void UnknownGenerationKeepsTheOtherSettings()
{
    // A newer build may save a generation this build does not know. Falling back to Default would silently drop the user's
    // core mask, hotkeys and everything else; only the generation may fall back, and to the latest.
    var path = SettingsTempPath();
    try
    {
        File.WriteAllText(path, "{\"Precision\":\"balanced\",\"AffinityMask\":\"0xF\",\"Generation\":\"v9_9\",\"ZeroGapHoldMicroseconds\":8000}");
        var loaded = RuntimePrecisionSettingsStore.Load(path);
        Assert.Equal(PrecisionGeneration.Latest, loaded.Generation);
        Assert.Equal(PrecisionMode.Balanced, loaded.Precision);
        Assert.Equal(8000L, loaded.ZeroGapHoldMicroseconds);
    }
    finally { File.Delete(path); }
}

static void PrecisionDialogOffersEveryGeneration()
{
    var code = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PlaybackVersionDialog.xaml.cs"));
    var precision = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PrecisionControlDialog.xaml"));
    var library = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    // The playback version has its own dialog (opened from 全局运行), listing the current and bundled legacy versions with notes;
    // 精度控制 no longer carries it.
    Assert.Contains("x:Name=\"PlaybackVersionButton\"", library);
    Assert.DoesNotContain("PrecisionGenerationBox", precision);
    Assert.Contains("foreach (var version in PlaybackVersions.All)", code);
    Assert.Contains("PlaybackVersion = Selected.Id", code);
    Assert.Contains("VersionList.SelectionChanged", code);
    // Notes split into one line per change, without the "x.y.z：" prefix.
    var changes = MacroStudio.Controls.PlaybackVersionDialog.Changes(PlaybackVersions.Resolve("2.0.2"));
    Assert.True(changes.Count >= 2 && !changes[0].StartsWith("2.0.2", StringComparison.Ordinal));
    Assert.Equal(PlaybackVersions.Current, PlaybackVersions.All[0].Id);
    Assert.True(PlaybackVersions.All[0].Folder is null);
    var ids = PlaybackVersions.All.Select(v => v.Id).ToArray();
    Assert.Equal("2.4.0,2.0.2,2.0.1,2.0.0,1.6.0,1.5.0,1.4.1,1.4.0,1.2.0", string.Join(",", ids));
    Assert.Equal(PlaybackVersions.Current, PlaybackVersions.Resolve("2.3.0").Id);
    Assert.Equal(PlaybackVersions.Current, PlaybackVersions.Resolve("2.2.2").Id);
    Assert.Equal(PlaybackVersions.Current, PlaybackVersions.Resolve("2.2.1").Id);
    Assert.Equal(PlaybackVersions.Current, PlaybackVersions.Resolve("2.2.0").Id);
    Assert.Equal(PlaybackVersions.Current, PlaybackVersions.Resolve("2.0.4").Id); // a 2.0.4 setting means the current engine
    foreach (var file in new[] { "Strings.resx", "Strings.zh-CN.resx", "Strings.zh-TW.resx" })
    {
        var resx = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", file));
        foreach (var version in PlaybackVersions.All) Assert.Contains($"name=\"{version.NotesKey}\"", resx);
    }
}

static void LegacySnapshotsAreTheReleasesSources()
{
    // Each project compiles its release's sources with the edits listed per snapshot. The snapshot script compares the
    // other files with the tag byte for byte.
    foreach (var version in PlaybackVersions.All.Where(v => v.Folder is not null))
    {
        var folder = Path.Combine("src", "legacy", version.Folder!);
        Assert.True(File.Exists(Path.Combine(folder, $"MacroHid.Legacy.{version.Folder}.csproj")));
        Assert.True(File.Exists(Path.Combine(folder, "Runtime", "MacroPlaybackExecutor.cs")));
        Assert.True(File.Exists(Path.Combine(folder, "Native", "NativePlayback.cpp")));
        var patched = Path.Combine(folder, "patched-files.txt");
        Assert.Contains("Runtime/ConditionMonitor.cs", File.ReadAllText(patched));
        if (new Version(version.Id) <= new Version(1, 6, 0))
        {
            var parser = File.ReadAllText(Path.Combine(folder, "Core", "McrxParser.cs"));
            var runner = File.ReadAllText(Path.Combine(folder, "Runtime", "ManagedMacroControlFlowRunner.cs"));
            Assert.Equal(1, parser.Split("External-card hook").Length - 1);
            Assert.Equal(2, runner.Split("External-card hook").Length - 1);
        }
    }
}

static void LegacyCardSupportFollowsEachRelease()
{
    // Cards each release parses itself, cards it can run through the current app, and cards it cannot run at all.
    var parallel = McrxParser.Parse("{\"version\":1,\"name\":\"p\",\"steps\":[{\"type\":\"parallel\",\"branches\":[{\"type\":\"parallel.branch\",\"name\":\"a\",\"steps\":[{\"type\":\"wait\",\"ms\":1}]},{\"type\":\"parallel.branch\",\"name\":\"b\",\"steps\":[]}]}]}");
    var types = LegacyMacroJson.StepTypes(parallel);
    Assert.True(types.Contains("parallel") && types.Contains("parallel.branch") && types.Contains("wait"));
    var weakNet = McrxParser.Parse("{\"version\":1,\"name\":\"n\",\"steps\":[{\"type\":\"repeat\",\"count\":2,\"steps\":[{\"type\":\"weak.net\",\"action\":\"stop\"}]}]}");
    Assert.True(LegacyMacroJson.StepTypes(weakNet).Contains("weak.net"));
    Assert.True(MacroHid.LegacyContract.LegacyExternalCards.EffectTypes.Contains("weak.net") && !MacroHid.LegacyContract.LegacyExternalCards.EffectTypes.Contains("parallel"));
    Assert.True(!MacroHid.LegacyContract.LegacyExternalCards.EffectTypes.Contains("key.tap") && !MacroHid.LegacyContract.LegacyExternalCards.EffectTypes.Contains("text.when"));
}

static void LegacyEnginesRunThroughTheCurrentController()
{
    // The selected release's own controller decides start/stop/hold; the current controller only forwards and reports.
    var controller = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackController.cs"));
    var scheduling = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.Scheduling.cs"));
    var main = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var app = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "App.xaml.cs"));
    Assert.Contains("if (executor is LegacyPreparedExecutor prepared) legacy = new LegacyRoute(prepared);", controller);
    Assert.Contains("route.Controller.TriggerPressedAsync()", controller);
    Assert.Contains("route.Controller.TriggerReleased()", controller);
    Assert.Contains("PlaybackEngineHost.Prepare(new SendInputMacroSink(), candidate.Document", scheduling);
    Assert.Contains("+ version.Id", scheduling);
    Assert.Contains("PlaybackEngineHost.Prepare(new SendInputMacroSink(), document", scheduling);
    Assert.Contains("StartDirectPlaybackAsync(document, id, resolver: null, options", main);
    Assert.Contains("PlaybackEngineHost.Activate(runtimePrecision)", app);
    Assert.Contains("PlaybackEngineHost.Shutdown()", app);
    Assert.DoesNotContain("NativePlaybackWarmup.", main);
}

static void PrecisionGenerationIsWiredEndToEnd()
{
    string Read(params string[] parts) => File.ReadAllText(Path.Combine(parts));
    var executor = Read("src", "shared", "MacroHid.Runtime", "MacroPlaybackExecutor.cs");
    var engine = Read("src", "shared", "MacroHid.Runtime", "NativePlaybackEngine.cs");
    var warmup = Read("src", "shared", "MacroHid.Runtime", "NativePlaybackWarmup.cs");
    var monitor = Read("src", "shared", "MacroHid.Runtime", "ConditionMonitor.cs");
    var mainWindow = Read("src", "ui", "MacroStudio", "MainWindow.xaml.cs");
    var app = Read("src", "ui", "MacroStudio", "App.xaml.cs");
    var interop = Read("src", "shared", "MacroHid.Runtime", "NativePlaybackInterop.cs");
    var header = Read("src", "native", "MacroHid.NativePlayback", "NativePlayback.h");
    var scheduler = Read("src", "native", "MacroHid.NativePlayback", "SharedPlaybackScheduler.inl");

    // Settings -> run options -> every native entry the executor and the condition monitor use.
    Assert.Contains("PressFloor = runtimePrecisionSettings.PressFloor", mainWindow);
    Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(executor, "generation: options\\.PressFloor\\.Generation").Count);
    Assert.Contains("generation: pressFloor.Generation", executor);
    Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(monitor, "generation: pressFloor\\.Generation").Count);
    Assert.Contains("PrepareForPrecision(options.Precision, options.AffinityMask, options.PressFloor.Generation)", executor);
    // Every precision warm-up passes the generation, so the engine that is prepared is the engine that runs.
    Assert.Contains("settings.Generation", EngineHostSource()); // the engine host warms the current engine with it
    Assert.Equal(0, System.Text.RegularExpressions.Regex.Matches(mainWindow, "QueueWarmUpForPrecision\\(runtimePrecisionSettings\\.Precision, \"\"\\)").Count);
    Assert.Contains("Generation = (uint)Generation", warmup);
    // The managed and native option structs carry the same trailing field, and the engine picks the legacy path from it.
    Assert.Contains("public uint Generation;", interop);
    Assert.Contains("uint32_t generation;", header);
    Assert.Contains("Generation = (uint)generation", engine);
    Assert.Contains("UsesLegacyNativeEngine(generation)", engine);
    Assert.Contains("options->generation == 2", scheduler);
}

static void PrecisionGenerationStringsExistInEveryLanguage()
{
    var keys = new[] { "PrecisionGeneration", "PrecisionGenerationLatest", "PrecisionGenerationV202", "PrecisionGenerationV20", "PrecisionGenerationV16", "PrecisionGenerationHelp",
                       "PrecisionGenerationDescLatest", "PrecisionGenerationDesc202", "PrecisionGenerationDesc20", "PrecisionGenerationDesc16" };
    foreach (var file in new[] { "Strings.resx", "Strings.zh-CN.resx", "Strings.zh-TW.resx" })
    {
        var xml = System.Xml.Linq.XDocument.Load(Path.Combine("src", "ui", "MacroStudio", "Resources", file));
        var names = xml.Descendants("data").ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? "");
        foreach (var key in keys)
        {
            Assert.True(names.TryGetValue(key, out var value) && value.Trim().Length > 0);
        }
    }
}

static List<(long Due, string What)> CompileDuesFor(string json, PrecisionGeneration generation)
{
    var floor = InputPressFloor.Factory with { Generation = generation };
    var actions = InputActionCompiler.Compile(McrxParser.Parse(json), startTick: 0, qpcFrequency: 1_000_000, pressFloor: floor);
    return actions.Select(a => (a.DueTick, a.Action switch
    {
        KeyInputAction k => $"{k.Key}.{k.Kind}",
        MouseButtonInputAction m => $"{m.Button}.{m.Kind}",
        _ => a.Action.GetType().Name
    })).ToList();
}

const string ClickWaitClick = "{\"steps\":[{\"type\":\"key.down\",\"key\":\"A\"},{\"type\":\"key.up\",\"key\":\"A\"},{\"type\":\"wait\",\"ms\":50},{\"type\":\"key.down\",\"key\":\"A\"},{\"type\":\"key.up\",\"key\":\"A\"}]}";

static void EarlierGenerationsKeepTheOldPressFloorTimeline()
{
    // Latest: the second press stays at the written 50 ms (only the first release is delayed by the 10 ms floor).
    var latest = CompileDuesFor(ClickWaitClick, PrecisionGeneration.Latest);
    Assert.Equal(0L, latest[0].Due); Assert.Equal(10_000L, latest[1].Due); Assert.Equal(50_000L, latest[2].Due); Assert.Equal(60_000L, latest[3].Due);
    // Earlier generations: the floor moved the whole timeline, so the wait counted from the delayed release: 10 + 50 = 60 ms.
    // 2.0.2 shipped the timeline fix: the same times as the latest.
    var shipped = CompileDuesFor(ClickWaitClick, PrecisionGeneration.V2_0_2);
    Assert.Equal(50_000L, shipped[2].Due); Assert.Equal(60_000L, shipped[3].Due);
    foreach (var generation in new[] { PrecisionGeneration.V2_0, PrecisionGeneration.V1_6 })
    {
        var old = CompileDuesFor(ClickWaitClick, generation);
        Assert.Equal(0L, old[0].Due); Assert.Equal(10_000L, old[1].Due);
        Assert.Equal(60_000L, old[2].Due);
        Assert.Equal(70_000L, old[3].Due);
    }
}

static void EarlierGenerationsStillHonourTheHoldFloor()
{
    // Whatever the generation, a press and its release are never closer than the floor.
    foreach (var generation in Enum.GetValues<PrecisionGeneration>())
    {
        var a = CompileDuesFor("{\"steps\":[{\"type\":\"key.down\",\"key\":\"A\"},{\"type\":\"key.up\",\"key\":\"A\"}]}", generation);
        Assert.True(a[1].Due - a[0].Due >= 10_000L);
    }
}

static void PressFloorKeepsEachKeysOwnOrder()
{
    // The same key pressed again before its delayed release would be an out-of-order press: it waits for that release.
    var a = CompileDues("{\"steps\":[{\"type\":\"key.down\",\"key\":\"A\"},{\"type\":\"key.up\",\"key\":\"A\"},{\"type\":\"key.down\",\"key\":\"A\"},{\"type\":\"key.up\",\"key\":\"A\"}]}");
    Assert.Equal(10_000L, a[1].Due);
    Assert.Equal(10_000L, a[2].Due); // second press not before the first release
    Assert.Equal(20_000L, a[3].Due);
}

static void PressFloorTotalDoesNotGrowWithTrailingWait()
{
    // down, up, wait 40: the written total is 40 ms; the delayed release (10 ms) sits inside it.
    var plan = CompiledPlaybackPlan.Create(McrxParser.Parse("{\"steps\":[{\"type\":\"key.down\",\"key\":\"A\"},{\"type\":\"key.up\",\"key\":\"A\"},{\"type\":\"wait\",\"ms\":40}]}"), 1_000_000);
    Assert.Equal(40_000L, plan.DurationTicks);
}
static void CompiledPlaybackPlanPreservesTrailingStepDuration()
{
    const long frequency = 1_000_000;
    var document = new MacroDocument(
        1,
        "duration",
        [
            new MouseMoveStep(MouseMoveMode.Relative, 500, 0, TimeSpan.FromMilliseconds(200))
        ]);

    var plan = CompiledPlaybackPlan.Create(document, frequency);

    Assert.Equal(200_000, plan.DurationTicks);
    Assert.True(plan.Batches.Count > 1);
    Assert.Equal(0, plan.Batches[0].DueTick);
    Assert.True(plan.Batches[^1].DueTick < plan.DurationTicks);
    var moved = 0;
    foreach (var batch in plan.Batches)
    {
        moved += Assert.IsType<MouseMoveInputAction>(batch.PreparedBatch.Actions[0]).X;
    }

    Assert.Equal(500, moved);
}

static void RelativeMouseMovesSpreadAcrossTheirDuration()
{
    const long frequency = 1_000_000;
    var smooth = InputActionCompiler.Compile(
        new MacroDocument(1, "smooth", [new MouseMoveStep(MouseMoveMode.Relative, 100, -50, TimeSpan.FromMilliseconds(40))]),
        0,
        frequency);
    Assert.True(smooth.Count > 1);
    Assert.Equal(100, smooth.Sum(action => ((MouseMoveInputAction)action.Action).X));
    Assert.Equal(-50, smooth.Sum(action => ((MouseMoveInputAction)action.Action).Y));
    Assert.Equal(0, smooth[0].DueTick);
    Assert.True(smooth[^1].DueTick > 0);
    Assert.True(smooth[^1].DueTick < 40_000);

    var flick = InputActionCompiler.Compile(
        new MacroDocument(1, "flick", [new MouseMoveStep(MouseMoveMode.Relative, 100, 0, TimeSpan.Zero)]),
        0,
        frequency);
    Assert.True(flick.Count >= 1);
    Assert.Equal(100, flick.Sum(action => ((MouseMoveInputAction)action.Action).X));

    var longDrag = MouseMoveSmoothing.Split(MouseMoveMode.Relative, 2400, 0, TimeSpan.Zero);
    Assert.Equal(8, longDrag.Count);
    Assert.Equal(2400, longDrag.Sum(slice => slice.X));

    var absolute = InputActionCompiler.Compile(
        new MacroDocument(1, "warp", [new MouseMoveStep(MouseMoveMode.Absolute, 10, 20, TimeSpan.FromMilliseconds(80))]),
        0,
        frequency);
    Assert.Single(absolute);
    Assert.Equal(new MouseMoveInputAction(MouseMoveMode.Absolute, 10, 20), absolute[0].Action);

    var slices = MouseMoveSmoothing.Split(MouseMoveMode.Relative, 500, 0, TimeSpan.FromMilliseconds(200));
    var early = 0;
    var late = 0;
    foreach (var slice in slices)
    {
        if (slice.Offset < TimeSpan.FromMilliseconds(100))
        {
            early += slice.X;
        }
        else
        {
            late += slice.X;
        }
    }

    Assert.Equal(500, early + late);
    Assert.True(early > late);
    Assert.True(slices[0].X > slices[^1].X);
}

static void FastRelativeMouseMovesBoundInputBursts()
{
    const int x = 96_000;
    const int y = -47_000;
    const long frequency = 1_000_000;
    var instant = CompiledPlaybackPlan.Create(new MacroDocument(1, "instant",
        [new MouseMoveStep(MouseMoveMode.Relative, x, y, TimeSpan.Zero)]), frequency);
    Assert.Equal(0L, instant.DurationTicks);
    Assert.Equal(8, instant.Batches.Count);
    Assert.True(instant.Batches.All(batch => batch.DueTick == 0));
    Assert.Equal(8, instant.ExportNativeTimeline().Inputs.Length);

    var timed = CompiledPlaybackPlan.Create(new MacroDocument(1, "timed",
        [
            new MouseMoveStep(MouseMoveMode.Relative, x, y, TimeSpan.FromMilliseconds(40)),
            new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)
        ]), frequency);
    var moves = timed.Batches.Where(batch => batch.DueTick < 40_000).ToArray();
    var byTime = moves.GroupBy(batch => batch.DueTick).ToArray();
    Assert.True(byTime.Select(group => group.Key).SequenceEqual([0L, 8_000L, 16_000L, 24_000L, 32_000L]));
    Assert.True(byTime.All(group => group.Count() <= 4));
    Assert.Equal(40_000L, timed.DurationTicks);
    Assert.Equal(40_000L, timed.Batches[^1].DueTick);
    Assert.IsType<KeyInputAction>(timed.Batches[^1].PreparedBatch.Actions.Single());

    foreach (var batches in new[] { instant.Batches, moves })
    {
        var deltas = batches.Select(batch => Assert.IsType<MouseMoveInputAction>(batch.PreparedBatch.Actions.Single())).ToArray();
        Assert.Equal(x, deltas.Sum(move => move.X));
        Assert.Equal(y, deltas.Sum(move => move.Y));
    }

    var extreme = MouseMoveSmoothing.Split(MouseMoveMode.Relative, int.MinValue, int.MaxValue, TimeSpan.FromMilliseconds(40));
    Assert.True(extreme.Count <= 20);
    Assert.Equal((long)int.MinValue, extreme.Sum(slice => (long)slice.X));
    Assert.Equal((long)int.MaxValue, extreme.Sum(slice => (long)slice.Y));
}

static void SmoothRelativePathsPreserveTrajectory()
{
    const long frequency = 1_000_000;
    var move = new MouseMoveStep(MouseMoveMode.Relative, 6_400, 0, TimeSpan.FromMilliseconds(160)) { CurveOffset = 300 };
    var release = new KeyStep(KeyActionKind.Up, HidKey.A, HidModifier.None, TimeSpan.Zero);
    var document = new MacroDocument(1, "smooth path", [move, release]);
    var samples = MouseMoveSmoothing.Split(move);
    Assert.Equal(40, samples.Count);
    Assert.True(samples.All(slice => slice.PreservePath && slice.X >= 0));
    Assert.True(samples.Select(slice => slice.Offset).SequenceEqual(Enumerable.Range(1, 40).Select(i => TimeSpan.FromMilliseconds(i * 4))));
    Assert.True(samples[0].X < samples[19].X && samples[^1].X < samples[19].X);
    Assert.Equal(6_400, samples.Sum(slice => slice.X));
    Assert.Equal(0, samples.Sum(slice => slice.Y));
    Assert.Equal(300, samples.Take(20).Sum(slice => slice.Y));
    Assert.Equal(-300, MouseMoveSmoothing.Split(move with { CurveOffset = -300 }).Take(20).Sum(slice => slice.Y));
    Assert.True(MouseMoveSmoothing.Split(move with { CurveOffset = 0 }).All(slice => slice.Y == 0 && slice.PreservePath));
    Assert.True(MouseMoveSmoothing.Split(move with { CurveOffset = null }).All(slice => !slice.PreservePath));
    Assert.Equal(new MouseMoveSlice(MouseMoveMode.Absolute, move.X, move.Y, TimeSpan.Zero),
        MouseMoveSmoothing.Split(move with { Mode = MouseMoveMode.Absolute }).Single());
    var extreme = MouseMoveSmoothing.Split(move with { X = int.MaxValue, Y = int.MinValue, CurveOffset = int.MaxValue });
    Assert.Equal((long)int.MaxValue, extreme.Sum(slice => (long)slice.X));
    Assert.Equal((long)int.MinValue, extreme.Sum(slice => (long)slice.Y));

    Assert.Equal(move, Assert.IsType<MouseMoveStep>(McrxParser.Parse(McrxSerializer.Serialize(document)).Steps[0]));
    var straightDocument = document with { Steps = [move with { CurveOffset = 0 }] };
    Assert.Equal(0, Assert.IsType<MouseMoveStep>(McrxParser.Parse(McrxSerializer.Serialize(straightDocument)).Steps[0]).CurveOffset);
    var oldDocument = McrxParser.Parse("""{"steps":[{"type":"mouse.move","x":10,"durationMs":160}]}""");
    Assert.True(Assert.IsType<MouseMoveStep>(oldDocument.Steps[0]).CurveOffset is null);
    Assert.DoesNotContain("curveOffset", McrxSerializer.Serialize(oldDocument));

    var plan = CompiledPlaybackPlan.Create(document, frequency);
    var native = plan.ExportNativeTimeline();
    Assert.Equal(160_000L, plan.DurationTicks);
    Assert.Equal(plan.Batches[^1].DueTick, plan.Batches[^2].DueTick);
    Assert.IsType<MouseMoveInputAction>(plan.Batches[^2].PreparedBatch.Actions.Single());
    Assert.IsType<KeyInputAction>(plan.Batches[^1].PreparedBatch.Actions.Single());
    Assert.True(native.Inputs.Take(samples.Count).All(input => input.Union.Mouse.ExtraInfo.ToUInt32() == MouseCursorUnclip.PreservePathExtraInfo
        && !MouseCursorUnclip.RequiresRecenter(input)));
    var oldInput = PreparedInputBatch.FromActions([new MouseMoveInputAction(MouseMoveMode.Relative, 5, 0)]).NativeInputs.Single();
    Assert.True(MouseCursorUnclip.RequiresRecenter(oldInput));

    var clock = new FakeHighResolutionClock(frequency);
    var managed = new List<(long Tick, InputAction Action)>();
    var runner = new ManagedMacroControlFlowRunner(new RecordingMacroSink(action => managed.Add((clock.GetTimestamp(), action))),
        new ImmediatePlaybackDelayStrategy(clock), clock, null, null);
    uint sequence = 1;
    var submitted = 0;
    Assert.Equal(MacroControlFlowResult.Completed,
        runner.Run(document, 0, frequency, CancellationToken.None, false, ref sequence, ref submitted));
    Assert.True(managed.SequenceEqual(plan.Batches.Select(batch => (batch.DueTick, batch.PreparedBatch.Actions.Single()))));
}

static void PlaybackExecutorKeepsConditionsActiveUntilIterationEnd()
{
    var playbackCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackExecutor.cs"));

    Assert.Contains("WaitForIterationEndBeforeDeactivatingConditions", playbackCode);
    Assert.Contains("iterationStartTick + iterationDurationTicks", playbackCode);
    Assert.Contains("monitors.Count > 0", playbackCode);
}

static void PlaybackExecutorRunsConditionThenActionsDuringLongSingleStep()
{
    var sink = new RecordingInputSink();
    var document = new MacroDocument(
        1,
        "condition-runtime",
        PlaybackSettings.Default,
        [
            new MouseMoveStep(MouseMoveMode.Relative, 500, 0, TimeSpan.FromMilliseconds(80))
        ],
        [
            new ConditionalDirective(
                "condition-1",
                "条件 1",
                0,
                0,
                new PixelMatcher(ScreenRegion.FromSinglePixel(10, 10), new RgbColor(1, 2, 3), 10),
                [
                    new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero),
                    new KeyStep(KeyActionKind.Up, HidKey.A, HidModifier.None, TimeSpan.Zero)
                ],
                StartStepPath: [0],
                EndStepPath: [0])
        ]);
    var executor = new MacroPlaybackExecutor(
        sink,
        livePixelEvaluator: _ => true);

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, Count: 1, PixelEvaluationMode.Live, NoWait: false),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.Equal(PlaybackRunStatus.Completed, result.Status);
    Assert.True(sink.Actions.Any(action => action.Equals(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None))));
    Assert.True(sink.Actions.Any(action => action.Equals(new KeyInputAction(KeyActionKind.Up, HidKey.A, HidModifier.None))));
}

static void PlaybackExecutorWaitsForSlowConditionEvaluationStartedInsideWindow()
{
    var sink = new RecordingInputSink();
    var document = new MacroDocument(
        1,
        "slow-condition-runtime",
        PlaybackSettings.Default,
        [
            new MouseMoveStep(MouseMoveMode.Relative, 500, 0, TimeSpan.FromMilliseconds(40))
        ],
        [
            new ConditionalDirective(
                "condition-1",
                "条件 1",
                0,
                0,
                new PixelMatcher(ScreenRegion.FromSinglePixel(10, 10), new RgbColor(1, 2, 3), 10),
                [
                    new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero),
                    new KeyStep(KeyActionKind.Up, HidKey.A, HidModifier.None, TimeSpan.Zero)
                ],
                StartStepPath: [0],
                EndStepPath: [0])
        ]);
    var evaluatorEntered = new ManualResetEventSlim(false);
    var executor = new MacroPlaybackExecutor(
        sink,
        livePixelEvaluator: _ =>
        {
            evaluatorEntered.Set();
            Thread.Sleep(80);
            return true;
        });

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, Count: 1, PixelEvaluationMode.Live, NoWait: false),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.True(evaluatorEntered.IsSet);
    Assert.Equal(PlaybackRunStatus.Completed, result.Status);
    Assert.True(sink.Actions.Any(action => action.Equals(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None))));
    Assert.True(sink.Actions.Any(action => action.Equals(new KeyInputAction(KeyActionKind.Up, HidKey.A, HidModifier.None))));
}

static void PlaybackExecutorLetsTriggeredConditionActionsFinishAfterWindow()
{
    var sink = new RecordingInputSink();
    var document = new MacroDocument(
        1,
        "condition-finish",
        PlaybackSettings.Default,
        [
            new MouseMoveStep(MouseMoveMode.Relative, 500, 0, TimeSpan.FromMilliseconds(15))
        ],
        [
            new ConditionalDirective(
                "condition-1",
                "条件 1",
                0,
                0,
                new PixelMatcher(ScreenRegion.FromSinglePixel(10, 10), new RgbColor(1, 2, 3), 10),
                [
                    new WaitStep(TimeSpan.FromMilliseconds(35)),
                    new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)
                ],
                StartStepPath: [0],
                EndStepPath: [0])
        ]);
    var executor = new MacroPlaybackExecutor(
        sink,
        livePixelEvaluator: _ => true);

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, Count: 1, PixelEvaluationMode.Live, NoWait: false),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.Equal(PlaybackRunStatus.Completed, result.Status);
    Assert.True(sink.Actions.Any(action => action.Equals(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None))));
}

static void InputActionCompilerExpandsHoldActions()
{
    var document = new MacroDocument(
        Version: 1,
        Name: "reports",
        Steps:
        [
            new KeyStep(KeyActionKind.Tap, HidKey.A, HidModifier.LeftCtrl, TimeSpan.FromMilliseconds(2)),
            new MouseButtonStep(MouseButton.Left, ButtonActionKind.Click, TimeSpan.FromMilliseconds(3)),
            new ConsumerStep(ConsumerControl.VolumeUp, ButtonActionKind.Click, TimeSpan.FromMilliseconds(4))
        ]);

    var actions = InputActionCompiler.Compile(document, startTick: 10_000, qpcFrequency: 1_000_000);

    Assert.Equal(6, actions.Count);
    Assert.Equal(10_000, actions[0].DueTick);
    Assert.Equal(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.LeftCtrl), actions[0].Action);
    Assert.Equal(40_000, actions[1].DueTick);
    Assert.Equal(new KeyInputAction(KeyActionKind.Up, HidKey.A, HidModifier.LeftCtrl), actions[1].Action);
    Assert.Equal(40_000, actions[2].DueTick);
    Assert.Equal(new MouseButtonInputAction(MouseButton.Left, ButtonActionKind.Down), actions[2].Action);
    Assert.Equal(43_000, actions[3].DueTick);
    Assert.Equal(new MouseButtonInputAction(MouseButton.Left, ButtonActionKind.Up), actions[3].Action);
    Assert.Equal(43_000, actions[4].DueTick);
    Assert.Equal(new ConsumerInputAction(ConsumerControl.VolumeUp, ButtonActionKind.Down), actions[4].Action);
    Assert.Equal(47_000, actions[5].DueTick);
    Assert.Equal(new ConsumerInputAction(ConsumerControl.VolumeUp, ButtonActionKind.Up), actions[5].Action);
}

static void InputActionCompilerKeepsHoldGapForZeroDelayKeyDownAndUp()
{
    const long frequency = 1_000_000;
    var document = new MacroDocument(
        1,
        "zero-delay-key",
        [
            new KeyStep(KeyActionKind.Down, HidKey.W, HidModifier.None, TimeSpan.Zero),
            new KeyStep(KeyActionKind.Up, HidKey.W, HidModifier.None, TimeSpan.Zero)
        ]);

    var actions = InputActionCompiler.Compile(document, startTick: 0, qpcFrequency: frequency);

    Assert.Equal(2, actions.Count);
    Assert.Equal(new KeyInputAction(KeyActionKind.Down, HidKey.W, HidModifier.None), actions[0].Action);
    Assert.Equal(new KeyInputAction(KeyActionKind.Up, HidKey.W, HidModifier.None), actions[1].Action);
    Assert.Equal(0, actions[0].DueTick);
    Assert.Equal(10_000, actions[1].DueTick);
}

static void InputActionCompilerAppliesKeyDownHoldBeforeMatchingKeyUp()
{
    const long frequency = 1_000_000;
    var document = new MacroDocument(
        1,
        "held-key",
        [
            new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.FromMilliseconds(5)),
            new KeyStep(KeyActionKind.Up, HidKey.A, HidModifier.None, TimeSpan.Zero)
        ]);

    var actions = InputActionCompiler.Compile(document, startTick: 0, qpcFrequency: frequency);

    Assert.Equal(2, actions.Count);
    Assert.Equal(0, actions[0].DueTick);
    Assert.Equal(5_000, actions[1].DueTick);
}

static void InputActionCompilerKeepsSimultaneousDistinctKeyDownsOnTheSameTick()
{
    const long frequency = 1_000_000;
    var document = new MacroDocument(
        1,
        "chord",
        [
            new KeyStep(KeyActionKind.Down, HidKey.LeftControl, HidModifier.None, TimeSpan.Zero),
            new KeyStep(KeyActionKind.Down, HidKey.C, HidModifier.None, TimeSpan.Zero),
            new KeyStep(KeyActionKind.Up, HidKey.C, HidModifier.None, TimeSpan.Zero),
            new KeyStep(KeyActionKind.Up, HidKey.LeftControl, HidModifier.None, TimeSpan.Zero)
        ]);

    var actions = InputActionCompiler.Compile(document, startTick: 0, qpcFrequency: frequency);

    Assert.Equal(4, actions.Count);
    Assert.Equal(0, actions[0].DueTick);
    Assert.Equal(0, actions[1].DueTick);
    Assert.Equal(30_000, actions[2].DueTick);
    Assert.Equal(30_000, actions[3].DueTick);
}

static void ModifierChordHoldKeepsShortCopyShortcutDownAndPreservesLongerHolds()
{
    const long frequency = 1_000_000;
    var shortChord = InputActionCompiler.Compile(
        new MacroDocument(1, "copy", [new KeyStep(KeyActionKind.Tap, HidKey.C, HidModifier.LeftCtrl, TimeSpan.FromMilliseconds(5))]),
        startTick: 0,
        qpcFrequency: frequency);
    Assert.Equal(0, shortChord[0].DueTick);
    Assert.Equal(30_000, shortChord[1].DueTick);

    var longChord = InputActionCompiler.Compile(
        new MacroDocument(1, "copy-held", [new KeyStep(KeyActionKind.Tap, HidKey.C, HidModifier.LeftCtrl, TimeSpan.FromMilliseconds(80))]),
        startTick: 0,
        qpcFrequency: frequency);
    Assert.Equal(80_000, longChord[1].DueTick);

    var plain = InputActionCompiler.Compile(
        new MacroDocument(1, "plain", [new KeyStep(KeyActionKind.Tap, HidKey.C, HidModifier.None, TimeSpan.FromMilliseconds(5))]),
        startTick: 0,
        qpcFrequency: frequency);
    Assert.Equal(5_000, plain[1].DueTick);

    var clock = new ModifierChordClock();
    var down = new KeyInputAction(KeyActionKind.Down, HidKey.C, HidModifier.LeftCtrl);
    var up = new KeyInputAction(KeyActionKind.Up, HidKey.C, HidModifier.LeftCtrl);
    clock.NoteSent([down], actualTick: 1_000);
    Assert.Equal(31_000, clock.AdjustDueTick([up], dueTick: 1_000, holdTicks: 30_000));
    Assert.True(ModifierChordClock.TrySplit([down, up], out var splitAt));
    Assert.Equal(1, splitAt);
}

static void StandaloneModifierTapsKeepRecordedDelay()
{
    const long frequency = 1_000_000;
    const long chordFloor = 30_000;
    var floor = InputPressFloor.FromMicroseconds(10_000, chordFloor);
    foreach (var modifier in new[]
    {
        HidKey.LeftShift, HidKey.RightShift, HidKey.LeftControl, HidKey.RightControl,
        HidKey.LeftAlt, HidKey.RightAlt, HidKey.LeftGui, HidKey.RightGui
    })
    {
        var document = new MacroDocument(1, "standalone-modifier",
        [
            new MouseButtonStep(MouseButton.Left, ButtonActionKind.Down, TimeSpan.Zero),
            new WaitStep(TimeSpan.FromMilliseconds(1)),
            new KeyStep(KeyActionKind.Down, modifier, HidModifier.None, TimeSpan.Zero),
            new WaitStep(TimeSpan.FromMilliseconds(5)),
            new KeyStep(KeyActionKind.Up, modifier, HidModifier.None, TimeSpan.Zero),
            new WaitStep(TimeSpan.FromMilliseconds(9)),
            new MouseButtonStep(MouseButton.Left, ButtonActionKind.Up, TimeSpan.Zero),
            new WaitStep(TimeSpan.FromMilliseconds(3))
        ]);
        long[] expected = [0, 1_000, 6_000, 15_000];
        var plan = CompiledPlaybackPlan.Create(document, frequency, pressFloor: floor);
        Assert.True(plan.Batches.Select(batch => batch.DueTick).SequenceEqual(expected));
        Assert.Equal(18_000L, plan.DurationTicks);

        var clock = new FakeHighResolutionClock(frequency);
        var reached = new List<long>();
        var runner = new ManagedMacroControlFlowRunner(new RecordingMacroSink(_ => reached.Add(clock.GetTimestamp())),
            new ImmediatePlaybackDelayStrategy(clock), clock, null, null, pressFloor: floor);
        uint sequence = 1;
        var submitted = 0;
        Assert.Equal(MacroControlFlowResult.Completed,
            runner.Run(document, 0, frequency, CancellationToken.None, false, ref sequence, ref submitted));
        Assert.True(reached.SequenceEqual(expected));
        Assert.Equal(18_000L, clock.GetTimestamp());

        var zeroGap = InputActionCompiler.Compile(new MacroDocument(1, "zero-gap-modifier",
        [
            new KeyStep(KeyActionKind.Down, modifier, HidModifier.None, TimeSpan.Zero),
            new KeyStep(KeyActionKind.Up, modifier, HidModifier.None, TimeSpan.Zero)
        ]), 0, frequency, pressFloor: floor);
        Assert.Equal(10_000L, zeroGap[1].DueTick);
    }

    var mouseChord = InputActionCompiler.Compile(new MacroDocument(1, "modifier-mouse-chord",
    [
        new KeyStep(KeyActionKind.Down, HidKey.LeftShift, HidModifier.None, TimeSpan.Zero),
        new WaitStep(TimeSpan.FromMilliseconds(1)),
        new MouseButtonStep(MouseButton.Left, ButtonActionKind.Down, TimeSpan.Zero),
        new WaitStep(TimeSpan.FromMilliseconds(5)),
        new MouseButtonStep(MouseButton.Left, ButtonActionKind.Up, TimeSpan.Zero),
        new KeyStep(KeyActionKind.Up, HidKey.LeftShift, HidModifier.None, TimeSpan.Zero)
    ]), 0, frequency, pressFloor: floor);
    Assert.Equal(31_000L, mouseChord[2].DueTick);
    Assert.Equal(31_000L, mouseChord[3].DueTick);
}

static void ModifierChordClockWaitsForPartnerPress()
{
    var clock = new ModifierChordClock();
    var shiftDown = new KeyInputAction(KeyActionKind.Down, HidKey.LeftShift, HidModifier.None);
    var shiftUp = new KeyInputAction(KeyActionKind.Up, HidKey.LeftShift, HidModifier.None);
    var keyDown = new KeyInputAction(KeyActionKind.Down, HidKey.C, HidModifier.None);
    var keyUp = new KeyInputAction(KeyActionKind.Up, HidKey.C, HidModifier.None);
    var mouseDown = new MouseButtonInputAction(MouseButton.Left, ButtonActionKind.Down);
    var mouseUp = new MouseButtonInputAction(MouseButton.Left, ButtonActionKind.Up);

    clock.NoteSent([mouseDown, shiftDown], actualTick: 1_000);
    Assert.Equal(6_000L, clock.AdjustDueTick([shiftUp], dueTick: 6_000, holdTicks: 30_000));
    Assert.False(ModifierChordClock.TrySplit([shiftDown, shiftUp], out _));
    clock.NoteSent([shiftUp, keyDown], actualTick: 6_000);
    Assert.Equal(7_000L, clock.AdjustDueTick([keyUp], dueTick: 7_000, holdTicks: 30_000));
    clock.NoteSent([keyUp, mouseUp], actualTick: 7_000);

    clock.NoteSent([shiftDown], actualTick: 10_000);
    clock.NoteSent([keyDown], actualTick: 12_000);
    Assert.Equal(42_000L, clock.AdjustDueTick([keyUp, shiftUp], dueTick: 15_000, holdTicks: 30_000));
    clock.NoteSent([keyUp, shiftUp], actualTick: 42_000);
    Assert.True(ModifierChordClock.TrySplit([shiftDown, keyDown, keyUp, shiftUp], out var splitAt));
    Assert.Equal(2, splitAt);

    clock.NoteSent([shiftDown, mouseDown], actualTick: 50_000);
    Assert.Equal(80_000L, clock.AdjustDueTick([mouseUp, shiftUp], dueTick: 55_000, holdTicks: 30_000));
}

static void InputActionCompilerUsesConfiguredPressFloors()
{
    const long frequency = 1_000_000;
    var zeroFloor = new InputPressFloor(TimeSpan.Zero, TimeSpan.FromMilliseconds(30));
    var zeroGap = InputActionCompiler.Compile(
        new MacroDocument(1, "zero-floor",
        [
            new KeyStep(KeyActionKind.Down, HidKey.W, HidModifier.None, TimeSpan.Zero),
            new KeyStep(KeyActionKind.Up, HidKey.W, HidModifier.None, TimeSpan.Zero)
        ]),
        startTick: 0,
        qpcFrequency: frequency,
        pressFloor: zeroFloor);
    Assert.Equal(0, zeroGap[0].DueTick);
    Assert.Equal(0, zeroGap[1].DueTick);

    var twoMicroseconds = new InputPressFloor(TimeSpan.FromTicks(20), TimeSpan.FromMilliseconds(30));
    var shortGap = InputActionCompiler.Compile(
        new MacroDocument(1, "two-us",
        [
            new KeyStep(KeyActionKind.Down, HidKey.W, HidModifier.None, TimeSpan.Zero),
            new KeyStep(KeyActionKind.Up, HidKey.W, HidModifier.None, TimeSpan.Zero)
        ]),
        startTick: 0,
        qpcFrequency: frequency,
        pressFloor: twoMicroseconds);
    Assert.Equal(2, shortGap[1].DueTick);

    var chordFloor = new InputPressFloor(TimeSpan.FromMilliseconds(10), TimeSpan.FromTicks(15_000));
    var shortChord = InputActionCompiler.Compile(
        new MacroDocument(1, "chord-floor", [new KeyStep(KeyActionKind.Tap, HidKey.C, HidModifier.LeftCtrl, TimeSpan.Zero)]),
        startTick: 0,
        qpcFrequency: frequency,
        pressFloor: chordFloor);
    Assert.Equal(1_500, shortChord[1].DueTick);

    var explicitWait = InputActionCompiler.Compile(
        new MacroDocument(1, "explicit",
        [
            new KeyStep(KeyActionKind.Down, HidKey.W, HidModifier.None, TimeSpan.Zero),
            new WaitStep(TimeSpan.FromMilliseconds(5)),
            new KeyStep(KeyActionKind.Up, HidKey.W, HidModifier.None, TimeSpan.Zero)
        ]),
        startTick: 0,
        qpcFrequency: frequency,
        pressFloor: new InputPressFloor(TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(30)));
    Assert.Equal(5_000, explicitWait[1].DueTick);
}

static void CompiledPlaybackPlanDoesNotBatchZeroDelayKeyDownAndUp()
{
    const long frequency = 1_000_000;
    var document = new MacroDocument(
        1,
        "zero-delay-batch",
        [
            new KeyStep(KeyActionKind.Down, HidKey.W, HidModifier.None, TimeSpan.Zero),
            new KeyStep(KeyActionKind.Up, HidKey.W, HidModifier.None, TimeSpan.Zero)
        ]);

    var plan = CompiledPlaybackPlan.Create(document, frequency);

    Assert.Equal(2, plan.Batches.Count);
    Assert.Equal(0, plan.Batches[0].DueTick);
    Assert.True(plan.Batches[1].DueTick > plan.Batches[0].DueTick);
    Assert.Equal(new KeyInputAction(KeyActionKind.Down, HidKey.W, HidModifier.None), plan.Batches[0].PreparedBatch.Actions[0]);
    Assert.Equal(new KeyInputAction(KeyActionKind.Up, HidKey.W, HidModifier.None), plan.Batches[1].PreparedBatch.Actions[0]);
}

static void InputActionCompilerEmitsTextActions()
{
    var document = new MacroDocument(
        Version: 1,
        Name: "text",
        Steps:
        [
            new TextStep("Hi")
        ]);

    var actions = InputActionCompiler.Compile(document, startTick: 500, qpcFrequency: 1_000_000);

    Assert.Equal(1, actions.Count);
    Assert.Equal(500, actions[0].DueTick);
    Assert.Equal(new TextInputAction("Hi"), actions[0].Action);
}

static void InputActionCompilerExpandsMacroCallsAndPixelWindows()
{
    var target = new MacroDocument(
        1,
        "burst",
        [
            new KeyStep(KeyActionKind.Tap, HidKey.B, HidModifier.None, TimeSpan.FromMilliseconds(1))
        ]);
    var condition = new PixelCondition(
        new PixelCoordinate(CoordinateScope.Screen, 10, 20),
        new RgbColor(255, 0, 0),
        4);
    var document = new MacroDocument(
        1,
        "flow",
        [
            new MacroCallStep("burst"),
            new PixelWhenStep(
                condition,
                [new MouseButtonStep(MouseButton.Left, ButtonActionKind.Click, TimeSpan.FromMilliseconds(1))],
                WindowStart: TimeSpan.FromMilliseconds(3),
                WindowEnd: TimeSpan.FromMilliseconds(5),
                PollInterval: TimeSpan.FromMilliseconds(1))
        ]);

    var actions = InputActionCompiler.Compile(
        document,
        startTick: 100,
        qpcFrequency: 1_000,
        pixelEvaluator: _ => true,
        macroResolver: name => name == "burst" ? target : null);

    Assert.Equal(4, actions.Count);
    Assert.Equal(100, actions[0].DueTick);
    Assert.Equal(new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None), actions[0].Action);
    Assert.Equal(101, actions[1].DueTick);
    Assert.Equal(new KeyInputAction(KeyActionKind.Up, HidKey.B, HidModifier.None), actions[1].Action);
    Assert.Equal(103, actions[2].DueTick);
    Assert.Equal(new MouseButtonInputAction(MouseButton.Left, ButtonActionKind.Down), actions[2].Action);
    Assert.Equal(104, actions[3].DueTick);
    Assert.Equal(new MouseButtonInputAction(MouseButton.Left, ButtonActionKind.Up), actions[3].Action);
}

static void InputActionCompilerEvaluatesPixelBranches()
{
    var condition = new PixelCondition(
        new PixelCoordinate(CoordinateScope.Screen, x: 5, y: 6),
        new RgbColor(1, 2, 3),
        tolerance: 0);
    var document = new MacroDocument(
        Version: 1,
        Name: "pixel",
        Steps:
        [
            new PixelWhenStep(condition,
            [
                new KeyStep(KeyActionKind.Down, HidKey.Enter, HidModifier.None, TimeSpan.Zero)
            ])
        ]);

    var falseActions = InputActionCompiler.Compile(document, 0, 1_000_000, _ => false);
    var trueActions = InputActionCompiler.Compile(document, 0, 1_000_000, _ => true);

    Assert.Equal(0, falseActions.Count);
    Assert.Equal(1, trueActions.Count);
    Assert.Equal(new KeyInputAction(KeyActionKind.Down, HidKey.Enter, HidModifier.None), trueActions[0].Action);
}

static void SampleBaselineMacroRemainsParseable()
{
    var json = File.ReadAllText(Path.Combine("samples", "baseline.mcrx"));
    var document = McrxParser.Parse(json);
    var scheduled = MacroScheduler.Compile(document, startTick: 0, qpcFrequency: 1_000_000);

    Assert.Equal("baseline", document.Name);
    Assert.Equal(7, scheduled.Count);
}

static void InputActionCompilerSamplesRandomWaitsForEachCompilation()
{
    var document = new MacroDocument(
        1,
        "random-delay",
        PlaybackSettings.Default,
        [
            new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero),
            new WaitStep(TimeSpan.FromMilliseconds(2), TimeSpan.FromMilliseconds(5)),
            new KeyStep(KeyActionKind.Up, HidKey.A, HidModifier.None, TimeSpan.Zero)
        ]);

    var first = InputActionCompiler.Compile(
        document,
        startTick: 0,
        qpcFrequency: 1_000,
        waitDurationSampler: wait => wait.MinDuration + TimeSpan.FromMilliseconds(1));
    var second = InputActionCompiler.Compile(
        document,
        startTick: 0,
        qpcFrequency: 1_000,
        waitDurationSampler: wait => wait.MaxDuration ?? wait.Duration);

    Assert.Equal(2, first.Count);
    Assert.Equal(2, second.Count);
    Assert.Equal(3, first[1].DueTick);
    Assert.Equal(5, second[1].DueTick);
}

static void McrxParserCoversWheelAndConsumerSteps()
{
    const string json = """
    {
      "version": 1,
      "name": "extended-input",
      "steps": [
        { "type": "mouse.wheel", "vertical": -1, "horizontal": 2 },
        { "type": "consumer.tap", "control": "VolumeUp" }
      ]
    }
    """;

    var document = McrxParser.Parse(json);

    Assert.Equal(3, document.Steps.Count);
    var wheel = Assert.IsType<MouseWheelStep>(document.Steps[0]);
    Assert.Equal(-1, wheel.Vertical);
    Assert.Equal(2, wheel.Horizontal);

    var consumer = Assert.IsType<ConsumerStep>(document.Steps[1]);
    Assert.Equal(ConsumerControl.VolumeUp, consumer.Control);
    Assert.Equal(ButtonActionKind.Down, consumer.Kind);
    Assert.Equal(ButtonActionKind.Up, Assert.IsType<ConsumerStep>(document.Steps[2]).Kind);

    var actions = InputActionCompiler.Compile(document, 0, 1_000_000);
    Assert.Equal(new MouseWheelInputAction(-1, 2, MouseButton.None), actions[0].Action);
    Assert.Equal(new ConsumerInputAction(ConsumerControl.VolumeUp, ButtonActionKind.Down), actions[1].Action);
    Assert.Equal(new ConsumerInputAction(ConsumerControl.VolumeUp, ButtonActionKind.Up), actions[2].Action);
}

static void McrxParserCoversKeyTextSteps()
{
    const string json = """
    {
      "version": 1,
      "name": "text-input",
      "steps": [
        { "type": "key.text", "text": "Hello 世界" }
      ]
    }
    """;

    var document = McrxParser.Parse(json);

    var text = Assert.IsType<TextStep>(document.Steps[0]);
    Assert.Equal("Hello 世界", text.Text);
}

static void McrxParserCoversMouseButtonCoordinates()
{
    const string json = """
    {
      "version": 1,
      "name": "mouse-coordinate",
      "steps": [
        { "type": "mouse.down", "button": "Left", "mode": "absolute", "x": 320, "y": 240 },
        { "type": "mouse.up", "button": "Left" }
      ]
    }
    """;

    var document = McrxParser.Parse(json);
    var down = Assert.IsType<MouseButtonStep>(document.Steps[0]);

    Assert.Equal(MouseMoveMode.Absolute, down.CoordinateMode);
    Assert.Equal(320, down.X);
    Assert.Equal(240, down.Y);

    var serialized = McrxSerializer.Serialize(document);
    Assert.Contains("\"mode\": \"absolute\"", serialized);
    Assert.Contains("\"x\": 320", serialized);
    Assert.Contains("\"y\": 240", serialized);

    var actions = InputActionCompiler.Compile(document, startTick: 1_000, qpcFrequency: 1_000);

    Assert.Equal(3, actions.Count);
    Assert.Equal(1_000, actions[0].DueTick);
    Assert.Equal(new MouseMoveInputAction(MouseMoveMode.Absolute, 320, 240), actions[0].Action);
    Assert.Equal(new MouseButtonInputAction(MouseButton.Left, ButtonActionKind.Down), actions[1].Action);
    Assert.Equal(new MouseButtonInputAction(MouseButton.Left, ButtonActionKind.Up), actions[2].Action);
}

static void McrxParserRoundTripsOcrClickAndRegexTextConditions()
{
    const string json = """
    {
      "version": 1,
      "name": "ocr-actions",
      "steps": [
        {
          "type": "ocr.click",
          "region": {
            "topLeft": { "x": 100, "y": 200 },
            "topRight": { "x": 500, "y": 200 },
            "bottomRight": { "x": 500, "y": 400 },
            "bottomLeft": { "x": 100, "y": 400 }
          },
          "expectedText": "\\d{9}",
          "contains": false,
          "useRegex": true,
          "language": "ch",
          "button": "Left",
          "clickCount": 2,
          "matchIndex": 2,
          "holdMs": 25,
          "intervalMs": 90,
          "offsetX": 4,
          "offsetY": -3
        }
      ],
      "conditions": [
        {
          "id": "uid",
          "name": "UID appeared",
          "startStep": 0,
          "endStep": 0,
          "type": "text",
          "region": {
            "topLeft": { "x": 10, "y": 20 },
            "topRight": { "x": 310, "y": 20 },
            "bottomRight": { "x": 310, "y": 120 },
            "bottomLeft": { "x": 10, "y": 120 }
          },
          "expectedText": "\\b\\d{9}\\b",
          "contains": true,
          "useRegex": true,
          "language": "ch"
        }
      ]
    }
    """;

    var document = McrxParser.Parse(json);
    var click = Assert.IsType<OcrClickStep>(document.Steps.Single());
    Assert.Equal(@"\d{9}", click.ExpectedText);
    Assert.True(click.UseRegex);
    Assert.False(click.Contains);
    Assert.Equal(2, click.ClickCount);
    Assert.Equal(2, click.MatchIndex);
    Assert.Equal(TimeSpan.FromMilliseconds(25), click.Hold);
    Assert.Equal(TimeSpan.FromMilliseconds(90), click.Interval);
    Assert.Equal(4, click.OffsetX);
    Assert.Equal(-3, click.OffsetY);

    var matcher = Assert.IsType<TextMatcher>(document.EffectiveConditions.Single().Condition);
    Assert.True(matcher.UseRegex);
    Assert.Equal(@"\b\d{9}\b", matcher.ExpectedText);

    var serialized = McrxSerializer.Serialize(document);
    Assert.Contains("\"type\": \"ocr.click\"", serialized);
    Assert.Contains("\"useRegex\": true", serialized);
    Assert.Contains("\"clickCount\": 2", serialized);
    Assert.Contains("\"matchIndex\": 2", serialized);

    var roundTrip = McrxParser.Parse(serialized);
    Assert.Equal(click, Assert.IsType<OcrClickStep>(roundTrip.Steps.Single()));
    Assert.Equal(matcher, Assert.IsType<TextMatcher>(roundTrip.EffectiveConditions.Single().Condition));
}

static void McrxParserRoundTripsTargetWindowActivation()
{
    const string json = """
    {
      "version": 1,
      "name": "target-window",
      "steps": [
        {
          "type": "window.activate",
          "processName": "YuanShen.exe",
          "windowTitle": "原神|Genshin",
          "useTitleRegex": true,
          "matchIndex": 2,
          "timeoutMs": 4500,
          "restore": true,
          "failIfNotFound": false
        }
      ]
    }
    """;

    var document = McrxParser.Parse(json);
    var activate = Assert.IsType<WindowActivateStep>(document.Steps.Single());
    Assert.Equal("YuanShen.exe", activate.ProcessName);
    Assert.Equal("原神|Genshin", activate.WindowTitle);
    Assert.True(activate.UseTitleRegex);
    Assert.Equal(2, activate.MatchIndex);
    Assert.Equal(TimeSpan.FromMilliseconds(4500), activate.Timeout);
    Assert.True(activate.Restore);
    Assert.False(activate.FailIfNotFound);

    var serialized = McrxSerializer.Serialize(document);
    Assert.Contains("\"type\": \"window.activate\"", serialized);
    Assert.Contains("\"processName\": \"YuanShen.exe\"", serialized);
    Assert.Contains("\"useTitleRegex\": true", serialized);
    Assert.Contains("\"timeoutMs\": 4500", serialized);
    Assert.Equal(activate, Assert.IsType<WindowActivateStep>(
        McrxParser.Parse(serialized).Steps.Single()));
}

static void McrxParserRoundTripsOcrTextExtraction()
{
    const string json = """
    {
      "version": 1,
      "name": "ocr-extract",
      "steps": [
        {
          "type": "ocr.extract-text",
          "region": {
            "topLeft": { "x": 10, "y": 20 },
            "topRight": { "x": 410, "y": 20 },
            "bottomRight": { "x": 410, "y": 120 },
            "bottomLeft": { "x": 10, "y": 120 }
          },
          "pattern": "UID[:：]\\s*([A-Za-z0-9_-]+)",
          "language": "ch",
          "useRegex": true,
          "matchIndex": 2,
          "captureGroup": 1,
          "filterTerms": "-6\n4=3",
          "keepDigitsOnly": true,
          "normalizeWhitespace": true,
          "failIfNotFound": false
        }
      ]
    }
    """;

    var document = McrxParser.Parse(json);
    var extract = Assert.IsType<OcrExtractTextStep>(document.Steps.Single());
    Assert.Equal(@"UID[:：]\s*([A-Za-z0-9_-]+)", extract.Pattern);
    Assert.Equal("ch", extract.Language);
    Assert.True(extract.UseRegex);
    Assert.Equal(2, extract.MatchIndex);
    Assert.Equal(1, extract.CaptureGroup);
    Assert.Equal("-6\n4=3", extract.FilterTerms);
    Assert.True(extract.KeepDigitsOnly);
    Assert.True(extract.NormalizeWhitespace);
    Assert.False(extract.FailIfNotFound);

    var serialized = McrxSerializer.Serialize(document);
    Assert.Contains("\"type\": \"ocr.extract-text\"", serialized);
    Assert.Contains("\"captureGroup\": 1", serialized);
    Assert.Contains("\"filterTerms\": \"-6\\n4=3\"", serialized);
    Assert.Contains("\"keepDigitsOnly\": true", serialized);
    Assert.Contains("\"failIfNotFound\": false", serialized);
    Assert.Equal(extract, Assert.IsType<OcrExtractTextStep>(
        McrxParser.Parse(serialized).Steps.Single()));
}

static void McrxParserPreservesFractionalMillisecondTiming()
{
    const string json = """
    {
      "version": 1,
      "name": "fractional-timing",
      "steps": [
        { "type": "key.tap", "key": "A", "holdMs": 0.75 },
        { "type": "wait", "ms": 0.5 },
        { "type": "mouse.move", "mode": "relative", "x": 1, "y": 2, "durationMs": 1.25 }
      ]
    }
    """;

    var document = McrxParser.Parse(json);
    var key = Assert.IsType<KeyStep>(document.Steps[0]);
    var wait = Assert.IsType<WaitStep>(document.Steps[1]);
    var keyUp = Assert.IsType<KeyStep>(document.Steps[2]);
    var waitAfterKey = Assert.IsType<WaitStep>(document.Steps[3]);
    var move = Assert.IsType<MouseMoveStep>(document.Steps[4]);

    Assert.Equal(KeyActionKind.Down, key.Kind);
    Assert.Equal(TimeSpan.FromTicks(7_500), wait.Duration);
    Assert.Equal(KeyActionKind.Up, keyUp.Kind);
    Assert.Equal(TimeSpan.FromTicks(5_000), waitAfterKey.Duration);
    Assert.Equal(TimeSpan.FromTicks(12_500), move.Duration);

    var serialized = McrxSerializer.Serialize(document);
    Assert.False(serialized.Contains("\"holdMs\": 0.75", StringComparison.Ordinal));
    Assert.Contains("\"ms\": 0.75", serialized);
    Assert.Contains("\"ms\": 0.5", serialized);
    Assert.Contains("\"durationMs\": 1.25", serialized);
}

static void McrxParserExpandsTapAndClickStepsIntoPressReleaseSteps()
{
    const string json = """
    {
      "version": 1,
      "name": "press-release",
      "steps": [
        { "type": "key.tap", "key": "A", "holdMs": 0.75 },
        { "type": "mouse.click", "button": "Left", "holdMs": 1.25 },
        { "type": "consumer.tap", "control": "VolumeUp", "holdMs": 0.5 },
        {
          "type": "repeat",
          "count": 2,
          "steps": [
            { "type": "mouse.click", "button": "Right" }
          ]
        }
      ]
    }
    """;

    var document = McrxParser.Parse(json);

    Assert.Equal(10, document.Steps.Count);
    Assert.Equal(KeyActionKind.Down, Assert.IsType<KeyStep>(document.Steps[0]).Kind);
    Assert.Equal(TimeSpan.FromTicks(7_500), Assert.IsType<WaitStep>(document.Steps[1]).Duration);
    Assert.Equal(KeyActionKind.Up, Assert.IsType<KeyStep>(document.Steps[2]).Kind);
    Assert.Equal(ButtonActionKind.Down, Assert.IsType<MouseButtonStep>(document.Steps[3]).Kind);
    Assert.Equal(TimeSpan.FromTicks(12_500), Assert.IsType<WaitStep>(document.Steps[4]).Duration);
    Assert.Equal(ButtonActionKind.Up, Assert.IsType<MouseButtonStep>(document.Steps[5]).Kind);
    Assert.Equal(ButtonActionKind.Down, Assert.IsType<ConsumerStep>(document.Steps[6]).Kind);
    Assert.Equal(TimeSpan.FromTicks(5_000), Assert.IsType<WaitStep>(document.Steps[7]).Duration);
    Assert.Equal(ButtonActionKind.Up, Assert.IsType<ConsumerStep>(document.Steps[8]).Kind);

    var repeat = Assert.IsType<RepeatStep>(document.Steps[9]);
    Assert.Equal(2, repeat.Count);
    Assert.Equal(ButtonActionKind.Down, Assert.IsType<MouseButtonStep>(repeat.Steps[0]).Kind);
    Assert.Equal(ButtonActionKind.Up, Assert.IsType<MouseButtonStep>(repeat.Steps[1]).Kind);

    var serialized = McrxSerializer.Serialize(new MacroDocument(
        1,
        "serialize",
        [
            new MouseButtonStep(MouseButton.Left, ButtonActionKind.Click, TimeSpan.FromMilliseconds(1)),
            new KeyStep(KeyActionKind.Tap, HidKey.B, HidModifier.None, TimeSpan.FromMilliseconds(1))
        ]));
    Assert.False(serialized.Contains("mouse.click", StringComparison.Ordinal));
    Assert.False(serialized.Contains("key.tap", StringComparison.Ordinal));
    Assert.Contains("\"type\": \"mouse.down\"", serialized);
    Assert.Contains("\"type\": \"mouse.up\"", serialized);
    Assert.Contains("\"type\": \"key.down\"", serialized);
    Assert.Contains("\"type\": \"key.up\"", serialized);
}

static void McrxSerializerWorksWhenJsonReflectionDefaultsAreDisabled()
{
    Assert.True(GetPrivateJsonOptions(typeof(McrxSerializer), "Options").TypeInfoResolver is not null);
    Assert.True(GetPrivateJsonOptions(typeof(MacroLibraryStore), "Options").TypeInfoResolver is not null);

    var processPath = Environment.ProcessPath
        ?? throw new InvalidOperationException("Process path is not available.");
    var startInfo = new ProcessStartInfo(processPath)
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false
    };
    if (string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
        startInfo.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
    startInfo.Environment["MACROHID_JSON_REFLECTION_DISABLED_PROBE"] = "1";

    using var process = Process.Start(startInfo)
        ?? throw new InvalidOperationException("Failed to start JSON reflection probe process.");
    var output = process.StandardOutput.ReadToEnd();
    var error = process.StandardError.ReadToEnd();
    process.WaitForExit(15_000);

    Assert.Equal(0, process.ExitCode);
    Assert.Contains("\"name\": \"json-probe\"", output);
    Assert.Equal(string.Empty, error);
}

static JsonSerializerOptions GetPrivateJsonOptions(Type type, string fieldName)
{
    var field = type.GetField(fieldName, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
        ?? throw new InvalidOperationException($"Field {type.Name}.{fieldName} was not found.");
    return (JsonSerializerOptions)(field.GetValue(null)
        ?? throw new InvalidOperationException($"Field {type.Name}.{fieldName} is null."));
}

static void McrxParserCoversMacroCallAndPixelTimeWindows()
{
    const string json = """
    {
      "version": 1,
      "name": "flow",
      "steps": [
        { "type": "macro.call", "macro": "burst" },
        {
          "type": "pixel.when",
          "scope": "screen",
          "x": 10,
          "y": 20,
          "r": 255,
          "g": 0,
          "b": 0,
          "tolerance": 6,
          "windowStartMs": 3000,
          "windowEndMs": 5000,
          "pollIntervalMs": 25,
          "then": [
            { "type": "key.tap", "key": "F" }
          ]
        }
      ]
    }
    """;

    var document = McrxParser.Parse(json);

    var call = Assert.IsType<MacroCallStep>(document.Steps[0]);
    Assert.Equal("burst", call.Macro);

    var pixel = Assert.IsType<PixelWhenStep>(document.Steps[1]);
    Assert.Equal(TimeSpan.FromSeconds(3), pixel.WindowStart);
    Assert.Equal(TimeSpan.FromSeconds(5), pixel.WindowEnd);
    Assert.Equal(TimeSpan.FromMilliseconds(25), pixel.PollInterval);
    Assert.Equal(new RgbColor(255, 0, 0), pixel.Condition.Expected);

    var serialized = McrxSerializer.Serialize(document);
    Assert.Contains("\"type\": \"macro.call\"", serialized);
    Assert.Contains("\"windowStartMs\": 3000", serialized);
    Assert.Contains("\"windowEndMs\": 5000", serialized);
    Assert.Contains("\"pollIntervalMs\": 25", serialized);
}

static void McrxParserCoversConditionalDirectiveTimeWindows()
{
    const string json = """
    {
      "version": 1,
      "name": "conditional",
      "steps": [
        { "type": "mouse.down", "button": "Left" },
        { "type": "mouse.up", "button": "Left" }
      ],
      "conditions": [
        {
          "id": "c1",
          "name": "red window",
          "startStep": 0,
          "endStep": 1,
          "windowStartMs": 3000,
          "windowEndMs": 5000,
          "pollMs": 10,
          "type": "pixel",
          "x": 8,
          "y": 9,
          "r": 255,
          "g": 0,
          "b": 0
        }
      ]
    }
    """;

    var document = McrxParser.Parse(json);

    Assert.Equal(1, document.EffectiveConditions.Count);
    var condition = document.EffectiveConditions[0];
    Assert.Equal(TimeSpan.FromSeconds(3), condition.WindowStart);
    Assert.Equal(TimeSpan.FromSeconds(5), condition.WindowEnd);
    Assert.Equal(ConditionTimeBase.PlaybackTrigger, condition.TimeBase);

    var serialized = McrxSerializer.Serialize(document);
    Assert.Contains("\"windowStartMs\": 3000", serialized);
    Assert.Contains("\"windowEndMs\": 5000", serialized);
    Assert.DoesNotContain("\"timeBase\"", serialized);
}

static void McrxParserRoundTripsConditionTimeBase()
{
    const string json = """
    {
      "version": 1,
      "name": "time-base",
      "steps": [
        { "type": "wait", "ms": 1 }
      ],
      "conditions": [
        {
          "id": "c1",
          "name": "after-prev",
          "startStep": 0,
          "endStep": 0,
          "windowStartMs": 100,
          "windowEndMs": 200,
          "timeBase": "AfterPreviousCondition",
          "type": "pixel",
          "x": 1,
          "y": 2,
          "r": 3,
          "g": 4,
          "b": 5
        },
        {
          "id": "c2",
          "name": "main-round",
          "startStep": 0,
          "endStep": 0,
          "windowStartMs": 0,
          "windowEndMs": 50,
          "timeBase": "MainIteration",
          "type": "pixel",
          "x": 6,
          "y": 7,
          "r": 8,
          "g": 9,
          "b": 10
        }
      ]
    }
    """;

    var document = McrxParser.Parse(json);
    Assert.Equal(ConditionTimeBase.AfterPreviousCondition, document.EffectiveConditions[0].TimeBase);
    Assert.Equal(ConditionTimeBase.MainIteration, document.EffectiveConditions[1].TimeBase);

    var serialized = McrxSerializer.Serialize(document);
    Assert.Contains("\"timeBase\": \"AfterPreviousCondition\"", serialized);
    Assert.Contains("\"timeBase\": \"MainIteration\"", serialized);

    var roundTrip = McrxParser.Parse(serialized);
    Assert.Equal(ConditionTimeBase.AfterPreviousCondition, roundTrip.EffectiveConditions[0].TimeBase);
    Assert.Equal(ConditionTimeBase.MainIteration, roundTrip.EffectiveConditions[1].TimeBase);
}

static void McrxParserRoundTripsEmptyConditionStepRange()
{
    const string json = """
    {
      "version": 1,
      "name": "empty-step-range",
      "steps": [ { "type": "wait", "ms": 1 } ],
      "conditions": [
        {
          "id": "c1",
          "name": "time-only",
          "startStep": -1,
          "endStep": -1,
          "windowStartMs": 10,
          "windowEndMs": 50,
          "type": "pixel",
          "x": 1, "y": 2, "r": 3, "g": 4, "b": 5
        }
      ]
    }
    """;

    var document = McrxParser.Parse(json);
    var condition = document.EffectiveConditions[0];
    Assert.False(condition.HasStepRange);
    Assert.True(condition.HasTimeRange);
    Assert.Equal(-1, condition.StartStepIndex);

    var serialized = McrxSerializer.Serialize(document);
    Assert.Contains("\"startStep\": -1", serialized);
    Assert.DoesNotContain("\"startPath\"", serialized);

    var roundTrip = McrxParser.Parse(serialized).EffectiveConditions[0];
    Assert.False(roundTrip.HasStepRange);
    Assert.Equal(TimeSpan.FromMilliseconds(10), roundTrip.WindowStart);
}

static void ConditionActivationScheduleOrsStepAndTimeIntervals()
{
    var matcher = new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0);
    var windows = new List<StepTimeWindow>
    {
        new(0, [0], 0, 100_000),
        new(1, [1], 100_000, 200_000)
    };
    const long frequency = 1_000_000;

    var both = new ConditionalDirective(
        "c",
        "c",
        0,
        0,
        matcher,
        [],
        WindowStart: TimeSpan.FromMilliseconds(500),
        WindowEnd: TimeSpan.FromMilliseconds(600),
        StartStepPath: [0],
        EndStepPath: [0]);
    var intervals = ConditionActivationSchedule.Resolve(both, windows, frequency);
    Assert.Equal(2, intervals.Count);
    Assert.True(intervals.Any(interval => interval.Anchor == ConditionTimeBase.MainIteration));
    Assert.True(intervals.Any(interval => interval.Anchor == ConditionTimeBase.PlaybackTrigger));
    Assert.True(ConditionActivationSchedule.Contains(intervals, 50));
    Assert.False(ConditionActivationSchedule.Contains(intervals, 250));
    Assert.True(ConditionActivationSchedule.Contains(intervals, 550));
    Assert.True(ConditionActivationSchedule.IsPastAll(intervals, 601));

    var timeOnly = both with { StartStepIndex = -1, EndStepIndex = -1, StartStepPath = null, EndStepPath = null };
    var timeIntervals = ConditionActivationSchedule.Resolve(timeOnly, windows, frequency);
    Assert.Equal(1, timeIntervals.Count);
    Assert.False(ConditionActivationSchedule.Contains(timeIntervals, 50));
    Assert.True(ConditionActivationSchedule.Contains(timeIntervals, 550));

    var empty = timeOnly with { WindowStart = null, WindowEnd = null };
    Assert.Equal(0, ConditionActivationSchedule.Resolve(empty, windows, frequency).Count);
}

static void MacroStudioConditionRangeSupportsUnlimitedStepsAndEmphasizedInputs()
{
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var styles = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "SharedStyles.xaml"));
    var schedule = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "ConditionActivationSchedule.cs"));

    Assert.Contains("EmphasizedInputTextBox", styles);
    Assert.Contains("Style=\"{StaticResource EmphasizedInputTextBox}\"", conditionXaml);
    Assert.Contains("CreateUnlimitedStepChoice", conditionCode);
    Assert.Contains("HasActivationConstraint", conditionCode);
    Assert.Contains("ConditionActivationSchedule", schedule);
    Assert.Contains("ConditionStepRangeOrTimeHint", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx")));
}

static void StepSequencePanelShowsExecutionStepNumbers()
{
    var steps = new MacroStep[]
    {
        new WaitStep(TimeSpan.FromMilliseconds(100)),
        new KeyStep(KeyActionKind.Down, HidKey.F14, HidModifier.None, TimeSpan.Zero),
        new WaitStep(TimeSpan.FromSeconds(200)),
        new KeyStep(KeyActionKind.Up, HidKey.F14, HidModifier.None, TimeSpan.Zero),
        new WaitStep(TimeSpan.FromSeconds(10))
    };
    var items = StepDisplayItem.FlattenWithExecutionOrdinals(steps);
    var numbered = items.Where(item => item.ExecutionOrdinal >= 0).ToList();

    Assert.Equal(5, numbered.Count);
    Assert.Equal("#1", numbered[0].StepNumberLabel);
    Assert.Equal("#2", numbered[1].StepNumberLabel);
    Assert.Equal("#5", numbered[4].StepNumberLabel);

    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    Assert.Contains("StepNumberLabel", stepSequenceXaml);
    Assert.Contains("FlattenWithExecutionOrdinals", stepSequenceCode);
    Assert.Contains("AssignExecutionOrdinals", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs")));
}

static void MacroStudioConditionRegionSupportsManualCoordinates()
{
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var strings = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));

    Assert.Contains("x:Name=\"SinglePixelModeCheckBox\"", conditionXaml);
    Assert.Contains("x:Name=\"RegionLeftBox\"", conditionXaml);
    Assert.Contains("x:Name=\"RegionRightBox\"", conditionXaml);
    Assert.Contains("x:Name=\"RegionXBox\"", conditionXaml);
    Assert.Contains("BuildRegionFromEditor", conditionCode);
    Assert.Contains("FromSinglePixel", conditionCode);
    Assert.Contains("ConditionRegionSinglePixelMode", strings);
    Assert.Contains("ConditionRegionTopLeft", strings);
    Assert.Contains("ConditionRegionBottomRight", strings);
}

static void ConditionTimelineResolvesAfterPreviousAndFirstConditionFallback()
{
    var timeline = new ConditionTimeline(conditionCount: 3, playbackTriggerTick: 1000, mainIterationTick: 2000);

    Assert.Equal(1000, timeline.ResolveBaseTick(0, ConditionTimeBase.PlaybackTrigger));
    Assert.Equal(2000, timeline.ResolveBaseTick(0, ConditionTimeBase.MainIteration));
    Assert.Equal(2000, timeline.ResolveBaseTick(0, ConditionTimeBase.AfterPreviousCondition));
    Assert.Equal(0, timeline.ResolveBaseTick(1, ConditionTimeBase.AfterPreviousCondition));

    timeline.MarkFinished(0, 2500);
    Assert.Equal(2500, timeline.ResolveBaseTick(1, ConditionTimeBase.AfterPreviousCondition));
    Assert.Equal(0, timeline.ResolveBaseTick(2, ConditionTimeBase.AfterPreviousCondition));

    timeline.MarkFinished(1, 3100);
    Assert.Equal(3100, timeline.ResolveBaseTick(2, ConditionTimeBase.AfterPreviousCondition));
    Assert.Equal(2000, timeline.ResolveBaseTick(2, ConditionTimeBase.MainIteration));
}

static void MacroStudioExposesConditionTimeBaseControls()
{
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var model = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Core", "ConditionModel.cs"));
    var timeline = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "ConditionTimeline.cs"));
    var strings = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));

    Assert.Contains("enum ConditionTimeBase", model);
    Assert.Contains("AfterPreviousCondition", model);
    Assert.Contains("MainIteration", model);
    Assert.Contains("x:Name=\"TimeBaseCombo\"", conditionXaml);
    Assert.Contains("Tag=\"PlaybackTrigger\"", conditionXaml);
    Assert.Contains("Tag=\"AfterPreviousCondition\"", conditionXaml);
    Assert.Contains("Tag=\"MainIteration\"", conditionXaml);
    Assert.Contains("TimeBaseCombo_SelectionChanged", conditionCode);
    Assert.Contains("UpdateTimeBaseHint", conditionCode);
    Assert.Contains("ConditionTimeBaseAfterPreviousHint", strings);
    Assert.Contains("class ConditionTimeline", timeline);
    Assert.Contains("ResolveBaseTick", timeline);
}

static void McrxParserCoversRandomWaitsAndConditionalDirectivePaths()
{
    const string json = """
    {
      "version": 1,
      "name": "path-condition",
      "steps": [
        { "type": "repeat", "count": 2, "steps": [
          { "type": "wait", "minMs": 1.25, "maxMs": 3.5 },
          { "type": "key.down", "key": "A" }
        ] }
      ],
      "conditions": [
        {
          "id": "c1",
          "name": "nested",
          "startStep": 0,
          "endStep": 0,
          "startPath": "0.0",
          "endPath": "0.1",
          "type": "pixel",
          "x": 1,
          "y": 2,
          "r": 3,
          "g": 4,
          "b": 5
        }
      ]
    }
    """;

    var document = McrxParser.Parse(json);
    var repeat = Assert.IsType<RepeatStep>(document.Steps[0]);
    var wait = Assert.IsType<WaitStep>(repeat.Steps[0]);
    Assert.Equal(TimeSpan.FromTicks(12_500), wait.MinDuration);
    Assert.Equal(TimeSpan.FromTicks(35_000), wait.MaxDuration);

    var condition = document.EffectiveConditions[0];
    Assert.Equal("0.0", condition.StartStepPathText);
    Assert.Equal("0.1", condition.EndStepPathText);

    var serialized = McrxSerializer.Serialize(document);
    Assert.Contains("\"minMs\": 1.25", serialized);
    Assert.Contains("\"maxMs\": 3.5", serialized);
    Assert.Contains("\"startPath\": \"0.0\"", serialized);
    Assert.Contains("\"endPath\": \"0.1\"", serialized);
}

static void McrxParserCoversSequenceStopsAndConditionExecutionMode()
{
    const string json = """
    {
      "version": 1,
      "name": "control-flow",
      "steps": [
        { "type": "sequence.stop-current" },
        { "type": "sequence.stop-iteration" },
        { "type": "sequence.stop-all" }
      ],
      "conditions": [
        {
          "id": "pause",
          "name": "pause main",
          "startStep": 0,
          "endStep": 1,
          "type": "pixel",
          "x": 1,
          "y": 2,
          "r": 3,
          "g": 4,
          "b": 5,
          "executionMode": "PauseMainTimeline",
          "then": [{ "type": "sequence.stop-all" }]
        }
      ]
    }
    """;

    var document = McrxParser.Parse(json);
    Assert.IsType<StopCurrentSequenceStep>(document.Steps[0]);
    Assert.IsType<StopCurrentIterationStep>(document.Steps[1]);
    Assert.IsType<StopAllSequencesStep>(document.Steps[2]);
    Assert.Equal(ConditionExecutionMode.PauseMainTimeline, document.EffectiveConditions[0].ExecutionMode);
    Assert.IsType<StopAllSequencesStep>(document.EffectiveConditions[0].ThenSteps.Single());

    var serialized = McrxSerializer.Serialize(document);
    Assert.Contains("\"type\": \"sequence.stop-current\"", serialized);
    Assert.Contains("\"type\": \"sequence.stop-iteration\"", serialized);
    Assert.Contains("\"type\": \"sequence.stop-all\"", serialized);
    Assert.Contains("\"executionMode\": \"PauseMainTimeline\"", serialized);
}

static void PlaybackExecutorWaitsForStartupGateConditionsBeforeMainSequence()
{
    var gate = new ConditionalDirective(
        "gate1",
        "ready",
        -1,
        -1,
        new PixelMatcher(ScreenRegion.FromSinglePixel(1, 1), new RgbColor(1, 2, 3), 0),
        [new WaitStep(TimeSpan.FromMilliseconds(1))],
        ExecutionMode: ConditionExecutionMode.GateMainSequence);

    var evaluator = new ScriptedConditionEvaluator([false, false, true]);
    var clock = new FakeHighResolutionClock(1_000_000);
    var delay = new ImmediatePlaybackDelayStrategy(clock);

    Assert.True(MacroPlaybackExecutor.WaitForStartupGates(
        [gate],
        evaluator,
        clock,
        delay,
        triggerTick: 0,
        qpcFrequency: 1_000_000,
        CancellationToken.None,
        pollInterval: TimeSpan.FromMilliseconds(1)));
    Assert.Equal(3, evaluator.EvaluateCount);

    using var cancellation = new CancellationTokenSource();
    var endlessEvaluator = new ScriptedConditionEvaluator(Enumerable.Repeat(false, 20));
    cancellation.CancelAfter(TimeSpan.FromMilliseconds(50));
    Assert.Throws<OperationCanceledException>(() => MacroPlaybackExecutor.WaitForStartupGates(
        [gate],
        endlessEvaluator,
        clock,
        delay,
        triggerTick: 0,
        qpcFrequency: 1_000_000,
        cancellation.Token,
        pollInterval: TimeSpan.FromMilliseconds(10)));

    var serialized = McrxSerializer.Serialize(new MacroDocument(
        1,
        "gated",
        PlaybackSettings.Default,
        [new WaitStep(TimeSpan.FromMilliseconds(1))],
        [gate]));
    Assert.Contains("\"executionMode\": \"GateMainSequence\"", serialized);
    Assert.Equal(
        ConditionExecutionMode.GateMainSequence,
        McrxParser.Parse(serialized).EffectiveConditions.Single().ExecutionMode);
}

static void MacroStudioExposesStartupGateConditionExecutionMode()
{
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var model = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Core", "ConditionModel.cs"));
    var executor = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackExecutor.cs"));

    Assert.Contains("GateMainSequence", model);
    Assert.Contains("Tag=\"GateMainSequence\"", conditionXaml);
    Assert.Contains("x:Name=\"GateModeHintText\"", conditionXaml);
    Assert.Contains("UpdateThenActionsVisibility", conditionCode);
    Assert.Contains("WaitForStartupGates", executor);
    Assert.Contains("WaitForStartupGatesSequentially", executor);
    Assert.Contains("ExecuteStartupGateThenSteps", executor);
    Assert.Contains("evaluator.Evaluate(gate.Condition, cancellationToken)", executor);
    Assert.Contains("GateMainSequence", executor);
    Assert.Contains("ConditionExecutionMode.GateMainSequence", conditionCode);
    Assert.DoesNotContain("ThenActionsSection.Visibility = Visibility.Collapsed", conditionCode);
    Assert.Contains("StepRangeSection", conditionXaml);
    Assert.Contains("UpdateExecutionModeVisibility", conditionCode);
    Assert.Contains("ResolveStartupGate", File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "ConditionActivationSchedule.cs")));
}

static void PlaybackExecutorWaitsForStartupGatesSequentiallyInListOrder()
{
    var gateA = new ConditionalDirective(
        "gate-a",
        "ocr",
        -1,
        -1,
        new PixelMatcher(ScreenRegion.FromSinglePixel(1, 1), new RgbColor(1, 2, 3), 0),
        [new WaitStep(TimeSpan.FromMilliseconds(1))],
        ExecutionMode: ConditionExecutionMode.GateMainSequence);
    var gateB = new ConditionalDirective(
        "gate-b",
        "pixel",
        -1,
        -1,
        new PixelMatcher(ScreenRegion.FromSinglePixel(2, 2), new RgbColor(4, 5, 6), 0),
        [],
        ExecutionMode: ConditionExecutionMode.GateMainSequence);

    // Gate A fails twice then passes; gate B fails once then passes.
    var evaluator = new ScriptedConditionEvaluator([false, false, true, false, true]);
    var clock = new FakeHighResolutionClock(1_000_000);
    var delay = new ImmediatePlaybackDelayStrategy(clock);
    var passed = new List<string>();

    Assert.True(MacroPlaybackExecutor.WaitForStartupGatesSequentially(
        [gateA, gateB],
        evaluator,
        clock,
        delay,
        qpcFrequency: 1_000_000,
        CancellationToken.None,
        gate => passed.Add(gate.Id),
        pollInterval: TimeSpan.FromMilliseconds(1)));
    Assert.Equal(2, passed.Count);
    Assert.Equal("gate-a", passed[0]);
    Assert.Equal("gate-b", passed[1]);
    Assert.Equal(5, evaluator.EvaluateCount);
}

static void McrxParserCoversPlaybackHotkeySettings()
{
    const string json = """
    {
      "version": 1,
      "name": "hotkey-playback",
      "playback": {
        "trigger": "Ctrl+Alt+F8",
        "stopTrigger": "Alt+Tab",
        "mode": "toggleLoop",
        "count": 3,
        "processFilter": "notepad.exe; chrome"
      },
      "steps": [
        { "type": "key.tap", "key": "A" }
      ]
    }
    """;

    var document = McrxParser.Parse(json);

    Assert.Equal(PlaybackMode.ToggleLoop, document.Playback.Mode);
    Assert.Equal(3, document.Playback.Count);
    Assert.Equal(HidKey.F8, document.Playback.Trigger!.Key);
    Assert.Equal(HidModifier.LeftCtrl | HidModifier.LeftAlt, document.Playback.Trigger.Modifiers);
    Assert.Equal("Ctrl+Alt+F8", document.Playback.Trigger.ToString());
    Assert.Equal("Alt+Tab", document.Playback.StopTrigger!.ToString());
    Assert.Equal("notepad.exe; chrome", document.Playback.ProcessFilter);

    var serialized = McrxSerializer.Serialize(document);
    Assert.Contains("\"processFilter\": \"notepad.exe; chrome\"", serialized);
    Assert.Contains("\"stopTrigger\"", serialized);
    Assert.Equal("Alt+Tab", McrxParser.Parse(serialized).Playback.StopTrigger!.ToString());
}

static void McrxParserCoversPlaybackPrecisionMode()
{
    const string json = """
    {
      "version": 1,
      "name": "precision-playback",
      "playback": {
        "mode": "fixedCount",
        "precision": "balanced"
      },
      "steps": [
        { "type": "wait", "ms": 0.5 }
      ]
    }
    """;

    var document = McrxParser.Parse(json);
    Assert.Equal(PrecisionMode.Balanced, document.Playback.Precision);

    var oldDocument = McrxParser.Parse("""{ "version": 1, "name": "old", "steps": [] }""");
    Assert.Equal(PrecisionMode.ExtremeDuringPlayback, oldDocument.Playback.Precision);
    Assert.Equal(PrecisionMode.ExtremeDuringPlayback, PlaybackSettings.Default.Precision);
    Assert.DoesNotContain("\"precision\"", McrxSerializer.Serialize(oldDocument));

    var serialized = McrxSerializer.Serialize(document);
    Assert.Contains("\"precision\": \"balanced\"", serialized);
}

static void PrecisionModeProfilesExposeTargetJitterBudgets()
{
    var basic = PrecisionModeProfiles.ForMode(PrecisionMode.Balanced);
    var high = PrecisionModeProfiles.ForMode(PrecisionMode.ExtremeDuringPlayback);
    var extreme = PrecisionModeProfiles.ForMode(PrecisionMode.UltraLowJitter);

    Assert.Equal("basic", basic.StableName);
    Assert.Equal(500, basic.TargetJitterMicroseconds);
    Assert.Equal("highPerformance", high.StableName);
    Assert.Equal(250, high.TargetJitterMicroseconds);
    Assert.Equal("extreme", extreme.StableName);
    Assert.Equal(100, extreme.TargetJitterMicroseconds);
    Assert.False(basic.UsesNativeEngine);
    Assert.False(high.UsesNativeEngine);
    Assert.True(extreme.UsesNativeEngine);
}

static void McrxParserCoversUltraLowJitterPrecisionMode()
{
    const string json = """
    {
      "version": 1,
      "name": "ultra-precision",
      "playback": {
        "mode": "fixedCount",
        "precision": "ultraLowJitter"
      },
      "steps": [
        { "type": "wait", "ms": 1 }
      ]
    }
    """;

    var document = McrxParser.Parse(json);

    Assert.Equal("UltraLowJitter", document.Playback.Precision.ToString());
    Assert.Equal(PrecisionMode.ExtremeDuringPlayback, PlaybackSettings.Default.Precision);

    var serialized = McrxSerializer.Serialize(document);
    Assert.Contains("\"precision\": \"ultraLowJitter\"", serialized);
}

static void McrxParserCoversPlaybackAffinityMask()
{
    const string json = """
    {
      "version": 1,
      "name": "affinity-playback",
      "playback": {
        "mode": "fixedCount",
        "count": 1,
        "precision": "ultraLowJitter",
        "affinityMask": "31"
      },
      "steps": [
        { "type": "wait", "ms": 1 }
      ]
    }
    """;

    var document = McrxParser.Parse(json);

    Assert.Equal("0x1F", document.Playback.AffinityMask);
    Assert.True(PlaybackAffinityMask.TryParse(document.Playback.AffinityMask, out var parsed));
    Assert.Equal(0x1Ful, parsed);

    var serialized = McrxSerializer.Serialize(document);
    Assert.Contains("\"affinityMask\": \"0x1F\"", serialized);
}

static void ColorSampleTextCopiesCoordinatesAndHexColor()
{
    var text = ColorSampleText.Format(120, 340, new RgbColor(0x3A, 0x7B, 0xD5));
    Assert.Equal("X=120 Y=340 坐标  色号：#3A7BD5", text);
    Assert.Equal("UpArrow", CoreHotkeys.DefaultColorSampleText);
    Assert.Equal("__core.colorSample", CoreHotkeys.ColorSampleId);
    Assert.Equal("UpArrow", CoreHotkeys.NormalizeText(""));
    Assert.Equal("F13", CoreHotkeys.ParseOrDefault("F13").ToString());
}

static void MacroLibraryPathFormatsExplorerBreadcrumbsAndResolvesMacros()
{
    var formatted = MacroLibraryPath.Format("全局", "战斗", "连发");
    Assert.Equal("全局 > 战斗 > 连发", formatted);
    Assert.Equal("全局 > 连发", MacroLibraryPath.Format("全局", "", "连发"));

    var parsed = MacroLibraryPath.Parse("全局 > 战斗 > 连发");
    Assert.Equal("全局", parsed.GroupKey);
    Assert.Equal("战斗", parsed.Folder);
    Assert.Equal("连发", parsed.MacroName);

    var slashParsed = MacroLibraryPath.Parse("全局/战斗/连发");
    Assert.Equal("战斗", slashParsed.Folder);

    var snapshot = new MacroLibrarySnapshot(
        [
            new MacroLibraryItem("id-root", "连发", "", "lianfa.mcrx", DateTimeOffset.UtcNow, GroupId: MacroLibraryStore.GlobalGroupId),
            new MacroLibraryItem("id-folder", "连发", "战斗", "lianfa2.mcrx", DateTimeOffset.UtcNow, GroupId: MacroLibraryStore.GlobalGroupId)
        ],
        null,
        ["战斗"],
        [new MacroLibraryGroup(MacroLibraryStore.GlobalGroupId, "全局", "", true)],
        [new MacroLibraryFolder(MacroLibraryStore.GlobalGroupId, "战斗")]);

    Assert.Equal("id-folder", MacroLibraryPath.ResolveMacro(snapshot, "全局 > 战斗 > 连发")?.Id);
    Assert.Equal("id-root", MacroLibraryPath.ResolveMacro(snapshot, "全局 > 连发")?.Id);
    Assert.Equal("id-folder", MacroLibraryPath.ResolveLocation(snapshot, "全局 > 战斗 > 连发")?.MacroId);
    Assert.Equal("战斗", MacroLibraryPath.ResolveLocation(snapshot, "全局 > 战斗")?.Folder);
    Assert.True(MacroLibraryPath.ResolveLocation(snapshot, "全局 > 战斗")?.MacroId is null);
}

static void PlaybackProcessFilterMatchesForegroundProcessNames()
{
    Assert.True(PlaybackProcessFilter.Matches(null, "notepad"));
    Assert.True(PlaybackProcessFilter.Matches("", "notepad"));
    Assert.True(PlaybackProcessFilter.Matches("notepad", "notepad.exe"));
    Assert.True(PlaybackProcessFilter.Matches("notepad.exe; chrome", "CHROME"));
    Assert.True(PlaybackProcessFilter.Matches("game, editor.exe", "editor.exe"));
    Assert.False(PlaybackProcessFilter.Matches("notepad", "chrome"));
    Assert.False(PlaybackProcessFilter.Matches("notepad", null));
}

static void GlobalKeyboardHookSeparatesDuplicateTabBindingsByForegroundProcess()
{
    using var hook = new GlobalKeyboardHook();
    var gestures = GetPrivateField<Dictionary<string, HotkeyGesture>>(hook, "gestures");
    var pressedKeys = GetPrivateField<HashSet<int>>(hook, "pressedKeys");
    var pressedIds = new List<string>();
    hook.TriggerPressed += (_, args) => pressedIds.Add(args.Id);

    gestures["genshin"] = new HotkeyGesture(HidModifier.None, HidKey.Tab);
    gestures["notepad"] = new HotkeyGesture(HidModifier.None, HidKey.Tab);
    pressedKeys.Add(0x09);

    InvokePrivate(hook, "EvaluatePressedTriggers");

    Assert.Equal(2, pressedIds.Count);
    Assert.True(pressedIds.Contains("genshin", StringComparer.OrdinalIgnoreCase));
    Assert.True(pressedIds.Contains("notepad", StringComparer.OrdinalIgnoreCase));
    Assert.False(MacroLibraryActivationFilter.FiltersOverlap("YuanShen.exe; GenshinImpact.exe", "notepad.exe"));

    var filters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["genshin"] = "YuanShen.exe; GenshinImpact.exe",
        ["notepad"] = "notepad.exe"
    };
    var notepadMatches = pressedIds
        .Where(id => MacroLibraryActivationFilter.Matches(filters[id], "notepad.exe"))
        .ToList();
    var genshinMatches = pressedIds
        .Where(id => MacroLibraryActivationFilter.Matches(filters[id], "YuanShen.exe"))
        .ToList();

    Assert.Single(notepadMatches);
    Assert.Equal("notepad", notepadMatches[0]);
    Assert.Single(genshinMatches);
    Assert.Equal("genshin", genshinMatches[0]);
}

static void McrxParserCoversModifierOnlyAndMouseSideButtonTriggers()
{
    var ctrl = McrxParser.ParseHotkeyGesture("Ctrl");
    Assert.Equal(HidModifier.LeftCtrl, ctrl.Modifiers);
    Assert.Equal(HidKey.None, ctrl.Key);
    Assert.Equal(MouseButton.None, ctrl.MouseButton);
    Assert.Equal("Ctrl", ctrl.ToString());

    var mouse = McrxParser.ParseHotkeyGesture("Ctrl+X1");
    Assert.Equal(HidModifier.LeftCtrl, mouse.Modifiers);
    Assert.Equal(HidKey.None, mouse.Key);
    Assert.Equal(MouseButton.X1, mouse.MouseButton);
    Assert.Equal("Ctrl+X1", mouse.ToString());
}

static void McrxParserCoversMultiKeyAndMouseComboTriggers()
{
    var multiKey = McrxParser.ParseHotkeyGesture("Ctrl+E+Q");
    Assert.Equal(HidModifier.LeftCtrl, multiKey.Modifiers);
    Assert.Equal(HidKey.E, multiKey.Key);
    Assert.True(multiKey.Keys.SequenceEqual([HidKey.E, HidKey.Q]));
    Assert.Empty(multiKey.MouseButtons);
    Assert.Equal("Ctrl+E+Q", multiKey.ToString());

    var mouseCombo = McrxParser.ParseHotkeyGesture("X1+E");
    Assert.Equal(MouseButton.X1, mouseCombo.MouseButton);
    Assert.True(mouseCombo.Keys.SequenceEqual([HidKey.E]));
    Assert.True(mouseCombo.MouseButtons.SequenceEqual([MouseButton.X1]));
    Assert.Equal("X1+E", mouseCombo.ToString());
}

static void McrxParserCoversNumpadSymbolAndMouseTriggerAliases()
{
    var numpad = McrxParser.ParseHotkeyGesture("Ctrl+KP1+NumMultiply+NumpadDivide+NumpadDecimal");
    Assert.True(numpad.Keys.SequenceEqual(
    [
        HidKey.Numpad1,
        HidKey.NumpadMultiply,
        HidKey.NumpadDivide,
        HidKey.NumpadDecimal
    ]));

    var plus = McrxParser.ParseHotkeyGesture("Ctrl++");
    Assert.Equal(HidModifier.LeftCtrl, plus.Modifiers);
    Assert.True(plus.Keys.SequenceEqual([HidKey.NumpadPlus]));
    Assert.Equal(plus, McrxParser.ParseHotkeyGesture(plus.ToString()));

    var symbols = McrxParser.ParseHotkeyGesture("{+}+|+:+\"+~+<+>+?");
    Assert.True(symbols.Keys.SequenceEqual(
    [
        HidKey.LeftBracket,
        HidKey.RightBracket,
        HidKey.Backslash,
        HidKey.Semicolon,
        HidKey.Quote,
        HidKey.Grave,
        HidKey.Comma,
        HidKey.Period,
        HidKey.Slash
    ]));

    var mouse = McrxParser.ParseHotkeyGesture("Mouse1+Mouse2+Mouse3+Mouse4+Mouse5");
    Assert.True(mouse.MouseButtons.SequenceEqual(
    [
        MouseButton.Left,
        MouseButton.Right,
        MouseButton.Middle,
        MouseButton.X1,
        MouseButton.X2
    ]));
    Assert.Equal(mouse, McrxParser.ParseHotkeyGesture(mouse.ToString()));
}

static void GlobalKeyboardHookMapsNumpadOemAndLockKeys()
{
    var expected = new Dictionary<int, HidKey>
    {
        [0x60] = HidKey.Numpad0,
        [0x61] = HidKey.Numpad1,
        [0x62] = HidKey.Numpad2,
        [0x63] = HidKey.Numpad3,
        [0x64] = HidKey.Numpad4,
        [0x65] = HidKey.Numpad5,
        [0x66] = HidKey.Numpad6,
        [0x67] = HidKey.Numpad7,
        [0x68] = HidKey.Numpad8,
        [0x69] = HidKey.Numpad9,
        [0x6A] = HidKey.NumpadMultiply,
        [0x6B] = HidKey.NumpadPlus,
        [0x6C] = HidKey.Separator,
        [0x6D] = HidKey.NumpadMinus,
        [0x6E] = HidKey.NumpadDecimal,
        [0x6F] = HidKey.NumpadDivide,
        [0x90] = HidKey.NumLock,
        [0x91] = HidKey.ScrollLock,
        [0x5B] = HidKey.LeftGui,
        [0x5C] = HidKey.RightGui,
        [0xBA] = HidKey.Semicolon,
        [0xBB] = HidKey.Equal,
        [0xBC] = HidKey.Comma,
        [0xBD] = HidKey.Minus,
        [0xBE] = HidKey.Period,
        [0xBF] = HidKey.Slash,
        [0xC0] = HidKey.Grave,
        [0xDB] = HidKey.LeftBracket,
        [0xDC] = HidKey.Backslash,
        [0xDD] = HidKey.RightBracket,
        [0xDE] = HidKey.Quote,
        [0xE2] = HidKey.NonUsBackslash
    };

    foreach (var (virtualKey, expectedKey) in expected)
    {
        Assert.True(GlobalKeyboardHook.TryMapVirtualKeyToHidKey(virtualKey, out var actual));
        Assert.Equal(expectedKey, actual);
    }
}

static void GlobalKeyboardHookDistinguishesPhysicalNumpadKeys()
{
    Assert.True(GlobalKeyboardHook.TryMapVirtualKeyToHidKey(0x23, 0x4F, false, out var numpad1));
    Assert.Equal(HidKey.Numpad1, numpad1);
    Assert.True(GlobalKeyboardHook.TryMapVirtualKeyToHidKey(0x23, 0x4F, true, out var end));
    Assert.Equal(HidKey.End, end);

    Assert.True(GlobalKeyboardHook.TryMapVirtualKeyToHidKey(0x2E, 0x53, false, out var numpadDecimal));
    Assert.Equal(HidKey.NumpadDecimal, numpadDecimal);
    Assert.True(GlobalKeyboardHook.TryMapVirtualKeyToHidKey(0x2E, 0x53, true, out var delete));
    Assert.Equal(HidKey.Delete, delete);

    Assert.True(GlobalKeyboardHook.TryMapVirtualKeyToHidKey(0x0D, 0x1C, true, out var numpadEnter));
    Assert.Equal(HidKey.NumpadEnter, numpadEnter);
    Assert.True(GlobalKeyboardHook.TryMapVirtualKeyToHidKey(0x0D, 0x1C, false, out var enter));
    Assert.Equal(HidKey.Enter, enter);

    using var hook = new GlobalKeyboardHook();
    var gestures = GetPrivateField<Dictionary<string, HotkeyGesture>>(hook, "gestures");
    gestures["numpad"] = new HotkeyGesture(HidModifier.None, HidKey.Numpad1);
    var pressedIds = new List<string>();
    hook.TriggerPressed += (_, args) => pressedIds.Add(args.Id);
    var handleKeyDown = typeof(GlobalKeyboardHook).GetMethod("HandleKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("Missing HandleKeyDown.");
    handleKeyDown.Invoke(hook, [0x23, 0x4F, false]);
    Assert.True(pressedIds.SequenceEqual(["numpad"]));
}

static void GlobalMouseHookMapsAllFiveStandardButtons()
{
    var messages = new (int Message, int MouseData, MouseButton Button, bool IsDown)[]
    {
        (0x0201, 0, MouseButton.Left, true),
        (0x0202, 0, MouseButton.Left, false),
        (0x0204, 0, MouseButton.Right, true),
        (0x0205, 0, MouseButton.Right, false),
        (0x0207, 0, MouseButton.Middle, true),
        (0x0208, 0, MouseButton.Middle, false),
        (0x020B, 0x0001 << 16, MouseButton.X1, true),
        (0x020C, 0x0001 << 16, MouseButton.X1, false),
        (0x020B, 0x0002 << 16, MouseButton.X2, true),
        (0x020C, 0x0002 << 16, MouseButton.X2, false)
    };

    foreach (var (message, mouseData, expectedButton, expectedIsDown) in messages)
    {
        Assert.True(GlobalKeyboardHook.TryMapMouseMessage(message, mouseData, out var actualButton, out var actualIsDown));
        Assert.Equal(expectedButton, actualButton);
        Assert.Equal(expectedIsDown, actualIsDown);
    }

    using var hook = new GlobalKeyboardHook();
    var gestures = GetPrivateField<Dictionary<string, HotkeyGesture>>(hook, "gestures");
    gestures["middle"] = new HotkeyGesture(HidModifier.None, HidKey.None, MouseButton.Middle);
    var pressedIds = new List<string>();
    hook.TriggerPressed += (_, args) => pressedIds.Add(args.Id);
    var handleMouseDown = typeof(GlobalKeyboardHook).GetMethod("HandleMouseDown", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("Missing HandleMouseDown.");
    handleMouseDown.Invoke(hook, [MouseButton.Middle]);
    Assert.True(pressedIds.SequenceEqual(["middle"]));
}

static void MacroRecordingSessionPreservesKeyboardMouseAndDelays()
{
    var recording = new MacroRecordingSession();

    Assert.True(recording.RecordKey(TimeSpan.FromMilliseconds(10), HidKey.A, true));
    Assert.False(recording.RecordKey(TimeSpan.FromMilliseconds(20), HidKey.A, true));
    Assert.True(recording.RecordKey(TimeSpan.FromMilliseconds(60), HidKey.A, false));
    Assert.True(recording.RecordMouseButton(TimeSpan.FromMilliseconds(75), MouseButton.Left, true, 300, 400));
    Assert.True(recording.RecordMouseButton(TimeSpan.FromMilliseconds(80), MouseButton.Left, false, 300, 400));
    Assert.True(recording.RecordMouseWheel(TimeSpan.FromMilliseconds(100), -1, 0));

    var steps = recording.Complete();
    Assert.Equal(9, steps.Count);
    Assert.Equal(5, recording.InputCount);
    Assert.Equal(KeyActionKind.Down, Assert.IsType<KeyStep>(steps[0]).Kind);
    Assert.Equal(TimeSpan.FromMilliseconds(50), Assert.IsType<WaitStep>(steps[1]).Duration);
    Assert.Equal(KeyActionKind.Up, Assert.IsType<KeyStep>(steps[2]).Kind);
    Assert.Equal(TimeSpan.FromMilliseconds(15), Assert.IsType<WaitStep>(steps[3]).Duration);
    var mouseDown = Assert.IsType<MouseButtonStep>(steps[4]);
    Assert.Equal(ButtonActionKind.Down, mouseDown.Kind);
    Assert.Equal(MouseMoveMode.Absolute, mouseDown.CoordinateMode);
    Assert.Equal(300, mouseDown.X);
    Assert.Equal(400, mouseDown.Y);
    Assert.Equal(TimeSpan.FromMilliseconds(5), Assert.IsType<WaitStep>(steps[5]).Duration);
    Assert.Equal(ButtonActionKind.Up, Assert.IsType<MouseButtonStep>(steps[6]).Kind);
    Assert.Equal(TimeSpan.FromMilliseconds(20), Assert.IsType<WaitStep>(steps[7]).Duration);
    Assert.Equal(-1, Assert.IsType<MouseWheelStep>(steps[8]).Vertical);
}

static void MacroRecordingSessionSamplesMovementAndReleasesHeldInputs()
{
    var recording = new MacroRecordingSession(new MacroRecordingOptions(
        RecordMouseMove: true,
        MinimumDelay: TimeSpan.FromMilliseconds(1),
        MouseMoveSampleInterval: TimeSpan.FromMilliseconds(16),
        MouseMoveMinimumDistance: 2));

    Assert.True(recording.RecordMouseMove(TimeSpan.Zero, 100, 100));
    Assert.False(recording.RecordMouseMove(TimeSpan.FromMilliseconds(5), 110, 110));
    Assert.False(recording.RecordMouseMove(TimeSpan.FromMilliseconds(20), 101, 101));
    Assert.True(recording.RecordMouseMove(TimeSpan.FromMilliseconds(25), 105, 105));
    Assert.True(recording.RecordKey(TimeSpan.FromMilliseconds(30), HidKey.B, true));

    var steps = recording.Complete();
    Assert.Equal(6, steps.Count);
    Assert.Equal(4, recording.InputCount);
    Assert.Equal(100, Assert.IsType<MouseMoveStep>(steps[0]).X);
    Assert.Equal(TimeSpan.FromMilliseconds(25), Assert.IsType<WaitStep>(steps[1]).Duration);
    Assert.Equal(105, Assert.IsType<MouseMoveStep>(steps[2]).X);
    Assert.Equal(TimeSpan.FromMilliseconds(5), Assert.IsType<WaitStep>(steps[3]).Duration);
    Assert.Equal(KeyActionKind.Down, Assert.IsType<KeyStep>(steps[4]).Kind);
    Assert.Equal(KeyActionKind.Up, Assert.IsType<KeyStep>(steps[5]).Kind);
}

static void MacroRecordingSessionRemovesStopHotkey()
{
    var recording = new MacroRecordingSession();
    recording.RecordKey(TimeSpan.Zero, HidKey.A, true);
    recording.RecordKey(TimeSpan.FromMilliseconds(10), HidKey.A, false);
    recording.RecordKey(TimeSpan.FromMilliseconds(100), HidKey.LeftControl, true);
    recording.RecordKey(TimeSpan.FromMilliseconds(101), HidKey.LeftShift, true);

    recording.DiscardTrailingStopHotkey();
    var steps = recording.Complete();

    Assert.Equal(3, steps.Count);
    Assert.Equal(HidKey.A, Assert.IsType<KeyStep>(steps[0]).Key);
    Assert.Equal(TimeSpan.FromMilliseconds(10), Assert.IsType<WaitStep>(steps[1]).Duration);
    Assert.Equal(HidKey.A, Assert.IsType<KeyStep>(steps[2]).Key);
}

static void MacroRecordingSessionIgnoresMouseMoveByDefault()
{
    var recording = new MacroRecordingSession();
    Assert.False(recording.RecordMouseMove(TimeSpan.Zero, 100, 100));
    Assert.True(recording.RecordKey(TimeSpan.FromMilliseconds(10), HidKey.A, true));
    var steps = recording.Complete();
    Assert.False(steps.OfType<MouseMoveStep>().Any());
    Assert.Equal(KeyActionKind.Down, Assert.IsType<KeyStep>(steps[0]).Kind);
}

static void MacroRecordingSessionUsesFixedDelayBetweenInputs()
{
    var recording = new MacroRecordingSession(new MacroRecordingOptions(
        Mode: MacroRecordingMode.FixedDelay,
        RecordMouseMove: false));
    Assert.True(recording.RecordKey(TimeSpan.Zero, HidKey.A, true));
    Assert.True(recording.RecordKey(TimeSpan.FromMilliseconds(250), HidKey.A, false));
    var steps = recording.Complete();
    Assert.Equal(3, steps.Count);
    Assert.Equal(InputPressTiming.DefaultPressReleaseGap, Assert.IsType<WaitStep>(steps[1]).Duration);
}

static void MacroRecordingSessionCanOmitDelays()
{
    var recording = new MacroRecordingSession(new MacroRecordingOptions(
        Mode: MacroRecordingMode.NoDelay,
        RecordMouseMove: false));
    Assert.True(recording.RecordKey(TimeSpan.Zero, HidKey.A, true));
    Assert.True(recording.RecordKey(TimeSpan.FromMilliseconds(80), HidKey.A, false));
    var steps = recording.Complete();
    Assert.Equal(2, steps.Count);
    Assert.False(steps.OfType<WaitStep>().Any());
}

static void McrxParserDefaultsMissingPlaybackSettings()
{
    const string json = """
    {
      "version": 1,
      "name": "manual",
      "steps": [
        { "type": "key.tap", "key": "A" }
      ]
    }
    """;

    var document = McrxParser.Parse(json);

    Assert.Equal(PlaybackMode.FixedCount, document.Playback.Mode);
    Assert.Equal(1, document.Playback.Count);
    Assert.Equal(null, document.Playback.Trigger);
}

static void McrxParserRejectsInvalidPlaybackSettings()
{
    const string invalidCountJson = """
    {
      "version": 1,
      "name": "invalid-count",
      "playback": { "mode": "fixedCount", "count": 0 },
      "steps": [
        { "type": "key.tap", "key": "A" }
      ]
    }
    """;

    const string invalidTriggerJson = """
    {
      "version": 1,
      "name": "invalid-trigger",
      "playback": { "trigger": "Ctrl+NotAKey", "mode": "fixedCount" },
      "steps": [
        { "type": "key.tap", "key": "A" }
      ]
    }
    """;

    const string duplicateStopTriggerJson = """
    {
      "version": 1,
      "name": "duplicate-stop-trigger",
      "playback": { "trigger": "Tab", "stopTrigger": "Tab", "mode": "toggleLoop" },
      "steps": []
    }
    """;

    Assert.Throws<JsonException>(() => McrxParser.Parse(invalidCountJson));
    Assert.Throws<JsonException>(() => McrxParser.Parse(invalidTriggerJson));
    Assert.Throws<JsonException>(() => McrxParser.Parse(duplicateStopTriggerJson));
}

static void SendInputEncoderMapsFunctionAndNavigationKeysDistinctly()
{
    Assert.Equal(0x70, SendInputEncoder.Encode(new KeyInputAction(KeyActionKind.Down, HidKey.F1, HidModifier.None))[0].VirtualKey);
    Assert.Equal(0x7B, SendInputEncoder.Encode(new KeyInputAction(KeyActionKind.Down, HidKey.F12, HidModifier.None))[0].VirtualKey);
    Assert.Equal(0x7C, SendInputEncoder.Encode(new KeyInputAction(KeyActionKind.Down, HidKey.F13, HidModifier.None))[0].VirtualKey);
    Assert.Equal(0x87, SendInputEncoder.Encode(new KeyInputAction(KeyActionKind.Down, HidKey.F24, HidModifier.None))[0].VirtualKey);

    var insert = SendInputEncoder.Encode(new KeyInputAction(KeyActionKind.Down, HidKey.Insert, HidModifier.None))[0];
    Assert.Equal(0x2D, insert.VirtualKey);
    Assert.True((insert.Flags & 0x0001u) != 0);

    var left = SendInputEncoder.Encode(new KeyInputAction(KeyActionKind.Down, HidKey.LeftArrow, HidModifier.None))[0];
    Assert.Equal(0x25, left.VirtualKey);
    Assert.True((left.Flags & 0x0001u) != 0);

    var printScreen = SendInputEncoder.Encode(new KeyInputAction(KeyActionKind.Down, HidKey.PrintScreen, HidModifier.None))[0];
    Assert.Equal(0x2C, printScreen.VirtualKey);
}

static void GlobalKeyboardHookMapsFunctionKeysWithoutPrintScreenCollision()
{
    Assert.True(GlobalKeyboardHook.TryMapVirtualKeyToHidKey(0x70, out var f1));
    Assert.Equal(HidKey.F1, f1);
    Assert.True(GlobalKeyboardHook.TryMapVirtualKeyToHidKey(0x7B, out var f12));
    Assert.Equal(HidKey.F12, f12);
    Assert.True(GlobalKeyboardHook.TryMapVirtualKeyToHidKey(0x7C, out var f13));
    Assert.Equal(HidKey.F13, f13);
    Assert.True(GlobalKeyboardHook.TryMapVirtualKeyToHidKey(0x87, out var f24));
    Assert.Equal(HidKey.F24, f24);

    Assert.True(GlobalKeyboardHook.TryMapVirtualKeyToHidKey(0x2C, out var printScreen));
    Assert.Equal(HidKey.PrintScreen, printScreen);
    Assert.True(GlobalKeyboardHook.TryMapVirtualKeyToHidKey(0x2D, out var insert));
    Assert.Equal(HidKey.Insert, insert);
    Assert.True(GlobalKeyboardHook.TryMapVirtualKeyToHidKey(0x25, out var left));
    Assert.Equal(HidKey.LeftArrow, left);
}

static void SendInputEncoderCoversInputActions()
{
    var keyboard = SendInputEncoder.Encode(new KeyInputAction(
        KeyActionKind.Down,
        HidKey.A,
        HidModifier.LeftCtrl | HidModifier.LeftShift));
    Assert.Equal(3, keyboard.Count);
    Assert.Equal(SendInputPacketKind.Keyboard, keyboard[0].Kind);
    Assert.Equal(0xA2, keyboard[0].VirtualKey);
    Assert.Equal(0xA0, keyboard[1].VirtualKey);
    Assert.Equal(0x41, keyboard[2].VirtualKey);

    var mouseMove = SendInputEncoder.Encode(new MouseMoveInputAction(MouseMoveMode.Relative, 25, -10, MouseButton.Left | MouseButton.X1));
    Assert.Equal(1, mouseMove.Count);
    Assert.Equal(SendInputPacketKind.Mouse, mouseMove[0].Kind);
    Assert.Equal(25, mouseMove[0].MouseX);
    Assert.Equal(-10, mouseMove[0].MouseY);
    Assert.Equal(0x0001u, mouseMove[0].Flags);

    var button = SendInputEncoder.Encode(new MouseButtonInputAction(MouseButton.X1, ButtonActionKind.Down));
    Assert.Equal(0x0080u, button[0].Flags);
    Assert.Equal(0x0001u, button[0].MouseData);

    var wheel = SendInputEncoder.Encode(new MouseWheelInputAction(-1, 2, MouseButton.None));
    Assert.Equal(2, wheel.Count);
    Assert.Equal(0x0800u, wheel[0].Flags);
    Assert.Equal(unchecked((uint)-120), wheel[0].MouseData);
    Assert.Equal(0x1000u, wheel[1].Flags);
    Assert.Equal(240u, wheel[1].MouseData);

    var consumer = SendInputEncoder.Encode(new ConsumerInputAction(ConsumerControl.VolumeUp, ButtonActionKind.Down));
    Assert.Equal(0xAF, consumer[0].VirtualKey);
}

static void SendInputEncoderCoversUnicodeTextActions()
{
    var packets = SendInputEncoder.Encode(new TextInputAction("A中"));

    Assert.Equal(4, packets.Count);
    Assert.Equal(SendInputPacketKind.Keyboard, packets[0].Kind);
    Assert.Equal(0, packets[0].VirtualKey);
    Assert.Equal((ushort)'A', packets[0].ScanCode);
    Assert.Equal(0x0004u, packets[0].Flags);
    Assert.Equal((ushort)'A', packets[1].ScanCode);
    Assert.Equal(0x0006u, packets[1].Flags);
    Assert.Equal((ushort)'中', packets[2].ScanCode);
    Assert.Equal(0x0004u, packets[2].Flags);
    Assert.Equal(0x0006u, packets[3].Flags);
}

static void TextPlaybackUsesClipboardPasteForFocusedFields()
{
    var actions = ClipboardTextSender.CreatePasteActions();
    Assert.Equal(2, actions.Count);
    var down = Assert.IsType<KeyInputAction>(actions[0]);
    var up = Assert.IsType<KeyInputAction>(actions[1]);
    Assert.Equal(KeyActionKind.Down, down.Kind);
    Assert.Equal(HidKey.V, down.Key);
    Assert.Equal(HidModifier.LeftCtrl, down.Modifiers);
    Assert.Equal(KeyActionKind.Up, up.Kind);
    Assert.Equal(HidKey.V, up.Key);

    var sinkCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "SendInputMacroSink.cs"));
    Assert.Contains("ClipboardTextSender.TrySend", sinkCode);
    Assert.Contains("action is TextInputAction", sinkCode);

    var inspectorCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "ManagedMacroControlFlowRunner.cs"));
    Assert.Contains("case TextStep text when", inspectorCode);
}

static void CommentStepsRoundTripAndDoNotEmitInput()
{
    var document = new MacroDocument(
        1,
        "notes",
        [
            new CommentStep("作者备注"),
            new WaitStep(TimeSpan.FromMilliseconds(10))
        ]);
    var roundTrip = McrxParser.Parse(McrxSerializer.Serialize(document));
    Assert.Equal("作者备注", Assert.IsType<CommentStep>(roundTrip.Steps[0]).Text);

    var compiled = InputActionCompiler.Compile(document, 0, Stopwatch.Frequency);
    Assert.Empty(compiled);

    var items = StepDisplayItem.FlattenWithExecutionOrdinals(document.Steps);
    Assert.True(items.Any(item => item.Title.Contains("作者备注")));
    Assert.Equal(-1, items[0].ExecutionOrdinal);
    Assert.Equal(0, items[1].ExecutionOrdinal);
}

static void NativePlaybackWaitsLongDelaysWithoutSpinFallback()
{
    var native = File.ReadAllText(Path.Combine("src", "native", "MacroHid.NativePlayback", "NativePlayback.cpp"));
    Assert.Contains("WaitForSingleObject(handle, 250)", native);
    Assert.DoesNotContain("std::clamp<int64_t>(waitUs / 1000 + 8, 1, 60000)", native);
    Assert.Contains("Sleep(remainingUs > 30'000 ? 1 : 0)", native);
}

static void MacroStudioConfirmsBeforeClearingTheSequence()
{
    var sequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml.cs"));
    Assert.Contains("ClearAllConfirm", sequenceCode);
    Assert.Contains("FocusMacroNameEditor", sequenceCode);
    var editorCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml.cs"));
    Assert.Contains("PreviewKeyDown += Editor_PreviewKeyDown", editorCode);
    Assert.Contains("e.Key == Key.System ? e.SystemKey : e.Key", editorCode);
    Assert.Contains("FindPrimaryInput(StepEditorFieldsPanel)", editorCode);
    Assert.Contains("box.SelectedText = Environment.NewLine", editorCode);
    Assert.Contains("ModifierKeys.Alt", editorCode);
    var paletteXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionPalettePanel.xaml"));
    Assert.Contains("AddCommentButton", paletteXaml);
    Assert.Contains("Tag=\"Comment\"", paletteXaml);
}

static void PreparedSendInputBatchesPreserveEncoderOutput()
{
    InputAction[] actions =
    [
        new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.LeftCtrl),
        new MouseWheelInputAction(-1, 0, MouseButton.None),
        new TextInputAction("中")
    ];

    var prepared = PreparedInputBatch.FromActions(actions);
    var expectedPackets = actions.SelectMany(action => SendInputEncoder.Encode(action)).ToArray();

    Assert.Equal(actions.Length, prepared.ActionCount);
    Assert.Equal(expectedPackets.Length, prepared.NativeInputCount);
    Assert.Equal(expectedPackets.Length, prepared.Packets.Count);
    for (var i = 0; i < expectedPackets.Length; i++)
    {
        Assert.Equal(expectedPackets[i], prepared.Packets[i]);
    }
}

static void PixelConditionsMatchWithinTolerance()
{
    var condition = new PixelCondition(
        new PixelCoordinate(CoordinateScope.Window, x: 42, y: 24, WindowTitle: "Editor"),
        new RgbColor(100, 110, 120),
        tolerance: 5);

    Assert.True(condition.Matches(new PixelSample(42, 24, new RgbColor(104, 106, 121))));
    Assert.False(condition.Matches(new PixelSample(42, 24, new RgbColor(106, 110, 120))));
}

static void CompositeConditionEvaluatorHandlesAllSupportedMatcherTypes()
{
    var evaluator = new CompositeConditionEvaluator(
        pixelEvaluator: _ => true,
        templateEvaluator: _ => true,
        pixelHashEvaluator: _ => true,
        textEvaluator: _ => true);

    var region = ScreenRegion.FromSinglePixel(10, 20);

    Assert.True(evaluator.Evaluate(new PixelMatcher(region, new RgbColor(1, 2, 3), 4)));
    Assert.True(evaluator.Evaluate(new TemplateMatcher(region, [1, 2, 3], 0.9)));
    Assert.True(evaluator.Evaluate(new PixelHashMatcher(region, [1, 2, 3], 0.9)));
    Assert.True(evaluator.Evaluate(new TextMatcher(region, "ok", Contains: true)));
}

static void OcrTextMatchingToleratesShortChineseRecognitionMisses()
{
    Assert.True(PaddleOcrBridge.TextMatches("停", "停止", contains: true));
    Assert.True(PaddleOcrBridge.TextMatches("停止", "停止", contains: true));
    Assert.True(PaddleOcrBridge.TextMatches("已停止", "停止", contains: true));
    Assert.False(PaddleOcrBridge.TextMatches("开始", "停止", contains: true));
    Assert.False(PaddleOcrBridge.TextMatches(string.Empty, "停止", contains: true));
}

static void NumericOcrGateRequiresFullTarget()
{
    const string expected = "45";
    string[] readings =
    [
        "00 59", "00 0 0 00", "4", "5", "54", "00:54", "54 54", "54 54 54", "５４ ５４",
        "5 4 5 4 5 4", "5\t4\t5\t4", "1 4 5", "4 5 6", "4 50", "4\r\n5", "4\u20285", "4.5",
        "00 45"
    ];
    foreach (var wrong in readings[..^1])
    {
        Assert.False(PaddleOcrBridge.TextMatches(wrong, expected, contains: true));
        Assert.False(PaddleOcrBridge.TextMatches(wrong, expected, contains: false));
        Assert.False(PaddleOcrBridge.TextMatches(wrong, expected, useRegex: true));
    }

    foreach (var reading in new[] { "45", "4 5", "４ ５", "𝟜\t𝟝" })
    {
        Assert.True(PaddleOcrBridge.TextMatches(reading, expected, contains: true));
        Assert.True(PaddleOcrBridge.TextMatches(reading, expected, contains: false));
        Assert.True(PaddleOcrBridge.TextMatches(reading, expected, useRegex: true));
    }

    foreach (var reading in new[] { "00 45", "00:45", "00 4 5", "145" })
    {
        Assert.True(PaddleOcrBridge.TextMatches(reading, expected, contains: true));
        Assert.False(PaddleOcrBridge.TextMatches(reading, expected, contains: false));
    }

    Assert.True(PaddleOcrBridge.TextMatches("45", "𝟜𝟝", contains: false));

    foreach (var reading in new[] { "56", "00:56", "00 ： 56", "00 56" })
    {
        Assert.False(PaddleOcrBridge.TextMatches(reading, "46", contains: true));
        Assert.False(PaddleOcrBridge.TextMatches(reading, "00:46", contains: true));
        Assert.False(PaddleOcrBridge.TextMatches(reading, "00:46", contains: false));
    }

    Assert.True(PaddleOcrBridge.TextMatches("4 6", "46", contains: false));
    Assert.True(PaddleOcrBridge.TextMatches("00:４ ６", "46"));
    Assert.False(PaddleOcrBridge.TextMatches("4\r\n6", "46"));
    Assert.False(PaddleOcrBridge.TextMatches("剩余56秒", "剩余46秒"));
    Assert.False(PaddleOcrBridge.TextMatches("54 54!", "45!"));
    Assert.True(PaddleOcrBridge.TextMatches("00 ： ４６", "00:46", contains: false));
    Assert.True(PaddleOcrBridge.TextMatches("剩余 46 秒", "剩余46秒", contains: false));
    Assert.True(PaddleOcrBridge.TextMatches("剩余 00 ： 46", "00:46"));

    const long frequency = 1_000_000;
    var clock = new FakeHighResolutionClock(frequency);
    var delay = new ImmediatePlaybackDelayStrategy(clock);
    var matcher = new TextMatcher(ScreenRegion.FromRect(10, 20, 90, 50), expected, Contains: true);
    var gate = new ConditionalDirective("ocr-gate", "45", -1, -1, matcher,
        [new KeyStep(KeyActionKind.Down, HidKey.W, HidModifier.None, TimeSpan.Zero)], ExecutionMode: ConditionExecutionMode.GateMainSequence);
    var evaluator = new ScriptedConditionEvaluator(readings.Select(reading =>
        PaddleOcrBridge.TextMatches(reading, matcher.ExpectedText, matcher.Contains, matcher.UseRegex)));
    var passedAtPoll = new List<int>();
    Assert.True(MacroPlaybackExecutor.WaitForStartupGatesSequentially([gate], evaluator, clock, delay,
        frequency, CancellationToken.None, _ => passedAtPoll.Add(evaluator.EvaluateCount), pollInterval: TimeSpan.FromMilliseconds(1)));
    Assert.Equal(readings.Length, passedAtPoll.Single());
}

static void OcrConditionTraceRecordsReadings()
{
    var records = new List<string>();
    var matcher = new TextMatcher(ScreenRegion.FromRect(976, 218, 1033, 263), "44", Contains: true);
    var trace = new OcrConditionTrace(matcher, "conditionId=sample", records.Add);
    var miss = new OcrRecognitionResult(true, true, "WindowsOcrServer", "01:45", null);
    var matched = miss with { Text = "01:\n44" };
    var error = miss with { Success = false, Text = "", Error = "recognition empty" };

    trace.Sample(miss, false, System.Diagnostics.Stopwatch.GetTimestamp());
    trace.Sample(miss, false, System.Diagnostics.Stopwatch.GetTimestamp());
    trace.Sample(error, false, System.Diagnostics.Stopwatch.GetTimestamp());
    trace.Sample(matched, true, System.Diagnostics.Stopwatch.GetTimestamp());
    trace.Record("actions-start", "steps=1");
    trace.Record("actions-end");

    Assert.Equal(4L, trace.Samples);
    Assert.Equal(5, records.Count);
    Assert.Contains("expected=\"44\"; matchMode=contains", records[0]);
    Assert.Contains("region=(976,218,57,45)", records[0]);
    Assert.Contains("recognized=\"01:45\"; matched=False", records[0]);
    Assert.Contains("sample=3", records[1]);
    Assert.Contains("success=False; recognized=\"\"; matched=False; error=\"recognition empty\"", records[1]);
    Assert.Contains("recognized=\"01:\\n44\"; matched=True", records[2]);
    Assert.False(records[2].Contains('\n'));
    Assert.Contains("event=actions-start", records[3]);
    Assert.Contains("event=actions-end", records[4]);
}

static void OcrRejectsSinglePixelRegion()
{
    // Use an existing executable path so the request would try to capture if the size guard failed.
    using var bridge = new PaddleOcrBridge(Environment.ProcessPath ?? throw new InvalidOperationException("Missing test process path"));
    var region = ScreenRegion.FromSinglePixel(0, 0);
    var result = bridge.RecognizeWithDiagnosticsAsync(region, "ch").GetAwaiter().GetResult();
    Assert.False(result.Success);
    Assert.Equal(region, result.Region);
    Assert.Equal("ch", result.Language);
    Assert.Contains("1×1", result.Error ?? string.Empty);
}

static void OcrTextMatchingSupportsSafeRegexAndTextBoxCoordinates()
{
    Assert.True(PaddleOcrBridge.TextMatches("UID 123456789", @"\b\d{9}\b", useRegex: true));
    Assert.False(PaddleOcrBridge.TextMatches("UID 12345", @"\b\d{9}\b", useRegex: true));
    Assert.False(PaddleOcrBridge.TextMatches("UID 123456789", @"([", useRegex: true));
    Assert.False(PaddleOcrBridge.IsValidRegex(@"([", out _));
    Assert.True(PaddleOcrBridge.IsValidRegex(@"\d{9}", out _));

    var region = ScreenRegion.FromRect(100, 200, 700, 500);
    OcrTextBox[] boxes =
    [
        new("UID 111111111", 20, 30, 180, 40),
        new("UID 222222222", 250, 30, 180, 40),
        new("Other", 20, 100, 100, 30)
    ];
    var second = PaddleOcrBridge.FindTextInBoxes(
        region,
        boxes,
        @"\d{9}",
        useRegex: true,
        matchIndex: 2,
        offsetX: 5,
        offsetY: -4);

    Assert.True(second is not null);
    Assert.Equal("UID 222222222", second!.Text);
    Assert.Equal(100 + 250 + 90 + 5, second.X);
    Assert.Equal(200 + 30 + 20 - 4, second.Y);
    Assert.True(PaddleOcrBridge.FindTextInBoxes(region, boxes, @"\d{9}", useRegex: true, matchIndex: 3) is null);
}

static void OcrTextExtractionHandlesMixedAndNonnumericUids()
{
    Assert.True(PaddleOcrBridge.TryExtractText(
        "-6  4=3   177933444",
        string.Empty,
        useRegex: true,
        matchIndex: 1,
        captureGroup: 0,
        filterTerms: "-6\n4=3",
        keepDigitsOnly: true,
        normalizeWhitespace: true,
        out var filteredUid,
        out _));
    Assert.Equal("177933444", filteredUid);

    Assert.True(PaddleOcrBridge.TryExtractText(
        "编号：A-12345-B",
        @"\d+",
        useRegex: true,
        matchIndex: 1,
        captureGroup: 0,
        normalizeWhitespace: true,
        out var continuousDigits,
        out _));
    Assert.Equal("12345", continuousDigits);

    Assert.True(PaddleOcrBridge.TryExtractText(
        "麻烦加我，UID：AbC-12_x，谢谢",
        @"(?i)UID\s*[:：=]?\s*([^\s，。！？,;；]+)",
        useRegex: true,
        matchIndex: 1,
        captureGroup: 1,
        normalizeWhitespace: true,
        out var mixedUid,
        out _));
    Assert.Equal("AbC-12_x", mixedUid);

    Assert.True(PaddleOcrBridge.TryExtractText(
        "UID：A B C-123",
        @"UID[:：]([A-Z0-9-]{6,})",
        useRegex: true,
        matchIndex: 1,
        captureGroup: 1,
        normalizeWhitespace: true,
        out var compactUid,
        out _));
    Assert.Equal("ABC-123", compactUid);

    Assert.True(PaddleOcrBridge.TryExtractText(
        "UID: first_1，UID: second-2",
        @"UID:\s*([A-Za-z0-9_-]+)",
        useRegex: true,
        matchIndex: 2,
        captureGroup: 1,
        normalizeWhitespace: false,
        out var secondUid,
        out _));
    Assert.Equal("second-2", secondUid);

    Assert.True(PaddleOcrBridge.TryExtractText(
        "用户发来：中文UID-甲",
        string.Empty,
        useRegex: true,
        matchIndex: 1,
        captureGroup: 0,
        normalizeWhitespace: true,
        out var fullText,
        out _));
    Assert.Equal("用户发来：中文UID-甲", fullText);

    Assert.False(PaddleOcrBridge.TryExtractText(
        "UID: anything",
        "([",
        useRegex: true,
        matchIndex: 1,
        captureGroup: 0,
        normalizeWhitespace: true,
        out _,
        out var invalidRegexError));
    Assert.True(!string.IsNullOrWhiteSpace(invalidRegexError));
}

static void WindowActivationMatcherNormalizesProcessNamesAndTitleRegex()
{
    Assert.Equal("YuanShen", WindowActivationService.NormalizeProcessName(" YuanShen.exe "));
    Assert.Equal("qq", WindowActivationService.NormalizeProcessName("qq"));
    Assert.True(WindowActivationService.TitleMatches("原神", "原", useRegex: false));
    Assert.True(WindowActivationService.TitleMatches("Genshin Impact", "^(Genshin|原神)", useRegex: true));
    Assert.False(WindowActivationService.TitleMatches("QQ", "^(Genshin|原神)", useRegex: true));
    Assert.True(WindowActivationService.IsValidTitleRegex("原神|Genshin", out _));
    Assert.False(WindowActivationService.IsValidTitleRegex("([", out _));
    Assert.False(WindowActivationService.TitleMatches("anything", "([", useRegex: true));

    var missing = WindowActivationService.Activate(new WindowActivateStep(
        $"MacroHidMissingProcess-{Guid.NewGuid():N}.exe",
        Timeout: TimeSpan.FromMilliseconds(1),
        FailIfNotFound: false));
    Assert.False(missing.Success);
    Assert.Contains("no visible window found", missing.Error ?? string.Empty);
}

static void LatencyHistogramComputesPercentiles()
{
    var histogram = new LatencyHistogram();
    foreach (var value in new[] { 100, 200, 300, 400, 500, 1_000 })
    {
        histogram.RecordMicroseconds(value);
    }

    Assert.Equal(6, histogram.Count);
    Assert.Equal(300, histogram.PercentileMicroseconds(0.50));
    Assert.Equal(500, histogram.PercentileMicroseconds(0.95));
    Assert.Equal(500, histogram.PercentileMicroseconds(0.99));
    Assert.Contains("p95=500us", histogram.Summary());
}

static void PlaybackControllerStopsToggleLoopOnTriggerPress()
{
    var document = new MacroDocument(
        1,
        "toggle",
        new PlaybackSettings(new HotkeyGesture(HidModifier.LeftCtrl, HidKey.F8), PlaybackMode.ToggleLoop, 1),
        [new KeyStep(KeyActionKind.Tap, HidKey.A, HidModifier.None, TimeSpan.Zero)]);
    var executor = new ControlledPlaybackExecutor();
    var controller = new MacroPlaybackController(document, executor);

    controller.TriggerPressedAsync().GetAwaiter().GetResult();

    Assert.Equal(PlaybackStatus.Running, controller.Status);
    Assert.Equal(PlaybackMode.ToggleLoop, executor.LastOptions!.Mode);

    controller.TriggerPressedAsync().GetAwaiter().GetResult();

    Assert.True(executor.LastCancellationToken.IsCancellationRequested);
    executor.Complete();
    controller.WhenIdleAsync().GetAwaiter().GetResult();
    Assert.Equal(PlaybackStatus.Idle, controller.Status);
}

static void PlaybackControllerRunsFixedCountOnceByDefault()
{
    var document = new MacroDocument(
        1,
        "fixed",
        [new KeyStep(KeyActionKind.Tap, HidKey.A, HidModifier.None, TimeSpan.Zero)]);
    var executor = new ControlledPlaybackExecutor();
    var controller = new MacroPlaybackController(document, executor);

    controller.TriggerPressedAsync().GetAwaiter().GetResult();

    Assert.Equal(PlaybackMode.FixedCount, executor.LastOptions!.Mode);
    Assert.Equal(1, executor.LastOptions.Count);
    executor.Complete();
    controller.WhenIdleAsync().GetAwaiter().GetResult();
    Assert.Equal(PlaybackStatus.Idle, controller.Status);
}

static void PlaybackControllerStopsFixedCountOnSecondTriggerPress()
{
    var document = new MacroDocument(
        1,
        "fixed-many",
        new PlaybackSettings(new HotkeyGesture(HidModifier.None, HidKey.F8), PlaybackMode.FixedCount, 20),
        [new WaitStep(TimeSpan.FromSeconds(1))]);
    var executor = new ControlledPlaybackExecutor();
    var controller = new MacroPlaybackController(document, executor);

    controller.TriggerPressedAsync().GetAwaiter().GetResult();
    controller.TriggerPressedAsync().GetAwaiter().GetResult();

    Assert.True(executor.LastCancellationToken.IsCancellationRequested);
    executor.Complete();
    controller.WhenIdleAsync().GetAwaiter().GetResult();
    Assert.Equal(PlaybackStatus.Idle, controller.Status);
}

static void PlaybackControllerCancelsHoldLoopWhenTriggerIsReleased()
{
    var document = new MacroDocument(
        1,
        "hold",
        new PlaybackSettings(new HotkeyGesture(HidModifier.None, HidKey.F9), PlaybackMode.HoldLoop, 1),
        [new KeyStep(KeyActionKind.Tap, HidKey.A, HidModifier.None, TimeSpan.Zero)]);
    var executor = new ControlledPlaybackExecutor();
    var controller = new MacroPlaybackController(document, executor);

    controller.TriggerPressedAsync().GetAwaiter().GetResult();
    controller.TriggerReleased();

    Assert.True(executor.LastCancellationToken.IsCancellationRequested);
    executor.Complete();
    controller.WhenIdleAsync().GetAwaiter().GetResult();
    Assert.Equal(PlaybackStatus.Idle, controller.Status);
}

static void PlaybackControllerContainsExecutorFailures()
{
    var document = new MacroDocument(
        1,
        "foreground-switch-failure",
        [new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)]);
    var failure = new InvalidOperationException("simulated SendInput failure after foreground switch");
    var controller = new MacroPlaybackController(document, new FailingPlaybackExecutor(failure));

    controller.TriggerPressedAsync().GetAwaiter().GetResult();
    var result = controller.WhenIdleAsync().GetAwaiter().GetResult();

    Assert.Equal(PlaybackRunStatus.Failed, result.Status);
    Assert.Equal(PlaybackStatus.Error, controller.Status);
    Assert.True(ReferenceEquals(failure, controller.LastError));
}

static void PlaybackExecutorChecksCancellationBeforeDelayedActions()
{
    var document = new MacroDocument(
        1,
        "cancel",
        [new WaitStep(TimeSpan.FromMilliseconds(10)), new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)]);
    var sink = new RecordingInputSink();
    using var cancellation = new CancellationTokenSource();
    var delay = new CancellingDelayStrategy(cancellation);
    var executor = new MacroPlaybackExecutor(sink, delay);

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, Count: 1, PixelEvaluationMode.MatchAll, NoWait: false),
        cancellation.Token).GetAwaiter().GetResult();

    Assert.True(result.Cancelled);
    Assert.False(sink.Actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
}

static void PlaybackExecutorReleasesOrdinaryKeyAfterInputFailure()
{
    var keyDown = new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None);
    var keyUp = new KeyInputAction(KeyActionKind.Up, HidKey.A, HidModifier.None);
    var sink = new FailOnceInputSink(failOnAttempt: 2);
    var document = new MacroDocument(
        1,
        "release-on-failure",
        [
            new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero),
            new WaitStep(TimeSpan.FromMilliseconds(1)),
            new KeyStep(KeyActionKind.Up, HidKey.A, HidModifier.None, TimeSpan.Zero)
        ]);
    var executor = new MacroPlaybackExecutor(sink);

    Assert.Throws<InvalidOperationException>(() => executor.RunAsync(
        document,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.MatchAll, NoWait: true),
        CancellationToken.None).GetAwaiter().GetResult());

    Assert.Equal(keyDown, sink.Actions[0]);
    Assert.Equal(keyUp, sink.Actions[^1]);
    Assert.Equal(3, sink.Attempts);
}

static void ToggleLoopSealsUnmatchedKeyBeforeNextRound()
{
    using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    var keyDown = new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None);
    var keyUp = new KeyInputAction(KeyActionKind.Up, HidKey.A, HidModifier.None);
    var sink = new CancellingOnActionInputSink(cancellation, keyDown, cancelAfterMatches: 2);
    var document = new MacroDocument(
        1,
        "loop-unmatched-kd",
        new PlaybackSettings(null, PlaybackMode.ToggleLoop, 1),
        [new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)]);
    var executor = new MacroPlaybackExecutor(sink);

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(PlaybackMode.ToggleLoop, 1, PixelEvaluationMode.MatchAll, NoWait: true),
        cancellation.Token).GetAwaiter().GetResult();

    Assert.True(result.Cancelled);
    var actions = sink.Actions.ToArray();
    var firstDown = Array.IndexOf(actions, keyDown);
    var firstUp = Array.IndexOf(actions, keyUp);
    var secondDown = Array.IndexOf(actions, keyDown, firstDown + 1);
    Assert.True(firstDown >= 0);
    Assert.True(firstUp > firstDown);
    Assert.True(secondDown > firstUp);
    Assert.Equal(keyUp, actions[^1]);
}

static void PlaybackExecutorResolvesMacroCallSteps()
{
    var sink = new RecordingInputSink();
    var target = new MacroDocument(
        1,
        "burst",
        [new KeyStep(KeyActionKind.Tap, HidKey.B, HidModifier.None, TimeSpan.FromMilliseconds(1))]);
    var document = new MacroDocument(
        1,
        "caller",
        [new MacroCallStep("burst")]);
    var executor = new MacroPlaybackExecutor(
        sink,
        macroResolver: name => name == "burst" ? target : null);

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, Count: 1, PixelEvaluationMode.MatchAll, NoWait: true),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.Equal(PlaybackRunStatus.Completed, result.Status);
    Assert.Equal(2, sink.Actions.Count);
    Assert.Equal(new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None), sink.Actions[0]);
    Assert.Equal(new KeyInputAction(KeyActionKind.Up, HidKey.B, HidModifier.None), sink.Actions[1]);
}

static void PlaybackExecutorStopsOnlyCurrentNestedSequence()
{
    var sink = new RecordingInputSink();
    var nested = new MacroDocument(
        1,
        "nested",
        [
            new KeyStep(KeyActionKind.Down, HidKey.B, HidModifier.None, TimeSpan.Zero),
            new StopCurrentSequenceStep(),
            new KeyStep(KeyActionKind.Down, HidKey.C, HidModifier.None, TimeSpan.Zero)
        ]);
    var root = new MacroDocument(
        1,
        "root",
        [
            new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero),
            new MacroCallStep("nested"),
            new KeyStep(KeyActionKind.Down, HidKey.D, HidModifier.None, TimeSpan.Zero)
        ]);
    var executor = new MacroPlaybackExecutor(sink, macroResolver: name => name == "nested" ? nested : null);

    var result = executor.RunAsync(
        root,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.MatchAll, NoWait: true),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.False(result.Cancelled);
    Assert.Equal(3, sink.Actions.Count);
    Assert.Equal(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None), sink.Actions[0]);
    Assert.Equal(new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None), sink.Actions[1]);
    Assert.Equal(new KeyInputAction(KeyActionKind.Down, HidKey.D, HidModifier.None), sink.Actions[2]);
}

static void StopCurrentMacroLayerAdvancesRootPlaybackIterations()
{
    var sink = new RecordingInputSink();
    var root = new MacroDocument(
        1,
        "root-layer",
        [
            new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero),
            new StopCurrentSequenceStep(),
            new KeyStep(KeyActionKind.Down, HidKey.B, HidModifier.None, TimeSpan.Zero)
        ]);
    var executor = new MacroPlaybackExecutor(sink);

    var result = executor.RunAsync(
        root,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, 3, PixelEvaluationMode.MatchAll, NoWait: true),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.False(result.Cancelled);
    Assert.Equal(3, result.IterationsCompleted);
    Assert.Equal(3, sink.Actions.Count(action => action == new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
    Assert.False(sink.Actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None)));
}

static void PlaybackExecutorStopsAllFixedCountIterations()
{
    var sink = new RecordingInputSink();
    var document = new MacroDocument(
        1,
        "stop-all",
        [
            new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero),
            new StopAllSequencesStep(),
            new KeyStep(KeyActionKind.Down, HidKey.B, HidModifier.None, TimeSpan.Zero)
        ]);
    var executor = new MacroPlaybackExecutor(sink);

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, 5, PixelEvaluationMode.MatchAll, NoWait: true),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.True(result.Cancelled);
    Assert.Equal(0, result.IterationsCompleted);
    Assert.True(sink.Actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
    Assert.False(sink.Actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None)));
}

static void PlaybackExecutorAllowsCancellableTailSelfCalls()
{
    using var cancellation = new CancellationTokenSource();
    var sink = new CancellingInputSink(cancellation, cancelAfter: 6);
    MacroDocument? document = null;
    document = new MacroDocument(
        1,
        "self",
        [
            new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero),
            new KeyStep(KeyActionKind.Up, HidKey.A, HidModifier.None, TimeSpan.Zero),
            new MacroCallStep("self")
        ]);
    var executor = new MacroPlaybackExecutor(sink, macroResolver: name => name == "self" ? document : null);

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.MatchAll, NoWait: true),
        cancellation.Token).GetAwaiter().GetResult();

    Assert.True(result.Cancelled);
    Assert.True(sink.Actions.Count >= 6);
}

static void PlaybackExecutorDurationEstimateStopsCyclicMacroCalls()
{
    var executorCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackExecutor.cs"));
    Assert.Contains("EstimateMacroCallDurationTicks", executorCode);
    Assert.Contains("if (!visiting.Add(document))", executorCode);
    Assert.Contains("ReferenceEqualityComparer.Instance", executorCode);

    using var cancellation = new CancellationTokenSource();
    var sink = new CancellingInputSink(cancellation, cancelAfter: 4);
    MacroDocument? document = null;
    document = new MacroDocument(
        1,
        "cycle",
        PlaybackSettings.Default,
        [
            new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero),
            new KeyStep(KeyActionKind.Up, HidKey.A, HidModifier.None, TimeSpan.Zero),
            new MacroCallStep("cycle")
        ],
        [
            new ConditionalDirective(
                "watch",
                "pixel",
                0,
                1,
                new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0),
                [])
        ]);
    var executor = new MacroPlaybackExecutor(sink, livePixelEvaluator: _ => false, macroResolver: name => name == "cycle" ? document : null);

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.Live, NoWait: true),
        cancellation.Token).GetAwaiter().GetResult();

    Assert.True(result.Cancelled);
}

static void ConditionStopAllCancelsMainTimeline()
{
    var sink = new RecordingInputSink();
    var matcher = new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0);
    var document = new MacroDocument(
        1,
        "condition-stop-all",
        PlaybackSettings.Default,
        [new WaitStep(TimeSpan.FromSeconds(1)), new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)],
        [new ConditionalDirective("stop", "stop", 0, 1, matcher, [new StopAllSequencesStep()])]);
    var executor = new MacroPlaybackExecutor(sink, livePixelEvaluator: _ => true);

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.Live, NoWait: false, PrecisionMode.Balanced),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.True(result.Cancelled);
    Assert.False(sink.Actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
}

static void ConditionStopIterationSkipsRemainingMainSequenceOnBatchPath()
{
    var sink = new RecordingInputSink();
    var matcher = new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0);
    var document = new MacroDocument(
        1,
        "condition-stop-iteration",
        PlaybackSettings.Default,
        [new WaitStep(TimeSpan.FromSeconds(1)), new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)],
        [new ConditionalDirective(
            "stop-iter",
            "stop-iter",
            0,
            1,
            matcher,
            [new StopCurrentIterationStep()],
            PollInterval: TimeSpan.FromMilliseconds(2))]);
    var executor = new MacroPlaybackExecutor(sink, livePixelEvaluator: _ => true);

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.Live, NoWait: false, PrecisionMode.Balanced),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.False(result.Cancelled);
    Assert.Equal(1, result.IterationsCompleted);
    Assert.False(sink.Actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
}

static void StartupGateThenStopIterationSkipsMainSequence()
{
    var sink = new RecordingInputSink();
    var matcher = new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0);
    var document = new MacroDocument(
        1,
        "gate-stop-iteration",
        PlaybackSettings.Default,
        [new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)],
        [new ConditionalDirective(
            "gate",
            "gate",
            0,
            0,
            matcher,
            [new StopCurrentIterationStep()],
            PollInterval: TimeSpan.FromMilliseconds(2),
            ExecutionMode: ConditionExecutionMode.GateMainSequence)]);
    var executor = new MacroPlaybackExecutor(sink, livePixelEvaluator: _ => true);

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.Live, NoWait: false, PrecisionMode.Balanced),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.False(result.Cancelled);
    Assert.Equal(1, result.IterationsCompleted);
    Assert.False(sink.Actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
}

static void ToggleLoopGateThenStopIterationContinuesNextRound()
{
    using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    var gateAction = new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None);
    var sink = new CancellingOnActionInputSink(cancellation, gateAction, cancelAfterMatches: 3);
    var matcher = new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0);
    var document = new MacroDocument(
        1,
        "gate-toggle-restart",
        new PlaybackSettings(null, PlaybackMode.ToggleLoop, 1),
        [new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)],
        [new ConditionalDirective(
            "gate",
            "gate",
            0,
            0,
            matcher,
            [new KeyStep(KeyActionKind.Down, HidKey.B, HidModifier.None, TimeSpan.Zero), new StopCurrentIterationStep()],
            PollInterval: TimeSpan.FromMilliseconds(2),
            ExecutionMode: ConditionExecutionMode.GateMainSequence)]);
    var executor = new MacroPlaybackExecutor(sink, livePixelEvaluator: _ => true);

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(PlaybackMode.ToggleLoop, 1, PixelEvaluationMode.Live, NoWait: false, PrecisionMode.Balanced),
        cancellation.Token).GetAwaiter().GetResult();

    Assert.True(result.Cancelled);
    Assert.True(result.IterationsCompleted >= 2);
    Assert.Equal(3, sink.Actions.Count(action => action == gateAction));
    Assert.False(sink.Actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
}

static void PauseConditionModeShiftsRemainingMainTimeline()
{
    var sink = new TimestampInputSink();
    var matcher = new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0);
    var document = new MacroDocument(
        1,
        "condition-pause",
        PlaybackSettings.Default,
        [new WaitStep(TimeSpan.FromMilliseconds(150)), new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)],
        [new ConditionalDirective(
            "pause",
            "pause",
            0,
            1,
            matcher,
            [new WaitStep(TimeSpan.FromMilliseconds(60)), new KeyStep(KeyActionKind.Down, HidKey.B, HidModifier.None, TimeSpan.Zero)],
            ExecutionMode: ConditionExecutionMode.PauseMainTimeline)]);
    var executor = new MacroPlaybackExecutor(sink, livePixelEvaluator: _ => true);
    var started = Stopwatch.GetTimestamp();

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.Live, NoWait: false, PrecisionMode.Balanced),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.False(result.Cancelled);
    var conditionAction = sink.Entries.Single(entry => entry.Action == new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None));
    var mainAction = sink.Entries.Single(entry => entry.Action == new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None));
    Assert.True(conditionAction.Timestamp < mainAction.Timestamp);
    var mainElapsedMs = (mainAction.Timestamp - started) * 1000.0 / Stopwatch.Frequency;
    Assert.True(mainElapsedMs >= 180);
}

static void ConditionActionsCallNestedMacrosAndStopOnlyCurrentChild()
{
    var sink = new TimestampInputSink();
    var matcher = new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0);
    var child = new MacroDocument(
        1,
        "child",
        [
            new KeyStep(KeyActionKind.Down, HidKey.B, HidModifier.None, TimeSpan.Zero),
            new StopCurrentSequenceStep(),
            new KeyStep(KeyActionKind.Down, HidKey.C, HidModifier.None, TimeSpan.Zero)
        ]);
    var sibling = new MacroDocument(
        1,
        "sibling",
        [new KeyStep(KeyActionKind.Down, HidKey.D, HidModifier.None, TimeSpan.Zero)]);
    var root = new MacroDocument(
        1,
        "macro1",
        PlaybackSettings.Default,
        [new WaitStep(TimeSpan.FromMilliseconds(60)), new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)],
        [new ConditionalDirective(
            "nested",
            "nested",
            0,
            1,
            matcher,
            [
                new MacroCallStep("child"),
                new MacroCallStep("sibling"),
                new KeyStep(KeyActionKind.Down, HidKey.E, HidModifier.None, TimeSpan.Zero)
            ],
            PollInterval: TimeSpan.FromMilliseconds(2),
            ExecutionMode: ConditionExecutionMode.PauseMainTimeline)]);
    var executor = new MacroPlaybackExecutor(
        sink,
        livePixelEvaluator: _ => true,
        macroResolver: name => name switch
        {
            "child" => child,
            "sibling" => sibling,
            _ => null
        });

    var result = executor.RunAsync(
        root,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.Live, NoWait: false, PrecisionMode.Balanced),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.False(result.Cancelled);
    var actions = sink.Entries.Select(entry => entry.Action).ToArray();
    Assert.True(actions.SequenceEqual(
    [
        new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None),
        new KeyInputAction(KeyActionKind.Down, HidKey.D, HidModifier.None),
        new KeyInputAction(KeyActionKind.Down, HidKey.E, HidModifier.None),
        new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)
    ]));
    Assert.False(actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.C, HidModifier.None)));
}

static void ConditionStopCurrentLayerKeepsMainIterationRunning()
{
    var sink = new TimestampInputSink();
    var matcher = new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0);
    var root = new MacroDocument(
        1,
        "condition-layer",
        PlaybackSettings.Default,
        [new WaitStep(TimeSpan.FromMilliseconds(60)), new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)],
        [new ConditionalDirective(
            "stop-layer",
            "stop-layer",
            0,
            1,
            matcher,
            [
                new KeyStep(KeyActionKind.Down, HidKey.B, HidModifier.None, TimeSpan.Zero),
                new StopCurrentSequenceStep(),
                new KeyStep(KeyActionKind.Down, HidKey.C, HidModifier.None, TimeSpan.Zero)
            ],
            PollInterval: TimeSpan.FromMilliseconds(2),
            ExecutionMode: ConditionExecutionMode.PauseMainTimeline)]);
    var executor = new MacroPlaybackExecutor(sink, livePixelEvaluator: _ => true);

    var result = executor.RunAsync(
        root,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.Live, NoWait: false, PrecisionMode.Balanced),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.False(result.Cancelled);
    var actions = sink.Entries.Select(entry => entry.Action).ToArray();
    Assert.True(actions.SequenceEqual(
    [
        new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None),
        new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)
    ]));
    Assert.False(actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.C, HidModifier.None)));
}

static void NestedConditionStopAllCancelsMainTimeline()
{
    var sink = new TimestampInputSink();
    var matcher = new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0);
    var child = new MacroDocument(
        1,
        "stopper",
        [
            new KeyStep(KeyActionKind.Down, HidKey.B, HidModifier.None, TimeSpan.Zero),
            new StopAllSequencesStep(),
            new KeyStep(KeyActionKind.Down, HidKey.C, HidModifier.None, TimeSpan.Zero)
        ]);
    var root = new MacroDocument(
        1,
        "macro1",
        PlaybackSettings.Default,
        [new WaitStep(TimeSpan.FromMilliseconds(250)), new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)],
        [new ConditionalDirective(
            "stop-all",
            "stop-all",
            0,
            1,
            matcher,
            [new MacroCallStep("stopper"), new KeyStep(KeyActionKind.Down, HidKey.D, HidModifier.None, TimeSpan.Zero)],
            PollInterval: TimeSpan.FromMilliseconds(2))]);
    var executor = new MacroPlaybackExecutor(
        sink,
        livePixelEvaluator: _ => true,
        macroResolver: name => name == "stopper" ? child : null);

    var result = executor.RunAsync(
        root,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, 3, PixelEvaluationMode.Live, NoWait: false, PrecisionMode.Balanced),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.True(result.Cancelled);
    Assert.Equal(0, result.IterationsCompleted);
    var actions = sink.Entries.Select(entry => entry.Action).ToArray();
    Assert.True(actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None)));
    Assert.False(actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
    Assert.False(actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.C, HidModifier.None)));
    Assert.False(actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.D, HidModifier.None)));
}

static void ToggleLoopRearmsVisualConditionsAfterStopIterationThenActions()
{
    using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    var evaluations = 0;
    var matcher = new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0);
    var conditionAction = new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None);
    var sink = new CancellingOnActionInputSink(cancellation, conditionAction, cancelAfterMatches: 3);
    var child = new MacroDocument(
        1,
        "condition-action",
        [new KeyStep(KeyActionKind.Down, HidKey.B, HidModifier.None, TimeSpan.Zero)]);
    var root = new MacroDocument(
        1,
        "macro1",
        new PlaybackSettings(null, PlaybackMode.ToggleLoop, 1),
        [new WaitStep(TimeSpan.FromMilliseconds(250)), new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)],
        [new ConditionalDirective(
            "visual",
            "visual",
            0,
            1,
            matcher,
            [
                new MacroCallStep("condition-action"),
                new StopCurrentIterationStep(),
                new KeyStep(KeyActionKind.Down, HidKey.D, HidModifier.None, TimeSpan.Zero)
            ],
            PollInterval: TimeSpan.FromMilliseconds(2),
            ExecutionMode: ConditionExecutionMode.PauseMainTimeline)]);
    var executor = new MacroPlaybackExecutor(
        sink,
        livePixelEvaluator: _ =>
        {
            Interlocked.Increment(ref evaluations);
            return true;
        },
        macroResolver: name => name == "condition-action" ? child : null);

    var result = executor.RunAsync(
        root,
        new PlaybackExecutionOptions(PlaybackMode.ToggleLoop, 1, PixelEvaluationMode.Live, NoWait: false, PrecisionMode.Balanced),
        cancellation.Token).GetAwaiter().GetResult();

    Assert.True(result.Cancelled);
    Assert.True(evaluations >= 3);
    Assert.Equal(3, sink.Actions.Count(action => action == conditionAction));
    Assert.False(sink.Actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
    Assert.False(sink.Actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.D, HidModifier.None)));
}

static void FixedCountRearmsStartupGatesAndStepRangeConditionsEachIteration()
{
    var sink = new RecordingInputSink();
    var matcher = new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0);
    var document = new MacroDocument(
        1,
        "loop-rearm",
        PlaybackSettings.Default,
        [
            new WaitStep(TimeSpan.FromMilliseconds(80)),
            new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)
        ],
        [
            new ConditionalDirective(
                "gate",
                "gate",
                -1,
                -1,
                matcher,
                [new KeyStep(KeyActionKind.Down, HidKey.B, HidModifier.None, TimeSpan.Zero)],
                PollInterval: TimeSpan.FromMilliseconds(2),
                ExecutionMode: ConditionExecutionMode.GateMainSequence),
            new ConditionalDirective(
                "step-range",
                "step-range",
                0,
                0,
                matcher,
                [new KeyStep(KeyActionKind.Down, HidKey.C, HidModifier.None, TimeSpan.Zero)],
                PollInterval: TimeSpan.FromMilliseconds(2))
        ]);
    var executor = new MacroPlaybackExecutor(sink, livePixelEvaluator: _ => true);

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(
            PlaybackMode.FixedCount,
            Count: 2,
            PixelEvaluationMode.Live,
            NoWait: false,
            PrecisionMode.Balanced),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.Equal(PlaybackRunStatus.Completed, result.Status);
    Assert.False(result.Cancelled);
    Assert.Equal(2, result.IterationsCompleted);
    Assert.Equal(2, sink.Actions.Count(action => action == new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None)));
    Assert.Equal(2, sink.Actions.Count(action => action == new KeyInputAction(KeyActionKind.Down, HidKey.C, HidModifier.None)));
    Assert.Equal(2, sink.Actions.Count(action => action == new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
}

static void ConditionSelfCallsDoNotRecursivelyRearmConditionMonitors()
{
    var sink = new TimestampInputSink();
    var evaluations = 0;
    var matcher = new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0);
    MacroDocument? root = null;
    root = new MacroDocument(
        1,
        "macro1",
        PlaybackSettings.Default,
        [new WaitStep(TimeSpan.FromMilliseconds(20)), new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)],
        [new ConditionalDirective(
            "self-call",
            "self-call",
            0,
            1,
            matcher,
            [
                new KeyStep(KeyActionKind.Down, HidKey.B, HidModifier.None, TimeSpan.Zero),
                new MacroCallStep("macro1")
            ],
            PollInterval: TimeSpan.FromMilliseconds(2),
            ExecutionMode: ConditionExecutionMode.PauseMainTimeline)]);
    var executor = new MacroPlaybackExecutor(
        sink,
        livePixelEvaluator: _ =>
        {
            Interlocked.Increment(ref evaluations);
            return true;
        },
        macroResolver: name => name == "macro1" ? root : null);

    var result = executor.RunAsync(
        root,
        new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.Live, NoWait: false, PrecisionMode.Balanced),
        CancellationToken.None).GetAwaiter().GetResult();

    Assert.False(result.Cancelled);
    Assert.Equal(1, evaluations);
    var actions = sink.Entries.Select(entry => entry.Action).ToArray();
    Assert.Equal(1, actions.Count(action => action == new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None)));
    Assert.Equal(2, actions.Count(action => action == new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
}

static void LocalizationNormalizesSupportedCultures()
{
    Assert.Equal("zh-CN", LocalizationService.NormalizeCultureName(new CultureInfo("zh-Hans-CN")));
    Assert.Equal("zh-TW", LocalizationService.NormalizeCultureName(new CultureInfo("zh-Hant-HK")));
    Assert.Equal("en-US", LocalizationService.NormalizeCultureName(new CultureInfo("fr-FR")));
}

static void LocalizationResourcesCoverPlaybackLabelInThreeLanguages()
{
    Assert.Equal("Playback", LocalizationService.Get("Playback", new CultureInfo("en-US")));
    Assert.Equal("播放", LocalizationService.Get("Playback", new CultureInfo("zh-CN")));
    Assert.Equal("播放", LocalizationService.Get("Playback", new CultureInfo("zh-TW")));
}

static void LocalizationResourcesCoverMacroWorkbenchLabelsInThreeLanguages()
{
    Assert.Equal("Macro Library Manager", LocalizationService.Get("MacroLibrary", new CultureInfo("en-US")));
    Assert.Equal("宏数据库管理", LocalizationService.Get("MacroLibrary", new CultureInfo("zh-CN")));
    Assert.Equal("巨集資料庫管理", LocalizationService.Get("MacroLibrary", new CultureInfo("zh-TW")));
    Assert.Equal("Keyboard Function", LocalizationService.Get("AddKeyboard", new CultureInfo("en-US")));
    Assert.Equal("键盘功能", LocalizationService.Get("AddKeyboard", new CultureInfo("zh-CN")));
    Assert.Equal("鍵盤功能", LocalizationService.Get("AddKeyboard", new CultureInfo("zh-TW")));
    Assert.Equal("Macro", LocalizationService.Get("AddMacro", new CultureInfo("en-US")));
    Assert.Equal("宏", LocalizationService.Get("AddMacro", new CultureInfo("zh-CN")));
    Assert.Equal("巨集", LocalizationService.Get("AddMacro", new CultureInfo("zh-TW")));
    Assert.Equal("Stop Current Iteration", LocalizationService.Get("AddStopIteration", new CultureInfo("en-US")));
    Assert.Equal("停止本轮播放", LocalizationService.Get("AddStopIteration", new CultureInfo("zh-CN")));
    Assert.Equal("停止本輪播放", LocalizationService.Get("AddStopIteration", new CultureInfo("zh-TW")));
    Assert.Equal("Pixel IF", LocalizationService.Get("PixelIf", new CultureInfo("en-US")));
    Assert.Equal("像素 IF 条件", LocalizationService.Get("PixelIf", new CultureInfo("zh-CN")));
    Assert.Equal("像素 IF 條件", LocalizationService.Get("PixelIf", new CultureInfo("zh-TW")));
    Assert.Equal("Relative", LocalizationService.Get("MoveModeRelative", new CultureInfo("en-US")));
    Assert.Equal("相对", LocalizationService.Get("MoveModeRelative", new CultureInfo("zh-CN")));
    Assert.Equal("相對", LocalizationService.Get("MoveModeRelative", new CultureInfo("zh-TW")));
    Assert.Equal("Absolute", LocalizationService.Get("MoveModeAbsolute", new CultureInfo("en-US")));
    Assert.Equal("绝对", LocalizationService.Get("MoveModeAbsolute", new CultureInfo("zh-CN")));
    Assert.Equal("絕對", LocalizationService.Get("MoveModeAbsolute", new CultureInfo("zh-TW")));
}

static void MacroStudioManifestRequestsAdministratorByDefault()
{
    var manifestPath = Path.Combine("src", "ui", "MacroStudio", "app.manifest");
    var projectPath = Path.Combine("src", "ui", "MacroStudio", "MacroStudio.csproj");

    Assert.True(File.Exists(manifestPath));
    Assert.Contains("level=\"requireAdministrator\"", File.ReadAllText(manifestPath));
    Assert.Contains("<ApplicationManifest>app.manifest</ApplicationManifest>", File.ReadAllText(projectPath));
}

static void MacroHidReleaseVersionIsTwoFourZero()
{
    var buildProps = File.ReadAllText("Directory.Build.props");
    var installer = File.ReadAllText(Path.Combine("installer", "MacroHID.iss"));
    var installerBuild = File.ReadAllText(Path.Combine("scripts", "Build-Installer.ps1"));
    var readme = File.ReadAllText("README.md");
    var releaseNotes = File.ReadAllText(Path.Combine("docs", "releases", "2.4.0.md"));

    Assert.Contains("<Version>2.4.0</Version>", buildProps);
    Assert.Contains("<AssemblyVersion>2.4.0.0</AssemblyVersion>", buildProps);
    Assert.Contains("<FileVersion>2.4.0.0</FileVersion>", buildProps);
    Assert.Contains("<InformationalVersion>2.4.0</InformationalVersion>", buildProps);
    Assert.Contains("<IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion>", buildProps);
    Assert.Contains("#define AppVersion \"2.4.0\"", installer);
    Assert.Contains("[string]$Version = \"2.4.0\"", installerBuild);
    Assert.Contains("MacroHID Studio 当前版本是 **2.4.0**", readme);
    Assert.Contains("MacroHID Studio 2.4.0", releaseNotes);
    Assert.Contains("<Version>2.4.0</Version>", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MacroStudio.csproj")));
}

static void MacroStudioUsesBorderlessCustomWindowChrome()
{
    var xaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var codeBehind = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var stepEditorXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml"));
    var lightThemeXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "LightTheme.xaml"));

    Assert.Contains("WindowStyle=\"None\"", xaml);
    Assert.Contains("WindowChrome.WindowChrome", xaml);
    Assert.Contains("MinimizeWindowButton", xaml);
    Assert.Contains("MaximizeWindowButton", xaml);
    Assert.Contains("CloseWindowButton", xaml);
    Assert.DoesNotContain("StepEditorPanel", xaml);
    Assert.Contains("InlineStepEditorPopup", stepSequenceXaml);
    Assert.Contains("MacroTargetBox", stepEditorXaml);
    Assert.Contains("PickPixelColorButton", stepEditorXaml);
    Assert.Contains("Color=\"#FCFBF8\"", lightThemeXaml);
    Assert.Contains("TopChromeBar_MouseLeftButtonDown", codeBehind);
    Assert.Contains("ToggleMaximize", codeBehind);
}

static void MacroStudioMaximizedBorderlessWindowRespectsTaskbarWorkArea()
{
    var codeBehind = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("OnSourceInitialized", codeBehind);
    Assert.Contains("HwndSource.FromHwnd", codeBehind);
    Assert.Contains("WindowProcedure", codeBehind);
    Assert.Contains("WM_GETMINMAXINFO", codeBehind);
    Assert.Contains("GetMonitorInfo", codeBehind);
    Assert.Contains("MONITOR_DEFAULTTONEAREST", codeBehind);
    Assert.Contains("rcWork", codeBehind);
    Assert.Contains("ptMaxPosition", codeBehind);
    Assert.Contains("ptMaxSize", codeBehind);
    Assert.Contains("source.RemoveHook(WindowProcedure)", codeBehind);
    Assert.Contains("WindowState = WindowState.Minimized", codeBehind);
    Assert.Contains("ApplyCloseBehavior", codeBehind);
    Assert.Contains("msg == WM_CLOSE", codeBehind);
    Assert.Contains("== SC_CLOSE", codeBehind);
    Assert.Contains("QueueClosePrompt();", codeBehind);
    Assert.Contains("if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;", codeBehind);
    Assert.Contains("dialog.ContentRendered += (_, _) => dialog.Activate();", codeBehind);
    Assert.Contains("CloseButtonBehavior", codeBehind);
    Assert.DoesNotContain("ShouldHideMinimizedWindowInTray()", codeBehind);
    Assert.DoesNotContain("SC_MINIMIZE && taskbarMinimizeDepth == 0", codeBehind);
}

static void SwitchingScreensDoesNotMinimizeMacroStudioToTheTray()
{
    Assert.False(TrayMinimizePolicy.ShouldHideToTray(ScreenSwitch()));
    Assert.False(TrayMinimizePolicy.ShouldHideToTray(ScreenSwitch() with { PointerOverTaskbar = true }));
    Assert.False(TrayMinimizePolicy.ShouldHideToTray(ScreenSwitch() with { WinDownMinimizeChord = true }));
    Assert.False(TrayMinimizePolicy.ShouldHideToTray(new TrayMinimizePolicy.Gesture(
        ProgrammaticMinimize: false,
        MonitorMoveChord: false,
        DisplayTransition: true,
        PointerOverTaskbar: true,
        WinDownMinimizeChord: false)));
    Assert.False(TrayMinimizePolicy.ShouldHideToTray(new TrayMinimizePolicy.Gesture(
        ProgrammaticMinimize: true,
        MonitorMoveChord: false,
        DisplayTransition: false,
        PointerOverTaskbar: true,
        WinDownMinimizeChord: true)));
    Assert.False(TrayMinimizePolicy.ShouldHideToTray(default));

    Assert.True(TrayMinimizePolicy.ShouldHideToTray(new TrayMinimizePolicy.Gesture(
        ProgrammaticMinimize: false,
        MonitorMoveChord: false,
        DisplayTransition: false,
        PointerOverTaskbar: true,
        WinDownMinimizeChord: false)));
    Assert.True(TrayMinimizePolicy.ShouldHideToTray(new TrayMinimizePolicy.Gesture(
        ProgrammaticMinimize: false,
        MonitorMoveChord: false,
        DisplayTransition: false,
        PointerOverTaskbar: false,
        WinDownMinimizeChord: true)));
    Assert.True(TrayMinimizePolicy.IsMinimizeCommand(0xF020));
    Assert.True(TrayMinimizePolicy.IsMinimizeCommand(0xF022));
    Assert.False(TrayMinimizePolicy.IsMinimizeCommand(0xF010));

    static TrayMinimizePolicy.Gesture ScreenSwitch() => new(
        ProgrammaticMinimize: false,
        MonitorMoveChord: true,
        DisplayTransition: false,
        PointerOverTaskbar: false,
        WinDownMinimizeChord: false);
}

static void MacroStudioUsesLauncherStyleSoftWorkbenchShell()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var lightThemeXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "LightTheme.xaml"));
    var darkThemeXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "DarkTheme.xaml"));
    var sharedStyles = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "SharedStyles.xaml"));
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));

    Assert.Contains("x:Name=\"AppShellRoot\"", mainWindowXaml);
    Assert.Contains("x:Name=\"CommandBar\"", mainWindowXaml);
    Assert.Contains("x:Name=\"DockHost\"", mainWindowXaml);
    Assert.Contains("x:Name=\"LeftDockContent\"", mainWindowXaml);
    Assert.Contains("x:Name=\"CenterDockContent\"", mainWindowXaml);
    Assert.Contains("x:Name=\"RightDockContent\"", mainWindowXaml);
    Assert.Contains("x:Name=\"BottomDockContent\"", mainWindowXaml);
    Assert.Contains("Height=\"900\"", mainWindowXaml);
    Assert.Contains("MinHeight=\"560\"", mainWindowXaml);
    Assert.Contains("Width=\"1440\"", mainWindowXaml);
    Assert.Contains("MinWidth=\"1040\"", mainWindowXaml);
    Assert.Contains("controls:WorkspaceDockHost x:Name=\"DockHost\" ClipToBounds=\"True\"", mainWindowXaml);
    Assert.Contains("ColumnDefinition x:Name=\"LeftDockColumn\" Width=\"218\" MinWidth=\"174\"", mainWindowXaml);
    Assert.Contains("ColumnDefinition x:Name=\"CenterDockColumn\" Width=\"*\" MinWidth=\"420\"", mainWindowXaml);
    Assert.Contains("ColumnDefinition x:Name=\"RightDockColumn\" Width=\"550\" MinWidth=\"270\"", mainWindowXaml);
    Assert.Contains("<controls:SmoothGridSplitter x:Name=\"LeftDockSplitter\"", mainWindowXaml);
    Assert.Contains("<controls:SmoothGridSplitter x:Name=\"RightDockSplitter\"", mainWindowXaml);
    Assert.DoesNotContain("Width=\"250\"", mainWindowXaml);
    Assert.Contains("AutomationProperties.AutomationId=\"ConditionSequenceColumn\"", mainWindowXaml);
    Assert.Contains("AutomationProperties.AutomationId=\"SequencePanelControl\"", mainWindowXaml);
    Assert.Contains("Grid.Column=\"4\"", mainWindowXaml);
    Assert.Contains("Background=\"{DynamicResource InspectorBackground}\"", mainWindowXaml);
    Assert.Contains("x:Name=\"JsonPanelHost\" Grid.Row=\"2\"", mainWindowXaml);
    Assert.Contains("<ContentControl x:Name=\"SequencePanelHost\">", mainWindowXaml);
    Assert.Contains("<Border ClipToBounds=\"True\">", mainWindowXaml);
    Assert.Contains("ClipToBounds=\"True\"", mainWindowXaml);
    Assert.Contains("<controls:ConditionDirectivePanel x:Name=\"ConditionPanel\"", mainWindowXaml);
    Assert.DoesNotContain("Grid.Column=\"6\"", mainWindowXaml);

    Assert.Contains("Color=\"#FCFBF8\"", lightThemeXaml);
    Assert.Contains("Color=\"#F6F4EF\"", lightThemeXaml);
    Assert.Contains("Color=\"#EFEAE2\"", lightThemeXaml);
    Assert.Contains("Color=\"#22211E\"", darkThemeXaml);
    Assert.Contains("Color=\"#282621\"", darkThemeXaml);

    Assert.Contains("Style x:Key=\"CommandBarButton\"", sharedStyles);
    Assert.Contains("Style TargetType=\"{x:Type TreeView}\"", sharedStyles);
    Assert.Contains("Style TargetType=\"{x:Type TreeViewItem}\"", sharedStyles);
    Assert.Contains("Style x:Key=\"SoftListItemBorder\"", sharedStyles);
    Assert.Contains("CornerRadius=\"14\"", sharedStyles);
    Assert.Contains("ShadowDepth=\"0\"", sharedStyles);

    Assert.Contains("ItemContainerStyle=\"{StaticResource StepTableContainer}\"", stepSequenceXaml);
    Assert.Contains("Style=\"{StaticResource SidebarPanelBorderStyle}\"", libraryXaml);
}

static void MacroStudioLaysOutBaseAndConditionalSequencesSideBySide()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));

    Assert.Contains("AutomationProperties.AutomationId=\"ConditionSequenceColumn\"", mainWindowXaml);
    Assert.Contains("<controls:SequencePanel x:Name=\"SequencePanelControl\"", mainWindowXaml);
    Assert.Contains("<controls:ConditionDirectivePanel x:Name=\"ConditionPanel\"", mainWindowXaml);
    Assert.Contains("x:Name=\"ConditionToolTitle\" Text=\"条件序列\"", mainWindowXaml);
    Assert.DoesNotContain("Header=\"条件\" IsExpanded=\"False\"", mainWindowXaml);
    Assert.True(mainWindowXaml.IndexOf("SequencePanelControl", StringComparison.Ordinal) < mainWindowXaml.IndexOf("ConditionPanel", StringComparison.Ordinal));

    Assert.Contains("x:Name=\"ConditionSequenceTitleText\"", conditionXaml);
    Assert.Contains("Text=\"条件列表\"", conditionXaml);
    Assert.Contains("x:Name=\"EmptyConditionHintText\"", conditionXaml);
    Assert.Contains("Content=\"添加\"", conditionXaml);
    Assert.Contains("Content=\"宏库\"", conditionXaml);
    Assert.Contains("触发后执行", conditionXaml);
    Assert.Contains("x:Name=\"ThenActionSequence\"", conditionXaml);
    Assert.Contains("x:Name=\"EditorBorder\"", conditionXaml);
    Assert.Contains("StepSequencePanel", conditionXaml);
    Assert.Contains("Text=\"触发后执行\"", conditionXaml);
    Assert.Contains("OnThenActionSequenceStepsChanged", conditionCode);
    Assert.Contains("EditorBorder.Visibility", conditionCode);
    Assert.Contains("ThenActionSequence.SetSteps", conditionCode);
    Assert.Contains("selectedIndex = 0", conditionCode);
    Assert.Contains("ReloadSelectedCondition(scrollThenActionsIntoView: false)", conditionCode);
}

static void MacroStudioOpensConditionThenActionEditor()
{
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));

    Assert.Contains("<local:StepSequencePanel x:Name=\"ThenActionSequence\"", conditionXaml);
    Assert.Contains("ThenActionSequence.StepsChanged += OnThenActionSequenceStepsChanged", conditionCode);
    Assert.Contains("ThenSteps = ThenActionSequence.Steps.ToList()", conditionCode);
    Assert.Contains("OnThenActionTemplateDropped", conditionCode);
    Assert.Contains("OnThenMacroLibraryDropped", conditionCode);
    Assert.Contains("StepEditorPanel", stepSequenceXaml);
    Assert.Contains("MacroActionTemplateFactory.CreateSteps", conditionCode);
    Assert.Contains("MacroStepTreeEditor.ReplaceAtPath", stepSequenceCode);
    Assert.Contains("BuildEditedStep", stepSequenceCode);
    Assert.DoesNotContain("new ThenActionsEditorWindow", conditionCode);
}

static void MacroStudioExposesInlineStepEditingAndConditionRangeControls()
{
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));

    Assert.Contains("StepTitle_MouseLeftButtonUp", stepSequenceXaml);
    Assert.Contains("StepList_PreviewMouseMove", stepSequenceXaml);
    Assert.Contains("StepDragFormat", stepSequenceCode);
    Assert.Contains("OpenInlineStepEditor", stepSequenceCode);
    Assert.Contains("InlineStepEditor.BuildEditedStep", stepSequenceCode);
    Assert.Contains("StartStepCombo", conditionXaml);
    Assert.Contains("EndStepCombo", conditionXaml);
    Assert.Contains("WindowStartMsBox", conditionXaml);
    Assert.Contains("WindowEndMsBox", conditionXaml);
    Assert.Contains("TimeBaseCombo", conditionXaml);
}

static void MacroStudioValidatesConditionTimeWindowsAndPersistsPathRanges()
{
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));

    Assert.Contains("SelectedValuePath=\"PathText\"", conditionXaml);
    Assert.Contains("StepChoiceLabelTemplate", conditionXaml);
    Assert.Contains("ItemTemplate=\"{StaticResource StepChoiceLabelTemplate}\"", conditionXaml);
    Assert.Contains("TryReadTimeWindow", conditionCode);
    Assert.Contains("SetTimeWindowValidity(false)", conditionCode);
    Assert.Contains("StartStepPath", conditionCode);
    Assert.Contains("EndStepPath", conditionCode);
    Assert.Contains("PathText", conditionCode);
    Assert.Contains("StepDisplayItem.FlattenWithExecutionOrdinals(steps, macroNameResolver: ResolveMacroDisplayName)", stepSequenceCode);
    Assert.Contains("public override string ToString() => Label;", stepSequenceCode);
    Assert.Contains("ConditionRangeHighlight", stepSequenceCode);
}

static void MacroStudioSuppressesConditionRangeEventsWhileRefreshingStepChoices()
{
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var setStepChoicesIndex = conditionCode.IndexOf("public void SetStepChoices", StringComparison.Ordinal);
    var nextMethodIndex = conditionCode.IndexOf("public void LoadConditions", StringComparison.Ordinal);
    Assert.True(setStepChoicesIndex >= 0);
    Assert.True(nextMethodIndex > setStepChoicesIndex);

    var setStepChoicesBody = conditionCode[setStepChoicesIndex..nextMethodIndex];
    Assert.Contains("var previousLoadingEditor = loadingEditor", setStepChoicesBody);
    Assert.Contains("loadingEditor = true", setStepChoicesBody);
    Assert.Contains("finally", setStepChoicesBody);
    Assert.Contains("loadingEditor = previousLoadingEditor", setStepChoicesBody);
}

static void MacroStudioLetsConditionSequencePickPixelColors()
{
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var samplerCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ScreenPixelSampler.cs"));

    Assert.Contains("PickConditionColorButton", conditionXaml);
    Assert.Contains("Content=\"取色\"", conditionXaml);
    Assert.Contains("Click=\"PickConditionColor_Click\"", conditionXaml);
    Assert.Contains("PickConditionColor_Click", conditionCode);
    Assert.Contains("PickScreenPixelAsync", conditionCode);
    Assert.Contains("DesktopScreenSnapshot", File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "DesktopScreenSnapshot.cs")));
    Assert.Contains("TryCaptureVirtualScreen", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ScreenPixelSampler.cs")));
    Assert.Contains("ColorRBox.Text", conditionCode);
    Assert.Contains("ColorGBox.Text", conditionCode);
    Assert.Contains("ColorBBox.Text", conditionCode);
    Assert.Contains("ColorPreview.Background", conditionCode);
    Assert.Contains("ScreenRegion.FromSinglePixel", conditionCode);
    Assert.Contains("ConditionsModified?.Invoke", conditionCode);
    Assert.Contains("GetPixel", samplerCode);
}

static void MacroStudioConditionEditorPersistsMatcherTypeAndFields()
{
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));

    Assert.Contains("ColorRBox_TextChanged", conditionXaml);
    Assert.Contains("ExpectedTextBox_TextChanged", conditionXaml);
    Assert.Contains("ContainsCheckBox_Changed", conditionXaml);
    Assert.Contains("CreateMatcherForSelectedType", conditionCode);
    Assert.Contains("UpdateSelectedMatcherFromEditor", conditionCode);
    Assert.Contains("new TextMatcher", conditionCode);
    Assert.Contains("pm with { Region = region }", conditionCode);
    Assert.Contains("txm with { Region = region }", conditionCode);
}

static void MacroStudioConditionTypePickerOnlyOffersPixelAndOcr()
{
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));

    Assert.Contains("ComboBoxItem Content=\"像素颜色\" Tag=\"pixel\"", conditionXaml);
    Assert.Contains("ComboBoxItem Content=\"文字识别 (OCR)\" Tag=\"text\"", conditionXaml);
    Assert.DoesNotContain("Tag=\"template\"", conditionXaml);
    Assert.DoesNotContain("Tag=\"pixelHash\"", conditionXaml);
    Assert.DoesNotContain("new TemplateMatcher", conditionCode);
    Assert.DoesNotContain("new PixelHashMatcher", conditionCode);
}

static void MacroStudioPackagesWindowsOcrFallbackForTextConditions()
{
    var ocrProjectPath = Path.Combine("src", "tools", "WindowsOcrServer", "WindowsOcrServer.csproj");
    var ocrProgramPath = Path.Combine("src", "tools", "WindowsOcrServer", "Program.cs");
    var bridgeCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "PaddleOcrBridge.cs"));
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var localRun = File.ReadAllText(Path.Combine("scripts", "Build-LocalRun.ps1"));
    var installer = File.ReadAllText(Path.Combine("scripts", "Build-Installer.ps1"));
    var solution = File.ReadAllText("MacroHID.sln");

    Assert.True(File.Exists(ocrProjectPath));
    Assert.True(File.Exists(ocrProgramPath));

    var ocrProject = File.ReadAllText(ocrProjectPath);
    var ocrProgram = File.ReadAllText(ocrProgramPath);

    Assert.Contains("net8.0-windows10.0.19041.0", ocrProject);
    Assert.Contains("Windows.Media.Ocr", ocrProgram);
    Assert.Contains("OcrEngine.TryCreateFromLanguage", ocrProgram);
    Assert.Contains("SoftwareBitmap.CreateCopyFromBuffer", ocrProgram);
    Assert.Contains("PrepareOcrPixels", ocrProgram);
    Assert.Contains("PrepareOcrCandidates", ocrProgram);
    Assert.Contains("GetEngines", ocrProgram);
    Assert.Contains("AutoInvertThreshold", ocrProgram);
    Assert.Contains("ContrastStretch", ocrProgram);
    Assert.Contains("ScoreOcrText", ocrProgram);
    Assert.Contains("EstimateOtsuThreshold", ocrProgram);
    Assert.Contains("PrepareGlyphBanner", ocrProgram);
    Assert.Contains("BitmapAlphaMode.Ignore", ocrProgram);
    Assert.Contains("Console.WriteLine(\"ready\")", ocrProgram);
    Assert.Contains("JsonSerializable(typeof(OcrRequest))", ocrProgram);
    Assert.Contains("JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)", ocrProgram);
    Assert.Contains("NormalizeInputLine(line)", ocrProgram);
    Assert.Contains("TrimStart('\\uFEFF')", ocrProgram);
    Assert.Contains("WindowsOcrServer.csproj", solution);

    Assert.Contains("WindowsOcrServer.exe", bridgeCode);
    Assert.Contains("paddleocr\", \"ppocr_server.exe", bridgeCode);
    Assert.Contains("DefaultStatusText", bridgeCode);
    Assert.Contains("StatusText", bridgeCode);
    Assert.Contains("capture blank", bridgeCode);
    Assert.Contains("LooksBlankOrUniform", File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "ScreenCaptureService.cs")));
    Assert.Contains("BuildArguments()", bridgeCode);

    Assert.Contains("OcrStatusText", conditionXaml);
    Assert.Contains("PaddleOcrBridge.DefaultStatusText", conditionCode);

    Assert.Contains("Build-Installer.ps1", localRun);
    Assert.Contains("WindowsOcrServer\\WindowsOcrServer.csproj", installer);
    Assert.Contains("Copy-WindowsOcrServer", installer);
    Assert.Contains("Assert-WindowsOcrServerCopied", installer);
}

static void OcrBridgeExposesDiagnosticRecognitionResults()
{
    var bridgeCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "PaddleOcrBridge.cs"));
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));

    Assert.Contains("OcrRecognitionResult", bridgeCode);
    Assert.Contains("LastRecognition", bridgeCode);
    Assert.Contains("RecognitionCompleted", bridgeCode);
    Assert.Contains("RecognizeWithDiagnosticsAsync", bridgeCode);
    Assert.Contains("backend missing", bridgeCode);
    Assert.Contains("recognition empty", bridgeCode);
    Assert.Contains("response.Error", bridgeCode);
    Assert.Contains("OcrStatusText", conditionXaml);
    Assert.Contains("PaddleOcrBridge.RecognitionCompleted", conditionCode);
    Assert.Contains("UpdateOcrStatus", conditionCode);
    Assert.Contains("recognizedText", conditionCode);
}

static void MacroStudioConditionEditorGuardsStaleSelectionWhileEditingOcr()
{
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var refreshListIndex = conditionCode.IndexOf("private void RefreshList()", StringComparison.Ordinal);
    var updateMatcherIndex = conditionCode.IndexOf("private void UpdateSelectedMatcherFromEditor()", StringComparison.Ordinal);
    var setRegionIndex = conditionCode.IndexOf("public void SetRegion(ScreenRegion region)", StringComparison.Ordinal);
    Assert.True(refreshListIndex >= 0);
    Assert.True(updateMatcherIndex > refreshListIndex);
    Assert.True(setRegionIndex > updateMatcherIndex);

    var refreshListBody = conditionCode[refreshListIndex..conditionCode.IndexOf("private static string DescribeMatcher", StringComparison.Ordinal)];
    var updateMatcherBody = conditionCode[updateMatcherIndex..conditionCode.IndexOf("public bool IsThenActionSequenceActive", StringComparison.Ordinal)];
    var setRegionBody = conditionCode[setRegionIndex..conditionCode.IndexOf("private static IConditionMatcher CreateMatcherForSelectedType", StringComparison.Ordinal)];

    Assert.Contains("suppressConditionSelectionChanged = true", refreshListBody);
    Assert.Contains("ClampConditionIndex(restoreIndex)", refreshListBody);
    Assert.Contains("TryGetSelectedCondition(out var editIndex, out var condition)", updateMatcherBody);
    Assert.Contains("ConditionList.SelectedIndex = editIndex", updateMatcherBody);
    Assert.Contains("TryGetSelectedCondition(out var editIndex, out var c)", setRegionBody);
    Assert.Contains("TextMatcher txm => txm with { Region = region }", setRegionBody);
}

static void MacroStudioConditionThenActionsExposeLocalAddMenu()
{
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var actionPaletteXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionPalettePanel.xaml"));

    Assert.Contains("AddThenActionButton", conditionXaml);
    Assert.Contains("ThenActionPalettePopup", conditionXaml);
    Assert.Contains("ThenActionPalette", conditionXaml);
    Assert.Contains("AddThenAction_Click", conditionCode);
    Assert.Contains("OnThenActionPaletteClicked", conditionCode);
    Assert.Contains("MacroActionTemplateFactory.CreateSteps", conditionCode);
    Assert.Contains("ScrollThenActionsIntoView", conditionCode);
    Assert.Contains("StatusMessageRequested", conditionCode);
    Assert.Contains("Tag=\"StopCurrent\"", actionPaletteXaml);
    Assert.Contains("Tag=\"StopIteration\"", actionPaletteXaml);
    Assert.Contains("Tag=\"StopAll\"", actionPaletteXaml);
}

static void MacroStudioConditionThenActionsUseActionPalettePopup()
{
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));

    Assert.Contains("<Popup x:Name=\"ThenActionPalettePopup\"", conditionXaml);
    Assert.Contains("local:ActionPalettePanel x:Name=\"ThenActionPalette\"", conditionXaml);
    Assert.Contains("ThenActionPalette.ActionClicked += OnThenActionPaletteClicked", conditionCode);
    Assert.Contains("ThenActionPalettePopup.IsOpen = true", conditionCode);
    Assert.Contains("ThenActionPalettePopup.IsOpen = false", conditionCode);
    Assert.DoesNotContain("ThenActionMenu", conditionXaml);
}

static void MacroStudioExposesMouseButtonCoordinateEditor()
{
    var stepEditorXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml"));
    var stepEditorCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml.cs"));
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var pickerXamlPath = Path.Combine("src", "ui", "MacroStudio", "Controls", "ScreenCoordinatePickerWindow.xaml");
    var pickerCodePath = Path.Combine("src", "ui", "MacroStudio", "Controls", "ScreenCoordinatePickerWindow.xaml.cs");

    Assert.Contains("MouseButtonCoordinateEnabledBox", stepEditorXaml);
    Assert.Contains("MouseButtonCoordinateModeBox", stepEditorXaml);
    Assert.Contains("MouseButtonXBox", stepEditorXaml);
    Assert.Contains("MouseButtonYBox", stepEditorXaml);
    Assert.Contains("PickMouseButtonCoordinateButton", stepEditorXaml);
    Assert.Contains("RefreshEnumBoxLocalization(MouseButtonCoordinateModeBox)", stepEditorCode);
    Assert.Contains("RefreshEnumBoxLocalization(MoveModeBox)", stepEditorCode);
    Assert.Contains("GetEnumLabel", stepEditorCode);
    Assert.DoesNotContain("Content = value.ToString()", stepEditorCode);
    Assert.DoesNotContain("取当前鼠标位置", stepEditorXaml);
    Assert.Contains("选择屏幕坐标", stepEditorXaml);
    Assert.Contains("button.CoordinateMode", stepEditorCode);
    Assert.Contains("MouseButtonXBox.Text", stepEditorCode);
    Assert.Contains("PickMouseButtonCoordinate_Click", stepEditorCode);
    Assert.Contains("new ScreenCoordinatePickerWindow", stepEditorCode);
    Assert.Contains("CoordinatePickerStarted", stepEditorCode);
    Assert.Contains("CoordinatePickerFinished", stepEditorCode);
    Assert.Contains("DialogOwnerService.ShowDialogSafe(picker, this) == true", stepEditorCode);
    Assert.Contains("picker.SelectedX", stepEditorCode);
    Assert.Contains("picker.SelectedY", stepEditorCode);
    Assert.Contains("InlineStepEditor.CoordinatePickerStarted", stepSequenceCode);
    Assert.Contains("InlineStepEditor.CoordinatePickerFinished", stepSequenceCode);
    Assert.Contains("StaysOpen=\"True\"", stepSequenceXaml);
    Assert.Contains("inlineCoordinatePickerActive", stepSequenceCode);
    Assert.Contains("InlineStepEditorPopup.IsOpen = true", stepSequenceCode);

    Assert.True(File.Exists(pickerXamlPath));
    Assert.True(File.Exists(pickerCodePath));
    var pickerXaml = File.ReadAllText(pickerXamlPath);
    var pickerCode = File.ReadAllText(pickerCodePath);
    Assert.Contains("WindowStyle=\"None\"", pickerXaml);
    Assert.Contains("Topmost=\"True\"", pickerXaml);
    Assert.Contains("PreviewMouseLeftButtonDown", pickerXaml);
    Assert.Contains("KeyDown", pickerXaml);
    Assert.Contains("SelectedX", pickerCode);
    Assert.Contains("SelectedY", pickerCode);
    Assert.Contains("Key.Escape", pickerCode);
    Assert.Contains("GetCursorPos", pickerCode);
}

static void MacroStudioExposesOcrRegexConditionAndTextClickEditor()
{
    var paletteXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionPalettePanel.xaml"));
    var stepEditorXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml"));
    var stepEditorCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml.cs"));
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var ocrServer = File.ReadAllText(Path.Combine("src", "tools", "WindowsOcrServer", "Program.cs"));
    var ocrBridge = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "PaddleOcrBridge.cs"));
    var runtime = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "ManagedMacroControlFlowRunner.cs"));
    var clipboardRuntime = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "WindowsClipboardService.cs"));

    Assert.Contains("Tag=\"OcrExtractText\"", paletteXaml);
    Assert.Contains("AddOcrExtractTextButton", paletteXaml);
    Assert.Contains("Tag=\"OcrClick\"", paletteXaml);
    Assert.Contains("AddOcrClickButton", paletteXaml);
    Assert.Contains("OcrClickEditPanel", stepEditorXaml);
    Assert.Contains("OcrClickExpectedTextBox", stepEditorXaml);
    Assert.Contains("OcrClickRegexBox", stepEditorXaml);
    Assert.Contains("PickOcrClickRegionButton", stepEditorXaml);
    Assert.Contains("TestOcrClickButton", stepEditorXaml);
    Assert.Contains("ScreenRegionPicker.PickRegion", stepEditorCode);
    Assert.Contains("FindTextAsync", stepEditorCode);
    Assert.Contains("BuildEditedOcrClickStep", stepEditorCode);
    Assert.Contains("OcrExtractTextEditPanel", stepEditorXaml);
    Assert.Contains("OcrExtractPatternBox", stepEditorXaml);
    Assert.Contains("OcrExtractPresetBox", stepEditorXaml);
    Assert.Contains("Tag=\"Digits\"", stepEditorXaml);
    Assert.Contains("Tag=\"FilterDigits\"", stepEditorXaml);
    Assert.Contains("Tag=\"Uid\"", stepEditorXaml);
    Assert.Contains("OcrExtractFilterTermsBox", stepEditorXaml);
    Assert.Contains("OcrExtractKeepDigitsOnlyBox", stepEditorXaml);
    Assert.Contains("OcrExtractCaptureGroupBox", stepEditorXaml);
    Assert.Contains("TestOcrExtractButton", stepEditorXaml);
    Assert.Contains("BuildEditedOcrExtractTextStep", stepEditorCode);
    Assert.Contains("OcrExtractPresetBox_SelectionChanged", stepEditorCode);
    Assert.Contains("$\"-6{Environment.NewLine}4=3\"", stepEditorCode);
    Assert.Contains("@\"\\d+\"", stepEditorCode);
    Assert.False(stepEditorXaml.Contains(
        "x:Name=\"OcrExtractRegexBox\"\r\n                              Content=\"使用正则表达式\"\r\n                              Margin=\"0,7,0,0\"\r\n                              IsChecked=\"True\"",
        StringComparison.Ordinal));
    Assert.Contains("OcrExtractRegexBox.IsChecked = true;", stepEditorCode);
    Assert.Contains("OcrExtractCaptureGroupBox is null", stepEditorCode);
    Assert.Contains("TryExtractText", stepEditorCode);

    Assert.Contains("RegexCheckBox", conditionXaml);
    Assert.Contains("RegexErrorText", conditionXaml);
    Assert.Contains("UseRegex = RegexCheckBox.IsChecked == true", conditionCode);
    Assert.Contains("PaddleOcrBridge.IsValidRegex", conditionCode);

    Assert.Contains("BuildOcrBoxes", ocrServer);
    Assert.Contains("OcrTextBoxResponse", ocrServer);
    Assert.Contains("FindTextInBoxes", ocrBridge);
    Assert.Contains("TimeSpan.FromMilliseconds(100)", ocrBridge);
    Assert.Contains("case OcrClickStep ocrClick", runtime);
    Assert.Contains("case OcrExtractTextStep ocrExtractText", runtime);
    Assert.Contains("WindowsClipboardService.TrySetText", runtime);
    Assert.Contains("SetClipboardData", clipboardRuntime);
    Assert.Contains("MouseMoveMode.Absolute", runtime);
}

static void MacroStudioExposesTargetWindowForegroundAction()
{
    var paletteXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionPalettePanel.xaml"));
    var editorXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml"));
    var editorCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml.cs"));
    var pickerXamlPath = Path.Combine("src", "ui", "MacroStudio", "Controls", "WindowTargetPickerDialog.xaml");
    var pickerCodePath = Path.Combine("src", "ui", "MacroStudio", "Controls", "WindowTargetPickerDialog.xaml.cs");
    var runtime = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "WindowActivationService.cs"));
    var runner = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "ManagedMacroControlFlowRunner.cs"));

    Assert.Contains("Tag=\"WindowActivate\"", paletteXaml);
    Assert.Contains("AddWindowActivateButton", paletteXaml);
    Assert.Contains("WindowActivateEditPanel", editorXaml);
    Assert.Contains("WindowProcessBox", editorXaml);
    Assert.Contains("WindowTitleRegexBox", editorXaml);
    Assert.Contains("WindowTimeoutMsBox", editorXaml);
    Assert.Contains("WindowFailIfNotFoundBox", editorXaml);
    Assert.Contains("PickWindowTarget_Click", editorCode);
    Assert.Contains("BuildEditedWindowActivateStep", editorCode);
    Assert.True(File.Exists(pickerXamlPath));
    Assert.True(File.Exists(pickerCodePath));
    Assert.Contains("WindowActivationService.EnumerateVisibleWindows", File.ReadAllText(pickerCodePath));

    Assert.Contains("EnumWindows", runtime);
    Assert.Contains("ShowWindowAsync", runtime);
    Assert.Contains("AttachThreadInput", runtime);
    Assert.Contains("SetForegroundWindow", runtime);
    Assert.Contains("GetForegroundWindow", runtime);
    Assert.Contains("IsForeground(lastTarget)", runtime);
    Assert.Contains("case WindowActivateStep windowActivate", runner);
    Assert.Contains("WindowActivationService.Activate", runner);
}

static void MacroStudioExposesKeyboardAndMouseInputRecording()
{
    var recorderPath = Path.Combine("src", "ui", "MacroStudio", "MacroInputRecorder.cs");
    var sequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml"));
    var sequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml.cs"));
    var mainWindow = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.True(File.Exists(recorderPath));
    var recorder = File.ReadAllText(recorderPath);
    Assert.Contains("WhKeyboardLl", recorder);
    Assert.Contains("WhMouseLl", recorder);
    Assert.Contains("WmMouseMove", recorder);
    Assert.Contains("WmMouseWheel", recorder);
    Assert.Contains("WmMouseHWheel", recorder);
    Assert.Contains("LlkHfInjected", recorder);
    Assert.Contains("LlmHfInjected", recorder);
    Assert.Contains("StopChordIsDown", recorder);
    Assert.Contains("session.RecordKey", recorder);
    Assert.Contains("session.RecordMouseButton", recorder);
    Assert.Contains("session.RecordMouseMove", recorder);
    Assert.Contains("session.RecordMouseWheel", recorder);

    Assert.Contains("RecordInputButton", sequenceXaml);
    Assert.Contains("Ctrl+Shift+F12", sequenceXaml);
    Assert.Contains("RecordingStartRequested", sequenceCode);
    Assert.Contains("RecordingStopRequested", sequenceCode);
    Assert.Contains("SetRecordingState", sequenceCode);

    Assert.Contains("keyboardHook?.Dispose()", mainWindow);
    Assert.Contains("RestartKeyboardHookAfterRecording", mainWindow);
    Assert.Contains("SequencePanelControl.InsertSteps(recordedSteps)", mainWindow);
    Assert.Contains("WindowState = WindowState.Minimized", mainWindow);
}

static void MacroStudioRecordsInputIntoSelectedConditionActions()
{
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var mainWindow = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("RecordThenActionsButton", conditionXaml);
    Assert.Contains("Ctrl+Shift+F12", conditionXaml);
    Assert.Contains("CanRecordThenActions", conditionCode);
    Assert.Contains("RecordingStartRequested", conditionCode);
    Assert.Contains("RecordingStopRequested", conditionCode);
    Assert.Contains("ConditionList.IsEnabled = !recording", conditionCode);
    Assert.Contains("InsertRecordedThenSteps", conditionCode);
    Assert.Contains("ThenActionSequence.InsertSteps(steps)", conditionCode);

    Assert.Contains("ConditionPanel.RecordingStartRequested += OnStartConditionRecording", mainWindow);
    Assert.Contains("StartMacroRecording(targetsCondition: true, mode)", mainWindow);
    Assert.Contains("macroRecordingTargetsCondition", mainWindow);
    Assert.Contains("ConditionPanel.InsertRecordedThenSteps(recordedSteps)", mainWindow);
    Assert.Contains("SetRecordingUiState", mainWindow);
}

static void MacroStudioRecordingButtonsChooseADelayModeFirst()
{
    var menu = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "RecordingModeMenu.cs"));
    var sequence = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml.cs"));
    var condition = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var mainWindow = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("MacroRecordingMode.Replica", menu);
    Assert.Contains("MacroRecordingMode.FixedDelay", menu);
    Assert.Contains("MacroRecordingMode.NoDelay", menu);
    Assert.Contains("RecordingModeMenu.Show", sequence);
    Assert.Contains("RecordingModeMenu.Show", condition);
    Assert.Contains("Action<MacroRecordingMode>", sequence);
    Assert.Contains("MacroRecordingOptions.ForUserMode(mode)", mainWindow);
    Assert.Contains("new MacroInputRecorder(options)", mainWindow);
}

static void MacroStudioCanPauseListeningWithoutClearingTriggers()
{
    var xaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var main = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var playback = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PlaybackPanel.xaml.cs"));
    var editor = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml.cs"));
    var sequence = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));

    Assert.Contains("PauseListeningButton", xaml);
    Assert.Contains("listeningPaused", main);
    Assert.Contains("pausedListeningIds", main);
    Assert.Contains("PauseListeningForCapture", main);
    Assert.Contains("ResumeListeningAfterCapture", main);
    Assert.Contains("ListeningPausedHint", main);
    Assert.DoesNotContain("listeningPaused && !pauseOwnedByCapture", main);
    Assert.Contains("TriggerCaptureStarted", playback);
    Assert.Contains("TriggerCaptureFinished", playback);
    Assert.Contains("AnyKeyCaptureStarted", editor);
    Assert.Contains("AnyKeyCaptureFinished", editor);
    Assert.Contains("StopStepKeyCapture();", editor);
    Assert.Contains("InlineStepEditor.ShowStep(null)", sequence);
    Assert.Contains("暂停监听", simplified);
    Assert.Contains("恢复监听", simplified);
}

static void MacroStudioKeepsStepEditorComboBoxValuesSelectable()
{
    var sharedStylesXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "SharedStyles.xaml"));
    var stepEditorXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml"));
    var stepEditorCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml.cs"));

    Assert.Contains("x:Name=\"PART_EditableTextBox\"", sharedStylesXaml);
    Assert.Contains("Property=\"IsEditable\" Value=\"True\"", sharedStylesXaml);
    Assert.Contains("TargetName=\"ContentSite\" Property=\"Visibility\" Value=\"Collapsed\"", sharedStylesXaml);
    Assert.Contains("TargetName=\"PART_EditableTextBox\" Property=\"Visibility\" Value=\"Visible\"", sharedStylesXaml);
    Assert.Contains("ActionKindBox", stepEditorXaml);
    Assert.Contains("MouseButtonBox", stepEditorXaml);
    Assert.Contains("MouseButtonCoordinateModeBox", stepEditorXaml);
    Assert.Contains("MoveModeBox", stepEditorXaml);
    Assert.Contains("comboBox.Text = item.Content?.ToString()", stepEditorCode);
    Assert.Contains("ResolveComboBoxEnumFromText<TEnum>", stepEditorCode);
}

static void MacroStudioStepEditorHidesHoldTimingAndCapturesModifierKeys()
{
    var xaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml"));
    var code = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml.cs"));
    var english = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.resx"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));
    var traditional = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-TW.resx"));

    Assert.DoesNotContain("StepCtrlBox", xaml);
    Assert.DoesNotContain("StepShiftBox", xaml);
    Assert.DoesNotContain("StepAltBox", xaml);
    Assert.DoesNotContain("StepWinBox", xaml);
    Assert.Contains("timing: step is MouseMoveStep", code);
    Assert.Contains("Hold = TimeSpan.Zero", code);
    Assert.Contains("ActionKindDown", code);
    Assert.DoesNotContain("if (IsModifierKey(key)) return;", code);
    Assert.Contains("name=\"ActionKindDown\"", english);
    Assert.Contains("按下", simplified);
    Assert.Contains("抬起", simplified);
    Assert.Contains("點按", traditional);
}

static void MacroStudioExposesUndoForLastSequenceEdit()
{
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var sequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var english = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.resx"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));
    var traditional = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-TW.resx"));

    Assert.Contains("StepUndoButton", stepSequenceXaml);
    Assert.Contains("UndoLastChange", sequenceCode);
    Assert.Contains("CaptureUndoSnapshot", sequenceCode);
    Assert.Contains("UndoApplied", sequenceCode);
    Assert.Contains("OnSequenceUndoApplied", mainWindowCode);
    Assert.Contains("name=\"Undo\"", english);
    Assert.Contains("<value>Undo</value>", english);
    Assert.Contains("name=\"Undo\"", simplified);
    Assert.Contains("<value>撤回</value>", simplified);
    Assert.Contains("name=\"Undo\"", traditional);
    Assert.Contains("<value>撤回</value>", traditional);
}

static void MacroStudioGivesEverySequenceRowInlineActionsAndStyledMenus()
{
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var sequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var sharedStyles = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "SharedStyles.xaml"));
    var english = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.resx"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));
    var traditional = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-TW.resx"));

    Assert.Contains("StepRow_MouseLeftButtonUp", stepSequenceXaml);
    Assert.Contains("StepCopyButton", stepSequenceXaml);
    Assert.Contains("StepRowDeleteButton", stepSequenceXaml);
    Assert.Contains("StepRowActionButton", stepSequenceXaml);
    Assert.Contains("StepCopy_Click", stepSequenceCode);
    Assert.Contains("StepRowDelete_Click", stepSequenceCode);
    Assert.Contains("DuplicateStepAtIndex", stepSequenceCode);
    Assert.Contains("DocumentEdited", sequenceCode);
    Assert.Contains("OnSequenceDocumentEdited", mainWindowCode);
    Assert.Contains("Style TargetType=\"{x:Type ContextMenu}\"", sharedStyles);
    Assert.Contains("Style TargetType=\"{x:Type MenuItem}\"", sharedStyles);
    Assert.Contains("CornerRadius=\"12\"", sharedStyles);
    Assert.Contains("name=\"Copy\"", english);
    Assert.Contains("<value>Copy</value>", english);
    Assert.Contains("name=\"Copy\"", simplified);
    Assert.Contains("<value>复制</value>", simplified);
    Assert.Contains("name=\"Copy\"", traditional);
    Assert.Contains("<value>複製</value>", traditional);
}

static void MacroStudioSupportsUndoShortcutAndClearingWholeSequence()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var sequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml.cs"));
    var english = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.resx"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));
    var traditional = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-TW.resx"));

    Assert.Contains("PreviewKeyDown=\"MainWindow_PreviewKeyDown\"", mainWindowXaml);
    Assert.Contains("MainWindow_PreviewKeyDown", mainWindowCode);
    Assert.Contains("UndoLastChange", mainWindowCode);
    Assert.Contains("ClearAllSteps", mainWindowCode);
    Assert.Contains("StepClearButton", stepSequenceXaml);
    Assert.Contains("ClearAllSteps", sequenceCode);
    Assert.Contains("name=\"ClearAll\"", english);
    Assert.Contains("<value>Clear All</value>", english);
    Assert.Contains("name=\"ClearAll\"", simplified);
    Assert.Contains("<value>清空</value>", simplified);
    Assert.Contains("name=\"ClearAll\"", traditional);
    Assert.Contains("<value>清空</value>", traditional);
}

static void MacroStudioSupportsMacroCallSelectionAndPlaybackAutosave()
{
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var stepEditorXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml"));
    var stepEditorCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml.cs"));
    var playbackXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PlaybackPanel.xaml"));
    var playbackCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PlaybackPanel.xaml.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var editingCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.Editing.cs"));

    Assert.Contains("OpenInlineStepEditor", stepSequenceCode);
    Assert.Contains("case MacroCallStep", stepEditorCode);
    Assert.Contains("MacroTargetBox", stepEditorXaml);
    Assert.Contains("RefreshMacroTargetBox", stepEditorCode);
    Assert.Contains("PlaybackSettings_TextChanged", playbackXaml);
    Assert.DoesNotContain("ProcessFilterBox", playbackXaml);
    Assert.DoesNotContain("ProcessFilterText", playbackCode);
    Assert.DoesNotContain("settings.ProcessFilter", playbackCode);
    Assert.Contains("PlaybackSettingsEdited", playbackCode);
    Assert.Contains("OnPlaybackSettingsEdited", mainWindowCode);
    Assert.Contains("AutoSaveCurrentMacro", mainWindowCode);
    Assert.Contains("SaveCurrentRevision", mainWindowCode);
    Assert.Contains("libraryStore.SaveMacro(id, document, expected, out var saved)", editingCode);
}

static void MacroStudioExposesGlobalPrecisionSelectorInMacroLibrary()
{
    var playbackXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PlaybackPanel.xaml"));
    var playbackCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PlaybackPanel.xaml.cs"));
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var english = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.resx"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));
    var traditional = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-TW.resx"));

    var precisionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PrecisionControlDialog.xaml"));
    Assert.DoesNotContain("PrecisionModeBox", playbackXaml);
    Assert.DoesNotContain("GetSelectedPrecisionMode", playbackCode);
    Assert.Contains("GlobalRuntimeTitleText", libraryXaml);
    Assert.Contains("PrecisionControlButton", libraryXaml);
    Assert.Contains("PrecisionModeBox", precisionXaml);
    Assert.Contains("Tag=\"balanced\"", precisionXaml);
    Assert.Contains("Tag=\"extremeDuringPlayback\"", precisionXaml);
    Assert.Contains("Tag=\"ultraLowJitter\"", precisionXaml);
    Assert.Contains("GetSelectedPrecisionMode", libraryCode);
    Assert.Contains("SetRuntimePrecisionControls", libraryCode);
    Assert.Contains("OnPrecisionControlRequested", mainWindowCode);
    Assert.Contains("LibraryPanel.GetSelectedPrecisionMode", mainWindowCode);
    Assert.Contains("RuntimePrecisionSettingsStore.Save", mainWindowCode);
    Assert.DoesNotContain("[\"precision\"] = ToPrecisionModeText(precision)", mainWindowCode);
    Assert.Contains("name=\"GlobalRuntime\"", english);
    Assert.Contains("name=\"PrecisionMode\"", english);
    Assert.Contains("name=\"PrecisionUltraLowJitter\"", english);
    Assert.Contains("<value>Low overhead</value>", english);
    Assert.Contains("<value>Balanced (recommended)</value>", english);
    Assert.Contains("<value>Extreme</value>", english);
    Assert.Contains("<value>低占用</value>", simplified);
    Assert.Contains("<value>均衡（推荐）</value>", simplified);
    Assert.Contains("<value>极限</value>", simplified);
    Assert.Contains("<value>低占用</value>", traditional);
    Assert.Contains("<value>均衡（建議）</value>", traditional);
    Assert.Contains("<value>極限</value>", traditional);
    Assert.DoesNotContain("0.5 ms", english);
    Assert.DoesNotContain("0.25 ms", english);
    Assert.DoesNotContain("0.1 ms", english);
    Assert.DoesNotContain("0.5 ms", simplified);
    Assert.DoesNotContain("0.25 ms", simplified);
    Assert.DoesNotContain("0.1 ms", simplified);
    Assert.DoesNotContain("0.5 ms", traditional);
    Assert.DoesNotContain("0.25 ms", traditional);
    Assert.DoesNotContain("0.1 ms", traditional);
}

static void MacroStudioExposesUltraAffinityMaskControl()
{
    var playbackXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PlaybackPanel.xaml"));
    var playbackCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PlaybackPanel.xaml.cs"));
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var english = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.resx"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));
    var traditional = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-TW.resx"));

    var precisionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PrecisionControlDialog.xaml"));
    var precisionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PrecisionControlDialog.xaml.cs"));
    Assert.DoesNotContain("AffinityMaskBox", playbackXaml);
    Assert.DoesNotContain("AffinityMaskText", playbackCode);
    Assert.Contains("PrecisionControlButton", libraryXaml);
    Assert.Contains("AffinityMaskBox", precisionXaml);
    Assert.Contains("AffinityMaskLabelText", precisionXaml);
    Assert.Contains("AffinityMaskHelpText", precisionXaml);
    Assert.Contains("AffinityMaskText", libraryCode);
    Assert.Contains("SetRuntimePrecisionControls", libraryCode);
    Assert.Contains("AffinityMaskHelpText.Text = L(\"AffinityMaskHelp\")", precisionCode);
    Assert.Contains("PlaybackAffinityMask.NormalizeOrThrow", mainWindowCode);
    Assert.DoesNotContain("[\"affinityMask\"] = affinityMask", mainWindowCode);
    Assert.Contains("NativePlaybackWarmup.QueueWarmUpForPrecision", EngineHostSource());
    Assert.Contains("name=\"AffinityMask\"", english);
    Assert.Contains("name=\"AffinityMaskHelp\"", english);
    Assert.Contains("<value>Ultra affinity mask</value>", english);
    Assert.Contains("<value>极限核心掩码</value>", simplified);
    Assert.Contains("限制极限模式播放线程", simplified);
    Assert.Contains("<value>極限核心遮罩</value>", traditional);
    Assert.Contains("限制極限模式播放執行緒", traditional);
    Assert.Contains("ChooseCoresButton", precisionXaml);
    Assert.Contains("TryPickAffinityMask", mainWindowCode);
    Assert.Contains("name=\"ChooseCores\"", english);
    Assert.Contains("<value>选择核心</value>", simplified);
    Assert.Contains("<value>選擇核心</value>", traditional);
}

static void CoreSelectionKeepsWorkersOnDistinctPhysicalCores()
{
    var ranked = new[]
    {
        new LogicalProcessor(1, 10, 0),
        new LogicalProcessor(2, 10, 0),
        new LogicalProcessor(3, 11, 0),
        new LogicalProcessor(0, 12, 0)
    };

    var workers = LogicalProcessorInventory.DistinctPhysicalWorkers(ranked, 2);

    Assert.Equal(2, workers.Count);
    Assert.Equal(1, workers[0]);
    Assert.Equal(3, workers[1]);
    Assert.False(workers.Contains(2));
    Assert.False(workers.Contains(0));
}

static void CoreSelectionDefaultsExcludeLogicalProcessorZero()
{
    var mixed = new[]
    {
        new LogicalProcessor(0, 0, 0),
        new LogicalProcessor(1, 0, 0),
        new LogicalProcessor(2, 1, 1)
    };
    var performance = LogicalProcessorInventory.DefaultSelection(mixed);
    Assert.Equal(1, performance.Count);
    Assert.Equal(1, performance[0]);

    var efficiencyOnly = new[]
    {
        new LogicalProcessor(0, 0, 1),
        new LogicalProcessor(4, 2, 1),
        new LogicalProcessor(5, 3, 1)
    };
    var fallback = LogicalProcessorInventory.DefaultSelection(efficiencyOnly);
    Assert.Equal(2, fallback.Count);
    Assert.False(fallback.Contains(0));
    Assert.True(fallback.Contains(4));
    Assert.True(fallback.Contains(5));
}

static void CoreSelectionMeasuresAProcessOncePerAppearance()
{
    var startup = new CoreSelectionSchedule();
    Assert.True(startup.TryConsumeAutomatic([], [], playbackBusy: false));
    Assert.False(startup.TryConsumeAutomatic([], [], playbackBusy: false));

    var named = new CoreSelectionSchedule();
    Assert.True(named.TryConsumeAutomatic(["game.exe"], ["game"], playbackBusy: false));
    Assert.False(named.TryConsumeAutomatic(["game.exe"], ["game"], playbackBusy: false));
    Assert.False(named.TryConsumeAutomatic(["game.exe"], [], playbackBusy: false));
    Assert.True(named.TryConsumeAutomatic(["game.exe"], ["game"], playbackBusy: false));

    var busy = new CoreSelectionSchedule();
    Assert.False(busy.TryConsumeAutomatic(["game"], ["game"], playbackBusy: true));
    Assert.False(busy.TryConsumeAutomatic(["game"], ["game"], playbackBusy: false));
}

static void CoreSelectionSkipsScanningWhilePlaybackIsActive()
{
    var native = File.ReadAllText(Path.Combine("src", "native", "MacroHid.NativePlayback", "NativePlayback.cpp"));
    var mainWindow = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var warmup = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackWarmup.cs"));

    Assert.Contains("const bool shouldPinToCore = options.enableCpuScan != 0 && CpuScanCacheReady()", native);
    Assert.Contains("selectedCore = shouldPinToCore ? SelectLowestJitterCore(false)", native);
    Assert.Contains("if (enableCpuScan && PlaybackIsActive())", native);
    Assert.DoesNotContain("SelectLowestJitterCore(true)", native);
    Assert.Contains("TryWarmUp(false)", warmup);
    Assert.Contains("PlaybackStatus.Running or PlaybackStatus.Stopping", mainWindow);
    Assert.Contains("CoreSelectionBusy", mainWindow);
    Assert.Contains("PlaybackEngineHost.AffinityMaskApplied(runtimePrecisionSettings, runtimePrecisionSettings.AffinityMask)", mainWindow);
    Assert.Contains("NativePlaybackWarmup.QueueWarmUpForAffinityMask(mask, force: true)", EngineHostSource());
    Assert.Contains("coreSelectionSchedule.TryConsumeAutomatic", mainWindow);
}

static void CorePickerCanTestCheckedCoresBeforeConfirming()
{
    var dialogXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "CorePickerDialog.xaml"));
    var dialogCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "CorePickerDialog.xaml.cs"));
    var warmup = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackWarmup.cs"));
    var native = File.ReadAllText(Path.Combine("src", "native", "MacroHid.NativePlayback", "NativePlayback.cpp"));
    var english = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.resx"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));

    Assert.Contains("x:Name=\"TestButton\"", dialogXaml);
    Assert.Contains("x:Name=\"SelectAllButton\"", dialogXaml);
    Assert.Contains("x:Name=\"SelectNoneButton\"", dialogXaml);
    Assert.Contains("Binding ResultText", dialogXaml);
    Assert.Contains("Click=\"TestButton_Click\"", dialogXaml);
    Assert.Contains("MeasureCheckedCores", dialogCode);
    Assert.Contains("CoreSelectionTestingCore", dialogCode);
    Assert.Contains("measureBlocked?.Invoke() == true", dialogCode);
    Assert.Contains("CoreSelectionTestResult", dialogCode);
    Assert.Contains("public static CoreMeasureResult MeasureCheckedCores", warmup);
    Assert.Contains("MhpScanCores", warmup);
    Assert.Contains("selectedWorker0MaxLateUs", native);
    Assert.Contains("progress(bit,", native);
    Assert.Contains("name=\"CoreSelectionTest\"", english);
    Assert.Contains("name=\"CoreSelectionSelectAll\"", english);
    Assert.Contains("<value>测试</value>", simplified);
    Assert.Contains("<value>全选</value>", simplified);
    Assert.Contains("x:Name=\"AutoSelectButton\"", dialogXaml);
    Assert.Contains("x:Name=\"SortByResultButton\"", dialogXaml);
    Assert.Contains("SelectByMeasuredLatency", dialogCode);
}

static void CoreSelectionAutoPicksLowestLatencyDistinctCores()
{
    (int ProcessorNumber, int PhysicalCoreId, long MaxLateUs)[] measured =
    [
        (0, 0, 0),
        (1, 0, 1),
        (4, 2, 8),
        (5, 2, 0),
        (8, 4, 2),
        (9, 4, 3),
    ];

    var two = LogicalProcessorInventory.SelectByMeasuredLatency(measured, 2);
    Assert.Equal(2, two.Count);
    Assert.Equal(5, two[0]);
    Assert.Equal(1, two[1]);

    var four = LogicalProcessorInventory.SelectByMeasuredLatency(measured, 4);
    Assert.Equal(4, four.Count);
    Assert.Equal(5, four[0]);
    Assert.Equal(1, four[1]);
    Assert.Equal(8, four[2]);
    Assert.Equal(0, four[3]);

    Assert.Empty(LogicalProcessorInventory.SelectByMeasuredLatency(measured, 0));
    Assert.Empty(LogicalProcessorInventory.SelectByMeasuredLatency([], 2));
}

static void DelayBatchAdjustmentShiftsEveryDelayCardAndKeepsUndo()
{
    MacroStep[] steps =
    [
        new WaitStep(TimeSpan.FromMilliseconds(10)),
        new WaitStep(TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(40)),
        new RepeatStep(2, [new WaitStep(TimeSpan.FromMilliseconds(5))]),
        new PixelWhenStep(
            new PixelCondition(new PixelCoordinate(CoordinateScope.Screen, 0, 0), new RgbColor(0, 0, 0), 0),
            [new WaitStep(TimeSpan.FromMilliseconds(8))]),
        new StopCurrentSequenceStep()
    ];

    var shifted = DelayBatchAdjustment.Shift(steps, TimeSpan.FromMilliseconds(3));
    Assert.Equal(4, shifted.DelayCount);
    Assert.Equal(4, shifted.AdjustedCount);
    Assert.Equal(13, ((WaitStep)shifted.Steps[0]).Duration.TotalMilliseconds);
    var random = (WaitStep)shifted.Steps[1];
    Assert.Equal(23, random.Duration.TotalMilliseconds);
    Assert.Equal(43, random.MaxDuration!.Value.TotalMilliseconds);
    Assert.Equal(8, ((WaitStep)((RepeatStep)shifted.Steps[2]).Steps[0]).Duration.TotalMilliseconds);
    Assert.Equal(11, ((WaitStep)((PixelWhenStep)shifted.Steps[3]).ThenSteps[0]).Duration.TotalMilliseconds);
    Assert.True(shifted.Steps[4] is StopCurrentSequenceStep);

    var clamped = DelayBatchAdjustment.Shift(steps, TimeSpan.FromMilliseconds(-100));
    Assert.Equal(TimeSpan.Zero, ((WaitStep)clamped.Steps[0]).Duration);
    var clampedRandom = (WaitStep)clamped.Steps[1];
    Assert.Equal(TimeSpan.Zero, clampedRandom.Duration);
    Assert.Equal(TimeSpan.Zero, clampedRandom.MaxDuration);

    var unchanged = DelayBatchAdjustment.Shift(steps, TimeSpan.Zero);
    Assert.Equal(4, unchanged.DelayCount);
    Assert.Equal(0, unchanged.AdjustedCount);
    Assert.True(ReferenceEquals(steps, unchanged.Steps));

    MacroStep[] floored =
    [
        new WaitStep(TimeSpan.FromMilliseconds(1)),
        new WaitStep(TimeSpan.FromMilliseconds(5)),
        new WaitStep(TimeSpan.FromMilliseconds(0.4))
    ];
    var held = DelayBatchAdjustment.Shift(floored, TimeSpan.FromMilliseconds(-1), TimeSpan.FromMilliseconds(1));
    Assert.Equal(1, held.AdjustedCount);
    Assert.Equal(1, ((WaitStep)held.Steps[0]).Duration.TotalMilliseconds);
    Assert.Equal(4, ((WaitStep)held.Steps[1]).Duration.TotalMilliseconds);
    Assert.Equal(0.4, ((WaitStep)held.Steps[2]).Duration.TotalMilliseconds);

    var sequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml.cs"));
    var applyStart = sequenceCode.IndexOf("private void ApplyDelayAdjustment()", StringComparison.Ordinal);
    var saveStart = sequenceCode.IndexOf("private void SaveLibrary_Click", StringComparison.Ordinal);
    Assert.True(applyStart >= 0 && saveStart > applyStart);
    var applyBody = sequenceCode[applyStart..saveStart];
    var undoIndex = applyBody.IndexOf("CaptureUndoSnapshot()", StringComparison.Ordinal);
    var applyIndex = applyBody.IndexOf("SetEditorDocument(", StringComparison.Ordinal);
    Assert.True(undoIndex >= 0 && applyIndex > undoIndex);
}

static void MacroStudioExposesCoreColorSampleHotkeyAndLibraryPathNavigation()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var sequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml"));
    var sequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var hookCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "GlobalKeyboardHook.cs"));
    var overlayCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ColorSampleOverlayWindow.cs"));
    var settingsCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Services", "RuntimePrecisionSettingsStore.cs"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));

    var basicXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroBasicControlDialog.xaml"));
    Assert.Contains("BasicControlButton", libraryXaml);
    Assert.Contains("ColorSampleHotkeyBox", basicXaml);
    Assert.Contains("CaptureColorSampleButton", basicXaml);
    Assert.Contains("DatabasePathBox", libraryXaml);
    Assert.Contains("TryReveal", libraryCode);
    Assert.Contains("StartLibraryDragWheelHook()", libraryCode);
    Assert.Contains("ScrollExplorerByWheelDelta", libraryCode);
    Assert.Contains("AutoScrollExplorer", libraryCode);
    Assert.Contains("IsScreenPointInsideExplorer(data.Point.X, data.Point.Y)", libraryCode);
    Assert.Contains("LibraryPathBox", sequenceXaml);
    Assert.Contains("LibraryPathNavigateRequested", sequenceCode);
    Assert.Contains("CoreHotkeys.ColorSampleId", mainWindowCode);
    Assert.Contains("CopyColorSample", mainWindowCode);
    Assert.Contains("RefreshKeyboardHook", mainWindowCode);
    Assert.Contains("ShouldSwallowColorSampleKey", hookCode);
    Assert.Contains("TimeSpan.FromMilliseconds(1500)", overlayCode);
    Assert.Contains("ColorSampleHotkey", settingsCode);
    Assert.Contains("取色快捷键", simplified);
    Assert.Contains("宏路径", simplified);
}

static void MacroStudioKeepsPrecisionAsGlobalRuntimeSetting()
{
    var settingsPath = Path.Combine("src", "ui", "MacroStudio", "Services", "RuntimePrecisionSettingsStore.cs");
    var playbackCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PlaybackPanel.xaml.cs"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.True(File.Exists(settingsPath));
    var settingsCode = File.ReadAllText(settingsPath);

    Assert.Contains("RuntimePrecisionSettings", settingsCode);
    Assert.Contains("RuntimePrecisionSettingsStore", settingsCode);
    Assert.Contains("RuntimePrecisionSettingsStore.Load", mainWindowCode);
    Assert.Contains("RuntimePrecisionSettingsStore.Save", mainWindowCode);
    Assert.DoesNotContain("PrecisionSettingsEdited", playbackCode);
    Assert.Contains("SetRuntimePrecisionControls", libraryCode);
    Assert.Contains("PrecisionSettingsEdited", libraryCode);
    Assert.Contains("runtimePrecisionSettings.Precision", mainWindowCode);
    Assert.Contains("runtimePrecisionSettings.AffinityMask", mainWindowCode);
    Assert.DoesNotContain("document.Playback.Precision,", mainWindowCode);
    Assert.DoesNotContain("document.Playback.AffinityMask)", mainWindowCode);
}

static void MacroStudioBasicControlConfirmKeepsEveryDialogField()
{
    // 回归：确定后 OnPrecisionSettingsEdited 会从面板重读设置。若重读时只拼出部分字段，
    // 默认间隔、组合键间隔、强制停止键、关闭按钮会被默认值覆盖并写盘，表现为"点确定不生效"。
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));

    var start = mainWindowCode.IndexOf("private RuntimePrecisionSettings ReadRuntimePrecisionSettingsFromPanel()", StringComparison.Ordinal);
    Assert.True(start >= 0);
    var end = mainWindowCode.IndexOf("private void WarmUpRuntimePrecision()", start, StringComparison.Ordinal);
    Assert.True(end > start);
    var readMethod = mainWindowCode[start..end];

    Assert.DoesNotContain("new RuntimePrecisionSettings(", readMethod);
    Assert.Contains("LibraryPanel.RuntimeSettings", readMethod);
    Assert.Contains("public RuntimePrecisionSettings RuntimeSettings => runtimeSettings;", libraryCode);
}

static void StartupPathWarmupRunsTheNativeBranch()
{
    // The first real hotkey paid ~2ms of JIT between PlanReady and NativeQueued when start-up warm-up only used an
    // inert sink. The native phase must use a macro without input steps so nothing is injected.
    var warmup = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "PlaybackPathWarmup.cs"));
    var app = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "App.xaml.cs"));
    var warmupNative = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackWarmup.cs"));
    Assert.Contains("public static int RunNative(", warmup);
    Assert.Contains("[new WaitStep(TimeSpan.FromMilliseconds(1))]", warmup);
    Assert.Contains("new MacroPlaybackExecutor(new SendInputMacroSink())", warmup);
    Assert.Contains("PlaybackPathWarmup.QueueRun(settings.Precision, settings.AffinityMask, settings.Generation)", EngineHostSource());
    Assert.Contains("PlaybackEngineHost.Activate(runtimePrecision)", app);
    // Workers are warmed for the selected profile, not always for 极限. Only the 1.6.0 generation keeps 1.6.0's fixed 极限 warm-up.
    var fixedProfile = warmupNative.IndexOf("PrecisionMode = 2,", StringComparison.Ordinal);
    Assert.True(fixedProfile < 0 || (fixedProfile > warmupNative.IndexOf("private static bool PrepareV1_6(", StringComparison.Ordinal)
        && warmupNative.IndexOf("private static bool PrepareV1_6(", StringComparison.Ordinal) > 0
        && warmupNative.LastIndexOf("PrecisionMode = 2,", StringComparison.Ordinal) == fixedProfile));
    Assert.Contains("PrecisionMode = Volatile.Read(ref preparedNativePrecision)", warmupNative);
    // 低占用 has no native branch to warm.
    Assert.Equal(0, PlaybackPathWarmup.RunNative(PrecisionMode.Balanced, "", PrecisionGeneration.Latest));
}

static void HoldTimesAreEditedInMilliseconds()
{
    Assert.Equal("10", HoldTimeText.FormatMilliseconds(10_000));
    Assert.Equal("30", HoldTimeText.FormatMilliseconds(30_000));
    Assert.Equal("0", HoldTimeText.FormatMilliseconds(0));
    Assert.Equal("12.345", HoldTimeText.FormatMilliseconds(12_345));
    Assert.Equal("0.5", HoldTimeText.FormatMilliseconds(500));
    foreach (var us in new long[] { 0, 1, 999, 10_000, 12_345, InputPressTiming.MaxHoldMicroseconds })
    {
        Assert.True(HoldTimeText.TryParseMilliseconds(HoldTimeText.FormatMilliseconds(us), out var back));
        Assert.Equal(us, back);
    }
    Assert.True(HoldTimeText.TryParseMilliseconds(" 7,5 ", out var comma));
    Assert.Equal(7_500L, comma);
    foreach (var bad in new[] { "", " ", "-1", "abc", "1.2345", "60000.001", "1e3", "10ms" })
        Assert.True(!HoldTimeText.TryParseMilliseconds(bad, out _));

    // The basic control dialog edits milliseconds and validates in place instead of a message box on confirm.
    var basicXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroBasicControlDialog.xaml"));
    var basicCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroBasicControlDialog.xaml.cs"));
    Assert.Contains("x:Name=\"ZeroGapHoldErrorText\"", basicXaml);
    Assert.Contains("x:Name=\"ModifierChordHoldErrorText\"", basicXaml);
    Assert.Contains("HoldTimeText.TryParseMilliseconds", basicCode);
    Assert.Contains("HoldTimeText.FormatMilliseconds(settings.ZeroGapHoldMicroseconds)", basicCode);
    Assert.DoesNotContain("L(\"HoldMicrosecondsInvalid\")", basicCode);

    // Message boxes follow the theme: MessageBoxSafe shows the themed dialog, the system box is only a fallback.
    var helper = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Services", "DialogOwnerService.cs"));
    var themed = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ThemedMessageDialog.cs"));
    Assert.Contains("Controls.ThemedMessageDialog.Show(owner, messageBoxText, caption, button, icon)", helper);
    Assert.Contains("ThemedDialogChrome.Apply(this)", themed);
    foreach (var value in new[] { "MessageBoxResult.OK", "MessageBoxResult.Cancel", "MessageBoxResult.Yes", "MessageBoxResult.No" })
        Assert.Contains(value, themed);
    var styles = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "SharedStyles.xaml"));
    foreach (var key in new[] { "FieldHelpText", "FieldErrorText", "DialogButtonRow", "FieldSectionTitle", "DialogSectionDivider" })
        Assert.Contains($"x:Key=\"{key}\"", styles);
    Assert.Contains("controls:FieldState.HasError", styles);
}

static void ThemesAndLanguagesStayInStep()
{
    static HashSet<string> Keys(string path, string pattern) =>
        System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(path), pattern).Select(m => m.Groups[1].Value).ToHashSet();
    var themes = Path.Combine("src", "ui", "MacroStudio", "Themes");
    var light = Keys(Path.Combine(themes, "LightTheme.xaml"), "x:Key=\"(\\w+)\"");
    var dark = Keys(Path.Combine(themes, "DarkTheme.xaml"), "x:Key=\"(\\w+)\"");
    Assert.Equal(string.Join(",", light.Order()), string.Join(",", dark.Order()));
    foreach (var key in new[] { "BadgeBlue", "BadgeAmber", "BadgeRed", "WorkspacePanelGlowBrush", "RailSelectionGlow", "SelectionBandBrush" })
        Assert.True(light.Contains(key));

    // Surfaces that sit on a panel follow the theme: no fixed light tints in the palette, no fixed glows.
    var palette = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionPalettePanel.xaml"));
    Assert.DoesNotContain("Background=\"#", palette);
    var shared = File.ReadAllText(Path.Combine(themes, "SharedStyles.xaml"));
    Assert.DoesNotContain("StaticResource WorkspacePanelGlowBrush", shared);
    Assert.DoesNotContain("StaticResource RailSelectionGlow", shared);
    // One condition palette, shared by the condition list and the sequence highlight.
    Assert.DoesNotContain("FromRgb(99, 102, 241)", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs")));
    Assert.DoesNotContain("FromRgb(99, 102, 241)", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs")));

    var resources = Path.Combine("src", "ui", "MacroStudio", "Resources");
    var en = Keys(Path.Combine(resources, "Strings.resx"), "<data name=\"(\\w+)\"");
    foreach (var file in new[] { "Strings.zh-CN.resx", "Strings.zh-TW.resx" })
    {
        var other = Keys(Path.Combine(resources, file), "<data name=\"(\\w+)\"");
        Assert.Equal("", string.Join(",", en.Except(other).Order()));
    }

    // Window chrome text comes from resources, not literals.
    var mainCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    Assert.DoesNotContain("? \"还原\" : \"最大化\"", mainCode);
    Assert.Contains("ThemeToggleButton.ToolTip = L(\"ToggleTheme\")", mainCode);
    Assert.Contains("UnlockerSettingsButton.Content = L(\"UnlockerSettings\")", mainCode);
    Assert.DoesNotContain("SetStatus(ex.Message)", mainCode);
    Assert.DoesNotContain("ToolTip = \"关闭\"", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ThemedDialogChrome.cs")));
    Assert.DoesNotContain("响应目标：", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PrecisionControlDialog.xaml.cs")));
}

static void HotkeyStartAlignmentAndSendCompensation()
{
    // Wiring: the controller carries the hook time to the worker, the executor anchors the first start to it, and the
    // native run is asked to compensate. Timing behaviour is covered by the native scheduler test and the latency probe.
    var executorCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackExecutor.cs"));
    var controllerCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackController.cs"));
    Assert.Contains("var phaseLockedNextStartTick = StartAnchorTick(options, plannedIterationStartTick);", executorCode);
    Assert.Contains("PlaybackTrigger.CallbackQpc.Value = callbackQpc;", controllerCode);
    Assert.Contains("compensateSendInput: options.CompensateSendInputCost", executorCode);

    // Options are part of the prepared-plan key, so both are init properties with "off" defaults for other callers.
    var defaults = new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.Skip, false);
    Assert.Equal(0, defaults.StartLeadMicroseconds);
    Assert.True(!defaults.CompensateSendInputCost);

    // Settings: persisted, clamped, and compensation only reaches the run for the latest generation.
    var dir = Path.Combine(Path.GetTempPath(), "macrohid-lead-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    try
    {
        var path = Path.Combine(dir, "settings.json");
        MacroStudio.Services.RuntimePrecisionSettingsStore.Save(
            MacroStudio.Services.RuntimePrecisionSettings.Default with { StartLeadMicroseconds = 99_999, CompensateSendInputCost = false }, path);
        var loaded = MacroStudio.Services.RuntimePrecisionSettingsStore.Load(path);
        Assert.Equal(MacroStudio.Services.RuntimePrecisionSettings.MaxStartLeadMicroseconds, loaded.StartLeadMicroseconds);
        Assert.True(!loaded.CompensateSendInputCost);
        Assert.True(MacroStudio.Services.RuntimePrecisionSettings.Default.CompensateSendInputCost);
        Assert.Equal(0, MacroStudio.Services.RuntimePrecisionSettings.Default.StartLeadMicroseconds);
    }
    finally { Directory.Delete(dir, recursive: true); }
    var mainCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    Assert.Contains("&& runtimePrecisionSettings.Generation == PrecisionGeneration.Latest", mainCode);
}

static void RawInputHotkeysMatchTheLowLevelHook()
{
    // Raw Input reports generic Shift/Ctrl/Alt; the trigger matcher works on the left/right codes the hook delivers.
    Assert.Equal(0xA0, GlobalKeyboardHook.NormalizeRawVirtualKey(0x10, 0x2A, false)); // left shift
    Assert.Equal(0xA1, GlobalKeyboardHook.NormalizeRawVirtualKey(0x10, 0x36, false)); // right shift
    Assert.Equal(0xA2, GlobalKeyboardHook.NormalizeRawVirtualKey(0x11, 0x1D, false)); // left ctrl
    Assert.Equal(0xA3, GlobalKeyboardHook.NormalizeRawVirtualKey(0x11, 0x1D, true));  // right ctrl
    Assert.Equal(0xA4, GlobalKeyboardHook.NormalizeRawVirtualKey(0x12, 0x38, false)); // left alt
    Assert.Equal(0xA5, GlobalKeyboardHook.NormalizeRawVirtualKey(0x12, 0x38, true));  // right alt
    Assert.Equal(0x77, GlobalKeyboardHook.NormalizeRawVirtualKey(0x77, 0x42, false)); // F8 unchanged

    var raw = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "GlobalKeyboardHook.RawInput.cs"));
    var hook = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "GlobalKeyboardHook.cs"));
    var main = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    // Our own playback must stay invisible to the hotkeys: injected raw input has no device.
    Assert.Contains("if (header.Device == IntPtr.Zero) return;", raw);
    // The colour-sample key is still swallowed; if that is impossible the low-level hook takes over.
    Assert.Contains("RegisterHotKey(rawWindow.Handle, ColorSampleHotkeyId", raw);
    Assert.Contains("if (Mode == HotkeyInputMode.RawInput && TryStartRawInput())", hook);
    Assert.Contains("ActiveMode = HotkeyInputMode.LowLevelHook;", hook);
    // Mouse raw input only when a binding needs it (it slowed injected mouse moves).
    Assert.Contains("var wantMouse = gestures.Values.Any(gesture => gesture.MouseButtons.Count > 0);", raw);
    Assert.Contains("keyboardHook.Mode != runtimePrecisionSettings.HotkeyInput", main);
    Assert.Equal(HotkeyInputMode.LowLevelHook, MacroStudio.Services.RuntimePrecisionSettings.Default.HotkeyInput);
}

static void SystemLatencyCheckAvoidsConfirmedNoisyCores()
{
    // Real stall probe through the managed API (short window): it reports every core and never restricts to fewer than two.
    var report = SystemLatencyCheck.Run(20, applyQuietCores: false);
    Assert.True(report is not null);
    Assert.Equal(Environment.ProcessorCount, report!.Cores.Count);
    Assert.True(report.Cores.All(core => core.MaxStallUs >= 0));
    var stable = SystemLatencyCheck.StableQuietMask;
    Assert.True(stable == 0 || System.Numerics.BitOperations.PopCount(stable) >= 2);

    // Avoidance follows the setting; the dialog never changes system configuration.
    var dialog = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "LatencyCheckDialog.xaml.cs"));
    var service = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "SystemLatencyCheck.cs"));
    var app = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "App.xaml.cs"));
    Assert.DoesNotContain("Registry", dialog + service);
    Assert.DoesNotContain("powercfg", dialog + service);
    Assert.Contains("var need = recentNoisy.Count == 1 ? 1 : 2;", service);
    Assert.Contains("if (runtimePrecision.AvoidNoisyCores) SystemLatencyCheck.QueueStartupCheck();", app);
    Assert.True(MacroStudio.Services.RuntimePrecisionSettings.Default.AvoidNoisyCores);
    SystemLatencyCheck.ApplyQuietCores(0);
}

static void MacroStudioTriggerCaptureIsReadOnlyAndSupportsMultiKeyCapture()
{
    var playbackXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PlaybackPanel.xaml"));
    var playbackCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PlaybackPanel.xaml.cs"));
    var hookCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "GlobalKeyboardHook.cs"));

    Assert.Contains("x:Name=\"TriggerTextBox\"", playbackXaml);
    Assert.Contains("IsReadOnly=\"True\"", playbackXaml);
    var basicXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroBasicControlDialog.xaml"));
    var basicCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroBasicControlDialog.xaml.cs"));
    Assert.Contains("x:Name=\"TriggerSupportHintText\"", playbackXaml);
    Assert.DoesNotContain("x:Name=\"StopTriggerTextBox\"", playbackXaml);
    Assert.Contains("x:Name=\"StopTriggerTextBox\"", basicXaml);
    Assert.Contains("x:Name=\"CaptureStopTriggerButton\"", basicXaml);
    Assert.Contains("ModifierChordHoldHelp", basicXaml);
    Assert.Contains("capturedTriggerKeys", playbackCode);
    Assert.Contains("capturedTriggerMouseButtons", playbackCode);
    Assert.Contains("ScheduleTriggerCaptureCommit", playbackCode);
    Assert.Contains("CaptureStopTrigger_Click", basicCode);
    Assert.Contains("new HotkeyGesture(ReadCurrentModifiers(), capturedTriggerKeys", playbackCode);
    Assert.Contains("MouseButton.Left => MacroHid.Core.MouseButton.Left", playbackCode);
    Assert.Contains("MouseButton.Middle => MacroHid.Core.MouseButton.Middle", playbackCode);
    Assert.Contains("trigger.Keys", hookCode);
    Assert.Contains("trigger.MouseButtons", hookCode);
    // Every key and every mouse button of a multi-input trigger must be down (loops, no LINQ on the hook thread).
    Assert.Contains("AllKeysDown(trigger.Keys) && AllButtonsDown(trigger.MouseButtons)", hookCode);
    Assert.Contains("if (!IsKeyDown(keys[i])) return false;", hookCode);
    Assert.Contains("if (!pressedMouseButtons.Contains(buttons[i])) return false;", hookCode);
    Assert.Contains("TryMapNumpadScanCode", hookCode);
    Assert.Contains("WmMiddleButtonDown", hookCode);

    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    Assert.Contains("CoreHotkeys.ForceStopId", mainWindowCode);
    Assert.Contains("PlaybackInputSafetyRegistry.ReleaseAllActiveInputs", mainWindowCode);
    Assert.Contains("ForceStopConflictsWithColorSample", basicCode);
}

static void MacroStudioSupportsMultipleHotkeyListenersAndLibraryTriggerSummaries()
{
    var hookCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "GlobalKeyboardHook.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var displayModels = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs"));
    var libraryPanelCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));

    Assert.Contains("HotkeyBinding", hookCode);
    Assert.Contains("HotkeyTriggeredEventArgs", hookCode);
    Assert.Contains("Start(IEnumerable<HotkeyBinding>", hookCode);
    Assert.Contains("triggersDown", hookCode);
    Assert.Contains("listeningControllers", mainWindowCode);
    Assert.Contains("keyboardHook.Start(bindings", mainWindowCode);
    Assert.Contains("TriggerPressed += KeyboardHook_TriggerPressed", mainWindowCode);
    Assert.Contains("ForegroundProcessService.GetForegroundProcessName", mainWindowCode);
    Assert.Contains("MacroLibraryActivationFilter.Matches", mainWindowCode);
    Assert.DoesNotContain("listeningProcessFilters", mainWindowCode);
    Assert.Contains("FormatPlaybackMode", displayModels);
    Assert.Contains("GroupProcessFilter", displayModels);
    Assert.Contains("public static MacroLibraryTreeNode Macro", displayModels);
    Assert.Contains("CreateMacroNode", libraryPanelCode);
}

static void MacroStudioExposesLibraryListenAllControlsAndConflictStatus()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var displayModels = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("StartAllListeningButton", libraryXaml);
    Assert.Contains("StopAllListeningButton", libraryXaml);
    Assert.Contains("StartListeningGroupsRequested", libraryCode);
    Assert.Contains("StopListeningAllRequested", libraryCode);
    Assert.Contains("SetListeningStates", libraryCode);
    Assert.Contains("MacroLibraryListenState", displayModels);
    Assert.Contains("ListeningBadgeText", displayModels);
    Assert.Contains("Conflict", displayModels);
    Assert.Contains("FindListeningConflicts", mainWindowCode);
    Assert.Contains("ProcessFiltersOverlap", mainWindowCode);
    Assert.Contains("RefreshLibraryListeningState", mainWindowCode);
}

static void ListeningTriggerResolverLetsPreferredMacrosOverrideEarlierConflicts()
{
    var candidates = new (string Id, string Trigger)[]
    {
        ("old", "F1"),
        ("other", "F2"),
        ("current", "F1")
    };

    static bool Conflicts((string Id, string Trigger) left, (string Id, string Trigger) right)
        => string.Equals(left.Trigger, right.Trigger, StringComparison.OrdinalIgnoreCase);

    var withoutPreference = ListeningTriggerResolver.Resolve(
        candidates,
        candidate => candidate.Id,
        Conflicts);
    Assert.Equal(2, withoutPreference.Count);
    Assert.Equal("other", withoutPreference[0].Id);
    Assert.Equal("current", withoutPreference[1].Id);

    var preferred = ListeningTriggerResolver.Resolve(
        candidates,
        candidate => candidate.Id,
        Conflicts,
        ["current"]);
    Assert.Equal(2, preferred.Count);
    Assert.Equal("other", preferred[0].Id);
    Assert.Equal("current", preferred[1].Id);

    var preferOld = ListeningTriggerResolver.Resolve(
        candidates,
        candidate => candidate.Id,
        Conflicts,
        ["old"]);
    Assert.Equal(2, preferOld.Count);
    Assert.Equal("old", preferOld[0].Id);
    Assert.Equal("other", preferOld[1].Id);
}

static void MacroStudioListeningOverridesPreviousConflictingTriggers()
{
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("ListeningTriggerResolver.Resolve", mainWindowCode);
    Assert.Contains("StartListeningCandidates(candidates, selectedIds)", mainWindowCode);
    Assert.Contains("StartListeningCandidates(candidates, [current.Item.Id])", mainWindowCode);
    Assert.DoesNotContain("throw new InvalidOperationException(FormatListeningConflictMessage(conflicts));", mainWindowCode);
}

static void MacroStudioReportsTriggerConflictsOnlyForSimultaneousListeners()
{
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("var listeningCandidates = candidates", mainWindowCode);
    Assert.Contains(".Where(candidate => listeningControllers.ContainsKey(candidate.Item.Id))", mainWindowCode);
    Assert.Contains("var conflicts = FindListeningConflicts(listeningCandidates);", mainWindowCode);
    Assert.DoesNotContain("RefreshLibraryListeningState(conflicts)", mainWindowCode);
}

static void MacroStudioSeparatesLibraryBatchListeningFromPlaybackCurrentListening()
{
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("LibraryPanel.StartListeningGroupsRequested += OnStartListeningGroups", mainWindowCode);
    Assert.Contains("LibraryPanel.StopListeningGroupsRequested += OnStopListeningGroups", mainWindowCode);
    Assert.Contains("LibraryPanel.StopListeningAllRequested += OnStopListeningAll", mainWindowCode);
    Assert.Contains("PlaybackPanelControl.StartListeningRequested += OnStartCurrentListening", mainWindowCode);
    Assert.Contains("PlaybackPanelControl.StopListeningRequested += OnStopCurrentListening", mainWindowCode);
    Assert.Contains("BuildCurrentListeningCandidate", mainWindowCode);
    Assert.Contains("RestartKeyboardHookFromListeningControllers", mainWindowCode);
    Assert.Contains("StopListeningController(string id)", mainWindowCode);
    Assert.DoesNotContain("PlaybackPanelControl.StartListeningRequested += OnStartListening;", mainWindowCode);
    Assert.DoesNotContain("PlaybackPanelControl.StopListeningRequested += OnStopListening;", mainWindowCode);
}

static void MacroStudioSupportsSelectedDatabaseBatchListening()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var displayModels = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("ManagerSelectionDot", libraryXaml);
    Assert.Contains("StopEveryListeningButton", libraryXaml);
    Assert.Contains("StartListeningGroupsRequested", libraryCode);
    Assert.Contains("StopListeningGroupsRequested", libraryCode);
    Assert.Contains("selectedManagerGroupIds", libraryCode);
    Assert.Contains("GetSelectedManagerGroupIds", libraryCode);
    Assert.Contains("UpdateManagerListeningButtons", libraryCode);
    Assert.Contains("ToggleManagerGroupSelection", libraryCode);
    Assert.Contains("ModifierKeys.Control", libraryCode);
    Assert.Contains("IsManagerSelected", displayModels);
    Assert.Contains("GroupSelectionVisibility", displayModels);
    Assert.Contains("CreateGroupListenState", libraryCode);
    Assert.Contains("IsGroupSummary", displayModels);
    Assert.Contains("OnStartListeningGroups(IReadOnlyList<string> groupIds)", mainWindowCode);
    Assert.Contains("OnStopListeningGroups(IReadOnlyList<string> groupIds)", mainWindowCode);
    Assert.Contains("BuildListeningCandidatesForGroups", mainWindowCode);
    Assert.Contains("StopListeningGroups(groupIds)", mainWindowCode);
    Assert.Contains("desiredIds.Add(candidate.Item.Id)", mainWindowCode);
}

static void MacroStudioUsesCompactDatabaseSelectionIndicators()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var displayModels = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs"));

    Assert.Contains("ManagerSelectionDot", libraryXaml);
    Assert.Contains("ManagerStateStrip", libraryXaml);
    Assert.Contains("ManagerSelectionDotVisibility", displayModels);
    Assert.Contains("StatusStripVisibility", displayModels);
    Assert.Contains("StatusStripBrush", displayModels);
    Assert.DoesNotContain("CheckBox x:Name=\"ManagerGroupCheckBox\"", libraryXaml);
    Assert.DoesNotContain("StatusOutlineVisibility", libraryXaml);
    Assert.DoesNotContain("Margin=\"-6,-5\"", libraryXaml);
}

static void MacroStudioKeepsPlaybackListeningButtonsBelowModeControls()
{
    var playbackXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PlaybackPanel.xaml"));
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));

    var playbackRowDefinitions = playbackXaml.Split("<RowDefinition").Length - 1;
    Assert.True(playbackRowDefinitions >= 5);
    Assert.Contains("<Grid Grid.Row=\"4\"", playbackXaml);
    Assert.True(playbackXaml.IndexOf("PlaybackModeBox", StringComparison.Ordinal) < playbackXaml.IndexOf("StartListeningButton", StringComparison.Ordinal));
    Assert.Contains("StartListeningButton", playbackXaml);
    Assert.Contains("StopListeningButton", playbackXaml);
    Assert.DoesNotContain("<WrapPanel Grid.Row=\"4\"", playbackXaml);
    Assert.Contains("x:Name=\"ListenAllButtonsGrid\"", libraryXaml);
    Assert.Contains("Grid.Column=\"0\"", libraryXaml);
    Assert.Contains("Grid.Column=\"2\"", libraryXaml);
}

static void MacroStudioAutosavesSequenceConditionsAndRebuildsListeners()
{
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("autoSaveTimer", mainWindowCode);
    Assert.Contains("ScheduleAutoSave", mainWindowCode);
    Assert.Contains("PerformDebouncedAutoSave", mainWindowCode);
    Assert.Contains("OnSequenceDocumentEdited()", mainWindowCode);
    Assert.Contains("ScheduleAutoSave();", mainWindowCode);
    Assert.Contains("OnConditionsModified", mainWindowCode);
    Assert.Contains("RestartListeningWithCurrentSettings", mainWindowCode);
    Assert.Contains("AutoSaveCurrentMacro(updateStatus: false)", mainWindowCode);
}

static void MacroStudioDropInsertionUsesTargetRowAndSuppressesDragClickDuplication()
{
    var actionPaletteXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionPalettePanel.xaml"));
    var actionPaletteCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionPalettePanel.xaml.cs"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("PreviewMouseLeftButtonDown=\"ActionPalette_PreviewMouseLeftButtonDown\"", actionPaletteXaml);
    Assert.Contains("paletteDragStarted", actionPaletteCode);
    Assert.Contains("e.Handled = true", actionPaletteCode);
    Assert.Contains("ActionTemplateDropped?.Invoke(kind, target.ParentPathText, target.InsertIndex)", stepSequenceCode);
    Assert.Contains("MacroLibraryDropped?.Invoke(macroId, target.ParentPathText, target.InsertIndex)", stepSequenceCode);
    Assert.Contains("GetStepDropTargetFromPoint", stepSequenceCode);
    Assert.Contains("MoveStepsToDropTarget", stepSequenceCode);
    Assert.Contains("InsertStepsAt", stepSequenceCode);
    Assert.Contains("StepPath", stepSequenceCode);
    Assert.Contains("StepDropTarget", stepSequenceCode);
    Assert.Contains("MacroStepTreeEditor.DeleteAtPath", stepSequenceCode);
    Assert.Contains("MacroStepTreeEditor.InsertAtPath", stepSequenceCode);
    Assert.Contains("MacroStepTreeEditor.MoveManyAtPath", stepSequenceCode);
    Assert.Contains("OnActionTemplateDropped(MacroActionTemplateKind kind, string parentPathText, int insertIndex)", mainWindowCode);
    Assert.Contains("OnMacroLibraryDropped(string macroId, string parentPathText, int insertIndex)", mainWindowCode);
}

static void MacroStudioSupportsMultiSelectDragFeedbackAndConditionOnlyPixel()
{
    var actionPaletteXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionPalettePanel.xaml"));
    var actionPaletteCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionPalettePanel.xaml.cs"));
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));

    Assert.Contains("SelectionMode=\"Extended\"", stepSequenceXaml);
    Assert.Contains("DropIndicator", stepSequenceXaml);
    Assert.Contains("DragLeave=\"StepList_DragLeave\"", stepSequenceXaml);
    Assert.Contains("GetSelectedStepPathTextsForDrag", stepSequenceCode);
    Assert.Contains("MoveStepsToDropTarget", stepSequenceCode);
    Assert.Contains("ShowStepDragGhost", stepSequenceCode);
    Assert.Contains("UpdateDropIndicator", stepSequenceCode);
    Assert.Contains("DragGhostAdorner", stepSequenceCode);
    Assert.Contains("StepDragPathSeparator", stepSequenceCode);
    Assert.Contains("AddPixelButton", actionPaletteXaml);
    Assert.Contains("Tag=\"Pixel\"", actionPaletteXaml);
    Assert.Contains("AddPixelText", actionPaletteCode);
    Assert.Contains("Tag=\"TextWhen\"", actionPaletteXaml);
    Assert.Contains("Tag=\"WeakNetStart\"", actionPaletteXaml);
    Assert.Contains("Tag=\"WeakNetStop\"", actionPaletteXaml);
    // Daemons run separate macros without restoring the old parallel action card.
    Assert.DoesNotContain("Tag=\"Parallel\"", actionPaletteXaml);
    Assert.DoesNotContain("AddParallel", actionPaletteCode);
    Assert.Contains("ParallelCards.FindIn(document, resolver)", EngineHostSource());
    Assert.True(ParallelCards.Contains([new RepeatStep(1, [new ParallelStep(new ParallelBranchStep("a", []), new ParallelBranchStep("b", []))])]));
    Assert.True(!ParallelCards.Contains([new WaitStep(TimeSpan.FromMilliseconds(1))]));
    Assert.Contains("AddConditionButton", conditionXaml);
    Assert.Contains("ConditionLibraryMenuButton", conditionXaml);
    Assert.Contains("InsertLibraryConditionMacroMenuItem", conditionXaml);
    Assert.Contains("ExtractConditionPackMenuItem", conditionXaml);
    Assert.Contains("InsertSelectedLibraryConditionMacroRequested", conditionCode);
    Assert.Contains("ListConditionMacrosInCurrentDatabase", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs")));
    Assert.Contains("ConditionMacroPickerDialog", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs")));
    Assert.True(File.Exists(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionMacroPickerDialog.xaml")));
    Assert.Contains("Always prefer the macro open in the editor", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs")));
    // Multi-step templates must still open the inline editor when one of the selected rows is clicked.
    Assert.Contains("Always focus the clicked row first", stepSequenceCode);
    Assert.Contains("activeEditorMacroId", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs")));
    Assert.Contains("ExtractConditionPack_Click", conditionCode);
    Assert.Contains("ExtractConditionPackRequested", conditionCode);
    Assert.Contains("MacroLibraryDroppedOnConditionList", conditionCode);
    Assert.Contains("OnConditionListMacroLibraryDropped", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs")));
    Assert.Contains("OnExtractConditionPackRequested", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs")));
    Assert.Contains("CondTypeCombo", conditionXaml);
    Assert.Contains("PixelOptionsPanel", conditionXaml);
}

static void MacroStudioDocksStepPropertiesAndRetainsInlineEditing()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var stepEditorXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml"));

    Assert.DoesNotContain("<controls:StepEditorPanel x:Name=\"StepEditor\"", mainWindowXaml);
    Assert.Contains("<controls:StepInspectorPanel x:Name=\"WorkspaceStepInspector\"", mainWindowXaml);
    Assert.Contains("AttachStepInspector(", mainWindowCode);
    Assert.DoesNotContain("StepEditor.Initialize", mainWindowCode);
    Assert.DoesNotContain("StepEditor.StepEdited", mainWindowCode);
    Assert.DoesNotContain("StepEditor.ApplyLocalization", mainWindowCode);
    Assert.Contains("InlineStepEditorPopup", stepSequenceXaml);
    Assert.Contains("InlineStepEditor", stepSequenceXaml);
    Assert.Contains("Placement=\"Right\"", stepSequenceXaml);
    Assert.Contains("InlineStepEditor.Initialize(editorState)", stepSequenceCode);
    Assert.Contains("InlineStepEditor.StepEdited += OnInlineStepEdited", stepSequenceCode);
    Assert.Contains("OpenInlineStepEditor", stepSequenceCode);
    Assert.Contains("OnInlineStepEdited", stepSequenceCode);
    Assert.Contains("InlineStepEditor.BuildEditedStep", stepSequenceCode);
    Assert.Contains("ApplyEditedStepAtPath", stepSequenceCode);
    Assert.Contains("MacroTargetBox", stepEditorXaml);
}

static void MacroStudioClosesInlineEditorAfterApplyAndReturnsFocusToSequence()
{
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var stepEditorXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml"));

    Assert.Contains("Closed=\"InlineStepEditorPopup_Closed\"", stepSequenceXaml);
    Assert.Contains("CloseInlineStepEditorAfterApply", stepSequenceCode);
    Assert.Contains("ResetStepDragState", stepSequenceCode);
    Assert.Contains("StepList.Focus()", stepSequenceCode);
    Assert.Contains("IsEditable=\"True\"", stepEditorXaml);
    Assert.Contains("DelayModeBox", stepEditorXaml);
    Assert.Contains("DelayMinMsBox", stepEditorXaml);
    Assert.Contains("DelayMaxMsBox", stepEditorXaml);
}

static void MacroStudioClosesInlineEditorOnOutsideClickButKeepsCoordinatePickerOpen()
{
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));

    Assert.Contains("x:Name=\"StepSequenceRoot\"", stepSequenceXaml);
    Assert.Contains("PreviewMouseDown=\"SequenceRoot_PreviewMouseDown\"", stepSequenceXaml);
    Assert.Contains("StaysOpen=\"True\"", stepSequenceXaml);
    Assert.Contains("inlineCoordinatePickerActive", stepSequenceCode);
    Assert.Contains("SequenceRoot_PreviewMouseDown", stepSequenceCode);
    Assert.Contains("IsClickInsideInlineEditor", stepSequenceCode);
    Assert.Contains("CloseInlineStepEditorForOutsideClick", stepSequenceCode);
    Assert.DoesNotContain("InlineStepEditorPopup.StaysOpen = inlineEditorPopupOriginalStaysOpen", stepSequenceCode);
}

static void MacroStudioClosesInlineEditorWhenFocusMovesToSiblingPanels()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));

    Assert.Contains("PreviewMouseDown=\"MainWindow_PreviewMouseDown\"", mainWindowXaml);
    Assert.Contains("MainWindow_PreviewMouseDown", mainWindowCode);
    Assert.Contains("SequencePanelControl.CloseInlineStepEditorOnExternalPointerDown", mainWindowCode);
    Assert.Contains("ConditionPanel.CloseInlineStepEditorOnExternalPointerDown", mainWindowCode);
    Assert.Contains("CloseInlineStepEditorOnExternalPointerDown", stepSequenceCode);
    Assert.Contains("IsClickInsideSequencePanel", stepSequenceCode);
    Assert.Contains("inlineCoordinatePickerActive", stepSequenceCode);
}

static void MacroStudioUsesSharedStepSequencePanelForBaseAndConditionActions()
{
    var stepSequenceXamlPath = Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml");
    var stepSequenceCodePath = Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs");
    var sequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml"));
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));

    Assert.True(File.Exists(stepSequenceXamlPath));
    Assert.True(File.Exists(stepSequenceCodePath));
    Assert.Contains("<local:StepSequencePanel x:Name=\"StepSequenceControl\"", sequenceXaml);
    Assert.Contains("<local:StepSequencePanel x:Name=\"ThenActionSequence\"", conditionXaml);
    Assert.Contains("ThenActionSequence.StepsChanged", conditionCode);
    Assert.DoesNotContain("new ThenActionsEditorWindow", conditionCode);
}

static void MacroStudioConditionActionsSupportExplorerSequenceInteractions()
{
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("SelectionMode=\"Extended\"", stepSequenceXaml);
    Assert.Contains("x:Name=\"SelectionRectangle\"", stepSequenceXaml);
    Assert.Contains("x:Name=\"DropIndicator\"", stepSequenceXaml);
    Assert.Contains("x:Name=\"InlineStepEditorPopup\"", stepSequenceXaml);
    Assert.Contains("StepCopyButton", stepSequenceXaml);
    Assert.Contains("StepRowDeleteButton", stepSequenceXaml);
    Assert.Contains("PreviewMouseMove=\"StepList_PreviewMouseMove\"", stepSequenceXaml);
    Assert.Contains("Drop=\"StepList_Drop\"", stepSequenceXaml);

    Assert.Contains("HandleExplorerShortcut", stepSequenceCode);
    Assert.Contains("MoveSelectedSteps", stepSequenceCode);
    Assert.Contains("CopySelectedStepsToClipboard", stepSequenceCode);
    Assert.Contains("CutSelectedStepsToClipboard", stepSequenceCode);
    Assert.Contains("PasteStepsFromClipboard", stepSequenceCode);
    Assert.Contains("AutoScrollStepList", stepSequenceCode);
    Assert.Contains("MacroStepTreeEditor.MoveManyAtPath", stepSequenceCode);
    Assert.Contains("CloseInlineStepEditorOnExternalPointerDown", stepSequenceCode);

    Assert.Contains("ThenActionSequence.HandleExplorerShortcut", conditionCode);
    Assert.Contains("ConditionPanel.HandleExplorerShortcut", mainWindowCode);
}

static void MacroStudioConditionListSupportsExplorerOperations()
{
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));

    Assert.Contains("SelectionMode=\"Extended\"", conditionXaml);
    Assert.Contains("AllowDrop=\"True\"", conditionXaml);
    Assert.Contains("Drop=\"ConditionList_Drop\"", conditionXaml);
    Assert.Contains("DragOver=\"ConditionList_DragOver\"", conditionXaml);
    Assert.Contains("ConditionList_PreviewMouseMove", conditionXaml);

    Assert.Contains("HandleExplorerShortcut", conditionCode);
    Assert.Contains("SelectAllConditions", conditionCode);
    Assert.Contains("CopySelectedConditionsToClipboard", conditionCode);
    Assert.Contains("CutSelectedConditionsToClipboard", conditionCode);
    Assert.Contains("PasteConditionsFromClipboard", conditionCode);
    Assert.Contains("MoveSelectedConditionsToIndex", conditionCode);
    Assert.Contains("ConditionClipboardPrefix", conditionCode);
    Assert.Contains("CloneConditionForPaste", conditionCode);
    Assert.Contains("ConditionalDirective.NewId()", conditionCode);
}

static void MacroStudioProvidesWorkspaceWindowMenu()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("x:Name=\"WindowMenuButton\"", mainWindowXaml);
    Assert.Contains("Visibility=\"Collapsed\"", mainWindowXaml);
    Assert.Contains("x:Name=\"WindowMenuContext\"", mainWindowXaml);
    Assert.Contains("ShowLibraryMenuItem", mainWindowXaml);
    Assert.Contains("FloatJsonMenuItem", mainWindowXaml);
    Assert.Contains("DockJsonMenuItem", mainWindowXaml);
    Assert.Contains("ResetWorkspaceLayoutMenuItem", mainWindowXaml);
    Assert.Contains("x:Name=\"LibraryPanelHost\"", mainWindowXaml);
    Assert.Contains("x:Name=\"SequencePanelHost\"", mainWindowXaml);
    Assert.Contains("x:Name=\"ConditionPanelHost\"", mainWindowXaml);
    Assert.Contains("x:Name=\"ActionPaletteHost\"", mainWindowXaml);
    Assert.Contains("x:Name=\"PlaybackPanelHost\"", mainWindowXaml);
    Assert.Contains("x:Name=\"JsonPanelHost\"", mainWindowXaml);

    Assert.Contains("OpenButton.Content = L(\"OpenMacroFile\")", mainWindowCode);
    Assert.Contains("SaveButton.Content = L(\"SaveMacroAs\")", mainWindowCode);
    Assert.Contains("OpenMacroFile", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.resx")));
    Assert.Contains("打开宏文件", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx")));
    Assert.Contains("開啟巨集檔案", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-TW.resx")));
    Assert.Contains("RegisterWorkspacePanel", mainWindowCode);
    Assert.Contains("ToggleWorkspacePanelVisibility", mainWindowCode);
    Assert.Contains("FloatWorkspacePanel", mainWindowCode);
    Assert.Contains("DockWorkspacePanel", mainWindowCode);
    Assert.Contains("ResetWorkspaceLayout", mainWindowCode);
    Assert.Contains("WorkspaceLayoutStore", mainWindowCode);
    Assert.Contains("\"library\"", mainWindowCode);
    Assert.Contains("\"sequence\"", mainWindowCode);
    Assert.Contains("\"conditions\"", mainWindowCode);
    Assert.Contains("\"json\"", mainWindowCode);
    Assert.Contains("\"actions\"", mainWindowCode);
    Assert.Contains("\"playback\"", mainWindowCode);
}

static void MacroStudioKeepsWorkspaceToolsDiscoverable()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("x:Name=\"ConditionWorkspaceButton\"", mainWindowXaml);
    Assert.Contains("x:Name=\"JsonWorkspaceButton\"", mainWindowXaml);
    Assert.Contains("Click=\"OpenWorkspaceTool_Click\"", mainWindowXaml);
    Assert.Contains("x:Name=\"WindowMenuButton\"", mainWindowXaml);
    Assert.Contains("x:Name=\"ShowPropertiesMenuItem\"", mainWindowXaml);
    Assert.Contains("x:Name=\"AdvancedSettingsMenuItem\"", mainWindowXaml);
    Assert.Contains("x:Name=\"GlobalCommandMenuItem\"", mainWindowXaml);
    Assert.Contains("x:Name=\"PropertiesRightToolButton\"", mainWindowXaml);
    Assert.Contains("x:Name=\"ActionRightToolButton\"", mainWindowXaml);
    Assert.Contains("x:Name=\"PlaybackRightToolButton\"", mainWindowXaml);
    Assert.Contains("AttachStepInspector(", mainWindowCode);
    Assert.Contains("PlaceInspectorPanel(PlaybackToolChrome", mainWindowCode);
}

static void MacroStudioDetachesMcrxJsonIntoToolPanel()
{
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var sequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml"));
    var sequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml.cs"));
    var jsonPanelXamlPath = Path.Combine("src", "ui", "MacroStudio", "Controls", "McrxJsonPanel.xaml");
    var jsonPanelCodePath = Path.Combine("src", "ui", "MacroStudio", "Controls", "McrxJsonPanel.xaml.cs");
    var panelWindowPath = Path.Combine("src", "ui", "MacroStudio", "Controls", "WorkspacePanelWindow.cs");
    var layoutStorePath = Path.Combine("src", "ui", "MacroStudio", "Services", "WorkspaceLayoutStore.cs");

    Assert.DoesNotContain("MCRX JSON", sequenceXaml);
    Assert.DoesNotContain("MacroEditor", sequenceXaml);
    Assert.Contains("private string editorText", sequenceCode);
    Assert.Contains("EditorTextChanged", sequenceCode);

    Assert.True(File.Exists(jsonPanelXamlPath));
    Assert.True(File.Exists(jsonPanelCodePath));
    var jsonPanelXaml = File.ReadAllText(jsonPanelXamlPath);
    var jsonPanelCode = File.ReadAllText(jsonPanelCodePath);
    Assert.Contains("x:Name=\"MacroEditor\"", jsonPanelXaml);
    Assert.Contains("ApplyJsonButton", jsonPanelXaml);
    Assert.Contains("EditorTextChanged", jsonPanelCode);
    Assert.Contains("ApplyJsonRequested", jsonPanelCode);
    Assert.Contains("TryApplyJsonTextToEditor", mainWindowCode);
    Assert.Contains("QueueJsonValidation(text)", mainWindowCode);
    Assert.Contains("TryApplyJsonTextToEditor(JsonPanel.EditorText, showStatus: true)", mainWindowCode);

    Assert.True(File.Exists(panelWindowPath));
    Assert.True(File.Exists(layoutStorePath));
    var panelWindowCode = File.ReadAllText(panelWindowPath);
    var layoutStoreCode = File.ReadAllText(layoutStorePath);
    Assert.Contains("DockRequested", panelWindowCode);
    Assert.Contains("PanelId", panelWindowCode);
    Assert.Contains("WorkspacePanelLayout", layoutStoreCode);
    Assert.Contains("MacroStudioWorkspaceLayout.json", layoutStoreCode);
}

static void MacroStudioUsesIdeDockRegionsForWorkspacePanels()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var layoutStoreCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Services", "WorkspaceLayoutStore.cs"));

    Assert.Contains("x:Name=\"LeftDockColumn\"", mainWindowXaml);
    Assert.Contains("x:Name=\"CenterDockColumn\"", mainWindowXaml);
    Assert.Contains("x:Name=\"RightDockColumn\"", mainWindowXaml);
    Assert.Contains("x:Name=\"BottomDockRow\"", mainWindowXaml);
    Assert.Contains("x:Name=\"BottomDockContent\"", mainWindowXaml);
    Assert.Contains("Grid.Row=\"2\"", mainWindowXaml);
    Assert.Contains("x:Name=\"JsonPanelHost\"", mainWindowXaml);
    Assert.Contains("Grid.Row=\"2\"", mainWindowXaml.Substring(mainWindowXaml.IndexOf("x:Name=\"JsonPanelHost\"", StringComparison.Ordinal)));
    Assert.DoesNotContain("ScrollViewer x:Name=\"InspectorPanel\"", mainWindowXaml);

    Assert.Contains("WorkspaceDockRegion", layoutStoreCode);
    Assert.Contains("DockRegion", layoutStoreCode);
    Assert.Contains("DockedSize", layoutStoreCode);
    Assert.Contains("Order", layoutStoreCode);
    Assert.Contains("IsPinned", layoutStoreCode);
    Assert.Contains("FloatingBounds", layoutStoreCode);

    Assert.Contains("WorkspaceDockRegion.Left", mainWindowCode);
    Assert.Contains("WorkspaceDockRegion.Center", mainWindowCode);
    Assert.Contains("WorkspaceDockRegion.Right", mainWindowCode);
    Assert.Contains("WorkspaceDockRegion.Bottom", mainWindowCode);
    Assert.Contains("ApplyWorkspaceDockRegion", mainWindowCode);
}

static void MacroStudioWorkspaceLayoutMigratesOldFloatingBounds()
{
    var layoutStoreCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Services", "WorkspaceLayoutStore.cs"));

    Assert.Contains("LegacyWorkspacePanelLayout", layoutStoreCode);
    Assert.Contains("FromLegacy", layoutStoreCode);
    Assert.Contains("FloatingBounds", layoutStoreCode);
    Assert.Contains("IsFloating ? WorkspaceDockRegion.Floating", layoutStoreCode);
    Assert.Contains("new WorkspaceFloatingBounds(legacy.Left, legacy.Top, legacy.Width, legacy.Height)", layoutStoreCode);
    Assert.Contains("Bottom,", layoutStoreCode);
    Assert.Contains("Right,", layoutStoreCode);
}

static void MacroStudioRepairsPreIdeWorkspaceLayouts()
{
    var layoutStoreCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Services", "WorkspaceLayoutStore.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("CurrentVersion", layoutStoreCode);
    Assert.Contains("Version", layoutStoreCode);
    Assert.Contains("version = 1", layoutStoreCode);
    Assert.Contains("NormalizeWorkspacePanelLayout", mainWindowCode);
    Assert.Contains("WorkspaceLayoutStore.CurrentVersion", mainWindowCode);
    Assert.Contains("panel.DefaultDockRegion", mainWindowCode);
    Assert.Contains("panel.DefaultIsVisible", mainWindowCode);
    Assert.Contains("SaveWorkspaceLayout();", mainWindowCode.Substring(mainWindowCode.IndexOf("ApplyWorkspaceLayout", StringComparison.Ordinal)));
}

static void MacroStudioDefaultsToCleanCodexStyleWorkspace()
{
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("RegisterWorkspacePanel(\"library\"", mainWindowCode);
    Assert.Contains("RegisterWorkspacePanel(\"sequence\"", mainWindowCode);
    Assert.Contains("RegisterWorkspacePanel(\"actions\"", mainWindowCode);
    Assert.Contains("RegisterWorkspacePanel(\"playback\"", mainWindowCode);
    Assert.Contains("RegisterWorkspacePanel(\"conditions\"", mainWindowCode);
    Assert.Contains("RegisterWorkspacePanel(\"json\"", mainWindowCode);
    Assert.Contains("defaultIsVisible: false", mainWindowCode);
    Assert.Contains("RegisterWorkspacePanel(\"conditions\", WorkspaceTitle(\"WorkspacePanelConditions\"), ConditionToolChrome, ConditionPanelHost, WorkspaceDockRegion.Right, 550, 3)", mainWindowCode);
    Assert.Contains("RegisterWorkspacePanel(\"json\", WorkspaceTitle(\"AdvancedJson\"), JsonToolChrome, JsonPanelHost, WorkspaceDockRegion.Bottom, 230, 0, defaultIsVisible: false)", mainWindowCode);
    Assert.Contains("DefaultIsVisible = defaultIsVisible", mainWindowCode);
}

static void MacroStudioToolWindowsUseUnifiedChrome()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var sharedStyles = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "SharedStyles.xaml"));
    var panelWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "WorkspacePanelWindow.cs"));

    Assert.Contains("ToolWindowHostStyle", sharedStyles);
    Assert.Contains("ToolWindowHeaderStyle", sharedStyles);
    Assert.Contains("ToolWindowTitle", sharedStyles);
    Assert.Contains("ToolWindowChromeButton", sharedStyles);
    Assert.Contains("Style=\"{StaticResource ToolWindowHostStyle}\"", mainWindowXaml);
    Assert.Contains("PART_Header", mainWindowXaml);
    Assert.Contains("FloatPanelFromHeader_Click", mainWindowXaml);
    Assert.Contains("CloseWorkspacePanel_Click", mainWindowXaml);
    Assert.Contains("FindResource(\"ToolWindowChromeButton\")", panelWindowCode);
    Assert.Contains("Segoe Fluent Icons", panelWindowCode);
}

static void MacroStudioFloatingToolWindowsUseCustomChrome()
{
    var panelWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "WorkspacePanelWindow.cs"));
    var sharedStyles = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "SharedStyles.xaml"));

    Assert.Contains("WindowStyle = WindowStyle.None", panelWindowCode);
    Assert.Contains("AllowsTransparency = true", panelWindowCode);
    Assert.Contains("ResizeMode = ResizeMode.CanResizeWithGrip", panelWindowCode);
    Assert.Contains("ToolWindowFloatingRootStyle", sharedStyles);
    Assert.Contains("ToolWindowFloatingContentStyle", sharedStyles);
    Assert.Contains("ToolWindowHeader_MouseLeftButtonDown", panelWindowCode);
    Assert.Contains("DragMove();", panelWindowCode);
    Assert.Contains("HideRequested?.Invoke", panelWindowCode);
    Assert.Contains("Content = \"\\uE711\"", panelWindowCode);
}

static void MacroStudioActionPaletteUsesIconCommandCards()
{
    var paletteXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionPalettePanel.xaml"));
    var paletteCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionPalettePanel.xaml.cs"));
    var sharedStyles = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "SharedStyles.xaml"));

    Assert.Contains("ActionPaletteCommandStyle", sharedStyles);
    Assert.Contains("ActionPaletteIconBadgeStyle", sharedStyles);
    Assert.Contains("UniformGrid", paletteXaml);
    Assert.Contains("BasicCommandGrid", paletteXaml);
    Assert.Contains("AdvancedCommandGrid", paletteXaml);
    Assert.Contains("LoopCommandGrid", paletteXaml);
    Assert.Contains("UpdateAdaptiveColumns", paletteCode);
    Assert.Contains("BasicCommandGrid.Columns = columns", paletteCode);
    Assert.Contains("Segoe Fluent Icons", paletteXaml);
    Assert.Contains("Data=\"{x:Static controls:ActionIcons.Delay}\"", paletteXaml);
    Assert.Contains("Data=\"{x:Static controls:ActionIcons.Keyboard}\"", paletteXaml);
    foreach (var kind in Enum.GetValues<MacroActionTemplateKind>())
    {
        var icon = ActionIcons.For(kind);
        Assert.True(icon.IsFrozen && !ReferenceEquals(icon, ActionIcons.Warning));
        var bounds = icon.Bounds;
        Assert.True(!bounds.IsEmpty && bounds.Left >= 0 && bounds.Top >= 0 && bounds.Right <= 24 && bounds.Bottom <= 24);
    }
    var keyboardRow = StepDisplayItem.FromStep(0, MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.Keyboard));
    Assert.True(ReferenceEquals(ActionIcons.Keyboard, keyboardRow.IconGeometry));
    Assert.Contains("DragHint", paletteXaml);
    Assert.DoesNotContain("Text=\"D\"", paletteXaml);
    Assert.DoesNotContain("Text=\"K\"", paletteXaml);
    Assert.DoesNotContain("Text=\"XY\"", paletteXaml);
}

static void MacroStudioSequenceToolbarUsesSoftCommandButtons()
{
    var sequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var sequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var sharedStyles = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "SharedStyles.xaml"));

    Assert.Contains("SequenceToolbarButton", sharedStyles);
    Assert.Contains("SequenceToolbarDangerButton", sharedStyles);
    Assert.Contains("SequenceToolbarIconButton", sharedStyles);
    Assert.Contains("SequenceToolbarDangerIconButton", sharedStyles);
    Assert.Contains("Style=\"{StaticResource SequenceToolbarIconButton}\"", sequenceXaml);
    Assert.Contains("Style=\"{StaticResource SequenceToolbarDangerIconButton}\"", sequenceXaml);
    Assert.Contains("Segoe Fluent Icons", sharedStyles);
    Assert.Contains("StepUndoText.Text", sequenceCode);
    Assert.Contains("StepClearText.Text", sequenceCode);
}

static void MacroStudioSequenceToolbarUsesCompactIconCommandGroup()
{
    var sequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var sharedStyles = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "SharedStyles.xaml"));

    Assert.Contains("SequenceToolbarGroup", sequenceXaml);
    Assert.Contains("SequenceToolbarIconButton", sharedStyles);
    Assert.Contains("SequenceToolbarDangerIconButton", sharedStyles);
    Assert.Contains("Style=\"{StaticResource SequenceToolbarIconButton}\"", sequenceXaml);
    Assert.Contains("Style=\"{StaticResource SequenceToolbarDangerIconButton}\"", sequenceXaml);
    Assert.Contains("ToolTip=\"{Binding Text, ElementName=StepUndoText}\"", sequenceXaml);
    Assert.Contains("Visibility=\"Collapsed\"", sequenceXaml);
    Assert.DoesNotContain("<StackPanel Orientation=\"Horizontal\">", sequenceXaml);
}

static void MacroStudioUsesRealDockHostWithoutStackedRightScrollClipping()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var dockHostPath = Path.Combine("src", "ui", "MacroStudio", "Controls", "WorkspaceDockHost.cs");

    Assert.True(File.Exists(dockHostPath));
    Assert.Contains("controls:WorkspaceDockHost", mainWindowXaml);
    Assert.Contains("x:Name=\"DockHost\"", mainWindowXaml);
    Assert.Contains("LeftDockContent", mainWindowXaml);
    Assert.Contains("CenterDockContent", mainWindowXaml);
    Assert.Contains("RightDockContent", mainWindowXaml);
    Assert.Contains("BottomDockContent", mainWindowXaml);
    Assert.DoesNotContain("ScrollViewer x:Name=\"RightDockScroll\"", mainWindowXaml);
    Assert.DoesNotContain("StackPanel x:Name=\"RightDockPanel\"", mainWindowXaml);
    Assert.Contains("GetDockTarget(WorkspaceDockRegion region)", mainWindowCode);
    Assert.Contains("DockHost.SetRegionVisible", mainWindowCode);
    Assert.Contains("DockHost.DockSizeChanged", mainWindowCode);
}

static void MacroStudioPersistsDockRegionSizesWithBottomClamp()
{
    var layoutStoreCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Services", "WorkspaceLayoutStore.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var dockHostCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "WorkspaceDockHost.cs"));

    Assert.Contains("WorkspaceDockSizes", layoutStoreCode);
    Assert.Contains("DockSizes", layoutStoreCode);
    Assert.Contains("LeftWidth", layoutStoreCode);
    Assert.Contains("RightWidth", layoutStoreCode);
    Assert.Contains("BottomHeight", layoutStoreCode);
    Assert.Contains("new WorkspaceDockSizes()", layoutStoreCode);
    Assert.Contains("ApplyDockSizes", mainWindowCode);
    Assert.Contains("SaveDockSizes", mainWindowCode);
    Assert.Contains("ClampBottomHeight", dockHostCode);
    Assert.Contains("MinBottomHeight", dockHostCode);
    Assert.Contains("MaxBottomHeightRatio", dockHostCode);
}

static void MacroStudioRightDockUsesSelectableToolGroups()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var sharedStyles = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "SharedStyles.xaml"));

    Assert.Contains("x:Name=\"RightToolTabs\"", mainWindowXaml);
    Assert.Contains("RightToolTabStyle", sharedStyles);
    Assert.Contains("RightToolDeck", mainWindowXaml);
    Assert.Contains("SelectRightToolPanel", mainWindowCode);
    Assert.Contains("RightToolButton_Click", mainWindowXaml);
    Assert.Contains("RightToolButton_Click", mainWindowCode);
    Assert.DoesNotContain("<StackPanel x:Name=\"RightDockPanel\">", mainWindowXaml);
    Assert.DoesNotContain("RightDockScroll", mainWindowXaml);
}

static void MacroStudioDockRegionsStretchAndExposeVerticalResizeHandles()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));

    Assert.DoesNotContain("<StackPanel x:Name=\"LeftDockContent\"", mainWindowXaml);
    Assert.DoesNotContain("<StackPanel x:Name=\"CenterDockContent\"", mainWindowXaml);
    Assert.DoesNotContain("<StackPanel x:Name=\"BottomDockContent\"", mainWindowXaml);
    Assert.Contains("<Grid x:Name=\"LeftDockContent\"", mainWindowXaml);
    Assert.Contains("<Grid x:Name=\"CenterDockContent\"", mainWindowXaml);
    Assert.Contains("<Grid x:Name=\"BottomDockContent\"", mainWindowXaml);
    Assert.Contains("x:Name=\"BottomDockSplitterRow\" Height=\"12\"", mainWindowXaml);
    Assert.Contains("Grid.Row=\"1\"", mainWindowXaml);
    Assert.Contains("Cursor=\"SizeNS\"", mainWindowXaml);
}

static void MacroStudioRightToolContentScrollsInsteadOfClipping()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));

    Assert.DoesNotContain("x:Name=\"ConditionToolScrollViewer\"", mainWindowXaml);
    Assert.Contains("x:Name=\"ConditionPanelHost\"", mainWindowXaml);
    Assert.Contains("x:Name=\"ActionPaletteToolScrollViewer\"", mainWindowXaml);
    Assert.Contains("x:Name=\"PlaybackToolScrollViewer\"", mainWindowXaml);
    Assert.Contains("VerticalScrollBarVisibility=\"Auto\"", mainWindowXaml);
    Assert.Contains("HorizontalScrollBarVisibility=\"Disabled\"", mainWindowXaml);
    Assert.Contains("CanContentScroll=\"False\"", mainWindowXaml);
    Assert.Contains("x:Name=\"ConditionEditorScrollViewer\"", conditionXaml);
    Assert.Contains("x:Name=\"ConditionListEditorSplitter\"", conditionXaml);
    Assert.Contains("ResizeDirection=\"Rows\"", conditionXaml);
}

static void MacroStudioUsesSafeDialogOwnershipAndDeferredFloatingRestore()
{
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var appCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "App.xaml.cs"));
    var macroLibraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var stepEditorCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml.cs"));
    var regionPickerCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ScreenRegionPicker.xaml.cs"));
    var pixelSamplerCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ScreenPixelSampler.cs"));
    var helperPath = Path.Combine("src", "ui", "MacroStudio", "Services", "DialogOwnerService.cs");

    Assert.True(File.Exists(helperPath));
    var helperCode = File.ReadAllText(helperPath);
    Assert.Contains("TryGetShownOwner", helperCode);
    Assert.Contains("ShowDialogSafe", helperCode);
    Assert.Contains("AssignOwnerIfShown", helperCode);
    Assert.Contains("MessageBoxSafe", helperCode);

    Assert.Contains("pendingFloatingPanelIds", mainWindowCode);
    Assert.Contains("ContentRendered += MainWindow_ContentRendered", mainWindowCode);
    Assert.Contains("RestorePendingFloatingPanels", mainWindowCode);
    Assert.Contains("QueueFloatingWorkspacePanel", mainWindowCode);
    Assert.DoesNotContain("Owner = this", mainWindowCode);
    Assert.DoesNotContain("Owner = Window.GetWindow(this)", conditionCode);
    Assert.DoesNotContain("Owner = Window.GetWindow(this)", stepEditorCode);
    Assert.DoesNotContain("picker.Owner = owner", regionPickerCode);
    Assert.DoesNotContain("ShowDialog(Window.GetWindow(this))", macroLibraryCode);
    Assert.Contains("DialogOwnerService.ShowDialogSafe", mainWindowCode);
    Assert.Contains("DialogOwnerService.ShowDialogSafe", macroLibraryCode);
    Assert.Contains("DialogOwnerService.ShowDialogSafe", pixelSamplerCode);
    Assert.Contains("DialogOwnerService.ShowDialogSafe", stepEditorCode);
    Assert.Contains("PickScreenPixelAsync", conditionCode);
    Assert.Contains("DialogOwnerService.MessageBoxSafe", appCode);
}

static void MacroStudioKeepsBottomSplitterHitTargetStableAtRuntime()
{
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.DoesNotContain("BottomDockSplitterRow.Height = bottomVisible ? GridLength.Auto", mainWindowCode);
    Assert.DoesNotContain("BottomDockSplitterRow.Height = bottomVisible ? new GridLength(12) : new GridLength(0)", mainWindowCode);
    Assert.Contains("BottomDockSplitterRow.Height = new GridLength(12)", mainWindowCode);
}

static void MacroStudioConditionEditorContentScrollsWithoutClippingThenActions()
{
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));

    Assert.Contains("x:Name=\"ConditionListRow\" Height=\"*\"", conditionXaml);
    Assert.Contains("x:Name=\"ConditionEditorRow\" Height=\"2*\"", conditionXaml);
    Assert.Contains("x:Name=\"ConditionListEditorSplitter\"", conditionXaml);
    Assert.Contains("Cursor=\"SizeNS\"", conditionXaml);
    Assert.Contains("x:Name=\"ConditionEditorScrollViewer\"", conditionXaml);
    Assert.Contains("Grid.Row=\"3\"", conditionXaml);
    Assert.Contains("VerticalScrollBarVisibility=\"Auto\"", conditionXaml);
    Assert.Contains("HorizontalScrollBarVisibility=\"Disabled\"", conditionXaml);
    Assert.Contains("CanContentScroll=\"False\"", conditionXaml);
    Assert.DoesNotContain("MaxHeight=\"620\"", conditionXaml);
    Assert.Contains("x:Name=\"ThenActionSequenceHost\"", conditionXaml);
    Assert.Contains("MinHeight=\"160\"", conditionXaml);
    Assert.Contains("x:Name=\"ThenActionsResizeThumb\"", conditionXaml);
    Assert.Contains("x:Name=\"ThenActionsSection\"", conditionXaml);
    Assert.Contains("x:Name=\"AddThenActionButton\"", conditionXaml);
    Assert.Contains("Content=\"添加动作\"", conditionXaml);
    Assert.Contains("ThenActionSequence.SetEmptyHint(LocalizationService.Get(\"ThenActionEmptyHint\"))", conditionCode);
    Assert.DoesNotContain("x:Name=\"ThenActionEmptyHintText\"", conditionXaml);
}

static void MacroStudioRefreshesJsonContentBeforeShowingToolWindow()
{
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("RefreshJsonPanelText()", mainWindowCode);
    Assert.Contains("if (visible && string.Equals(id, \"json\", StringComparison.OrdinalIgnoreCase))", mainWindowCode);
    Assert.Contains("RefreshJsonPanelText();", mainWindowCode);
    Assert.Contains("if (string.Equals(id, \"json\", StringComparison.OrdinalIgnoreCase))", mainWindowCode);
    Assert.Contains("JsonPanel.EditorText = SequencePanelControl.EditorText", mainWindowCode);
}

static void MacroStudioJsonPanelAvoidsDuplicateTitle()
{
    var jsonXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "McrxJsonPanel.xaml"));
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));

    Assert.Contains("JsonToolTitle", mainWindowXaml);
    Assert.DoesNotContain("x:Name=\"JsonTitleText\"", jsonXaml);
    Assert.DoesNotContain("Style=\"{StaticResource PanelTitle}\"", jsonXaml);
    Assert.Contains("JsonApplyBar", jsonXaml);
}

static void MacroStudioMacroLibraryPanelAvoidsDuplicateToolTitle()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));

    Assert.Contains("LibraryToolTitle", mainWindowXaml);
    Assert.DoesNotContain("x:Name=\"LibraryTitleText\"", libraryXaml);
    Assert.DoesNotContain("Style=\"{StaticResource PanelTitle}\"", libraryXaml);
    Assert.DoesNotContain("LibraryTitleText.Text", libraryCode);
}

static void MacroStudioThemeToggleReplacesExistingThemeDictionaries()
{
    var themeServiceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Services", "ThemeService.cs"));
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("Click=\"ThemeToggle_Click\"", mainWindowXaml);
    Assert.Contains("ThemeService.Toggle()", mainWindowCode);
    Assert.Contains("RefreshThemeToggleButton", mainWindowCode);
    Assert.Contains("RemoveExistingThemeDictionaries", themeServiceCode);
    Assert.Contains("IsThemeDictionary", themeServiceCode);
    Assert.Contains("mergedDictionaries.RemoveAt(index)", themeServiceCode);
    Assert.DoesNotContain("mergedDictionaries.Insert(0, newDictionary)", themeServiceCode);
}

static void MacroStudioKeepsBottomResizeHandleAvailableWhenBottomPanelIsHidden()
{
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var dockHostCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "WorkspaceDockHost.cs"));

    Assert.DoesNotContain("BottomDockSplitterRow.Height = bottomVisible ? new GridLength(12) : new GridLength(0)", mainWindowCode);
    Assert.Contains("BottomDockSplitterRow.Height = new GridLength(12)", mainWindowCode);
    Assert.DoesNotContain("bottomSplitter.Visibility = visible ? Visibility.Visible : Visibility.Collapsed", dockHostCode);
    Assert.Contains("bottomSplitter.Visibility = Visibility.Visible", dockHostCode);
    Assert.Contains("PreviewMouseLeftButtonDown", dockHostCode);
    Assert.Contains("OpenBottomRegionForResize", dockHostCode);
}

static void MacroStudioFloatingToolWindowsExposeManualResizeHandles()
{
    var windowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "WorkspacePanelWindow.cs"));
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));

    Assert.Contains("Thumb", windowCode);
    Assert.Contains("ResizeBottomThumb", windowCode);
    Assert.Contains("ResizeRightThumb", windowCode);
    Assert.Contains("ResizeCornerThumb", windowCode);
    Assert.Contains("DragDelta", windowCode);
    Assert.Contains("ResizeWindow", windowCode);
    Assert.Contains("Cursor = Cursors.SizeNS", windowCode);
    Assert.Contains("Cursor = Cursors.SizeWE", windowCode);
    Assert.Contains("Cursor = Cursors.SizeNWSE", windowCode);
    Assert.Contains("ResizeBehavior=\"PreviousAndNext\"", mainWindowXaml);
    Assert.Contains("ResizeBehavior=\"PreviousAndNext\"", conditionXaml);
}

static void MacroStudioExposesHighFeedbackWorkspaceMotionStyles()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var sharedStyles = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "SharedStyles.xaml"));
    var actionPaletteXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionPalettePanel.xaml"));
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));

    Assert.Contains("WorkspacePanelEnterStoryboard", sharedStyles);
    Assert.Contains("WorkspacePanelGlowBrush", sharedStyles);
    Assert.Contains("AnimatedDockSplitterStyle", sharedStyles);
    Assert.Contains("RailSelectionGlow", sharedStyles);
    Assert.Contains("ActionPaletteDragAdornerStyle", sharedStyles);
    Assert.Contains("DropIndicatorPulseStoryboard", sharedStyles);
    Assert.Contains("SelectionBandBrush", sharedStyles);
    Assert.Contains("Style=\"{StaticResource AnimatedDockSplitterStyle}\"", mainWindowXaml);
    Assert.Contains("ActionPaletteDragAdornerStyle", actionPaletteXaml);
    Assert.Contains("DropIndicatorPulseStoryboard", stepSequenceXaml);
}

static void MacroStudioMovesConversionIntoMacroLibraryAndRemovesDiagnosticsControls()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));

    Assert.DoesNotContain("ValidateButton", mainWindowXaml);
    Assert.DoesNotContain("ProbeButton", mainWindowXaml);
    Assert.DoesNotContain("ValidateMacro_Click", mainWindowCode);
    Assert.DoesNotContain("Probe_Click", mainWindowCode);
    Assert.DoesNotContain("ConversionPanelControl", mainWindowXaml);
    Assert.DoesNotContain("DiagnosticsPanelControl", mainWindowXaml);
    Assert.DoesNotContain("ConversionPanelControl", mainWindowCode);
    Assert.DoesNotContain("DiagnosticsPanelControl", mainWindowCode);

    Assert.Contains("ImportMacroButton", libraryXaml);
    Assert.DoesNotContain("ImportRazerModulesButton", libraryXaml);
    Assert.DoesNotContain("ExportFormatBox", libraryXaml);
    Assert.Contains("ExportMacroButton", libraryXaml);
    Assert.Contains("ExportWizardDialog", libraryCode);
    Assert.Contains("TryGetRazerMacroGuid", libraryCode);
    Assert.Contains("GetRazerModuleReferences", libraryCode);
    Assert.Contains("ResolveReferencedRazerModuleClosure", libraryCode);
    Assert.Contains("PreserveRazerModuleCalls: true", libraryCode);
    Assert.DoesNotContain("ImportRazerModules_Click", libraryCode);
    Assert.Contains("AddAliasesToMacro", libraryCode);
    Assert.Contains("CreateMacro(imported.Document, folder: GetCurrentFolder(), aliases:", libraryCode);
    Assert.Contains("ImportApplied", libraryCode);
    Assert.Contains("DocumentRequested", libraryCode);
    Assert.Contains("ResultMessage", libraryCode);
    Assert.Contains("LibraryPanel.ImportApplied += OnImportApplied", mainWindowCode);
    Assert.Contains("LibraryPanel.DocumentRequested += () => GetDocumentWithPlayback()", mainWindowCode);
    Assert.Contains("LibraryPanel.ResultMessage += msg => SetStatus(msg)", mainWindowCode);
}

static void MacroStudioPreservesRazerModuleCallsWhenImportingMainMacros()
{
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));

    Assert.Contains("BuildSmartImportCatalog(selectedFiles, includeNeighbors: archiveName is null)", libraryCode);
    Assert.Contains("ResolveReferencedRazerModuleClosure(selectedFiles, modulesByGuid)", libraryCode);
    Assert.Contains("StoreRazerMacro", libraryCode);
    Assert.DoesNotContain("razerModuleFiles", libraryCode);
}

static void MacroStudioExposesPersistentActionColorsInSharedSequences()
{
    var paletteXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionPalettePanel.xaml"));
    var paletteCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionPalettePanel.xaml.cs"));
    var appearanceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionAppearanceDialog.xaml"));
    var appearanceService = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Services", "ActionAppearanceService.cs"));
    var displayModels = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs"));
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));

    Assert.Contains("ActionColorSettingsButton", paletteXaml);
    Assert.Contains("ActionColorSettingsButton_Click", paletteCode);
    Assert.Contains("TextColorButton", appearanceXaml);
    Assert.Contains("IconColorButton", appearanceXaml);
    Assert.Contains("BackgroundColorButton", appearanceXaml);
    Assert.Contains("ActionAppearanceSettings.json", appearanceService);
    Assert.Contains("SetColor", appearanceService);
    Assert.Contains("AppearanceChanged", appearanceService);
    Assert.Contains("ActionForeground", displayModels);
    Assert.Contains("IconBrush", displayModels);
    Assert.Contains("BackgroundBrush", displayModels);
    Assert.Contains("Background=\"{Binding BackgroundBrush}\"", stepSequenceXaml);
    Assert.Contains("Foreground=\"{Binding ActionForeground}\"", stepSequenceXaml);
    Assert.Contains("Foreground=\"{Binding IconBrush}\"", stepSequenceXaml);
    Assert.Contains("<local:StepSequencePanel x:Name=\"ThenActionSequence\"", conditionXaml);
}

static void MacroStudioUsesStrongerActionHoverAndDimmedLightTheme()
{
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var lightThemeXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "LightTheme.xaml"));
    var darkThemeXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "DarkTheme.xaml"));

    Assert.Contains("x:Name=\"HoverOverlay\"", stepSequenceXaml);
    Assert.Contains("x:Name=\"HoverRail\"", stepSequenceXaml);
    Assert.Contains("BorderThickness=\"0,0,0,1\"", stepSequenceXaml);
    Assert.Contains("ActionHoverOverlay", lightThemeXaml);
    Assert.Contains("ActionHoverOverlay", darkThemeXaml);
    Assert.Contains("Color=\"#FCFBF8\"", lightThemeXaml);
    Assert.Contains("Color=\"#FFFDF9\"", lightThemeXaml);
    Assert.DoesNotContain("Color=\"#FFFFFF\"", lightThemeXaml);
}

static void MacroStudioSupportsCtrlYRedoHistory()
{
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var sequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("StepRedoButton", stepSequenceXaml);
    Assert.Contains("RedoRequested", stepSequenceCode);
    Assert.Contains("redoStack", sequenceCode);
    Assert.Contains("RedoLastChange", sequenceCode);
    Assert.Contains("redoStack.Clear()", sequenceCode);
    Assert.Contains("SequencePanelControl.RedoLastChange()", mainWindowCode);
    Assert.Contains("key == Key.Y", mainWindowCode);
}

static void MacroStudioSupportsMultiSelectToolbarMoveOperations()
{
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));

    Assert.Contains("MoveSelectedSteps", stepSequenceCode);
    Assert.Contains("GetSelectedStepPaths", stepSequenceCode);
    Assert.Contains("AreSameParent", stepSequenceCode);
    Assert.Contains("MacroStepTreeEditor.MoveManyAtPath", stepSequenceCode);
    Assert.Contains("StepUp_Click", stepSequenceCode);
    Assert.Contains("StepDown_Click", stepSequenceCode);
}

static void MacroStudioSupportsExplorerStyleBoxSelectionInSequencePanels()
{
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));

    Assert.Contains("x:Name=\"SelectionRectangle\"", stepSequenceXaml);
    Assert.Contains("PreviewMouseLeftButtonUp=\"StepList_PreviewMouseLeftButtonUp\"", stepSequenceXaml);
    Assert.Contains("BeginBoxSelection", stepSequenceCode);
    Assert.Contains("UpdateBoxSelection", stepSequenceCode);
    Assert.Contains("FinishBoxSelection", stepSequenceCode);
    Assert.Contains("SelectStepItemsInsideBox", stepSequenceCode);
    Assert.Contains("StepList.CaptureMouse()", stepSequenceCode);
    Assert.Contains("boxSelectionBasePaths", stepSequenceCode);

    Assert.Contains("SelectionMode=\"Extended\"", conditionXaml);
    Assert.Contains("x:Name=\"ConditionSelectionRectangle\"", conditionXaml);
    Assert.Contains("PreviewMouseLeftButtonDown=\"ConditionList_PreviewMouseLeftButtonDown\"", conditionXaml);
    Assert.Contains("PreviewMouseMove=\"ConditionList_PreviewMouseMove\"", conditionXaml);
    Assert.Contains("PreviewMouseLeftButtonUp=\"ConditionList_PreviewMouseLeftButtonUp\"", conditionXaml);
    Assert.Contains("BeginConditionBoxSelection", conditionCode);
    Assert.Contains("UpdateConditionBoxSelection", conditionCode);
    Assert.Contains("FinishConditionBoxSelection", conditionCode);
    Assert.Contains("SelectConditionItemsInsideBox", conditionCode);
    Assert.Contains("ConditionList.CaptureMouse()", conditionCode);
    Assert.Contains("GetSelectedConditionIndexes", conditionCode);
}

static void MacroStudioSupportsExplorerShortcutsAutoscrollAndStableMultiDrag()
{
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("HandleExplorerShortcut", stepSequenceCode);
    Assert.Contains("SelectAllSteps", stepSequenceCode);
    Assert.Contains("CopySelectedStepsToClipboard", stepSequenceCode);
    Assert.Contains("CutSelectedStepsToClipboard", stepSequenceCode);
    Assert.Contains("PasteStepsFromClipboard", stepSequenceCode);
    Assert.Contains("StepClipboardPrefix", stepSequenceCode);
    Assert.Contains("SelectStepPaths", stepSequenceCode);

    Assert.Contains("dragSelectionSnapshot", stepSequenceCode);
    Assert.Contains("IsSelectedStepPath(stepDragStartPath)", stepSequenceCode);
    Assert.Contains("GetSelectedStepPathTextsForDrag(stepDragStartPath)", stepSequenceCode);

    Assert.Contains("boxSelectionAutoScrollTimer", stepSequenceCode);
    Assert.Contains("AutoScrollStepList", stepSequenceCode);
    Assert.Contains("FindVisualChild<ScrollViewer>", stepSequenceCode);
    Assert.Contains("StartStepDragWheelHook", stepSequenceCode);
    Assert.Contains("ScrollStepListByWheelDelta", stepSequenceCode);
    Assert.Contains("ResolveDropTarget", stepSequenceCode);
    Assert.Contains("IsPointInAutoScrollEdge", stepSequenceCode);
    Assert.Contains("stickyDropTarget", stepSequenceCode);

    Assert.Contains("SequencePanelControl.HandleExplorerShortcut", mainWindowCode);
    Assert.Contains("ConditionPanel.HandleExplorerShortcut", mainWindowCode);
}

static void MacroStudioActionTemplateGateRejectsDuplicateGestureInserts()
{
    var gate = new ActionTemplateInsertGate(TimeSpan.FromMilliseconds(250));
    const long frequency = 1_000;

    Assert.True(gate.TryAccept(MacroActionTemplateKind.Delay, nowTicks: 1_000, frequency));
    Assert.False(gate.TryAccept(MacroActionTemplateKind.Delay, nowTicks: 1_050, frequency));
    Assert.True(gate.TryAccept(MacroActionTemplateKind.Keyboard, nowTicks: 1_060, frequency));
    Assert.True(gate.TryAccept(MacroActionTemplateKind.Delay, nowTicks: 1_400, frequency));
}

static void MacroStepTreeEditorInsertsAndDeletesInsideLoopsByPath()
{
    var steps = new MacroStep[]
    {
        new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero),
        new RepeatStep(3, []),
        new KeyStep(KeyActionKind.Up, HidKey.A, HidModifier.None, TimeSpan.Zero)
    };

    var withNestedWait = MacroStepTreeEditor.InsertAtPath(
        steps,
        parentPath: [1],
        insertIndex: 0,
        [new WaitStep(TimeSpan.FromMilliseconds(100))]);

    Assert.Equal(3, withNestedWait.Count);
    var loop = Assert.IsType<RepeatStep>(withNestedWait[1]);
    Assert.Single(loop.Steps);
    Assert.IsType<WaitStep>(loop.Steps[0]);

    var afterNestedDelete = MacroStepTreeEditor.DeleteAtPath(withNestedWait, [1, 0]);
    Assert.Equal(3, afterNestedDelete.Count);
    Assert.Equal(HidKey.A, Assert.IsType<KeyStep>(afterNestedDelete[0]).Key);
    Assert.Equal(HidKey.A, Assert.IsType<KeyStep>(afterNestedDelete[2]).Key);
    Assert.Empty(Assert.IsType<RepeatStep>(afterNestedDelete[1]).Steps);

    var movedIntoLoop = MacroStepTreeEditor.MoveAtPath(afterNestedDelete, [0], [1], 0);
    Assert.Equal(2, movedIntoLoop.Count);
    var movedLoop = Assert.IsType<RepeatStep>(movedIntoLoop[0]);
    Assert.Single(movedLoop.Steps);
    Assert.Equal(KeyActionKind.Down, Assert.IsType<KeyStep>(movedLoop.Steps[0]).Kind);
}

static void MacroStepTreeEditorMovesMultipleSelectedStepsIntoLoopsByPath()
{
    var steps = new MacroStep[]
    {
        new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero),
        new WaitStep(TimeSpan.FromMilliseconds(10)),
        new MouseButtonStep(MouseButton.Left, ButtonActionKind.Down, TimeSpan.Zero),
        new RepeatStep(2, []),
        new KeyStep(KeyActionKind.Up, HidKey.A, HidModifier.None, TimeSpan.Zero)
    };

    var moveMany = typeof(MacroStepTreeEditor).GetMethod(
        "MoveManyAtPath",
        [typeof(IReadOnlyList<MacroStep>), typeof(IReadOnlyList<IReadOnlyList<int>>), typeof(IReadOnlyList<int>), typeof(int)]);
    Assert.True(moveMany is not null);

    var sourcePaths = new IReadOnlyList<int>[] { [0], [2] };
    var moved = (IReadOnlyList<MacroStep>)moveMany!.Invoke(null, [steps, sourcePaths, new[] { 3 }, 0])!;

    Assert.Equal(3, moved.Count);
    Assert.IsType<WaitStep>(moved[0]);
    var repeat = Assert.IsType<RepeatStep>(moved[1]);
    Assert.Equal(2, repeat.Steps.Count);
    Assert.Equal(KeyActionKind.Down, Assert.IsType<KeyStep>(repeat.Steps[0]).Kind);
    Assert.Equal(ButtonActionKind.Down, Assert.IsType<MouseButtonStep>(repeat.Steps[1]).Kind);
    Assert.Equal(KeyActionKind.Up, Assert.IsType<KeyStep>(moved[2]).Kind);
}

static void MacroStepTreeEditorEditsLinkedPressReleasePairs()
{
    var keyboardSteps = new MacroStep[]
    {
        new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero),
        new WaitStep(TimeSpan.FromMilliseconds(10)),
        new KeyStep(KeyActionKind.Up, HidKey.A, HidModifier.None, TimeSpan.Zero)
    };

    var editedKeyboard = MacroStepTreeEditor.ReplaceAtPathWithLinkedPressRelease(
        keyboardSteps,
        [2],
        new KeyStep(KeyActionKind.Up, HidKey.B, HidModifier.LeftShift, TimeSpan.Zero));

    var keyDown = Assert.IsType<KeyStep>(editedKeyboard[0]);
    var keyUp = Assert.IsType<KeyStep>(editedKeyboard[2]);
    Assert.Equal(HidKey.B, keyDown.Key);
    Assert.Equal(HidModifier.LeftShift, keyDown.Modifiers);
    Assert.Equal(HidKey.B, keyUp.Key);
    Assert.Equal(HidModifier.LeftShift, keyUp.Modifiers);

    var mouseSteps = new MacroStep[]
    {
        new MouseButtonStep(MouseButton.Left, ButtonActionKind.Down, TimeSpan.Zero, MouseMoveMode.Absolute, 100, 200),
        new WaitStep(TimeSpan.FromMilliseconds(5)),
        new MouseButtonStep(MouseButton.Left, ButtonActionKind.Up, TimeSpan.Zero)
    };

    var editedMouse = MacroStepTreeEditor.ReplaceAtPathWithLinkedPressRelease(
        mouseSteps,
        [0],
        new MouseButtonStep(MouseButton.X1, ButtonActionKind.Down, TimeSpan.Zero, MouseMoveMode.Absolute, 300, 400));

    var mouseDown = Assert.IsType<MouseButtonStep>(editedMouse[0]);
    var mouseUp = Assert.IsType<MouseButtonStep>(editedMouse[2]);
    Assert.Equal(MouseButton.X1, mouseDown.Button);
    Assert.Equal(MouseButton.X1, mouseUp.Button);
    Assert.Equal(MouseMoveMode.Absolute, mouseDown.CoordinateMode);
    Assert.Equal(300, mouseDown.X);
    Assert.Equal(400, mouseDown.Y);
    Assert.False(mouseUp.HasCoordinate);
}

static void StepDisplayFindsLoopEndWhenPreferringContainerEnd()
{
    var items = StepDisplayItem.FlattenSteps(
    [
        new RepeatStep(2, [new WaitStep(TimeSpan.FromMilliseconds(10))])
    ]);

    var start = StepDisplayItem.FindByPath(items, [0], preferContainerEnd: false);
    var end = StepDisplayItem.FindByPath(items, [0], preferContainerEnd: true);
    var wait = StepDisplayItem.FindByPath(items, [0, 0]);

    Assert.Equal(StepDisplayKind.LoopStart, start!.Kind);
    Assert.Equal(StepDisplayKind.LoopEnd, end!.Kind);
    Assert.Equal(StepDisplayKind.Delay, wait!.Kind);
}

static void MacroStudioDropIndicatorUsesLoopEndWhenInsertingAfterALoop()
{
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));

    Assert.Contains("preferContainerEnd: true", stepSequenceCode);
    Assert.Contains("FindByPath", stepSequenceCode);
    Assert.Contains("GetDropIndicatorY", stepSequenceCode);
}

static void StepDisplayLabelsUsePressReleaseWording()
{
    Assert.Equal(
        "A按下",
        StepDisplayItem.FromStep(0, new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero)).Title);
    Assert.Equal(
        "A抬起",
        StepDisplayItem.FromStep(1, new KeyStep(KeyActionKind.Up, HidKey.A, HidModifier.None, TimeSpan.Zero)).Title);
    Assert.Equal(
        "Ctrl+Alt+A按下",
        StepDisplayItem.FromStep(2, new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.LeftCtrl | HidModifier.LeftAlt, TimeSpan.Zero)).Title);
    Assert.Equal(
        "左键按下",
        StepDisplayItem.FromStep(3, new MouseButtonStep(MouseButton.Left, ButtonActionKind.Down, TimeSpan.Zero)).Title);
    Assert.Equal(
        "右键抬起",
        StepDisplayItem.FromStep(4, new MouseButtonStep(MouseButton.Right, ButtonActionKind.Up, TimeSpan.Zero)).Title);
    Assert.Equal(
        "鼠标按键 4按下",
        StepDisplayItem.FromStep(5, new MouseButtonStep(MouseButton.X1, ButtonActionKind.Down, TimeSpan.Zero)).Title);
}

static void MacroStudioDisplaysRandomDelayAndTotalDurationRanges()
{
    var wait = new WaitStep(TimeSpan.FromMilliseconds(8), TimeSpan.FromMilliseconds(15));
    var item = StepDisplayItem.FromStep(0, wait);
    Assert.Equal("8ms-15ms", item.Title);

    var sequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml.cs"));
    Assert.Contains("MacroDurationEstimator.EstimateSteps", sequenceCode);
    Assert.Contains("FormatDurationRange", sequenceCode);
    Assert.Contains("ResolveMacroForEstimate", sequenceCode);
    Assert.Contains("\" ~ \"", sequenceCode);
}

static void MacroDurationEstimatorIncludesNestedMacroCalls()
{
    var child = new MacroDocument(
        1,
        "child",
        [new WaitStep(TimeSpan.FromMilliseconds(120))]);
    var parent = new MacroDocument(
        1,
        "parent",
        [
            new WaitStep(TimeSpan.FromMilliseconds(30)),
            new MacroCallStep("child")
        ]);

    var range = MacroDurationEstimator.EstimateSteps(
        parent.Steps,
        reference => string.Equals(reference, "child", StringComparison.OrdinalIgnoreCase) ? child : null);

    Assert.Equal(TimeSpan.FromMilliseconds(150), range.Min);
    Assert.Equal(TimeSpan.FromMilliseconds(150), range.Max);
}

static void StudioTableShowsPlannedStartsAfterMacroCalls()
{
    var fixedWait = new WaitStep(TimeSpan.FromMilliseconds(80));
    var targets = new Dictionary<string, MacroDocument>
    {
        ["inner"] = new(1, "inner", [new WaitStep(TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(20))]),
        ["outer"] = new(1, "outer", [fixedWait, new RepeatStep(2, [new MacroCallStep("inner")])]),
        ["fixed"] = new(1, "fixed", [fixedWait]),
        ["recursive"] = new(1, "recursive", [new MacroCallStep("recursive")]),
        ["gated"] = new MacroDocument(1, "gated", [fixedWait]) with
        {
            Conditions = [new ConditionalDirective("gate", "gate", -1, -1,
                new PixelMatcher(ScreenRegion.FromRect(0, 0, 1, 1), new RgbColor(255, 255, 255), 0),
                [], ExecutionMode: ConditionExecutionMode.GateMainSequence)]
        }
    };

    var planned = StepDisplayItem.FlattenWithExecutionOrdinals(
        [new MacroCallStep("outer"), new MacroCallStep("fixed"), fixedWait],
        macroDocumentResolver: name => targets.GetValueOrDefault(name));
    Assert.Equal("0.000", planned[0].Table.Start);
    Assert.Contains("0.100–0.120 s", planned[0].Table.Parameter);
    Assert.Equal("0.100–0.120", planned[1].Table.Start);
    Assert.Equal("0.180–0.200", planned[2].Table.Start);

    foreach (var unknown in new[] { "missing", "recursive", "gated" })
    {
        var dynamic = StepDisplayItem.FlattenWithExecutionOrdinals(
            [new MacroCallStep(unknown), new MacroCallStep("fixed")],
            macroDocumentResolver: name => targets.GetValueOrDefault(name));
        Assert.Equal("0.000", dynamic[0].Table.Start);
        Assert.Equal("—", dynamic[1].Table.Start);
        Assert.Contains("0.080 s", dynamic[1].Table.Parameter);
    }
}

static void OcrDisplayTextFiltersNoiseAndCollapsesWhitespace()
{
    var formatted = OcrDisplayText.Format(new OcrRecognitionResult(
        true,
        true,
        "WindowsOcrServer",
        "0 0 继续 挑战\r\n重新  挑战 由浃 k 炜",
        null,
        [
            new OcrTextBox("0", 0, 0, 8, 8),
            new OcrTextBox("继续 挑战", 10, 0, 80, 20),
            new OcrTextBox("重新 挑战", 10, 24, 80, 20),
            new OcrTextBox("由浃", 90, 24, 20, 20)
        ]));

    Assert.Contains("继续 挑战", formatted);
    Assert.Contains("重新 挑战", formatted);
    Assert.DoesNotContain("\r", formatted);
    Assert.DoesNotContain("\n", formatted);
    Assert.DoesNotContain("  ", formatted);
}

static void StepDisplayLabelsResolveMacroCallIdsToNames()
{
    const string macroId = "b0faee5c-9bde-47ef-bcaa-ac25544e21e8";
    Func<string, string> resolveMacroName = value => value == macroId ? "2as（无前摇）" : value;

    var fromStep = typeof(StepDisplayItem).GetMethod(
        "FromStep",
        [typeof(int), typeof(MacroStep), typeof(int), typeof(IReadOnlyList<int>), typeof(Func<string, string>)]);
    var flattenSteps = typeof(StepDisplayItem).GetMethod(
        "FlattenSteps",
        [typeof(IReadOnlyList<MacroStep>), typeof(int), typeof(IReadOnlyList<int>), typeof(Func<string, string>)]);

    Assert.True(fromStep is not null);
    Assert.True(flattenSteps is not null);

    var item = (StepDisplayItem)fromStep!.Invoke(null, [0, new MacroCallStep(macroId), 0, null, resolveMacroName])!;
    Assert.Equal("调用宏: 2as（无前摇）", item.Title);

    var nested = (List<StepDisplayItem>)flattenSteps!.Invoke(null, [
        new MacroStep[] { new RepeatStep(1, [new MacroCallStep(macroId)]) },
        0,
        null,
        resolveMacroName
    ])!;
    Assert.True(nested.Any(step => step.Title == "调用宏: 2as（无前摇）"));
}

static void MacroStudioResolvesMacroCallAliasesForDisplayAndPlayback()
{
    var sequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var stepEditorCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepEditorPanel.xaml.cs"));

    Assert.Contains("MacroLibraryResolver.Resolve", sequenceCode);
    Assert.Contains("MacroLibraryResolver.Resolve", mainWindowCode);
    Assert.Contains("MacroLibraryResolver.Resolve(items, previous, group)", stepEditorCode);
    Assert.Contains("Tag = item.Id, Content = item.Name", stepEditorCode);
}

static void MacroStudioMergesConditionPanelChangesBeforePlayback()
{
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var getDocumentIndex = mainWindowCode.IndexOf("private MacroDocument GetDocumentWithPlayback()", StringComparison.Ordinal);
    var nextMethodIndex = mainWindowCode.IndexOf("private void ApplyPlaybackSettingsToEditor()", StringComparison.Ordinal);
    Assert.True(getDocumentIndex >= 0);
    Assert.True(nextMethodIndex > getDocumentIndex);

    var body = mainWindowCode[getDocumentIndex..nextMethodIndex];
    Assert.Contains("ConditionPanel.Conditions.ToList()", body);
    Assert.Contains("document with { Conditions = ConditionPanel.Conditions.ToList() }", body);
    Assert.Contains("ConditionsMatch", body);
    Assert.Contains("SequencePanelControl.SetEditorDocument(merged)", body);
}

static void RuntimeDiagnosticsReportSendInputAvailabilityFromStats()
{
    var present = RuntimeDiagnosticsSnapshot.FromInputStats(new InputSubmissionStats(
        ActionsSubmitted: 7,
        NativeInputsSubmitted: 12,
        FailedSubmissions: 0,
        LastWin32Error: 0,
        LastSubmitQpc: 1234,
        LastSubmitDurationMicroseconds: 42,
        Timing: new PlaybackTimingStats(3, -10, 250, "count=3 p50=12us p95=18us p99=20us")));
    Assert.True(present.InputBackend.Available);
    Assert.Contains("SendInput", present.InputBackend.Detail);
    Assert.Contains("actions=7", present.InputBackend.Detail);
    Assert.Contains("nativeInputs=12", present.InputBackend.Detail);
    Assert.Contains("submit=42us", present.InputBackend.Detail);
    Assert.Contains("jitter=count=3", present.InputBackend.Detail);
}

static void ConditionMonitorUsesPrecisionThreadAndPreparedThenActions()
{
    var conditionCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "ConditionMonitor.cs"));

    Assert.Contains("new Thread(() => PollLoop", conditionCode);
    // AboveNormal polling; only the 1.6.0 generation restores its Highest polling thread.
    Assert.Contains("Priority = v16 ? ThreadPriority.Highest : ThreadPriority.AboveNormal", conditionCode);
    Assert.Contains("PrecisionPlaybackContext.Enter(precision)", conditionCode);
    Assert.Contains("CompiledPlaybackPlan.Create", conditionCode);
    Assert.Contains("NativePlaybackEngine.TryRun", conditionCode);
    Assert.Contains("NativePlaybackEngineMode.Inline", conditionCode);
    Assert.Contains("SubmitPrepared", conditionCode);
    Assert.Contains("WaitForTriggeredCompletion", conditionCode);
    Assert.Contains("monitorThread.Join", conditionCode);
    Assert.DoesNotContain("Task.Run(() => PollLoop", conditionCode);
    Assert.DoesNotContain("Thread.Sleep(Math.Max(1, pollMs))", conditionCode);
}

static void PlaybackExecutorActivatesConditionMonitorsByTimeWindows()
{
    var executorCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackExecutor.cs"));

    Assert.Contains("CreateConditionTimeWindows", executorCode);
    Assert.Contains("ConditionActivationSchedule.Resolve", executorCode);
    Assert.Contains("ActivateAllMonitors", executorCode);
    Assert.Contains("WaitForTriggeredConditionActions", executorCode);
    Assert.Contains("monitor.WaitForTriggeredCompletion", executorCode);
    Assert.DoesNotContain("EstimateStepIndex(batchIndex, iterationPlan.Batches.Count, document.Steps)", executorCode);
}

static void PlaybackExecutorDefaultsConditionEndWindowToIterationEnd()
{
    var executorCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackExecutor.cs"));
    var scheduleCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "ConditionActivationSchedule.cs"));

    Assert.Contains("ConditionActivationSchedule.Resolve", executorCode);
    Assert.Contains("CreateConditionTimeWindows", executorCode);
    Assert.Contains("HasStepRange", scheduleCode);
    Assert.Contains("HasTimeRange", scheduleCode);
    Assert.Contains("MergeOverlapping", scheduleCode);
    Assert.DoesNotContain("MinTimeSpan(directive.WindowEnd, stepEnd) ?? stepEnd", executorCode);
    Assert.DoesNotContain("directive.WindowEnd is { } explicitEnd", executorCode);
}

static void LatencyProbeReportsPrecisionHistograms()
{
    var probeCode = File.ReadAllText(Path.Combine("src", "tools", "LatencyProbe", "Program.cs"));

    Assert.Contains("scheduleJitter", probeCode);
    Assert.Contains("submitDuration", probeCode);
    Assert.Contains("encodeCost", probeCode);
    Assert.Contains("conditionTrigger", probeCode);
    Assert.Contains("PreparedInputBatch.FromActions", probeCode);
    Assert.Contains("QpcPlaybackDelayStrategy", probeCode);
}

static void LatencyProbeReportsLoopOutliersAndProfiles()
{
    var probeCode = File.ReadAllText(Path.Combine("src", "tools", "LatencyProbe", "Program.cs"));

    Assert.Contains("--profile", probeCode);
    Assert.Contains("--loop-steps", probeCode);
    Assert.Contains("--loop-interval-us", probeCode);
    Assert.Contains("--cpu-scan", probeCode);
    Assert.Contains("loopEndDrift", probeCode);
    Assert.Contains("loopDurationError", probeCode);
    Assert.Contains("p99.9", probeCode);
    Assert.Contains("outliersOverTarget", probeCode);
    Assert.Contains("PrecisionMode.UltraLowJitter", probeCode);
}

static void LatencyProbeUsesPrecisionTargetThresholds()
{
    var probeCode = File.ReadAllText(Path.Combine("src", "tools", "LatencyProbe", "Program.cs"));

    Assert.Contains("PrecisionModeProfiles.ForMode(profile).TargetJitterMicroseconds", probeCode);
    Assert.Contains("--target-us", probeCode);
    Assert.Contains("targetPrecision", probeCode);
    Assert.Contains("outliersOverTarget", probeCode);
}

static void NativePlaybackProjectExposesStableCAbi()
{
    var nativeDir = Path.Combine("src", "native", "MacroHid.NativePlayback");
    var projectPath = Path.Combine(nativeDir, "MacroHid.NativePlayback.vcxproj");
    var headerPath = Path.Combine(nativeDir, "NativePlayback.h");
    var implementationPath = Path.Combine(nativeDir, "NativePlayback.cpp");

    Assert.True(File.Exists(projectPath));
    Assert.True(File.Exists(headerPath));
    Assert.True(File.Exists(implementationPath));

    var project = File.ReadAllText(projectPath);
    var header = File.ReadAllText(headerPath);
    var implementation = File.ReadAllText(implementationPath);

    Assert.Contains("<ConfigurationType>DynamicLibrary</ConfigurationType>", project);
    Assert.Contains("<Platform>x64</Platform>", project);
    Assert.Contains("MhpCreatePlan", header);
    Assert.Contains("MhpRunPlan", header);
    Assert.Contains("MhpCancel", header);
    Assert.Contains("MhpDestroyPlan", header);
    Assert.Contains("MhpGetLastErrorText", header);
    Assert.Contains("MhpBatch", header);
    Assert.Contains("MhpRunOptions", header);
    Assert.Contains("MhpRunStats", header);
    Assert.Contains("SendInput", implementation);
    Assert.Contains("CreateWaitableTimerExW", implementation);
    Assert.Contains("SetThreadAffinityMask", implementation);
    Assert.Contains("ResolveCpuSetIdForLogicalProcessor", implementation);
    Assert.Contains("SetThreadSelectedCpuSets(thread, &cpuSetId, 1)", implementation);
    Assert.DoesNotContain("SetThreadSelectedCpuSets(thread, &cpuSetIndex", implementation);
    // The realtime class only in the older engine's PrecisionScope (the 1.6.0 generation) and, in the shared scheduler, only
    // while a Max (2.1) profile is warm (ApplyProcessClass).
    Assert.Equal(1, implementation.Split("REALTIME_PRIORITY_CLASS").Length - 1);
    Assert.Contains("which used the realtime class for 极致", implementation);
    var scheduler = File.ReadAllText(Path.Combine(nativeDir, "SharedPlaybackScheduler.inl"));
    Assert.Equal(1, scheduler.Split("REALTIME_PRIORITY_CLASS").Length - 1);
    Assert.Contains("void ApplyProcessClass(bool max)", scheduler);
    Assert.Contains("MhpFlagMaxPreemption = 2", File.ReadAllText(Path.Combine(nativeDir, "NativePlayback.h")));
    Assert.Contains("THREAD_PRIORITY_TIME_CRITICAL", implementation);
    Assert.Contains("AvSetMmThreadCharacteristicsW", implementation);
    Assert.Contains("_mm_pause", implementation);
}

static void RuntimeExportsNativePlaybackTimelineAndFallbackBridge()
{
    var runtimeDir = Path.Combine("src", "shared", "MacroHid.Runtime");
    var planCode = File.ReadAllText(Path.Combine(runtimeDir, "CompiledPlaybackPlan.cs"));
    var executorCode = File.ReadAllText(Path.Combine(runtimeDir, "MacroPlaybackExecutor.cs"));
    var sinkCode = File.ReadAllText(Path.Combine(runtimeDir, "SendInputMacroSink.cs"));
    var diagnosticsCode = File.ReadAllText(Path.Combine(runtimeDir, "RuntimeDiagnostics.cs"));
    var interopPath = Path.Combine(runtimeDir, "NativePlaybackInterop.cs");
    var enginePath = Path.Combine(runtimeDir, "NativePlaybackEngine.cs");

    Assert.True(File.Exists(interopPath));
    Assert.True(File.Exists(enginePath));

    var interopCode = File.ReadAllText(interopPath);
    var engineCode = File.ReadAllText(enginePath);

    Assert.Contains("ExportNativeTimeline", planCode);
    Assert.Contains("NativePlaybackTimeline", planCode);
    Assert.Contains("MhpBatch", interopCode);
    Assert.Contains("MhpRunStats", interopCode);
    Assert.Contains("MhpCreatePlan", interopCode);
    Assert.Contains("MhpRunPlan", interopCode);
    Assert.Contains("MhpCancel", interopCode);
    Assert.Contains("NativePlaybackEngine", engineCode);
    Assert.Contains("TryRun", engineCode);
    Assert.Contains("NativeFallbackReason", sinkCode);
    Assert.Contains("BackendName", sinkCode);
    Assert.Contains("selectedCpu=", diagnosticsCode);
    Assert.Contains("nativeFallback", diagnosticsCode);
    Assert.Contains("PrecisionMode.UltraLowJitter", executorCode);
    Assert.Contains("NativePlaybackEngine.TryRun", executorCode);
    Assert.Contains("fallbackReason", executorCode);
}

static void RuntimeUsesNativeLiteForHighPerformancePrecision()
{
    var runtimeDir = Path.Combine("src", "shared", "MacroHid.Runtime");
    var engineCode = File.ReadAllText(Path.Combine(runtimeDir, "NativePlaybackEngine.cs"));
    var executorCode = File.ReadAllText(Path.Combine(runtimeDir, "MacroPlaybackExecutor.cs"));
    var nativeCode = File.ReadAllText(Path.Combine("src", "native", "MacroHid.NativePlayback", "NativePlayback.cpp"));
    var probeCode = File.ReadAllText(Path.Combine("src", "tools", "LatencyProbe", "Program.cs"));

    Assert.Contains("CanUseNativePrecision", executorCode);
    Assert.Contains("PrecisionMode.ExtremeDuringPlayback or PrecisionMode.UltraLowJitter", executorCode);
    Assert.DoesNotContain("options.Precision != PrecisionMode.UltraLowJitter", executorCode);
    Assert.Contains("ToNativePrecisionMode", engineCode);
    Assert.Contains("PrecisionMode.ExtremeDuringPlayback => 1", engineCode);
    Assert.Contains("NativePlaybackEngineMode.Inline", engineCode);
    Assert.Contains("precision == PrecisionMode.UltraLowJitter && enableCpuScan", engineCode);
    Assert.DoesNotContain("native playback is only used by UltraLowJitter", engineCode);
    Assert.Contains("profile is PrecisionMode.ExtremeDuringPlayback or PrecisionMode.UltraLowJitter", probeCode);
    Assert.Contains("options.precisionMode == MhpUltraLowJitter ? 2500 : 800", nativeCode);
    Assert.Contains("options->precisionMode == MhpUltraLowJitter", nativeCode);
}

static void RuntimeKeepsExternalConditionDirectivesOnNativeTimeline()
{
    var executorCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackExecutor.cs"));

    Assert.Contains("TryRunNativeIterationWithConditionMonitors", executorCode);
    Assert.Contains("CreateConditionMonitors(", executorCode);
    Assert.Contains("options.Precision", executorCode);
    Assert.Contains("if (!TryRunNativeIteration(", executorCode);
    Assert.Contains("nativeControl", executorCode);
    Assert.Contains("CompleteAllMonitorsAfterCurrentEvaluation(monitors)", executorCode);
    Assert.Contains("WaitForTriggeredConditionActions(monitors, iterationToken)", executorCode);
    Assert.Contains("RequestStopIteration", executorCode);
    Assert.Contains("out bool stopIterationRequested", executorCode);
    Assert.DoesNotContain("condition ranges require managed step activation", executorCode);
    var prepare = executorCode[executorCode.IndexOf("private NativePlaybackPreparedPlan? TryCreateNativePreparedPlan", StringComparison.Ordinal)..];
    prepare = prepare[..prepare.IndexOf("\n    private ", 1, StringComparison.Ordinal)];
    Assert.DoesNotContain("document.EffectiveConditions.Count == 0", prepare);
    Assert.Contains("inline PixelWhen requires managed step activation", executorCode);
    Assert.Contains("ContainsPixelWhen(document.Steps)", executorCode);
}

static void LatencyProbeExposesNativeBackendAndOutlierTracing()
{
    var probeCode = File.ReadAllText(Path.Combine("src", "tools", "LatencyProbe", "Program.cs"));

    Assert.Contains("--backend", probeCode);
    Assert.Contains("auto|managed|native", probeCode);
    Assert.Contains("--trace-outliers", probeCode);
    Assert.Contains("--outlier-threshold-us", probeCode);
    Assert.Contains("--warm-native", probeCode);
    Assert.Contains("--affinity-mask", probeCode);
    Assert.Contains("ProcessorAffinity", probeCode);
    Assert.Contains("nativeRunOverhead", probeCode);
    Assert.Contains("nativePlanCreate", probeCode);
    Assert.Contains("nativeSubmitDuration", probeCode);
    Assert.Contains("nativeBatchLate", probeCode);
    Assert.Contains("nativeLoopEndLate", probeCode);
    Assert.Contains("cpuMigrationCount", probeCode);
    Assert.Contains("selectedCpu=", probeCode);
    Assert.Contains("waitPathBreakdown", probeCode);
    Assert.Contains("TraceOutlierCsv", probeCode);
    Assert.Contains("NativePlaybackEngine.TryRun", probeCode);
}

static void NativePlaybackExportsPerOutlierTraceEvents()
{
    var nativeDir = Path.Combine("src", "native", "MacroHid.NativePlayback");
    var header = File.ReadAllText(Path.Combine(nativeDir, "NativePlayback.h"));
    var implementation = File.ReadAllText(Path.Combine(nativeDir, "NativePlayback.cpp"));
    var interop = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackInterop.cs"));
    var engine = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackEngine.cs"));
    var probe = File.ReadAllText(Path.Combine("src", "tools", "LatencyProbe", "Program.cs"));

    Assert.Contains("MhpOutlierEvent", header);
    Assert.Contains("outlierEvents", header);
    Assert.Contains("outlierEventCapacity", header);
    Assert.Contains("outlierEventsWritten", header);
    Assert.Contains("RecordOutlierEvent", implementation);
    Assert.Contains("NativeOutlierEvent", interop);
    Assert.Contains("OutlierEvents", engine);
    Assert.Contains("TraceNativeEventsIfNeeded", probe);
    Assert.Contains("native-loop-batch", probe);
    Assert.Contains("loopEnd=", probe);
}

static void NativePlaybackUsesDelayedRescueFastLaneForDenseUltraTimelines()
{
    var implementation = File.ReadAllText(Path.Combine("src", "native", "MacroHid.NativePlayback", "NativePlayback.cpp"));

    Assert.Contains("constexpr int StandbyWorkerCount = 2", implementation);
    Assert.Contains("constexpr int CoreScanSamplesPerCore = 128", implementation);
    Assert.Contains("ShouldUseSingleOwnerFastLane", implementation);
    Assert.Contains("HelperRescueDelayTicks", implementation);
    Assert.Contains("frequency * 2 / 1000000", implementation);
    Assert.Contains("SelectHelperCoreMasks", implementation);
    Assert.Contains("std::vector<std::thread> redundantThreads", implementation);
    Assert.Contains("helperRescueDelayTicks", implementation);
    Assert.Contains("ScanEligibleCores", implementation);
    Assert.Contains("SelectLowestJitterCores", implementation);
    Assert.Contains("const auto selectedCores = SelectLowestJitterCoresV1_6(StandbyWorkerCount, true)", implementation);
    Assert.DoesNotContain("SelectLowestJitterCoreExcluding", implementation);
    Assert.Contains("targetTick = helper ? state.dueTick + state.helperRescueDelayTicks : state.dueTick", implementation);
    Assert.Contains("activeWorkerCount", implementation);
    Assert.Contains("const bool singleOwnerFastLane = ShouldUseSingleOwnerFastLane", implementation);
    Assert.Contains("const int activeWorkerCount = StandbyWorkerCount", implementation);
    Assert.Contains("for (int i = 0; i < context.activeWorkerCount; i++)", implementation);
}

static void NativePlaybackScoresAllEligibleCoresInsteadOfHardSkippingCpuRanges()
{
    var implementation = File.ReadAllText(Path.Combine("src", "native", "MacroHid.NativePlayback", "NativePlayback.cpp"));

    Assert.Contains("score", implementation);
    Assert.Contains("p99LateUs", implementation);
    Assert.Contains("p999LateUs", implementation);
    Assert.Contains("CoreChoiceBetter", implementation);
    Assert.DoesNotContain("noisyCoreSkipCount", implementation);
}

static void NativePlaybackAvoidsBlindCpuPinningAndReportsStartupCosts()
{
    var nativeDir = Path.Combine("src", "native", "MacroHid.NativePlayback");
    var header = File.ReadAllText(Path.Combine(nativeDir, "NativePlayback.h"));
    var implementation = File.ReadAllText(Path.Combine(nativeDir, "NativePlayback.cpp"));
    var interop = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackInterop.cs"));
    var engine = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackEngine.cs"));
    var sink = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "SendInputMacroSink.cs"));

    Assert.Contains("loopStepCount", header);
    Assert.Contains("maxLoopEndLateUs", header);
    Assert.Contains("cacheMeasuredWithJitter", implementation);
    Assert.Contains("cachedProcessMask == processMask", implementation);
    Assert.Contains("(!enableCpuScan || cacheMeasuredWithJitter || PlaybackIsActive())", implementation);
    Assert.Contains("const bool shouldPinToCore = options.enableCpuScan != 0 && CpuScanCacheReady()", implementation);
    Assert.Contains("if (shouldPinToCore && selectedCore.mask != 0)", implementation);
    Assert.Contains("const bool shouldPinStandbyWorkers = options != nullptr && options->enableCpuScan != 0", implementation);
    Assert.Contains("if (!shouldPinStandbyWorkers)", implementation);
    Assert.Contains("GetSystemCpuSetInformation", implementation);
    Assert.Contains("SYSTEM_CPU_SET_INFORMATION", implementation);
    Assert.Contains("ResolveCpuSetIdForLogicalProcessor", implementation);
    Assert.Contains("SetThreadSelectedCpuSets(thread, &cpuSetId, 1)", implementation);
    Assert.DoesNotContain("SetThreadSelectedCpuSets(thread, &cpuSetIndex", implementation);
    Assert.Contains("BeginPowerThrottlingScope", implementation);
    Assert.Contains("SetProcessInformation", implementation);
    Assert.Contains("ProcessPowerThrottlingIgnoreTimerResolution", implementation);
    Assert.Contains("SetProcessPriorityBoost", implementation);
    Assert.Contains("SetThreadPriorityBoost", implementation);
    Assert.Contains("RedundantWaitState", implementation);
    Assert.Contains("RunRedundantWaiter", implementation);
    Assert.Contains("ShouldUseRedundantWaiter", implementation);
    Assert.Contains("std::thread", implementation);
    Assert.Contains("cpuSetAppliedCount", header);
    Assert.Contains("LoopStepCount", interop);
    Assert.Contains("MaxLoopEndLateUs", interop);
    Assert.Contains("CpuSetAppliedCount", interop);
    Assert.Contains("NativePlanCreateMicroseconds", engine);
    Assert.Contains("NativeStartupMicroseconds", engine);
    Assert.Contains("CpuSetAppliedCount", engine);
    Assert.Contains("NativePlanCreateMicroseconds", sink);
    Assert.Contains("CpuSetAppliedCount", sink);
    Assert.Contains("cpuSetApplied=", File.ReadAllText(Path.Combine("src", "tools", "LatencyProbe", "Program.cs")));
}

static void NativePlaybackReportsAppliedSchedulerPriorityState()
{
    var nativeDir = Path.Combine("src", "native", "MacroHid.NativePlayback");
    var header = File.ReadAllText(Path.Combine(nativeDir, "NativePlayback.h"));
    var implementation = File.ReadAllText(Path.Combine(nativeDir, "NativePlayback.cpp"));
    var interop = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackInterop.cs"));
    var engine = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackEngine.cs"));
    var sink = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "SendInputMacroSink.cs"));
    var diagnostics = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "RuntimeDiagnostics.cs"));
    var probe = File.ReadAllText(Path.Combine("src", "tools", "LatencyProbe", "Program.cs"));

    Assert.Contains("processPriorityApplied", header);
    Assert.Contains("threadPriorityApplied", header);
    Assert.Contains("mmcssApplied", header);
    Assert.Contains("processPriorityBoostDisabled", header);
    Assert.Contains("threadPriorityBoostDisabled", header);
    Assert.Contains("workerPriorityAppliedCount", header);
    Assert.Contains("workerMmcssAppliedCount", header);
    Assert.Contains("workerPriorityBoostDisabledCount", header);
    Assert.Contains("stats.processPriorityApplied++", implementation);
    Assert.Contains("stats.threadPriorityApplied++", implementation);
    Assert.Contains("stats.mmcssApplied++", implementation);
    Assert.Contains("workerPriorityAppliedCount.fetch_add", implementation);
    Assert.Contains("ProcessPriorityApplied", interop);
    Assert.Contains("WorkerPriorityAppliedCount", interop);
    Assert.Contains("ProcessPriorityApplied", engine);
    Assert.Contains("PriorityState", engine);
    Assert.Contains("ProcessPriorityApplied", sink);
    Assert.Contains("PriorityState", diagnostics);
    Assert.Contains("priorityState=", probe);
}

static void NativePlaybackExposesStandbyEngineAbiAndOrderingGates()
{
    var nativeDir = Path.Combine("src", "native", "MacroHid.NativePlayback");
    var header = File.ReadAllText(Path.Combine(nativeDir, "NativePlayback.h"));
    var implementation = File.ReadAllText(Path.Combine(nativeDir, "NativePlayback.cpp"));
    var interop = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackInterop.cs"));

    Assert.Contains("MhpWarmEngine", header);
    Assert.Contains("MhpShutdownEngine", header);
    Assert.Contains("nativeEngineMode", header);
    Assert.Contains("standbyUsed", header);
    Assert.Contains("primaryWorkerWins", header);
    Assert.Contains("helperWorkerWins", header);
    Assert.Contains("engineWakeCostUs", header);
    Assert.Contains("MhpWarmEngine", interop);
    Assert.Contains("MhpShutdownEngine", interop);
    Assert.Contains("NativeEngineMode", interop);
    Assert.Contains("StandbyUsed", interop);
    Assert.Contains("PrimaryWorkerWins", interop);
    Assert.Contains("HelperWorkerWins", interop);
    Assert.Contains("EngineWakeCostUs", interop);
    Assert.Contains("StandbyEngine", implementation);
    Assert.Contains("standbyStartEvent", implementation);
    Assert.Contains("batchDoneGates", implementation);
    Assert.Contains("InterlockedCompareExchange", implementation);
    Assert.Contains("WaitForMultipleObjects", implementation);
    Assert.Contains("timelineStartTick", implementation);
    Assert.Contains("context.timelineStartTick.store(workerStart", implementation);
}

static void RuntimeUsesWarmedStandbyNativeEngineByDefaultAndKeepsInlineFallback()
{
    var engine = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackEngine.cs"));
    var warmup = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackWarmup.cs"));
    var sink = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "SendInputMacroSink.cs"));
    var diagnostics = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "RuntimeDiagnostics.cs"));

    Assert.Contains("NativePlaybackEngineMode", engine);
    Assert.Contains("Standby", engine);
    Assert.Contains("Inline", engine);
    Assert.DoesNotContain("prefersInlineForDenseUltra", engine);
    // Engine order: standby first with inline as fallback; Inline requests inline only. Arrays are static, not per run.
    Assert.Contains("StandbyThenInline = [NativeEngineMode.Standby, NativeEngineMode.Inline]", engine);
    Assert.DoesNotContain("[NativeEngineMode.Inline, NativeEngineMode.Standby]", engine);
    Assert.Contains("InlineOnly = [NativeEngineMode.Inline]", engine);
    Assert.Contains("effectiveEngineMode == NativePlaybackEngineMode.Inline ? InlineOnly : StandbyThenInline", engine);
    Assert.Contains("enableCpuScan: NativePlaybackWarmup.CpuScanReady", File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackExecutor.cs")));
    Assert.Contains("MhpPrepareEngine", warmup);
    Assert.Contains("MhpShutdownEngine", warmup);
    Assert.Contains("standby unavailable", engine);
    Assert.Contains("native-standby", engine);
    Assert.Contains("native-inline", engine);
    Assert.Contains("StandbyUsed", engine);
    Assert.Contains("PrimaryWorkerWins", sink);
    Assert.Contains("HelperWorkerWins", sink);
    Assert.Contains("EngineWakeCostMicroseconds", sink);
    Assert.Contains("standbyUsed", diagnostics);
    Assert.Contains("workerWins", diagnostics);
    Assert.Contains("engineWake", diagnostics);
}

static void LatencyProbeExposesNativeEngineModeSelection()
{
    var probeCode = File.ReadAllText(Path.Combine("src", "tools", "LatencyProbe", "Program.cs"));

    Assert.Contains("--native-engine", probeCode);
    Assert.Contains("auto|standby|inline", probeCode);
    Assert.Contains("ParseNativeEngineMode", probeCode);
    Assert.Contains("NativePlaybackEngineMode.Standby", probeCode);
    Assert.Contains("NativePlaybackEngineMode.Inline", probeCode);
    Assert.Contains("standbyUsed", probeCode);
    Assert.Contains("workerWins", probeCode);
    Assert.Contains("engineWake", probeCode);
}

static void MacroStudioWarmsNativePlaybackBeforeFirstTrigger()
{
    var warmupPath = Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackWarmup.cs");
    var appCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "App.xaml.cs"));

    Assert.True(File.Exists(warmupPath));
    var warmupCode = File.ReadAllText(warmupPath);

    Assert.Contains("NativePlaybackWarmup", warmupCode);
    Assert.Contains("CpuScanReady", warmupCode);
    Assert.Contains("MhpPrepareEngine", warmupCode);
    Assert.Contains("TryWarmUp(false)", warmupCode);
    Assert.Contains("Prepare(true,", warmupCode);
    Assert.Contains("QueueWarmUpForPrecision", warmupCode);
    Assert.Contains("RuntimePrecisionSettingsStore.Load", appCode);
    Assert.Contains("PlaybackEngineHost.Activate(runtimePrecision)", appCode);
    Assert.Contains("QueueWarmUpForPrecision", EngineHostSource());
    Assert.DoesNotContain("NativePlaybackWarmup.CpuScanReady", File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackEngine.cs")));
    Assert.DoesNotContain("Task.Run(NativePlaybackWarmup.TryWarmUp)", appCode);
}

static void PlaybackControllerUsesSuppliedExecutionOptions()
{
    var controller = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackController.cs"));
    var mainWindow = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("PlaybackExecutionOptions executionOptions", controller);
    Assert.Contains("this.executionOptions = executionOptions", controller);
    Assert.Contains("RunAndResetAsync(currentExecutor, currentDocument, options", controller);
    Assert.DoesNotContain("document.Playback.Precision)", controller);
    Assert.Contains("var options = CreatePlaybackOptions(document)", mainWindow);
    Assert.Contains("new(document, prepared, options)", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.Scheduling.cs")));
}

static void RunNowPlaysLoopModesOnceAndEscCanStopIt()
{
    var loop = new PlaybackExecutionOptions(PlaybackMode.ToggleLoop, 0, PixelEvaluationMode.Live, NoWait: false)
        .ForImmediateRun();
    Assert.Equal(PlaybackMode.FixedCount, loop.Mode);
    Assert.Equal(1, loop.Count);

    var hold = new PlaybackExecutionOptions(PlaybackMode.HoldLoop, 4, PixelEvaluationMode.Live, NoWait: false)
        .ForImmediateRun();
    Assert.Equal(PlaybackMode.FixedCount, hold.Mode);
    Assert.Equal(1, hold.Count);

    var counted = new PlaybackExecutionOptions(PlaybackMode.FixedCount, 3, PixelEvaluationMode.Live, NoWait: false)
        .ForImmediateRun();
    Assert.Equal(PlaybackMode.FixedCount, counted.Mode);
    Assert.Equal(3, counted.Count);

    var mainWindow = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    Assert.Contains("options.ForImmediateRun()", mainWindow);
    Assert.Contains("CoreHotkeys.EmergencyStopId", mainWindow);
    Assert.Contains("HidKey.Escape", mainWindow);
    Assert.Contains("MouseCursorUnclip", File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "SendInputMacroSink.cs")));
    Assert.Contains("GetClipCursor", File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MouseCursorUnclip.cs")));
    Assert.Contains("GetClipCursor", File.ReadAllText(Path.Combine("src", "native", "MacroHid.NativePlayback", "NativePlayback.cpp")));
    Assert.Contains("SubmitPlaybackInput", File.ReadAllText(Path.Combine("src", "native", "MacroHid.NativePlayback", "NativePlayback.cpp")));
    Assert.Contains("next is MouseMoveInputAction", File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "CompiledPlaybackPlan.cs")));
    Assert.Contains("RunNowOnceHint", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx")));
    Assert.Contains("RunNowOnceHint", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-TW.resx")));
}

static void NativeWarmupKeepsTheFirstTriggerFast()
{
    var nativeCode = File.ReadAllText(Path.Combine("src", "native", "MacroHid.NativePlayback", "NativePlayback.cpp"));
    var warmupCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackWarmup.cs"));
    var precisionScript = File.ReadAllText(Path.Combine("scripts", "Measure-PrecisionProfiles.ps1"));
    var precisionDoc = File.ReadAllText(Path.Combine("docs", "precision.md"));

    Assert.Contains("constexpr int StandbyWorkerCount = 2;", nativeCode);
    Assert.DoesNotContain("constexpr int StandbyWorkerCount = 4;", nativeCode);
    Assert.Contains("public static void TryWarmUp()", warmupCode);
    Assert.Contains("TryWarmUp(false)", warmupCode);
    Assert.Contains("TryWarmUpForAffinityMask", warmupCode);
    Assert.Contains("Prepare(true,", warmupCode);
    Assert.Contains("AutoTuneAffinity", precisionScript);
    Assert.Contains("Tune-LatencyAffinity.ps1", precisionScript);
    Assert.Contains("$tuneParameters = @", precisionScript);
    Assert.Contains("& $tuneScript @tuneParameters", precisionScript);
    Assert.Contains("*>&1", precisionScript);
    Assert.Contains("Auto-tuned affinity mask", precisionScript);
    Assert.Contains("-AutoTuneAffinity", precisionDoc);
}

static void RuntimePrecreatesNativePlaybackPlansOffTriggerHotPath()
{
    var runtimeDir = Path.Combine("src", "shared", "MacroHid.Runtime");
    var preparedPath = Path.Combine(runtimeDir, "NativePlaybackPreparedPlan.cs");
    var engine = File.ReadAllText(Path.Combine(runtimeDir, "NativePlaybackEngine.cs"));
    var executor = File.ReadAllText(Path.Combine(runtimeDir, "MacroPlaybackExecutor.cs"));
    var probe = File.ReadAllText(Path.Combine("src", "tools", "LatencyProbe", "Program.cs"));
    var mainWindow = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.True(File.Exists(preparedPath));
    var prepared = File.ReadAllText(preparedPath);

    Assert.Contains("sealed class NativePlaybackPreparedPlan", prepared);
    Assert.Contains("IDisposable", prepared);
    Assert.Contains("MhpCreatePlan", prepared);
    Assert.Contains("MhpDestroyPlan", prepared);
    Assert.Contains("TryCreatePreparedPlan", engine);
    Assert.Contains("TryRunPrepared", engine);
    Assert.Contains("bool includePlanCreateInStartup = false", engine);
    Assert.Contains("cachedNativePlan", executor);
    Assert.Contains("localPreparedPlan?.Dispose()", executor);
    Assert.Contains("TryRunNativeIteration", executor);
    Assert.Contains("NativePlaybackPreparedPlan?", executor);
    Assert.Contains("public void Prepare", executor);
    Assert.Contains("cachedNativePlan", executor);
    Assert.Contains("executor.Prepare(document", EngineHostSource());
    Assert.Contains("--precreate-native-plan", probe);
    Assert.Contains("TryCreatePreparedPlan", probe);
    Assert.Contains("TryRunPrepared", probe);
}

static void RuntimeAppliesConfiguredUltraAffinityMask()
{
    var controller = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackController.cs"));
    var executor = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "MacroPlaybackExecutor.cs"));
    var affinityScopePath = Path.Combine("src", "shared", "MacroHid.Runtime", "ProcessAffinityScope.cs");
    var warmup = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "NativePlaybackWarmup.cs"));
    var coreModel = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Core", "MacroModel.cs"));

    Assert.True(File.Exists(affinityScopePath));
    var affinityScope = File.ReadAllText(affinityScopePath);

    Assert.Contains("string AffinityMask", coreModel);
    Assert.Contains("PlaybackAffinityMask", coreModel);
    Assert.Contains("string AffinityMask", controller);
    Assert.Contains("runtimePrecisionSettings.AffinityMask", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs")));
    // Only the 1.6.0 generation applies the process core mask around a run and its masked warm-up, as 1.6.0 did.
    Assert.Contains("v16 ? ProcessAffinityScope.TryEnter(options.AffinityMask) : null", executor);
    Assert.Equal(1, executor.Split("ProcessAffinityScope.TryEnter").Length - 1);
    Assert.Equal(1, warmup.Split("ProcessAffinityScope.TryEnter").Length - 1);
    Assert.True(warmup.IndexOf("ProcessAffinityScope.TryEnter", StringComparison.Ordinal)
        > warmup.IndexOf("private static bool PrepareV1_6(", StringComparison.Ordinal));
    Assert.Contains("MhpPrepareEngine(ref options, mask", warmup);
    Assert.Contains("PlaybackAffinityMask.TryParse", affinityScope);
    Assert.Contains("ProcessorAffinity", affinityScope);
    Assert.Contains("previousAffinity", affinityScope);
    Assert.Contains("QueueWarmUpForAffinityMask", warmup);
    Assert.Contains("TryWarmUpForAffinityMask", warmup);
}

static void LatencyEtwTraceScriptCapturesDpcIsrContext()
{
    var scriptPath = Path.Combine("scripts", "Trace-LatencyOutliers.ps1");
    Assert.True(File.Exists(scriptPath));

    var script = File.ReadAllText(scriptPath);
    var precisionDoc = File.ReadAllText(Path.Combine("docs", "precision.md"));

    Assert.Contains("wpr.exe", script);
    Assert.Contains("-start", script);
    Assert.Contains("CPU", script);
    Assert.Contains("DPC", script);
    Assert.Contains("ISR", script);
    Assert.Contains("LatencyProbe.exe", script);
    Assert.Contains("--trace-outliers", script);
    Assert.Contains(".etl", script);
    Assert.Contains("wpr.exe -stop", script);
    Assert.Contains("Assert-LastExitCode", script);
    Assert.Contains("$LASTEXITCODE", script);
    Assert.Contains("administrator", script);
    Assert.Contains("Trace-LatencyOutliers.ps1", precisionDoc);
    Assert.Contains("Windows Performance Analyzer", precisionDoc);
}

static void LatencyAffinityTunerScansCpuMasksWithoutAdmin()
{
    var scriptPath = Path.Combine("scripts", "Tune-LatencyAffinity.ps1");
    Assert.True(File.Exists(scriptPath));

    var script = File.ReadAllText(scriptPath);
    var precisionDoc = File.ReadAllText(Path.Combine("docs", "precision.md"));

    Assert.Contains("LatencyProbe.exe", script);
    Assert.Contains("--affinity-mask", script);
    Assert.Contains("--precreate-native-plan", script);
    Assert.Contains("--trace-outliers", script);
    Assert.Contains("Score", script);
    Assert.Contains("outliersOverTarget", script);
    Assert.Contains("nativeBatchLate", script);
    Assert.Contains("recommended affinity mask", script);
    Assert.Contains("Export-Csv", script);
    Assert.DoesNotContain("wpr.exe", script);
    Assert.Contains("Tune-LatencyAffinity.ps1", precisionDoc);
}

static void LatencyAffinityTunerConfirmsMasksAcrossMultiplePasses()
{
    var tuner = File.ReadAllText(Path.Combine("scripts", "Tune-LatencyAffinity.ps1"));
    var precisionScript = File.ReadAllText(Path.Combine("scripts", "Measure-PrecisionProfiles.ps1"));
    var precisionDoc = File.ReadAllText(Path.Combine("docs", "precision.md"));

    Assert.Contains("[int]$Passes", tuner);
    Assert.Contains("for ($pass = 1", tuner);
    Assert.Contains("WorstNativeBatchMaxUs", tuner);
    Assert.Contains("TotalNativeBatchOutliers", tuner);
    Assert.Contains("WorstNativeLoopEndMaxUs", tuner);
    Assert.Contains("TotalNativeLoopEndOutliers", tuner);
    Assert.Contains("Passes = $TunePasses", precisionScript);
    Assert.Contains("[int]$TunePasses", precisionScript);
    Assert.Contains("-TunePasses", precisionDoc);
}

static void LatencyAffinityTunerIncludesEdgeDropMaskVariants()
{
    var tuner = File.ReadAllText(Path.Combine("scripts", "Tune-LatencyAffinity.ps1"));
    var precisionDoc = File.ReadAllText(Path.Combine("docs", "precision.md"));

    Assert.Contains("Add-AffinityMaskCandidate", tuner);
    Assert.Contains("$candidateSet", tuner);
    Assert.Contains("$dropFirstMask", tuner);
    Assert.Contains("$dropLastMask", tuner);
    Assert.Contains("edge-drop", precisionDoc);
}

static void PrecisionProfileBenchmarkScriptValidatesAllTargetTiers()
{
    var scriptPath = Path.Combine("scripts", "Measure-PrecisionProfiles.ps1");
    Assert.True(File.Exists(scriptPath));

    var script = File.ReadAllText(scriptPath);
    var precisionDoc = File.ReadAllText(Path.Combine("docs", "precision.md"));

    Assert.Contains("LatencyProbe.exe", script);
    Assert.Contains("Basic", script);
    Assert.Contains("HighPerformance", script);
    Assert.Contains("Extreme", script);
    Assert.Contains("TargetUs = 500", script);
    Assert.Contains("TargetUs = 250", script);
    Assert.Contains("TargetUs = 100", script);
    Assert.Contains("NativeTier = \"native-lite\"", script);
    Assert.Contains("NativeTier = \"native-ultra\"", script);
    Assert.Contains("MetricName = \"nativeBatchLate\"", script);
    Assert.Contains("EffectiveBackend", script);
    Assert.Contains("--backend", script);
    Assert.Contains("--profile", script);
    Assert.Contains("--native-engine", script);
    Assert.Contains("--warm-native", script);
    Assert.Contains("--precreate-native-plan", script);
    Assert.Contains("--affinity-mask", script);
    Assert.Contains("Export-Csv", script);
    Assert.Contains("precision-profiles", script);
    Assert.Contains("precision report", script);
    Assert.Contains("OutliersOverTarget", script);
    Assert.Contains("FailOnTargetMiss", script);
    Assert.Contains("AllProfilesPassed", script);
    Assert.Contains("exit 2", script);
    Assert.Contains("Measure-PrecisionProfiles.ps1", precisionDoc);
    Assert.Contains("-FailOnTargetMiss", precisionDoc);
}

static void BuildScriptsPackageNativePlaybackEngine()
{
    var localRun = File.ReadAllText(Path.Combine("scripts", "Build-LocalRun.ps1"));
    var installer = File.ReadAllText(Path.Combine("scripts", "Build-Installer.ps1"));
    var workflow = File.ReadAllText(Path.Combine(".github", "workflows", "ci.yml"));
    var iss = File.ReadAllText(Path.Combine("installer", "MacroHID.iss"));

    Assert.Contains("Build-Installer.ps1", localRun);
    Assert.Contains("Build-NativePlayback.ps1", installer);
    Assert.Contains("Publish-Checked", installer);
    Assert.Contains("$localStudio $true", installer);
    Assert.Contains("(Join-Path $localStudio \"ocr\") $true", installer);
    Assert.Contains("Start Item", installer);
    Assert.Contains("$desktopShortcut -TargetPath $localExe", installer);
    Assert.Contains("Confirm-StopBuildProcesses", installer);
    Assert.Contains("Build-Installer.ps1", localRun);
    Assert.Contains("Publish-StagedOutputs", installer);
    Assert.True(File.Exists("打包.cmd"));
    Assert.Contains("MacroHid.NativePlayback.dll", installer);
    Assert.Contains("MacroHid.NativePlayback.vcxproj", workflow);
    Assert.Contains("setup-msbuild", workflow);
    Assert.Contains("MacroHid.NativePlayback.dll", iss);
}

static void InstallerPreservesUserDataUnlessExplicitlyConfirmed()
{
    var iss = File.ReadAllText(Path.Combine("installer", "MacroHID.iss"));
    var installerDoc = File.ReadAllText(Path.Combine("docs", "installer.md"));

    Assert.Contains("CurUninstallStepChanged", iss);
    Assert.Contains("DeleteUserDataPrompt", iss);
    Assert.Contains("DeleteUserDataFinalWarning", iss);
    Assert.Contains("MB_DEFBUTTON2", iss);
    Assert.Contains("IDNO", iss);
    Assert.Contains("ExpandConstant('{userappdata}\\MacroHID-UI')", iss);
    Assert.DoesNotContain("ExpandConstant('{userappdata}\\MacroHID')", iss);
    Assert.DoesNotContain("ExpandConstant('{userappdata}\\MacroHID\\MacroLibrary')", iss);
    Assert.Contains("DelTree(UserDataPath, True, True, True)", iss);
    Assert.Contains("DisableDirPage=no", iss);
    Assert.Contains("AlwaysShowDirOnReadyPage=yes", iss);
    Assert.DoesNotContain("[UninstallDelete]", iss);
    Assert.Contains("卸载时默认保留该目录", installerDoc);
    Assert.Contains("Silent uninstall always preserves user data", installerDoc);
}

static void RazerSampleXmlSeparatesDirectImportMacrosFromModuleReferences()
{
    var directFiles = new[]
    {
        Path.Combine("samples", "razer-synapse-precision-eq-1ms.xml"),
        Path.Combine("samples", "razer-synapse-precision-f13f14-1ms.xml"),
        Path.Combine("samples", "razer-synapse-nested-main.xml")
    };

    foreach (var file in directFiles)
    {
        var xml = File.ReadAllText(file);
        Assert.DoesNotContain("<Type>7</Type>", xml);
        Assert.DoesNotContain("<guid>", xml);

        var import = MacroConversionService.ImportToMcrx(new MacroImportRequest(xml, Path.GetFileName(file)));
        Assert.Equal(MacroConversionFormat.RazerSynapseXml, import.SourceFormat);
        Assert.True(import.Document.Steps.Count > 0);
    }

    var referenceFile = Path.Combine("samples", "macrohid-razer-module-reference-main.xml");
    var referenceXml = File.ReadAllText(referenceFile);
    Assert.Contains("<Type>7</Type>", referenceXml);
    Assert.Contains("<guid>6c2a00ef-5cf8-4e78-bcb9-0f7f3fdcb106</guid>", referenceXml);
    Assert.Contains("converter-only", referenceXml);
}

static void HardwareEventProbeCapturesRawInputStartupAndCadenceMetrics()
{
    var solution = File.ReadAllText("MacroHID.sln");
    var projectPath = Path.Combine("src", "tools", "HardwareEventProbe", "HardwareEventProbe.csproj");
    var programPath = Path.Combine("src", "tools", "HardwareEventProbe", "Program.cs");
    var localRun = File.ReadAllText(Path.Combine("scripts", "Build-LocalRun.ps1"));

    Assert.Contains("HardwareEventProbe", solution);
    Assert.True(File.Exists(projectPath));
    Assert.True(File.Exists(programPath));

    var project = File.ReadAllText(projectPath);
    Assert.Contains("net8.0-windows", project);
    Assert.Contains("<UseWindowsForms>true</UseWindowsForms>", project);

    var program = File.ReadAllText(programPath);
    Assert.Contains("RegisterRawInputDevices", program);
    Assert.Contains("GetRawInputData", program);
    Assert.Contains("QueryPerformanceCounter", program);
    Assert.Contains("WM_INPUT", program);
    Assert.Contains("RI_MOUSE_BUTTON_4_DOWN", program);
    Assert.Contains("RI_MOUSE_BUTTON_5_DOWN", program);
    Assert.Contains("StartupLatency", program);
    Assert.Contains("captureComplete", program);
    Assert.Contains("captureCompleteness", program);
    Assert.Contains("cumulativeDriftAbs skipped", program);
    Assert.Contains("loopLocalDriftAbs", program);
    Assert.Contains("loopEndLocalDriftAbs", program);
    Assert.Contains("StartCaptureTimeout", program);
    Assert.Contains("captureTimeoutStarted", program);
    Assert.Contains("ShowReport", program);
    Assert.Contains("ReportTextBox", program);
    Assert.Contains("--exit-after-report", program);
    Assert.Contains("ExitAfterReport", program);
    Assert.Contains("--analysis-skip-events", program);
    Assert.Contains("AnalysisSkipEvents", program);
    Assert.Contains("analysisSkipEvents", program);
    Assert.Contains("metricEvents", program);
    Assert.Contains("actualIntervalUs", program);
    Assert.Contains("actualIntervalMin", program);
    Assert.Contains("actualIntervalMax", program);
    Assert.Contains("actualIntervalRange", program);
    Assert.Contains("intervalErrorMin", program);
    Assert.Contains("intervalErrorMax", program);
    Assert.Contains("over2msCount", program);
    Assert.Contains("over5msCount", program);
    Assert.Contains("FormatRangeStats", program);
    Assert.Contains("UseRazerF13F14DefaultWhenNoArguments", program);
    Assert.Contains("RazerF13F14Default", program);
    Assert.Contains("analysisSkipEvents = 10", program);
    Assert.Contains("Razer E/Q sample", program);
    Assert.Contains("--expected-events 50000 --loop-steps 10 --interval-us 1000 --filter-vk E,Q", program);
    Assert.Contains("Default double-click preset", program);
    Assert.Contains("--expected-events", program);
    Assert.Contains("--loop-steps", program);
    Assert.Contains("--interval-us", program);
    Assert.Contains("--filter-vk", program);
    Assert.Contains("--csv", program);
    Assert.Contains("droppedOrExtraEvents", program);

    Assert.Contains("Build-Installer.ps1", localRun);
}

static void EmbeddedConverterImportsMacroConverterFormats()
{
    const string qmacro = """
    MoveTo 640, 360
    LeftClick 1
    Delay 250
    KeyPress "F1", 1
    SayString "MacroConverter"
    """;
    const string lua = """
    macro.begin("Lua")
    macro.move(10, 20)
    macro.click("right", 1)
    macro.wait(15)
    macro.key("Escape", 1)
    macro.text("hello")
    macro.finish()
    """;
    const string xmouse = """
    <XMouseProfile name="XMouse Demo">
      <Button name="Button4">
        <Action type="simulated-keystrokes" keys="{CTRL}C{WAITMS:200}{LMB}" />
      </Button>
    </XMouseProfile>
    """;
    const string macroXml = """
    <MacroConverterMacro version="1" name="XML Demo">
      <Nodes>
        <Node id="start" type="start" label="Start" x="0" y="120" />
        <Node id="move" type="mouse.move" label="Move" x="160" y="120"><Data x="320" y="240" durationMs="120" /></Node>
        <Node id="click" type="mouse.click" label="Click" x="320" y="120"><Data button="left" count="1" /></Node>
        <Node id="end" type="end" label="End" x="480" y="120" />
      </Nodes>
      <Edges>
        <Edge id="e-start-move" source="start" target="move" kind="default" />
        <Edge id="e-move-click" source="move" target="click" kind="default" />
        <Edge id="e-click-end" source="click" target="end" kind="default" />
      </Edges>
    </MacroConverterMacro>
    """;
    const string razer = """
    <Macro>
      <Name>Razer Demo</Name>
      <MacroEvents>
        <MacroEvent><Type>6</Type><Number>2</Number><LoopEvent><State>0</State></LoopEvent></MacroEvent>
        <MacroEvent><Type>2</Type><MouseEvent><MouseButton>0</MouseButton><State>0</State></MouseEvent></MacroEvent>
        <MacroEvent><Type>0</Type><Number>0.010</Number></MacroEvent>
        <MacroEvent><Type>2</Type><MouseEvent><MouseButton>0</MouseButton><State>1</State></MouseEvent></MacroEvent>
        <MacroEvent><Type>6</Type><Number>2</Number><LoopEvent><State>1</State></LoopEvent></MacroEvent>
      </MacroEvents>
      <Version>4</Version>
    </Macro>
    """;

    var qmacroResult = MacroConversionService.ImportToMcrx(new MacroImportRequest(qmacro, "sample.mq"));
    Assert.Equal(MacroConversionFormat.QMacro, qmacroResult.SourceFormat);
    Assert.IsType<TextStep>(qmacroResult.Document.Steps.Last());
    Assert.False(ContainsTapOrClick(qmacroResult.Document.Steps));

    var luaResult = MacroConversionService.ImportToMcrx(new MacroImportRequest(lua, "sample.lua"));
    Assert.Equal(MacroConversionFormat.Lua, luaResult.SourceFormat);
    Assert.True(luaResult.Document.Steps.OfType<TextStep>().Any());
    Assert.False(ContainsTapOrClick(luaResult.Document.Steps));

    var xmouseResult = MacroConversionService.ImportToMcrx(new MacroImportRequest(xmouse, "sample.xmbcs"));
    Assert.Equal(MacroConversionFormat.XMouse, xmouseResult.SourceFormat);
    Assert.True(xmouseResult.Document.Steps.OfType<WaitStep>().Any());
    Assert.False(ContainsTapOrClick(xmouseResult.Document.Steps));

    var macroXmlResult = MacroConversionService.ImportToMcrx(new MacroImportRequest(macroXml, "sample.xml"));
    Assert.Equal(MacroConversionFormat.MacroConverterXml, macroXmlResult.SourceFormat);
    Assert.IsType<MouseMoveStep>(macroXmlResult.Document.Steps[0]);
    Assert.False(ContainsTapOrClick(macroXmlResult.Document.Steps));

    var razerResult = MacroConversionService.ImportToMcrx(new MacroImportRequest(razer, "sample.xml"));
    Assert.Equal(MacroConversionFormat.RazerSynapseXml, razerResult.SourceFormat);
    var repeat = Assert.IsType<RepeatStep>(razerResult.Document.Steps[0]);
    Assert.Equal(2, repeat.Count);
    Assert.IsType<MouseButtonStep>(repeat.Steps[0]);
    Assert.False(ContainsTapOrClick(razerResult.Document.Steps));
}

static void EmbeddedConverterPreservesRazerSubMillisecondTiming()
{
    const string razer = """
    <Macro>
      <Name>Razer Precision</Name>
      <MacroEvents>
        <MacroEvent><Type>2</Type><MouseEvent><MouseButton>0</MouseButton><State>0</State></MouseEvent></MacroEvent>
        <MacroEvent><Type>0</Type><Number>0.00075</Number></MacroEvent>
        <MacroEvent><Type>2</Type><MouseEvent><MouseButton>0</MouseButton><State>1</State></MouseEvent></MacroEvent>
        <MacroEvent><Type>0</Type><Number>0.00125</Number></MacroEvent>
        <MacroEvent><Type>1</Type><KeyEvent><Makecode>65</Makecode><State>0</State></KeyEvent></MacroEvent>
        <MacroEvent><Type>0</Type><Number>0.0005</Number></MacroEvent>
        <MacroEvent><Type>1</Type><KeyEvent><Makecode>65</Makecode><State>1</State></KeyEvent></MacroEvent>
      </MacroEvents>
      <Version>4</Version>
    </Macro>
    """;

    var import = MacroConversionService.ImportToMcrx(new MacroImportRequest(razer, "precision.xml"));

    var mouseDown = Assert.IsType<MouseButtonStep>(import.Document.Steps[0]);
    var mouseHold = Assert.IsType<WaitStep>(import.Document.Steps[1]);
    var wait = Assert.IsType<WaitStep>(import.Document.Steps[3]);
    var keyDown = Assert.IsType<KeyStep>(import.Document.Steps[4]);
    var keyHold = Assert.IsType<WaitStep>(import.Document.Steps[5]);

    Assert.Equal(ButtonActionKind.Down, mouseDown.Kind);
    Assert.Equal(TimeSpan.FromTicks(7_500), mouseHold.Duration);
    Assert.Equal(TimeSpan.FromTicks(12_500), wait.Duration);
    Assert.Equal(KeyActionKind.Down, keyDown.Kind);
    Assert.Equal(TimeSpan.FromTicks(5_000), keyHold.Duration);
    Assert.False(ContainsTapOrClick(import.Document.Steps));
}

static void EmbeddedConverterPreservesRazerOverlappingPressReleaseOrder()
{
    const string razer = """
    <Macro>
      <Name>Razer Chord</Name>
      <MacroEvents>
        <MacroEvent><Type>1</Type><Id>1</Id><KeyEvent><Makecode>17</Makecode><State>0</State></KeyEvent></MacroEvent>
        <MacroEvent><Type>0</Type><Number>0.001</Number></MacroEvent>
        <MacroEvent><Type>1</Type><Id>2</Id><KeyEvent><Makecode>65</Makecode><State>0</State></KeyEvent></MacroEvent>
        <MacroEvent><Type>0</Type><Number>0.001</Number></MacroEvent>
        <MacroEvent><Type>1</Type><Id>3</Id><KeyEvent><Makecode>65</Makecode><State>1</State></KeyEvent></MacroEvent>
        <MacroEvent><Type>0</Type><Number>0.001</Number></MacroEvent>
        <MacroEvent><Type>1</Type><Id>4</Id><KeyEvent><Makecode>17</Makecode><State>1</State></KeyEvent></MacroEvent>
      </MacroEvents>
      <Version>4</Version>
    </Macro>
    """;

    var import = MacroConversionService.ImportToMcrx(new MacroImportRequest(razer, "chord.xml"));

    Assert.Equal(7, import.Document.Steps.Count);

    var ctrlDown = Assert.IsType<KeyStep>(import.Document.Steps[0]);
    var firstWait = Assert.IsType<WaitStep>(import.Document.Steps[1]);
    var aDown = Assert.IsType<KeyStep>(import.Document.Steps[2]);
    var secondWait = Assert.IsType<WaitStep>(import.Document.Steps[3]);
    var aUp = Assert.IsType<KeyStep>(import.Document.Steps[4]);
    var thirdWait = Assert.IsType<WaitStep>(import.Document.Steps[5]);
    var ctrlUp = Assert.IsType<KeyStep>(import.Document.Steps[6]);

    Assert.Equal(KeyActionKind.Down, ctrlDown.Kind);
    Assert.Equal(HidKey.LeftControl, ctrlDown.Key);
    Assert.Equal(TimeSpan.FromMilliseconds(1), firstWait.Duration);
    Assert.Equal(KeyActionKind.Down, aDown.Kind);
    Assert.Equal(HidKey.A, aDown.Key);
    Assert.Equal(TimeSpan.FromMilliseconds(1), secondWait.Duration);
    Assert.Equal(KeyActionKind.Up, aUp.Kind);
    Assert.Equal(HidKey.A, aUp.Key);
    Assert.Equal(TimeSpan.FromMilliseconds(1), thirdWait.Duration);
    Assert.Equal(KeyActionKind.Up, ctrlUp.Kind);
    Assert.Equal(HidKey.LeftControl, ctrlUp.Key);
    Assert.False(import.Diagnostics.Any(item => item.Code is "razer.keyReleaseMissing"));
}

static void EmbeddedConverterImportsRazerModuleReferencesAsMacroCalls()
{
    const string razer = """
    <Macro>
      <Name>Main Macro</Name>
      <MacroEvents>
        <MacroEvent>
          <Type>7</Type>
          <guid>{missing-module-guid}</guid>
          <Name>Nested Burst</Name>
        </MacroEvent>
      </MacroEvents>
      <Version>4</Version>
    </Macro>
    """;

    var import = MacroConversionService.ImportToMcrx(new MacroImportRequest(razer, "nested.xml"));

    var call = Assert.IsType<MacroCallStep>(import.Document.Steps.Single());
    Assert.Equal("Nested Burst", call.Macro);
}

static void EmbeddedConverterPreservesSuppliedRazerModulesAsNestedCalls()
{
    const string main = """
    <Macro>
      <Name>Main Macro</Name>
      <MacroEvents>
        <MacroEvent><Type>7</Type><guid>child-guid</guid></MacroEvent>
      </MacroEvents>
      <Version>4</Version>
    </Macro>
    """;
    const string child = """
    <Macro>
      <Name>Child Macro</Name>
      <Guid>child-guid</Guid>
      <MacroEvents>
        <MacroEvent><Type>1</Type><KeyEvent><Makecode>65</Makecode><State>0</State></KeyEvent></MacroEvent>
      </MacroEvents>
      <Version>4</Version>
    </Macro>
    """;
    var duplicateAuxiliaries = new AuxiliaryMacroFile[]
    {
        new("child.xml", child),
        new("copy/child.xml", child)
    };

    var import = MacroConversionService.ImportToMcrx(new MacroImportRequest(
        main,
        "main.xml",
        MacroConversionFormat.RazerSynapseXml,
        duplicateAuxiliaries,
        PreserveRazerModuleCalls: true));

    var call = Assert.IsType<MacroCallStep>(import.Document.Steps.Single());
    Assert.Equal("Child Macro", call.Macro);
    var references = MacroConversionService.GetRazerModuleReferences(main);
    Assert.Equal("child-guid", references.Single().Guid);
}

static void NativePlaybackPauseControlShiftsRunningTimeline()
{
    if (!OperatingSystem.IsWindows())
    {
        return;
    }

    var dllPath = Path.GetFullPath(Path.Combine(
        "src",
        "native",
        "MacroHid.NativePlayback",
        "x64",
        "Release",
        "MacroHid.NativePlayback.dll"));
    Assert.True(File.Exists(dllPath));

    var library = NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "MacroHid.NativePlayback.dll"));
    IntPtr plan = IntPtr.Zero;
    IntPtr control = IntPtr.Zero;
    IntPtr stats = IntPtr.Zero;
    try
    {
        var createPlan = Marshal.GetDelegateForFunctionPointer<ProbeCreatePlanDelegate>(
            NativeLibrary.GetExport(library, "MhpCreatePlan"));
        var runControlled = Marshal.GetDelegateForFunctionPointer<ProbeRunControlledDelegate>(
            NativeLibrary.GetExport(library, "MhpRunPlanControlled"));
        var createControl = Marshal.GetDelegateForFunctionPointer<ProbeCreateControlDelegate>(
            NativeLibrary.GetExport(library, "MhpCreatePlaybackControl"));
        var pause = Marshal.GetDelegateForFunctionPointer<ProbeControlCommandDelegate>(
            NativeLibrary.GetExport(library, "MhpPausePlayback"));
        var resume = Marshal.GetDelegateForFunctionPointer<ProbeControlCommandDelegate>(
            NativeLibrary.GetExport(library, "MhpResumePlayback"));
        var destroyControl = Marshal.GetDelegateForFunctionPointer<ProbeControlCommandDelegate>(
            NativeLibrary.GetExport(library, "MhpDestroyPlaybackControl"));
        var destroyPlan = Marshal.GetDelegateForFunctionPointer<ProbeControlCommandDelegate>(
            NativeLibrary.GetExport(library, "MhpDestroyPlan"));

        var batches = new[]
        {
            new ProbeNativeBatch(
                (long)Math.Round(Stopwatch.Frequency * 0.080, MidpointRounding.AwayFromZero),
                0,
                0,
                0)
        };
        Assert.Equal(0, createPlan(IntPtr.Zero, 0, batches, 1, out plan));
        Assert.True(plan != IntPtr.Zero);
        control = createControl();
        Assert.True(control != IntPtr.Zero);
        stats = Marshal.AllocHGlobal(512);

        var options = new ProbeNativeRunOptions
        {
            PrecisionMode = 1,
            QpcFrequency = Stopwatch.Frequency,
            NativeEngineMode = 2,
            OutlierThresholdUs = 250
        };
        NativePlaybackWarmup.TryWarmUp();
        var cancelFlag = 0;
        var started = Stopwatch.GetTimestamp();
        var run = Task.Run(() => runControlled(plan, ref options, ref cancelFlag, control, stats));
        Thread.Sleep(20);
        pause(control);
        Thread.Sleep(60);
        resume(control);

        Assert.Equal(0, run.GetAwaiter().GetResult());
        var elapsedMs = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
        Assert.True(elapsedMs >= 125);

        destroyControl(control);
        control = IntPtr.Zero;
        destroyPlan(plan);
        plan = IntPtr.Zero;
    }
    finally
    {
        if (stats != IntPtr.Zero) Marshal.FreeHGlobal(stats);
        if (control != IntPtr.Zero)
        {
            var destroy = Marshal.GetDelegateForFunctionPointer<ProbeControlCommandDelegate>(
                NativeLibrary.GetExport(library, "MhpDestroyPlaybackControl"));
            destroy(control);
        }
        if (plan != IntPtr.Zero)
        {
            var destroy = Marshal.GetDelegateForFunctionPointer<ProbeControlCommandDelegate>(
                NativeLibrary.GetExport(library, "MhpDestroyPlan"));
            destroy(plan);
        }
        NativeLibrary.Free(library);
    }
}

static void PauseConditionKeepsMainTimelineOnNativePlayback()
{
    if (!OperatingSystem.IsWindows())
    {
        return;
    }

    var sourceDll = Path.GetFullPath(Path.Combine(
        "src",
        "native",
        "MacroHid.NativePlayback",
        "x64",
        "Release",
        "MacroHid.NativePlayback.dll"));
    var runtimeDll = Path.Combine(AppContext.BaseDirectory, "MacroHid.NativePlayback.dll");
    Assert.True(File.Exists(runtimeDll));

    var sink = new SendInputMacroSink();
    var matcher = new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0);
    var document = new MacroDocument(
        1,
        "native-condition-pause",
        PlaybackSettings.Default,
        [new WaitStep(TimeSpan.FromMilliseconds(200)), new TextStep(string.Empty)],
        [new ConditionalDirective(
            "pause-native",
            "pause native",
            0,
            1,
            matcher,
            [new WaitStep(TimeSpan.FromMilliseconds(60)), new TextStep(string.Empty)],
            ExecutionMode: ConditionExecutionMode.PauseMainTimeline)]);
    // Pause is independent of the CPU-scanning precision profile. Hosted VMs may
    // expose only one physical core; the non-scanning native profile still exercises
    // the same pause control without relaxing the backend or duration assertions.
    using var executor = new MacroPlaybackExecutor(sink, livePixelEvaluator: _ => true);
    executor.Prepare(document, new(PlaybackMode.FixedCount, 1, PixelEvaluationMode.Live, false, PrecisionMode.ExtremeDuringPlayback));
    var started = Stopwatch.GetTimestamp();

    var result = executor.RunAsync(
        document,
        new PlaybackExecutionOptions(
            PlaybackMode.FixedCount,
            1,
            PixelEvaluationMode.Live,
            NoWait: false,
            PrecisionMode.ExtremeDuringPlayback),
        CancellationToken.None).GetAwaiter().GetResult();

    var elapsedMs = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
    Assert.False(result.Cancelled);
    Assert.True(elapsedMs >= 235);
    if (!(result.InputStats?.BackendName ?? string.Empty).StartsWith("native", StringComparison.Ordinal))
        throw new InvalidOperationException($"Expected native pause backend; status={result.Status}; " +
            $"backend={result.InputStats?.BackendName}; fallback={result.InputStats?.NativeFallbackReason}; elapsed={elapsedMs:F1}ms; " +
            $"preparation={PlaybackRuntimeStatus.Preparation}; disablePrepare={Environment.GetEnvironmentVariable("MACROHID_DISABLE_PREPARE")}; " +
            $"nativePrepared={typeof(MacroPlaybackExecutor).GetField("nativePreparationAvailable", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(executor)}; " +
            $"modules={string.Join(",", Process.GetCurrentProcess().Modules.Cast<ProcessModule>().Where(m => m.ModuleName.Contains("NativePlayback")).Select(m => m.FileName))}");
}

static void EmbeddedConverterImportsGIMacrosJson()
{
    const string main = """
    [
      // GIMacros allows comments in sample files.
      ["kd", "q", 10],
      ["ku", "q", 20],
      ["md", "left", 0],
      ["mu", "left", 15],
      ["view", [3, -2], 3],
      ["loop", 2, [["wait", 5], ["kd", "space", 0], ["ku", "space", 1]]],
      ["import", "parts/burst.json"],
      ["unknown", "ignored"]
    ]
    """;
    const string imported = """
    [
      ["kd", "1", 0],
      ["ku", "1", 2]
    ]
    """;

    var result = MacroConversionService.ImportToMcrx(new MacroImportRequest(
        main,
        "main.json",
        AuxiliaryFiles: [new AuxiliaryMacroFile("parts/burst.json", imported)]));

    Assert.Equal(MacroConversionFormat.GIMacrosJson, result.SourceFormat);
    Assert.True(result.Document.Steps.OfType<KeyStep>().Any(step => step.Kind == KeyActionKind.Down && step.Key == HidKey.Q));
    Assert.True(result.Document.Steps.OfType<KeyStep>().Any(step => step.Kind == KeyActionKind.Up && step.Key == HidKey.Q));
    Assert.True(result.Document.Steps.OfType<MouseButtonStep>().Any(step => step.Kind == ButtonActionKind.Down && step.Button == MouseButton.Left));
    Assert.True(result.Document.Steps.OfType<WaitStep>().Any(step => step.Duration == TimeSpan.FromMilliseconds(10)));

    var moves = result.Document.Steps.OfType<MouseMoveStep>().Where(step => step.Mode == MouseMoveMode.Relative).ToArray();
    Assert.Equal(3, moves.Length);
    Assert.Equal(3, moves.Sum(step => step.X));
    Assert.Equal(-2, moves.Sum(step => step.Y));

    var repeat = result.Document.Steps.OfType<RepeatStep>().Single();
    Assert.Equal(2, repeat.Count);
    Assert.True(repeat.Steps.OfType<KeyStep>().Any(step => step.Key == HidKey.Space));
    Assert.True(result.Document.Steps.OfType<KeyStep>().Any(step => step.Key == HidKey.D1));
    Assert.True(result.Diagnostics.Any(item => item.Code == "gimacros.unsupportedCommand"));
}

static void EmbeddedConverterExportsGIMacrosJson()
{
    var document = new MacroDocument(
        1,
        "GI Demo",
        [
            new KeyStep(KeyActionKind.Tap, HidKey.Q, HidModifier.None, TimeSpan.FromMilliseconds(12)),
            new MouseButtonStep(MouseButton.Right, ButtonActionKind.Click, TimeSpan.FromMilliseconds(8)),
            new MouseMoveStep(MouseMoveMode.Relative, 4, -1, TimeSpan.FromMilliseconds(3)),
            new RepeatStep(2, [new WaitStep(TimeSpan.FromMilliseconds(5))])
        ]);

    var export = MacroConversionService.ExportFromMcrx(document, MacroConversionFormat.GIMacrosJson, "gi-demo.json");

    Assert.Equal("gi-demo.json", export.FileName);
    Assert.Contains("\"kd\"", export.Output);
    Assert.Contains("\"view\"", export.Output);
    Assert.Contains("[\"kd\",\"q\",0]", export.Output);
    Assert.DoesNotContain("\"kd\"," + Environment.NewLine, export.Output);
    Assert.False(export.Diagnostics.Any(item => item.Severity == MacroDiagnosticSeverity.Warning));

    var imported = MacroConversionService.ImportToMcrx(new MacroImportRequest(export.Output, "gi-demo.json"));
    Assert.Equal(MacroConversionFormat.GIMacrosJson, imported.SourceFormat);
    Assert.True(imported.Document.Steps.OfType<KeyStep>().Any(step => step.Kind == KeyActionKind.Down && step.Key == HidKey.Q));
    Assert.True(imported.Document.Steps.OfType<RepeatStep>().Any(step => step.Count == 2));
}

static void EmbeddedConverterImportsGengDiJiScripts()
{
    const string script = """
    预加载
    {
    press('enter', 100);
    map(15);
    book(20);
    click([0, 0], 5);
    click([65535, 65535], 5);
    tpc([32768, 32768], 10);
    kDown('alt', 5);
    kUp('alt', 20);
    moveR([1000, 0], 60);
    }
    钓客#0
    {
    click([54231, 60979], 40);
    }
    """;

    GengDiJiScript.TestScreenBounds = (0, 0, 1920, 1080);
    try
    {
        var result = MacroConversionService.ImportToMcrx(new MacroImportRequest(script, "gengdiji-route.txt"));
        Assert.Equal(MacroConversionFormat.GengDiJi, result.SourceFormat);
        Assert.Equal("gengdiji-route", result.Document.Name);
        Assert.True(result.Document.Steps.OfType<CommentStep>().Any(step => step.Text == "预加载"));
        Assert.True(result.Document.Steps.OfType<CommentStep>().Any(step => step.Text == "钓客#0"));
        Assert.True(result.Document.Steps.OfType<KeyStep>().Any(step => step.Kind == KeyActionKind.Down && step.Key == HidKey.Enter));
        Assert.True(result.Document.Steps.OfType<KeyStep>().Any(step => step.Key == HidKey.M));
        Assert.True(result.Document.Steps.OfType<KeyStep>().Any(step => step.Key == HidKey.F1));
        Assert.True(result.Document.Steps.OfType<KeyStep>().Any(step => step.Key == HidKey.LeftAlt));

        var moves = result.Document.Steps.OfType<MouseMoveStep>().Where(step => step.Mode == MouseMoveMode.Absolute).ToArray();
        Assert.True(moves.Any(step => step.X == 0 && step.Y == 0));
        Assert.True(moves.Any(step => step.X == 1919 && step.Y == 1079));
        Assert.True(result.Diagnostics.Any(item => item.Code == "gengdiji.tpcConfirm"));
        Assert.True(result.Document.Steps.OfType<WaitStep>().Any(step => step.Duration == TimeSpan.FromMilliseconds(100)));

        var qmacroTxt = MacroConversionService.DetectFormat("MoveTo 640, 360\nDelay 250\n", "sample.txt");
        Assert.Equal(MacroConversionFormat.QMacro, qmacroTxt);

        var samplePath = @"E:\耕地机宏文件实例\-6.txt";
        if (File.Exists(samplePath))
        {
            var sample = MacroConversionService.ImportToMcrx(new MacroImportRequest(File.ReadAllText(samplePath), samplePath));
            Assert.Equal(MacroConversionFormat.GengDiJi, sample.SourceFormat);
            Assert.True(sample.Document.Steps.OfType<CommentStep>().Any(step => step.Text.Contains("提前预加载", StringComparison.Ordinal)));
            Assert.True(sample.Document.Steps.OfType<MouseMoveStep>().Any());
            Assert.True(sample.Document.Steps.OfType<KeyStep>().Any(step => step.Key == HidKey.Enter));
        }
    }
    finally
    {
        GengDiJiScript.TestScreenBounds = null;
    }
}

static void EmbeddedConverterExportsGengDiJiScripts()
{
    GengDiJiScript.TestScreenBounds = (0, 0, 1920, 1080);
    try
    {
        var document = new MacroDocument(
            1,
            "导出示例",
            [
                new KeyStep(KeyActionKind.Tap, HidKey.Enter, HidModifier.None, TimeSpan.Zero),
                new WaitStep(TimeSpan.FromMilliseconds(100)),
                new MouseMoveStep(MouseMoveMode.Absolute, 0, 0, TimeSpan.Zero),
                new MouseButtonStep(MouseButton.Left, ButtonActionKind.Down, TimeSpan.Zero),
                new MouseButtonStep(MouseButton.Left, ButtonActionKind.Up, TimeSpan.Zero),
                new WaitStep(TimeSpan.FromMilliseconds(5)),
                new MouseMoveStep(MouseMoveMode.Relative, 4, 0, TimeSpan.Zero),
                new WaitStep(TimeSpan.FromMilliseconds(60))
            ]);

        var export = MacroConversionService.ExportFromMcrx(document, MacroConversionFormat.GengDiJi, "route.txt");
        Assert.Equal("route.txt", export.FileName);
        Assert.Contains("press('enter', 100);", export.Output);
        Assert.Contains("click([0, 0], 5);", export.Output);
        Assert.Contains("moveR3D([4, 0], 60);", export.Output);

        var imported = MacroConversionService.ImportToMcrx(new MacroImportRequest(export.Output, "route.txt"));
        Assert.Equal(MacroConversionFormat.GengDiJi, imported.SourceFormat);
        Assert.True(imported.Document.Steps.OfType<KeyStep>().Any(step => step.Key == HidKey.Enter));
        Assert.True(imported.Document.Steps.OfType<MouseMoveStep>().Any(step => step.Mode == MouseMoveMode.Absolute && step.X == 0 && step.Y == 0));
    }
    finally
    {
        GengDiJiScript.TestScreenBounds = null;
    }
}

static void EmbeddedConverterExportsMacroConverterFormats()
{
    var document = new MacroDocument(
        1,
        "Export Demo",
        [
            new MouseMoveStep(MouseMoveMode.Absolute, 100, 200, TimeSpan.Zero),
            new MouseButtonStep(MouseButton.Left, ButtonActionKind.Click, TimeSpan.FromMilliseconds(10)),
            new WaitStep(TimeSpan.FromMilliseconds(25)),
            new KeyStep(KeyActionKind.Tap, HidKey.F1, HidModifier.None, TimeSpan.Zero),
            new TextStep("MacroConverter")
        ]);

    var mcrx = MacroConversionService.ExportFromMcrx(document, MacroConversionFormat.MacroHidMcrx);
    Assert.Contains("\"key.text\"", mcrx.Output);

    var xml = MacroConversionService.ExportFromMcrx(document, MacroConversionFormat.MacroConverterXml);
    Assert.Contains("<MacroConverterMacro", xml.Output);
    Assert.Contains("keyboard.text", xml.Output);

    var lua = MacroConversionService.ExportFromMcrx(document, MacroConversionFormat.Lua);
    Assert.Contains("macro.text(\"MacroConverter\")", lua.Output);

    var qmacro = MacroConversionService.ExportFromMcrx(document, MacroConversionFormat.QMacro);
    Assert.Contains("SayString \"MacroConverter\"", qmacro.Output);

    var xmouse = MacroConversionService.ExportFromMcrx(document, MacroConversionFormat.XMouse);
    Assert.Contains("{LMB}", xmouse.Output);

    var razer = MacroConversionService.ExportFromMcrx(document, MacroConversionFormat.RazerSynapseXml);
    Assert.Contains("<Macro>", razer.Output);
    Assert.True(razer.Diagnostics.Any(item => item.Severity == MacroDiagnosticSeverity.Warning));
}

static void EmbeddedConverterExportsRazerKeyDownAndUpWithoutDoubling()
{
    var document = new MacroDocument(
        1,
        "E hold",
        [
            new KeyStep(KeyActionKind.Down, HidKey.E, HidModifier.None, TimeSpan.Zero),
            new WaitStep(TimeSpan.FromMilliseconds(50)),
            new KeyStep(KeyActionKind.Up, HidKey.E, HidModifier.None, TimeSpan.Zero)
        ]);

    var export = MacroConversionService.ExportFromMcrx(document, MacroConversionFormat.RazerSynapseXml);
    var keyStates = System.Text.RegularExpressions.Regex
        .Matches(export.Output, @"<KeyEvent>\s*<Makecode>(\d+)</Makecode>\s*<State>(\d+)</State>", System.Text.RegularExpressions.RegexOptions.Singleline)
        .Select(match => (Makecode: match.Groups[1].Value, State: match.Groups[2].Value))
        .ToList();

    Assert.Equal(2, keyStates.Count);
    Assert.Equal("0", keyStates[0].State);
    Assert.Equal("1", keyStates[1].State);
    Assert.Equal(keyStates[0].Makecode, keyStates[1].Makecode);
    Assert.Contains("<Number>0.05</Number>", export.Output);

    var tapExport = MacroConversionService.ExportFromMcrx(
        new MacroDocument(
            1,
            "tap",
            [new KeyStep(KeyActionKind.Tap, HidKey.A, HidModifier.None, TimeSpan.FromMilliseconds(10))]),
        MacroConversionFormat.RazerSynapseXml);
    var tapStates = System.Text.RegularExpressions.Regex
        .Matches(tapExport.Output, @"<KeyEvent>\s*<Makecode>\d+</Makecode>\s*<State>(\d+)</State>", System.Text.RegularExpressions.RegexOptions.Singleline)
        .Select(match => match.Groups[1].Value)
        .ToList();
    Assert.Equal(2, tapStates.Count);
    Assert.Equal("0", tapStates[0]);
    Assert.Equal("1", tapStates[1]);
}

static void MacroStudioConditionListSupportsWheelScrollWhileDragging()
{
    var conditionXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));

    Assert.Contains("StartConditionDragWheelHook", conditionCode);
    Assert.Contains("AutoScrollConditionList", conditionCode);
    Assert.Contains("BeginConditionListDragInteraction", conditionCode);
    Assert.Contains("x:Name=\"ConditionListRow\" Height=\"*\"", conditionXaml);
    Assert.Contains("x:Name=\"ConditionEditorRow\" Height=\"2*\"", conditionXaml);
    Assert.Contains("x:Name=\"ThenActionsResizeThumb\"", conditionXaml);
    Assert.DoesNotContain("MaxHeight=\"420\"", conditionXaml);
}

static void EmbeddedConverterReportsWarningsForUnsupportedExternalFeatures()
{
    var document = new MacroDocument(
        1,
        "Unsupported",
        [
            new ConsumerStep(ConsumerControl.VolumeUp, ButtonActionKind.Click, TimeSpan.Zero),
            new PixelWhenStep(
                new PixelCondition(new PixelCoordinate(CoordinateScope.Screen, 10, 20), new RgbColor(1, 2, 3), 0),
                [new KeyStep(KeyActionKind.Tap, HidKey.A, HidModifier.None, TimeSpan.Zero)])
        ]);

    var export = MacroConversionService.ExportFromMcrx(document, MacroConversionFormat.Lua);

    Assert.True(export.Diagnostics.Any(item => item.Severity == MacroDiagnosticSeverity.Warning));
    Assert.True(export.Output.Contains("macro.begin", StringComparison.Ordinal));
}

static void MacroLibraryStorePersistsAndDuplicatesMacros()
{
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        var store = new MacroLibraryStore(root);
        var created = store.CreateMacro("Burst A", "Combat",
        [
            new KeyStep(KeyActionKind.Tap, HidKey.A, HidModifier.None, TimeSpan.FromMilliseconds(0.5)),
            new WaitStep(TimeSpan.FromMilliseconds(12))
        ]);

        var snapshot = store.Load();
        Assert.Equal(1, snapshot.Items.Count);
        Assert.Equal("Burst A", snapshot.Items[0].Name);
        Assert.Equal("Combat", snapshot.Items[0].Folder);
        Assert.Equal(created.Id, snapshot.SelectedMacroId);

        var saved = store.ReadMacro(created.Id);
        Assert.Equal("Burst A", saved.Name);
        Assert.Equal(4, saved.Steps.Count);
        Assert.False(ContainsTapOrClick(saved.Steps));

        var duplicate = store.DuplicateMacro(created.Id, "Burst A Copy");
        var reloaded = new MacroLibraryStore(root).Load();
        Assert.Equal(2, reloaded.Items.Count);
        Assert.True(reloaded.Items.Any(item => item.Id == duplicate.Id && item.Name == "Burst A Copy"));
        Assert.Equal("Burst A Copy", new MacroLibraryStore(root).ReadMacro(duplicate.Id).Name);
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static void MacroLibraryStorePersistsConditionMacrosAndClonesPacks()
{
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        var store = new MacroLibraryStore(root);
        var gate = new ConditionalDirective(
            "gate1",
            "countdown",
            0,
            0,
            new TextMatcher(ScreenRegion.FromRect(0, 0, 100, 40), "3", Contains: true),
            [new WaitStep(TimeSpan.FromMilliseconds(5))],
            ExecutionMode: ConditionExecutionMode.GateMainSequence);
        var created = store.CreateMacro(
            new MacroDocument(
                1,
                "开局走",
                PlaybackSettings.Default,
                [],
                [gate],
                Kind: MacroKind.Condition),
            folder: "Packs");

        Assert.True(created.IsConditionMacro);
        var reloadedItem = store.Load().Items.Single(item => item.Id == created.Id);
        Assert.Equal(MacroKind.Condition, reloadedItem.Kind);
        var document = store.ReadMacro(created.Id);
        Assert.Equal(MacroKind.Condition, document.Kind);
        Assert.Contains("\"kind\": \"condition\"", McrxSerializer.Serialize(document));

        var duplicate = store.DuplicateMacro(created.Id, "开局走 Copy");
        Assert.True(duplicate.IsConditionMacro);
        Assert.Equal(1, store.ReadMacro(duplicate.Id).EffectiveConditions.Count);

        var cloned = ConditionPackCloner.CloneWithNewIds(document.EffectiveConditions);
        Assert.Equal(1, cloned.Count);
        Assert.False(string.Equals(cloned[0].Id, document.EffectiveConditions[0].Id, StringComparison.Ordinal));
        Assert.Equal(document.EffectiveConditions[0].Name, cloned[0].Name);
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static void MacroLibraryStoreResolvesExternalAliases()
{
    const string razerGuid = "b0faee5c-9bde-47ef-bcaa-ac25544e21e8";
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        var store = new MacroLibraryStore(root);
        var created = store.CreateMacro(
            new MacroDocument(1, "2as", [new WaitStep(TimeSpan.FromMilliseconds(1))]),
            aliases: [razerGuid]);

        var reloaded = new MacroLibraryStore(root).Load().Items.Single(item => item.Id == created.Id);

        Assert.True(reloaded.Aliases?.Contains(razerGuid, StringComparer.OrdinalIgnoreCase) == true);
        Assert.True(reloaded.MatchesReference(razerGuid));
        Assert.True(reloaded.MatchesReference(created.Id));
        Assert.True(reloaded.MatchesReference("2as"));

        var updated = store.AddAliasesToMacro(created.Id, ["module-guid-2"]);
        Assert.True(updated.MatchesReference("module-guid-2"));
        Assert.Equal(2, updated.Aliases?.Count ?? 0);
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static void MacroLibraryExportBundleSeparatesFolderMacrosFromDependencies()
{
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        var store = new MacroLibraryStore(root);
        store.CreateFolder("Raid");
        var dep = store.CreateMacro("Shared Burst", steps: [new WaitStep(TimeSpan.FromMilliseconds(1))]);
        var inside = store.CreateMacro(
            new MacroDocument(1, "Opener", PlaybackSettings.Default, [new MacroCallStep(dep.Id)]),
            folder: "Raid");

        var snapshot = store.Load();
        var bundle = MacroLibraryExportBundles.FromFolder(
            store,
            snapshot,
            groupId: MacroLibraryStore.GlobalGroupId,
            folder: "Raid");

        Assert.Equal(1, bundle.Primary.Count);
        Assert.Equal(inside.Id, bundle.Primary[0].Item.Id);
        Assert.Equal(1, bundle.Dependencies.Count);
        Assert.Equal(dep.Id, bundle.Dependencies[0].Item.Id);
    }
    finally
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}

static void MacroLibraryExportBundleCollectsDependenciesForSinglePrimaryMacro()
{
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        var store = new MacroLibraryStore(root);
        var nested = store.CreateMacro("2az", steps: [new WaitStep(TimeSpan.FromMilliseconds(1))]);
        var child = store.CreateMacro(
            new MacroDocument(1, "2as", PlaybackSettings.Default, [new MacroCallStep(nested.Name)]));
        var primary = store.CreateMacro(
            new MacroDocument(
                1,
                "丝柯克0丝",
                PlaybackSettings.Default,
                [
                    new MacroCallStep(child.Id),
                    new MacroCallStep(child.Name),
                    new WaitStep(TimeSpan.FromMilliseconds(210)),
                    new MacroCallStep(nested.Name)
                ]));

        var snapshot = store.Load();
        var bundle = MacroLibraryExportBundles.FromItems(store, snapshot, [primary]);

        Assert.Equal(1, bundle.Primary.Count);
        Assert.Equal(primary.Id, bundle.Primary[0].Item.Id);
        Assert.Equal(2, bundle.Dependencies.Count);
        Assert.True(bundle.Dependencies.Any(entry => entry.Item.Id == child.Id));
        Assert.True(bundle.Dependencies.Any(entry => entry.Item.Id == nested.Id));
    }
    finally
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}

static void MacroStudioExportWizardHasFormatAndPackagingSteps()
{
    var xaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ExportWizardDialog.xaml"));
    var code = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ExportWizardDialog.xaml.cs"));
    Assert.Contains("x:Name=\"FormatList\"", xaml);
    Assert.Contains("x:Name=\"PackagingPanel\"", xaml);
    Assert.Contains("ExportPackagingMode", code);
    Assert.Contains("ThemedDialogChrome.Apply", code);
}

static void MacroStudioExportUsesWizardInsteadOfFormatCombo()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));

    Assert.DoesNotContain("ExportFormatBox", libraryXaml);
    Assert.DoesNotContain("ExportFormatLabelText", libraryXaml);
    Assert.DoesNotContain("InitializeExportFormatBox", libraryCode);
    Assert.Contains("ExportWizardDialog", libraryCode);
    Assert.Contains("BuildItemExportBundle", libraryCode);
    Assert.Contains("bundle.Dependencies.Count == 0", libraryCode);
    Assert.DoesNotContain("target.Macros.Count <= 1", libraryCode);
    Assert.True(
        libraryCode.Contains("MacroLibraryExportWriter", StringComparison.Ordinal)
        || libraryCode.Contains("WriteTwoFolders", StringComparison.Ordinal));
}

static void MacroStudioCanOpenReferencedSubmacrosFromSequenceSteps()
{
    var stepXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var stepCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var sequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml.cs"));
    var mainCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var english = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.resx"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));

    Assert.Contains("MouseLeftButtonDown=\"StepRow_MouseLeftButtonDown\"", stepXaml);
    Assert.Contains("x:Name=\"EnterSubmacroMenuItem\"", stepXaml);
    Assert.Contains("x:Name=\"ReturnPreviousMacroButton\"", stepXaml);
    Assert.Contains("OpenReferencedMacroRequested", stepCode);
    Assert.Contains("ReturnPreviousMacroRequested", stepCode);
    Assert.Contains("TryRequestOpenReferencedMacro", stepCode);
    Assert.Contains("OpenReferencedMacroRequested", sequenceCode);
    Assert.Contains("OnOpenReferencedMacroRequested", mainCode);
    Assert.Contains("OnReturnPreviousMacroRequested", mainCode);
    Assert.Contains("macroNavigationStack", mainCode);
    Assert.Contains("ClearMacroNavigationStackUnlessSuppressed", mainCode);
    Assert.Contains("TrySaveActiveEditorForNavigation", mainCode);
    Assert.Contains("name=\"EnterSubmacro\"", english);
    Assert.Contains("name=\"ReturnPreviousMacro\"", english);
    Assert.Contains("<value>进入子宏</value>", simplified);
    Assert.Contains("<value>返回上一宏</value>", simplified);
}

static void MacroLibraryExportWriterMaterializesTwoFolderLayout()
{
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    var parentDir = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        Directory.CreateDirectory(parentDir);
        var store = new MacroLibraryStore(root);
        store.CreateFolder("Raid");
        var dep = store.CreateMacro("Shared Burst", steps: [new WaitStep(TimeSpan.FromMilliseconds(1))]);
        var inside = store.CreateMacro(
            new MacroDocument(1, "Opener", PlaybackSettings.Default, [new MacroCallStep(dep.Id)]),
            folder: "Raid");

        var snapshot = store.Load();
        var bundle = MacroLibraryExportBundles.FromFolder(
            store,
            snapshot,
            groupId: MacroLibraryStore.GlobalGroupId,
            folder: "Raid");

        MacroLibraryExportWriter.WriteTwoFolders(
            bundle,
            parentDir,
            exportRootName: "Raid-导出",
            primaryFolderName: "Raid",
            dependenciesFolderName: "依赖子宏",
            format: MacroConversionFormat.MacroHidMcrx);

        Assert.True(File.Exists(Path.Combine(parentDir, "Raid-导出", "Raid", inside.FileName)));
        Assert.True(File.Exists(Path.Combine(parentDir, "Raid-导出", "依赖子宏", dep.FileName)));

        var zipPath = Path.Combine(parentDir, "Raid-export.zip");
        MacroLibraryExportWriter.WriteZip(
            bundle,
            zipPath,
            exportRootName: "Raid-导出",
            primaryFolderName: "Raid",
            dependenciesFolderName: "依赖子宏",
            format: MacroConversionFormat.MacroHidMcrx);
        Assert.True(File.Exists(zipPath));
        Assert.True(new FileInfo(zipPath).Length > 0);
    }
    finally
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        if (Directory.Exists(parentDir)) Directory.Delete(parentDir, recursive: true);
    }
}

static void MacroCallReferenceCollectorWalksNestedStructures()
{
    var document = new MacroDocument(
        1,
        "Main",
        PlaybackSettings.Default,
        [
            new MacroCallStep("child-id"),
            new RepeatStep(2, [new MacroCallStep("loop-child")]),
            new PixelWhenStep(
                new PixelCondition(new PixelCoordinate(CoordinateScope.Screen, 1, 2), new RgbColor(1, 2, 3), 4),
                [new MacroCallStep("pixel-child")])
        ],
        [
            new ConditionalDirective(
                "c1",
                "cond",
                0,
                0,
                new PixelMatcher(ScreenRegion.FromSinglePixel(1, 1), new RgbColor(1, 2, 3), 4),
                [new MacroCallStep("cond-child")])
        ]);

    var refs = MacroCallReferenceCollector.Collect(document);
    Assert.Equal(4, refs.Count);
    Assert.True(refs.Contains("child-id"));
    Assert.True(refs.Contains("loop-child"));
    Assert.True(refs.Contains("pixel-child"));
    Assert.True(refs.Contains("cond-child"));
}

static void MacroLibraryImportRemapsNestedCallsOntoExistingAliases()
{
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        const string razerGuid = "1f71b76c-998f-4834-b349-131a2f29a8cc";
        var store = new MacroLibraryStore(root);
        var child = store.CreateMacro(
            new MacroDocument(1, "2as", [new WaitStep(TimeSpan.FromMilliseconds(1))]),
            aliases: [razerGuid]);
        var imported = store.ImportMacros(
        [
            new MacroDocument(
                1,
                "eaaq+223222",
                PlaybackSettings.Default,
                [
                    new MacroCallStep("eaaq带后摇"),
                    new MacroCallStep(razerGuid),
                    new RepeatStep(2, [new MacroCallStep(razerGuid)])
                ],
                Id: Guid.NewGuid().ToString("N"))
        ]);

        Assert.Equal(1, imported.Count);
        var document = store.ReadMacro(imported[0].Id);
        var namedCall = Assert.IsType<MacroCallStep>(document.Steps[0]);
        Assert.Equal("eaaq带后摇", namedCall.Macro);

        var guidCall = Assert.IsType<MacroCallStep>(document.Steps[1]);
        Assert.Equal(child.Id, guidCall.Macro);

        var nested = Assert.IsType<RepeatStep>(document.Steps[2]);
        var nestedCall = Assert.IsType<MacroCallStep>(nested.Steps[0]);
        Assert.Equal(child.Id, nestedCall.Macro);
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static void MacroLibraryImportRemapsNestedCallsOntoExistingNamesFromExtraMap()
{
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        const string razerGuid = "3994b861-0813-48db-949b-bf699f58a99a";
        var store = new MacroLibraryStore(root);
        var child = store.CreateMacro("2as（无前摇）", steps: [new WaitStep(TimeSpan.FromMilliseconds(1))]);
        var imported = store.ImportMacros(
        [
            new MacroDocument(
                1,
                "Parent",
                PlaybackSettings.Default,
                [new MacroCallStep(razerGuid)],
                Id: Guid.NewGuid().ToString("N"))
        ], extraReferenceMap: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [razerGuid] = child.Name
        });

        var document = store.ReadMacro(imported.Single().Id);
        var call = Assert.IsType<MacroCallStep>(document.Steps[0]);
        Assert.Equal(child.Id, call.Macro);
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static void MacroLibraryDuplicatePreservesExternalAliases()
{
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        const string razerGuid = "d74f5349-2d1c-43eb-85b3-fc92cfac40ff";
        var store = new MacroLibraryStore(root);
        var original = store.CreateMacro(
            new MacroDocument(1, "2az", [new WaitStep(TimeSpan.FromMilliseconds(1))]),
            aliases: [razerGuid]);
        var duplicate = store.DuplicateMacro(original.Id, "2az Copy");

        Assert.True(duplicate.MatchesReference(razerGuid));
        Assert.True(duplicate.MatchesReference(original.Id));
        Assert.False(string.Equals(duplicate.Id, original.Id, StringComparison.OrdinalIgnoreCase));
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static void MacroLibraryMcrxExportImportRoundTripsNestedAliasCalls()
{
    var sourceRoot = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    var exportRoot = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    var targetRoot = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        const string razerGuid = "1f71b76c-998f-4834-b349-131a2f29a8cc";
        var source = new MacroLibraryStore(sourceRoot);
        var child = source.CreateMacro(
            new MacroDocument(1, "2as", [new WaitStep(TimeSpan.FromMilliseconds(5))]),
            aliases: [razerGuid]);
        var parent = source.CreateMacro(
            new MacroDocument(
                1,
                "eaaq+223222",
                PlaybackSettings.Default,
                [
                    new MacroCallStep(razerGuid),
                    new RepeatStep(2, [new MacroCallStep(child.Id)])
                ]));

        var snapshot = source.Load();
        var bundle = MacroLibraryExportBundles.FromItems(source, snapshot, [parent]);
        Assert.Equal(1, bundle.Dependencies.Count);
        var exportedCall = Assert.IsType<MacroCallStep>(bundle.Primary[0].Document.Steps[0]);
        Assert.Equal("2as", exportedCall.Macro);

        Directory.CreateDirectory(exportRoot);
        MacroLibraryExportWriter.WriteTwoFolders(
            bundle,
            exportRoot,
            exportRootName: "combo-导出",
            primaryFolderName: "combo",
            dependenciesFolderName: "依赖子宏",
            format: MacroConversionFormat.MacroHidMcrx);

        var exportedFiles = Directory.GetFiles(exportRoot, "*.mcrx", SearchOption.AllDirectories)
            .Select(path => McrxParser.Parse(File.ReadAllText(path)))
            .ToList();
        var target = new MacroLibraryStore(targetRoot);
        var imported = target.ImportMacros(exportedFiles);
        var importedSnapshot = target.Load();
        var importedChild = importedSnapshot.Items.Single(item => item.Name == "2as");
        var importedParent = importedSnapshot.Items.Single(item => item.Name == "eaaq+223222");
        var importedDocument = target.ReadMacro(importedParent.Id);
        var call = Assert.IsType<MacroCallStep>(importedDocument.Steps[0]);
        Assert.True(importedChild.MatchesReference(call.Macro));
        Assert.Equal(importedChild.Id, call.Macro);
        Assert.Equal(2, imported.Count);
    }
    finally
    {
        if (Directory.Exists(sourceRoot)) Directory.Delete(sourceRoot, recursive: true);
        if (Directory.Exists(exportRoot)) Directory.Delete(exportRoot, recursive: true);
        if (Directory.Exists(targetRoot)) Directory.Delete(targetRoot, recursive: true);
    }
}

static void RazerExportPreservesNestedMacroCallsAndStableGuid()
{
    const string id = "7c2627cda7a14ee9ad1da986853d0e6f";
    var document = new MacroDocument(
        1,
        "Main Combo",
        PlaybackSettings.Default,
        [
            new MacroCallStep("2as"),
            new RepeatStep(2, [new MacroCallStep("2as")])
        ],
        Id: id);

    var first = MacroConversionService.ExportFromMcrx(document, MacroConversionFormat.RazerSynapseXml);
    var second = MacroConversionService.ExportFromMcrx(document, MacroConversionFormat.RazerSynapseXml);
    Assert.False(first.Diagnostics.Any(item => item.Code == "razer.unsupportedStep"));
    Assert.Contains("<Type>7</Type>", first.Output);
    Assert.Contains("<Name>2as</Name>", first.Output);
    Assert.Contains($"<Guid>{Guid.Parse(id):D}</Guid>", first.Output);
    Assert.Equal(first.Output, second.Output);

    var imported = MacroConversionService.ImportToMcrx(new MacroImportRequest(
        first.Output,
        "main.xml",
        MacroConversionFormat.RazerSynapseXml,
        PreserveRazerModuleCalls: true));
    var call = Assert.IsType<MacroCallStep>(imported.Document.Steps[0]);
    Assert.Equal("2as", call.Macro);
    var loop = Assert.IsType<RepeatStep>(imported.Document.Steps[1]);
    Assert.Equal("2as", Assert.IsType<MacroCallStep>(loop.Steps[0]).Macro);
}

static void RazerExportImportRoundTripsNestedModuleCalls()
{
    var sourceRoot = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    var exportRoot = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    var targetRoot = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        const string razerGuid = "a394a4e8-5413-4f3d-97d1-6b503c52eac5";
        var source = new MacroLibraryStore(sourceRoot);
        var child = source.CreateMacro(
            new MacroDocument(1, "3aww", [new WaitStep(TimeSpan.FromMilliseconds(1))]),
            aliases: [razerGuid]);
        var parent = source.CreateMacro(
            new MacroDocument(1, "Opener", PlaybackSettings.Default, [new MacroCallStep(razerGuid)]));

        var snapshot = source.Load();
        var bundle = MacroLibraryExportBundles.FromItems(source, snapshot, [parent]);
        Directory.CreateDirectory(exportRoot);
        MacroLibraryExportWriter.WriteTwoFolders(
            bundle,
            exportRoot,
            "opener-导出",
            "opener",
            "依赖子宏",
            MacroConversionFormat.RazerSynapseXml);

        var xmlFiles = Directory.GetFiles(exportRoot, "*.xml", SearchOption.AllDirectories)
            .Select(path => new AuxiliaryMacroFile(Path.GetFileName(path), File.ReadAllText(path)))
            .ToList();
        var parentFile = xmlFiles.Single(file => file.Content.Contains("<Name>Opener</Name>", StringComparison.Ordinal));
        var childFile = xmlFiles.Single(file =>
            file.Content.Contains("<Name>3aww</Name>", StringComparison.Ordinal)
            && !file.Content.Contains("<Name>Opener</Name>", StringComparison.Ordinal));

        var importedChild = MacroConversionService.ImportToMcrx(new MacroImportRequest(
            childFile.Content,
            childFile.FileName,
            MacroConversionFormat.RazerSynapseXml));
        var importedParent = MacroConversionService.ImportToMcrx(new MacroImportRequest(
            parentFile.Content,
            parentFile.FileName,
            MacroConversionFormat.RazerSynapseXml,
            xmlFiles,
            PreserveRazerModuleCalls: true));

        var target = new MacroLibraryStore(targetRoot);
        MacroConversionService.TryGetRazerMacroGuid(childFile.Content, out var childGuid);
        var storedChild = target.CreateMacro(importedChild.Document, aliases: [childGuid]);
        var storedParent = target.ImportMacros([importedParent.Document]).Single();
        var call = Assert.IsType<MacroCallStep>(target.ReadMacro(storedParent.Id).Steps.Single());
        Assert.True(storedChild.MatchesReference(call.Macro));
        Assert.Equal("3aww", target.Load().Items.Single(item => item.MatchesReference(call.Macro)).Name);
    }
    finally
    {
        if (Directory.Exists(sourceRoot)) Directory.Delete(sourceRoot, recursive: true);
        if (Directory.Exists(exportRoot)) Directory.Delete(exportRoot, recursive: true);
        if (Directory.Exists(targetRoot)) Directory.Delete(targetRoot, recursive: true);
    }
}

static void EmbeddedConverterCollectsNeighborMcrxDependencies()
{
    var child = new MacroDocument(1, "2as", PlaybackSettings.Default, [new WaitStep(TimeSpan.FromMilliseconds(1))], Id: "child-id");
    var parent = new MacroDocument(
        1,
        "Parent",
        PlaybackSettings.Default,
        [new MacroCallStep("2as")],
        Id: "parent-id");
    var extras = MacroConversionService.CollectReferencedMcrxDocuments(
        [parent],
        [new AuxiliaryMacroFile("2as.mcrx", McrxSerializer.Serialize(child))]);
    Assert.Equal(1, extras.Count);
    Assert.Equal("2as", extras[0].Name);
}

static void MacroLibraryImportPreservesNestedMacroCallIdentity()
{
    var sourceRoot = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    var targetRoot = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        var source = new MacroLibraryStore(sourceRoot);
        var child = source.CreateMacro(
            "Child Burst",
            steps: [new WaitStep(TimeSpan.FromMilliseconds(5))]);
        var parent = source.CreateMacro(
            new MacroDocument(
                1,
                "Main Combo",
                PlaybackSettings.Default,
                [
                    new MacroCallStep(child.Id),
                    new RepeatStep(2, [new MacroCallStep(child.Id)])
                ],
                [
                    new ConditionalDirective(
                        "cond1",
                        "call child",
                        0,
                        0,
                        new PixelMatcher(ScreenRegion.FromSinglePixel(1, 1), new RgbColor(1, 2, 3), 4),
                        [new MacroCallStep(child.Id)])
                ]));

        var target = new MacroLibraryStore(targetRoot);
        var imported = target.ImportMacros(
        [
            McrxParser.Parse(McrxSerializer.Serialize(source.ReadMacro(child.Id))),
            McrxParser.Parse(McrxSerializer.Serialize(source.ReadMacro(parent.Id)))
        ]);

        Assert.Equal(2, imported.Count);
        var snapshot = target.Load();
        var importedChild = snapshot.Items.Single(item => item.Name == "Child Burst");
        var importedParent = snapshot.Items.Single(item => item.Name == "Main Combo");
        Assert.True(importedChild.MatchesReference(child.Id));
        Assert.False(string.Equals(importedChild.Id, child.Id, StringComparison.OrdinalIgnoreCase));

        var importedDocument = target.ReadMacro(importedParent.Id);
        var call = Assert.IsType<MacroCallStep>(importedDocument.Steps[0]);
        Assert.True(importedChild.MatchesReference(call.Macro));
        Assert.Equal(importedChild.Id, call.Macro);

        var nested = Assert.IsType<RepeatStep>(importedDocument.Steps[1]);
        var nestedCall = Assert.IsType<MacroCallStep>(nested.Steps[0]);
        Assert.Equal(importedChild.Id, nestedCall.Macro);

        var conditionCall = Assert.IsType<MacroCallStep>(importedDocument.EffectiveConditions.Single().ThenSteps.Single());
        Assert.Equal(importedChild.Id, conditionCall.Macro);
    }
    finally
    {
        if (Directory.Exists(sourceRoot))
        {
            Directory.Delete(sourceRoot, recursive: true);
        }

        if (Directory.Exists(targetRoot))
        {
            Directory.Delete(targetRoot, recursive: true);
        }
    }
}

static void EmbeddedConverterRoundTripsMacroCallSteps()
{
    var document = new MacroDocument(
        1,
        "Main Combo",
        [
            new MacroCallStep("Child Burst"),
            new WaitStep(TimeSpan.FromMilliseconds(1))
        ]);

    var export = MacroConversionService.ExportFromMcrx(document, MacroConversionFormat.MacroConverterXml);
    Assert.False(export.Diagnostics.Any(item => item.Severity == MacroDiagnosticSeverity.Warning));
    Assert.Contains("macro.call", export.Output);
    Assert.Contains("Child Burst", export.Output);

    var import = MacroConversionService.ImportToMcrx(new MacroImportRequest(export.Output, "main.xml"));
    var call = Assert.IsType<MacroCallStep>(import.Document.Steps[0]);
    Assert.Equal("Child Burst", call.Macro);
}

static void MacroLibraryStorePersistsEmptyFoldersAndMovesMacrosLikeFiles()
{
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        var store = new MacroLibraryStore(root);
        store.CreateFolder("Combat");
        var macro = store.CreateMacro("Burst", steps: [new WaitStep(TimeSpan.FromMilliseconds(1))]);

        var moved = store.MoveMacro(macro.Id, "Combat");
        var reloaded = new MacroLibraryStore(root).Load();

        Assert.True(reloaded.Folders.Contains("Combat", StringComparer.Ordinal));
        Assert.Equal("Combat", moved.Folder);
        Assert.Equal("Combat", reloaded.Items.Single(item => item.Id == macro.Id).Folder);

        store.DeleteFolder("Combat", deleteMacros: false);
        var afterFolderDelete = store.Load();

        Assert.False(afterFolderDelete.Folders.Contains("Combat", StringComparer.Ordinal));
        Assert.Equal("", afterFolderDelete.Items.Single(item => item.Id == macro.Id).Folder);
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static void MacroLibraryStoreReordersMacrosWithinFolders()
{
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        var store = new MacroLibraryStore(root);
        var alpha = store.CreateMacro("Alpha", steps: [new WaitStep(TimeSpan.FromMilliseconds(1))]);
        var beta = store.CreateMacro("Beta", steps: [new WaitStep(TimeSpan.FromMilliseconds(1))]);
        var gamma = store.CreateMacro("Gamma", steps: [new WaitStep(TimeSpan.FromMilliseconds(1))]);

        store.MoveMacro(gamma.Id, string.Empty, beforeMacroId: alpha.Id);
        store.MoveMacro(beta.Id, "Combat", beforeMacroId: null);
        store.MoveMacro(alpha.Id, "Combat", beforeMacroId: beta.Id);

        var reloaded = new MacroLibraryStore(root).Load();
        var reloadedIds = reloaded.Items.Select(item => item.Id).ToArray();
        Assert.Equal(3, reloadedIds.Length);
        Assert.Equal(gamma.Id, reloadedIds[0]);
        Assert.Equal(alpha.Id, reloadedIds[1]);
        Assert.Equal(beta.Id, reloadedIds[2]);
        Assert.Equal("Combat", reloaded.Items.Single(item => item.Id == alpha.Id).Folder);
        Assert.Equal("Combat", reloaded.Items.Single(item => item.Id == beta.Id).Folder);
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static void MacroLibraryStoreRenamesMacrosAndFolders()
{
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        var store = new MacroLibraryStore(root);
        var macro = store.CreateMacro("Burst", "Combat", [new WaitStep(TimeSpan.FromMilliseconds(1))]);

        var renamedMacro = store.RenameMacro(macro.Id, "Burst Prime");
        store.RenameFolder("Combat", "Raid");

        var reloaded = new MacroLibraryStore(root).Load();
        var item = reloaded.Items.Single(item => item.Id == macro.Id);

        Assert.Equal("Burst Prime", renamedMacro.Name);
        Assert.Equal("Burst Prime", store.ReadMacro(macro.Id).Name);
        Assert.Equal("Raid", item.Folder);
        Assert.False(reloaded.Folders.Contains("Combat", StringComparer.Ordinal));
        Assert.True(reloaded.Folders.Contains("Raid", StringComparer.Ordinal));
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static void MacroLibraryStoreMigratesLegacyMacrosIntoGlobalProcessGroup()
{
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(
            Path.Combine(root, "library.json"),
            """
            {
              "items": [
                {
                  "id": "legacy-1",
                  "name": "Legacy",
                  "folder": "Combat",
                  "fileName": "legacy-1.mcrx",
                  "updatedAt": "2026-06-20T12:00:00+00:00"
                }
              ],
              "folders": ["Combat"],
              "selectedMacroId": "legacy-1"
            }
            """);

        var snapshot = new MacroLibraryStore(root).Load();
        var global = snapshot.Groups.Single(group => group.IsGlobal);

        Assert.Equal(MacroLibraryStore.GlobalGroupId, global.Id);
        Assert.Equal("", global.ProcessFilter);
        Assert.Equal(global.Id, snapshot.Items.Single().GroupId);
        Assert.True(snapshot.GroupFolders.Any(folder =>
            folder.GroupId == global.Id
            && folder.Name == "Combat"));
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static void MacroLibraryStoreRepairsDuplicateIndexEntries()
{
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(
            Path.Combine(root, "library.json"),
            """
            {
              "items": [
                {
                  "id": "macro-a",
                  "name": "A",
                  "folder": "",
                  "fileName": "a.mcrx",
                  "updatedAt": "2026-07-13T12:00:00+00:00"
                },
                {
                  "id": "macro-a",
                  "name": "A ghost",
                  "folder": "",
                  "fileName": "a-ghost.mcrx",
                  "updatedAt": "2026-07-13T12:01:00+00:00"
                },
                {
                  "id": "macro-b",
                  "name": "B",
                  "folder": "",
                  "fileName": "b.mcrx",
                  "updatedAt": "2026-07-13T12:02:00+00:00"
                },
                {
                  "id": "macro-c",
                  "name": "B ghost",
                  "folder": "",
                  "fileName": "b.mcrx",
                  "updatedAt": "2026-07-13T12:03:00+00:00"
                }
              ],
              "selectedMacroId": "macro-c"
            }
            """);

        var snapshot = new MacroLibraryStore(root).Load();
        var persisted = File.ReadAllText(Path.Combine(root, "library.json"));

        Assert.Equal(2, snapshot.Items.Count);
        Assert.True(snapshot.Items.Any(item => item.Id == "macro-a" && item.FileName == "a.mcrx"));
        Assert.True(snapshot.Items.Any(item => item.Id == "macro-b" && item.FileName == "b.mcrx"));
        Assert.Equal("macro-a", snapshot.SelectedMacroId);
        Assert.DoesNotContain("a-ghost.mcrx", persisted);
        Assert.DoesNotContain("macro-c", persisted);
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static void MacroLibraryStoreCreatesEditsAndDeletesProcessGroups()
{
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        var store = new MacroLibraryStore(root);
        var group = store.CreateGroup("Photoshop", "Photoshop.exe");
        store.CreateFolder("Brushes", group.Id);
        var macro = store.CreateMacro("Brush", "Brushes", [new WaitStep(TimeSpan.FromMilliseconds(1))], group.Id);

        var edited = store.UpdateGroup(group.Id, "Adobe Photoshop", "photoshop");
        var afterEdit = store.Load();

        Assert.Equal("Adobe Photoshop", edited.Name);
        Assert.Equal("photoshop", afterEdit.Groups.Single(item => item.Id == group.Id).ProcessFilter);
        Assert.Equal(group.Id, afterEdit.Items.Single(item => item.Id == macro.Id).GroupId);
        Assert.True(afterEdit.GroupFolders.Any(folder => folder.GroupId == group.Id && folder.Name == "Brushes"));

        store.DeleteGroup(group.Id);
        var afterDelete = store.Load();

        Assert.False(afterDelete.Groups.Any(item => item.Id == group.Id));
        Assert.Equal(MacroLibraryStore.GlobalGroupId, afterDelete.Items.Single(item => item.Id == macro.Id).GroupId);
        Assert.False(afterDelete.GroupFolders.Any(folder => folder.GroupId == group.Id));
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static void MacroLibraryStoreMovesMacrosAcrossProcessGroups()
{
    var root = Path.Combine(Path.GetTempPath(), "MacroHID-tests", Guid.NewGuid().ToString("N"));
    try
    {
        var store = new MacroLibraryStore(root);
        var chrome = store.CreateGroup("Chrome", "chrome");
        var game = store.CreateGroup("Game", "game.exe");
        var alpha = store.CreateMacro("Alpha", steps: [new WaitStep(TimeSpan.FromMilliseconds(1))], groupId: chrome.Id);
        var beta = store.CreateMacro("Beta", steps: [new WaitStep(TimeSpan.FromMilliseconds(1))], groupId: chrome.Id);
        var gamma = store.CreateMacro("Gamma", steps: [new WaitStep(TimeSpan.FromMilliseconds(1))], groupId: game.Id);

        store.MoveMacro(gamma.Id, "Raid", beforeMacroId: null, groupId: chrome.Id);
        store.MoveMacro(beta.Id, "Raid", beforeMacroId: gamma.Id, groupId: chrome.Id);
        store.MoveMacro(alpha.Id, "Raid", beforeMacroId: beta.Id, groupId: chrome.Id);

        var reloaded = store.Load();
        var raidIds = reloaded.Items
            .Where(item => item.GroupId == chrome.Id && item.Folder == "Raid")
            .Select(item => item.Id)
            .ToArray();

        Assert.Equal(3, raidIds.Length);
        Assert.Equal(alpha.Id, raidIds[0]);
        Assert.Equal(beta.Id, raidIds[1]);
        Assert.Equal(gamma.Id, raidIds[2]);
        Assert.True(reloaded.GroupFolders.Any(folder => folder.GroupId == chrome.Id && folder.Name == "Raid"));
        Assert.False(reloaded.GroupFolders.Any(folder => folder.GroupId == game.Id && folder.Name == "Raid"));
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static void MacroLibraryActivationFilterUsesProcessGroupFilters()
{
    Assert.True(MacroLibraryActivationFilter.Matches("chrome", "chrome.exe"));
    Assert.True(MacroLibraryActivationFilter.Matches("", "notepad.exe"));
    Assert.True(MacroLibraryActivationFilter.Matches("chrome.exe; editor", "CHROME"));
    Assert.False(MacroLibraryActivationFilter.Matches("chrome", "notepad"));
    Assert.False(MacroLibraryActivationFilter.Matches("chrome", null));

    Assert.True(MacroLibraryActivationFilter.FiltersOverlap("", "chrome"));
    Assert.True(MacroLibraryActivationFilter.FiltersOverlap("chrome", "chrome.exe; editor"));
    Assert.False(MacroLibraryActivationFilter.FiltersOverlap("chrome", "notepad"));
}

static void MacroStudioMacroLibraryUsesFolderTree()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var displayModels = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs"));

    Assert.Contains("TreeView x:Name=\"MacroTreeView\"", libraryXaml);
    Assert.Contains("HierarchicalDataTemplate", libraryXaml);
    Assert.Contains("MacroLibraryTreeNode", displayModels);
    Assert.Contains("RefreshTree", libraryCode);
    Assert.Contains("CreateFolder", libraryCode);
    Assert.Contains("MoveMacro", libraryCode);
    Assert.Contains("MacroTreeView_Drop", libraryCode);
}

static void MacroStudioMacroLibraryPresentsDatabaseManagerHierarchy()
{
    var displayModels = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs"));
    var english = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.resx"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));
    var traditional = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-TW.resx"));

    Assert.Contains("WorkspacePanelLibrary", english);
    Assert.Contains("<value>Macro Library Manager</value>", english);
    Assert.Contains("<value>宏数据库管理</value>", simplified);
    Assert.Contains("<value>巨集資料庫管理</value>", traditional);
    Assert.Contains("ProcessGroupDatabaseSummary", displayModels);
    Assert.Contains("进程组宏库", simplified);
    Assert.Contains("行程群組巨集庫", traditional);
}

static void MacroStudioMacroLibraryUsesProgressiveDatabaseViews()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));

    Assert.Contains("BackToManagerButton", libraryXaml);
    Assert.Contains("DatabasePathBox", libraryXaml);
    Assert.Contains("ManagerOnlyControls", libraryXaml);
    Assert.Contains("DatabaseOnlyControls", libraryXaml);
    Assert.Contains("LibraryImportExportPanel", libraryXaml);
    Assert.Contains("showingDatabaseContents", libraryCode);
    Assert.Contains("EnterDatabaseView", libraryCode);
    Assert.Contains("ReturnToManagerView", libraryCode);
    Assert.Contains("ApplyProgressiveViewState", libraryCode);
    Assert.Contains("BuildManagerNodes", libraryCode);
    Assert.Contains("BuildDatabaseNodes", libraryCode);
    Assert.Contains("ImportMacroButton.IsEnabled = showingDatabaseContents", libraryCode);
    Assert.Contains("MacroTreeNode_MouseLeftButtonDown", libraryCode);
    Assert.Contains("EnterDatabaseView(node.ProcessGroup.Id)", libraryCode);
    Assert.Contains("<value>新建数据库</value>", simplified);
    Assert.Contains("<value>返回管理</value>", simplified);
}

static void MacroStudioMacroLibraryExposesProcessGroupControls()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var displayModels = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs"));
    var storeCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Core", "MacroLibraryStore.cs"));

    Assert.Contains("NewGroupButton", libraryXaml);
    Assert.Contains("GroupProcessFilterBox", libraryXaml);
    Assert.Contains("CreateGroup", libraryCode);
    Assert.Contains("UpdateGroup", libraryCode);
    Assert.Contains("DeleteGroup", libraryCode);
    Assert.Contains("public static MacroLibraryTreeNode Group", displayModels);
    Assert.Contains("MoveMacro(macroId, target.Folder, target.BeforeMacroId, target.GroupId)", libraryCode);
    Assert.Contains("public sealed record MacroLibraryGroup", storeCode);
}

static void MacroStudioMacroLibraryCanPickRunningProcessesAndExecutableFilesForGroups()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));

    Assert.Contains("SelectProcessButton", libraryXaml);
    Assert.Contains("SelectProcessFileButton", libraryXaml);
    Assert.Contains("SelectProcess_Click", libraryXaml);
    Assert.Contains("SelectProcessFile_Click", libraryXaml);
    Assert.Contains("Process.GetProcesses", libraryCode);
    Assert.Contains("ContextMenu", libraryCode);
    Assert.Contains("OpenFileDialog", libraryCode);
    Assert.Contains("Path.GetFileName", libraryCode);
    Assert.Contains("ApplySelectedGroupProcessFilter", libraryCode);
    Assert.Contains("SelectProcess", simplified);
    Assert.Contains("SelectProcessFile", simplified);
}

static void MacroStudioListenersApplyProcessGroupFilters()
{
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));

    Assert.Contains("EffectiveProcessFilter", mainWindowCode);
    Assert.Contains("GroupProcessFilter", mainWindowCode);
    Assert.Contains("MacroLibraryActivationFilter.Matches", mainWindowCode);
    Assert.Contains("activeTriggeredControllerIds", mainWindowCode);
    Assert.Contains("MacroLibraryActivationFilter.FiltersOverlap", mainWindowCode);
    Assert.DoesNotContain("document.Playback.ProcessFilter ?? string.Empty", mainWindowCode);
}

static void MacroStudioMacroLibrarySupportsBatchMacroImport()
{
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));

    Assert.Contains("Multiselect = true", libraryCode);
    Assert.Contains("ImportMacroFiles(dialog.FileNames)", libraryCode);
    Assert.Contains("ConversionSmartImported", libraryCode);
    Assert.Contains("ConversionBatchImportFailed", libraryCode);
    Assert.Contains("<value>已导入 {0} 个宏（选择 {1} 个文件，自动识别 {2} 个子宏）。</value>", simplified);
    Assert.DoesNotContain("ImportRazerModules", simplified);
    Assert.DoesNotContain("雷云模块", simplified);
}

static void MacroStudioRemapsNestedMacroCallsWhenImportingMcrxFiles()
{
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var storeCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Core", "MacroLibraryStore.cs"));
    var serializerCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Core", "McrxSerializer.cs"));
    var parserCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Core", "McrxParser.cs"));
    var modelCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Core", "MacroModel.cs"));

    Assert.Contains("string? Id = null", modelCode);
    Assert.Contains("root[\"id\"] = document.Id", serializerCode);
    Assert.Contains("root.TryGetProperty(\"id\"", parserCode);
    Assert.Contains("ImportMacros(", storeCode);
    Assert.Contains("MacroCallRewriter.RemapReferences", storeCode);
    Assert.Contains("RewriteToLibraryNames", File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Core", "MacroCallRewriter.cs")));
    Assert.Contains("extraReferenceMap", storeCode);
    Assert.Contains("LoadNeighborLibraryReferenceMap", libraryCode);
    Assert.Contains("CollectReferencedMcrxDocuments", libraryCode);
    Assert.Contains("ImportMacros(", libraryCode);
    Assert.Contains("BeginExport", libraryCode);
    Assert.Contains("MacroLibraryExportWriter", libraryCode);
}

static void MacroStudioMacroLibraryRightClickDeleteKeepsItsTargetAndReportsFailures()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));

    Assert.Contains("Opened=\"MacroTreeContextMenu_Opened\"", libraryXaml);
    Assert.Contains("Closed=\"MacroTreeContextMenu_Closed\"", libraryXaml);
    Assert.Contains("contextMenuTargetNode = node", libraryCode);
    Assert.Contains("DeleteNode(contextMenuTargetNode ?? GetSelectedNode())", libraryCode);
    Assert.Contains("MacroDeleted?.Invoke(item.Id)", libraryCode);
    Assert.DoesNotContain("MacroDeleted?.Invoke(state.SelectedMacroId)", libraryCode);
    Assert.Contains("DeleteDatabaseConfirm", libraryCode);
    Assert.Contains("ReportDeleteFailure", libraryCode);
    Assert.Contains("OnLibraryStructureEdited();", mainWindowCode);
    Assert.Contains("<value>删除宏数据库“{0}”？其中的宏将移回“全局”数据库。</value>", simplified);
    Assert.Contains("<value>删除失败：{0}</value>", simplified);
}

static void MacroStudioMacroLibraryDefersListeningRefreshWhileRenaming()
{
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var appCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "App.xaml.cs"));

    Assert.Contains("if (renamingNode is not null)", libraryCode);
    Assert.Contains("refreshTreeAfterRename = true", libraryCode);
    Assert.Contains("QueueCommitRename(node)", libraryCode);
    Assert.Contains("DispatcherPriority.Input", libraryCode);
    Assert.Contains("RefreshAfterRenameIfNeeded", libraryCode);
    Assert.Contains("dispatcherErrorDialogPending", appCode);
    Assert.Contains("e.Handled = true", appCode);
    Assert.Contains("DispatcherPriority.ContextIdle", appCode);
    Assert.DoesNotContain("Log($\"[UI ERROR] {inner.GetType().Name}: {inner.Message}\\nStack (first 5):\\n{string.Join(\"\\n\", inner.StackTrace?.Split('\\n').Take(5) ?? [])}\");\n        DialogOwnerService.MessageBoxSafe", appCode);
}

static void MacroStudioRenameUsesThemedInlineTextBox()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var styleStart = libraryXaml.IndexOf("x:Key=\"ExplorerRenameTextBoxStyle\"", StringComparison.Ordinal);
    Assert.True(styleStart >= 0);
    var styleEnd = libraryXaml.IndexOf("</Style>", styleStart, StringComparison.Ordinal);
    Assert.True(styleEnd > styleStart);
    var style = libraryXaml[styleStart..styleEnd];

    Assert.Contains("Property=\"Background\" Value=\"{DynamicResource ControlBackground}\"", style);
    Assert.Contains("Property=\"Foreground\" Value=\"{DynamicResource PrimaryText}\"", style);
    Assert.Contains("Property=\"CaretBrush\" Value=\"{DynamicResource PrimaryText}\"", style);
    Assert.Contains("BorderBrush=\"{DynamicResource Accent}\"", style);
    Assert.Contains("CornerRadius=\"6\"", style);
    Assert.Contains("PART_ContentHost", style);
    Assert.Contains("IsRenaming", style);

    Assert.Contains("x:Name=\"RenameTextBox\"", libraryXaml);
    Assert.Contains("Style=\"{StaticResource ExplorerRenameTextBoxStyle}\"", libraryXaml);
    var treeRenameStart = libraryXaml.IndexOf("x:Name=\"RenameTextBox\"", StringComparison.Ordinal);
    var treeRenameEnd = libraryXaml.IndexOf("/>", treeRenameStart, StringComparison.Ordinal);
    Assert.True(treeRenameEnd > treeRenameStart);
    Assert.Contains("Style=\"{StaticResource ExplorerRenameTextBoxStyle}\"", libraryXaml[treeRenameStart..treeRenameEnd]);
}

static void MacroStudioPolishesInputChromeMenusAndEmptyStates()
{
    var sharedStyles = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "SharedStyles.xaml"));
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var sequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml"));
    var playbackXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PlaybackPanel.xaml"));
    var playbackCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PlaybackPanel.xaml.cs"));
    var stepSequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var displayModels = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs"));
    var pickerXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "WindowTargetPickerDialog.xaml"));
    var english = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.resx"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));
    var traditional = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-TW.resx"));

    Assert.Contains("x:Name=\"PART_ContentHost\"", sharedStyles);
    Assert.Contains("CornerRadius=\"11\"", sharedStyles);
    Assert.Contains("Padding\" Value=\"10,0\"", sharedStyles);
    Assert.Contains("VerticalAlignment=\"Center\"", sharedStyles);
    Assert.Contains("VerticalScrollBarVisibility\" Value=\"Disabled\"", sharedStyles);
    Assert.Contains("x:Key=\"PlaceholderHintStyle\"", sharedStyles);
    Assert.Contains("x:Key=\"ToolToggleButton\"", sharedStyles);
    Assert.Contains("x:Key=\"MenuItemSubmenuHeaderTemplate\"", sharedStyles);
    Assert.Contains("Property=\"Role\" Value=\"SubmenuHeader\"", sharedStyles);
    Assert.Contains("Text=\"{TemplateBinding InputGestureText}\"", sharedStyles);
    Assert.Contains("TargetType=\"{x:Type Slider}\"", sharedStyles);
    Assert.Contains("Style=\"{StaticResource ComboBoxEditableTextBoxStyle}\"", sharedStyles);

    Assert.Contains("x:Name=\"MacroSearchPlaceholderText\"", libraryXaml);
    Assert.Contains("x:Name=\"GroupProcessFilterPlaceholderText\"", libraryXaml);
    Assert.Contains("Style=\"{StaticResource ToolToggleButton}\"", sequenceXaml);
    Assert.Contains("x:Name=\"TriggerCaptureHintText\"", playbackXaml);
    Assert.Contains("x:Name=\"TriggerTextBox\"", playbackXaml);
    Assert.Contains("Tag = \"Capturing\"", playbackCode);
    Assert.Contains("x:Name=\"EmptySequenceOverlay\"", stepSequenceXaml);
    Assert.Contains("EmptySequenceOverlay.Visibility", stepSequenceCode);
    Assert.Contains("x:Name=\"FilterPlaceholderText\"", pickerXaml);

    Assert.DoesNotContain("if (!string.IsNullOrWhiteSpace(Trigger)) return \"未监听\";", displayModels);
    Assert.Contains("name=\"CaptureTriggerHint\"", english);
    Assert.Contains("<value>按下触发键…</value>", simplified);
    Assert.Contains("<value>按下觸發鍵…</value>", traditional);
}

static void MacroStudioUsesFluentWindowChromeAndThemedDialogs()
{
    var mainWindowXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var sharedStyles = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "SharedStyles.xaml"));
    var chromeCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ThemedDialogChrome.cs"));
    var pickerCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "WindowTargetPickerDialog.xaml.cs"));
    var colorCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "RgbColorPickerDialog.xaml.cs"));
    var appearanceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionAppearanceDialog.xaml.cs"));
    var thenActionsCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ThenActionsEditorWindow.xaml.cs"));
    var appXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "App.xaml"));

    Assert.Contains("Segoe UI Variable, Segoe UI", mainWindowXaml);
    Assert.Contains("Content=\"&#xE921;\"", mainWindowXaml);
    Assert.Contains("Content=\"&#xE922;\"", mainWindowXaml);
    Assert.Contains("Content=\"&#xE8BB;\"", mainWindowXaml);
    Assert.Contains("RefreshWindowChromeButtons", mainWindowCode);
    Assert.Contains("\\uE708", mainWindowCode);
    Assert.Contains("x:Key=\"ThemedDialogRootStyle\"", sharedStyles);
    Assert.Contains("ThemedDialogChrome.Apply", pickerCode);
    Assert.Contains("ThemedDialogChrome.Apply", colorCode);
    Assert.Contains("ThemedDialogChrome.Apply", appearanceCode);
    Assert.Contains("ThemedDialogChrome.Apply", thenActionsCode);
    Assert.Contains("WindowStyle = WindowStyle.None", chromeCode);
    Assert.Contains("AllowsTransparency = true", chromeCode);
    Assert.Contains("Segoe UI Variable, Segoe UI", appXaml);
}

static void MacroStudioMacroLibrarySupportsExplorerRenameCopyAndPaste()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var storeCode = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Core", "MacroLibraryStore.cs"));
    var displayModels = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs"));

    Assert.Contains("MacroTreeNode_MouseLeftButtonDown", libraryXaml);
    Assert.Contains("RenameTextBox", libraryXaml);
    Assert.Contains("CopyMenuItem", libraryXaml);
    Assert.Contains("PasteMenuItem", libraryXaml);
    Assert.Contains("MacroTreeView_KeyDown", libraryXaml);
    Assert.Contains("BeginRename", libraryCode);
    Assert.Contains("CommitRename", libraryCode);
    Assert.Contains("CopySelectionToClipboard", libraryCode);
    Assert.Contains("PasteClipboard", libraryCode);
    Assert.Contains("RenameMacro", storeCode);
    Assert.Contains("RenameFolder", storeCode);
    Assert.Contains("IsRenaming", displayModels);
}

static void MacroStudioMacroLibraryToolbarUsesNewDropdownOnly()
{
    var xaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var code = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var mainWindow = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var displayModels = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs"));

    Assert.Contains("x:Name=\"NewMacroMenuButton\"", xaml);
    Assert.Contains("ToolbarNewMacroMenuItem", xaml);
    Assert.Contains("ToolbarNewConditionMacroMenuItem", xaml);
    Assert.Contains("NewConditionMacro_Click", code);
    Assert.Contains("MacroKind.Condition", code);
    Assert.Contains("SelectLibraryMacro", code);
    Assert.Contains("InsertConditionMacroRequested", code);
    Assert.Contains("InsertedMacroCall", mainWindow);
    Assert.Contains("InsertConditionPack", mainWindow);
    Assert.Contains("InsertConditionPack(pack, document.Name)", mainWindow);
    Assert.Contains("EnsureUniqueConditionName", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs")));
    Assert.Contains("item.Name = name", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs")));
    Assert.Contains("INotifyPropertyChanged", File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs")));
    Assert.Contains("ConditionMacroBrush", displayModels);
    Assert.Contains("ToolbarNewFolderMenuItem", xaml);
    Assert.DoesNotContain("x:Name=\"CopyMacroButton\"", xaml);
    Assert.DoesNotContain("x:Name=\"PasteMacroButton\"", xaml);
    Assert.DoesNotContain("x:Name=\"DeleteMacroButton\"", xaml);
    Assert.DoesNotContain("x:Name=\"NewFolderButton\"", xaml);
}

static void MacroStudioExplorerContextMenuSwitchesByTargetKind()
{
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    Assert.Contains("ConfigureExplorerContextMenu", libraryCode);
    Assert.Contains("ExplorerExportFolderMenuItem", libraryXaml);
    Assert.Contains("ExplorerExportMacroMenuItem", libraryXaml);
    Assert.DoesNotContain("x:Name=\"ExplorerOpenMenuItem\"", libraryXaml);
    Assert.DoesNotContain("x:Name=\"ExplorerDuplicateMenuItem\"", libraryXaml);
    Assert.DoesNotContain("x:Name=\"ExplorerSelectAllMenuItem\"", libraryXaml);
}

static void MacroStudioMacroLibraryUsesDynamicThemeTextColors()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var displayModels = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs"));
    var sharedStyles = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Themes", "SharedStyles.xaml"));

    Assert.Contains("Foreground=\"{DynamicResource PrimaryText}\"", libraryXaml);
    Assert.DoesNotContain("Foreground=\"{Binding TitleBrush}\"", libraryXaml);
    Assert.DoesNotContain("TitleBrush", displayModels);
    Assert.DoesNotContain("TextBrush", displayModels);
    Assert.Contains("TargetType=\"{x:Type ToolTip}\"", sharedStyles);
    Assert.Contains("Background=\"{DynamicResource ControlBackground}\"", sharedStyles);
    Assert.Contains("TextElement.Foreground=\"{TemplateBinding Foreground}\"", sharedStyles);
    Assert.Contains("x:Key=\"HorizontalScrollThumb\"", sharedStyles);
    Assert.Contains("Property=\"Orientation\" Value=\"Horizontal\"", sharedStyles);
}

static void MacroStudioMacroLibraryScrollbarDragIsNotCapturedAsMacroDrag()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));

    Assert.Contains("ScrollViewer.VerticalScrollBarVisibility=\"Auto\"", libraryXaml);
    Assert.Contains("ScrollViewer.CanContentScroll=\"False\"", libraryXaml);
    Assert.Contains("IsScrollbarDragSource", libraryCode);
    Assert.Contains("FindVisualParent<ScrollBar>", libraryCode);
    Assert.Contains("FindVisualParent<Thumb>", libraryCode);
    Assert.Contains("FindVisualParent<TreeViewItem>", libraryCode);
    Assert.Contains("treeViewItem.DataContext is not MacroLibraryTreeNode { Item: { } item }", libraryCode);
    Assert.DoesNotContain("MacroTreeView.SelectedItem is not MacroLibraryTreeNode { Item: { } item }", libraryCode);
}

static void MacroStudioMacroLibraryKeepsViewportStableWhileRefreshingAndDragging()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var displayModels = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs"));

    Assert.Contains("<Grid.RowDefinitions>", libraryXaml);
    Assert.Contains("Grid.Row=\"1\"", libraryXaml);
    Assert.Contains("MinHeight=\"144\"", libraryXaml);
    Assert.Contains("LibraryToolsScrollViewer", libraryXaml);
    Assert.Contains("PreviewMouseWheel=\"MacroTreeView_PreviewMouseWheel\"", libraryXaml);
    Assert.Contains("DragOver=\"MacroTreeView_DragOver\"", libraryXaml);

    Assert.Contains("CaptureExpandedFolders", libraryCode);
    Assert.Contains("RestoreMacroTreeScroll", libraryCode);
    Assert.Contains("GetMacroTreeScrollViewer", libraryCode);
    Assert.Contains("WM_MOUSEWHEEL", libraryCode);
    Assert.Contains("ScrollMacroTreeByWheelDelta", libraryCode);
    Assert.Contains("WM_MOUSEWHEEL_LOW_LEVEL", libraryCode);
    Assert.Contains("StartLibraryDragWheelHook", libraryCode);
    Assert.Contains("StopLibraryDragWheelHook", libraryCode);
    Assert.Contains("LibraryDragMouseHookCallback", libraryCode);
    Assert.DoesNotContain("IsExpanded = IsFolder;", displayModels);
}

static void MacroStudioMacroLibraryAcceptsDragDropsAfterWheelScrolling()
{
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));

    Assert.Contains("e.Effects = DragDropEffects.Move", libraryCode);
    Assert.Contains("ComboBoxItem Tag=\"manual\"", libraryXaml);
    Assert.Contains("GetMacroDropTarget(e.GetPosition(MacroTreeView), macroId)", libraryCode);
    Assert.Contains("MoveMacro(macroId, target.Folder, target.BeforeMacroId, target.GroupId)", libraryCode);
    Assert.Contains("SelectLibrarySortMode(\"manual\")", libraryCode);
    Assert.Contains("GetNextMacroIdInFolder", libraryCode);
    Assert.Contains("e.Effects = DragDropEffects.Move", libraryCode.Substring(libraryCode.IndexOf("private void MacroTreeView_Drop", StringComparison.Ordinal)));
}

static void MacroStudioMacroLibraryIgnoresBlankDragDropTargets()
{
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var targetMethodStart = libraryCode.IndexOf("private MacroLibraryDropTarget GetMacroDropTarget", StringComparison.Ordinal);
    var targetMethodEnd = libraryCode.IndexOf("private string? GetNextMacroIdInFolder", StringComparison.Ordinal);
    var targetMethod = libraryCode[targetMethodStart..targetMethodEnd];
    var dragOverMethodStart = libraryCode.IndexOf("private void MacroTreeView_DragOver", StringComparison.Ordinal);
    var dragOverMethodEnd = libraryCode.IndexOf("private IntPtr MacroTreeWndProc", StringComparison.Ordinal);
    var dragOverMethod = libraryCode[dragOverMethodStart..dragOverMethodEnd];

    Assert.Contains("return MacroLibraryDropTarget.NoOp;", targetMethod);
    Assert.DoesNotContain("return new MacroLibraryDropTarget(string.Empty, null);", targetMethod);
    Assert.Contains("var target = GetMacroDropTarget(e.GetPosition(MacroTreeView), macroId);", dragOverMethod);
    Assert.Contains("target.IsNoOp ? DragDropEffects.None : DragDropEffects.Move", dragOverMethod);
}

static void MacroStudioMacroLibraryThrottlesEdgeAutoscrollWhileDragging()
{
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var autoScrollStart = libraryCode.IndexOf("private void AutoScrollMacroTree", StringComparison.Ordinal);
    var autoScrollEnd = libraryCode.IndexOf("private void ScrollMacroTreeByWheelDelta", StringComparison.Ordinal);
    var autoScrollMethod = libraryCode[autoScrollStart..autoScrollEnd];

    Assert.Contains("LibraryAutoScrollIntervalMilliseconds", libraryCode);
    Assert.Contains("lastLibraryAutoScrollTick", libraryCode);
    Assert.Contains("Environment.TickCount64", autoScrollMethod);
    Assert.Contains("now - lastLibraryAutoScrollTick < LibraryAutoScrollIntervalMilliseconds", autoScrollMethod);
}

static void MacroStudioMacroLibraryShowsDragDropTargetIndicators()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var displayModels = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs"));

    Assert.Contains("DropBeforeVisibility", libraryXaml);
    Assert.Contains("DropAfterVisibility", libraryXaml);
    Assert.Contains("DropIntoVisibility", libraryXaml);
    Assert.Contains("DragLeave=\"MacroTreeView_DragLeave\"", libraryXaml);
    Assert.Contains("MacroLibraryDropIndicator", displayModels);
    Assert.Contains("DropIndicator", displayModels);
    Assert.Contains("SetMacroDropIndicator(target)", libraryCode);
    Assert.Contains("ClearMacroDropIndicator", libraryCode);
    Assert.Contains("MacroLibraryDropIndicator.Into", libraryCode);
    Assert.Contains("MacroLibraryDropIndicator.Before", libraryCode);
    Assert.Contains("MacroLibraryDropIndicator.After", libraryCode);
}

static void MacroActionTemplatesCreatePlayablePressReleaseSteps()
{
    var delay = Assert.IsType<WaitStep>(MacroActionTemplateFactory.CreateSteps(MacroActionTemplateKind.Delay)[0]);
    Assert.Equal(TimeSpan.FromMilliseconds(100), delay.Duration);

    var keySteps = MacroActionTemplateFactory.CreateSteps(MacroActionTemplateKind.Keyboard);
    Assert.Equal(3, keySteps.Count);
    Assert.Equal(KeyActionKind.Down, Assert.IsType<KeyStep>(keySteps[0]).Kind);
    Assert.Equal(TimeSpan.Zero, Assert.IsType<KeyStep>(keySteps[0]).Hold);
    Assert.Equal(TimeSpan.FromMilliseconds(5), Assert.IsType<WaitStep>(keySteps[1]).Duration);
    Assert.Equal(KeyActionKind.Up, Assert.IsType<KeyStep>(keySteps[2]).Kind);
    Assert.Equal(TimeSpan.Zero, Assert.IsType<KeyStep>(keySteps[2]).Hold);

    var mouseSteps = MacroActionTemplateFactory.CreateSteps(MacroActionTemplateKind.MouseButton);
    Assert.Equal(3, mouseSteps.Count);
    Assert.Equal(ButtonActionKind.Down, Assert.IsType<MouseButtonStep>(mouseSteps[0]).Kind);
    Assert.Equal(TimeSpan.Zero, Assert.IsType<MouseButtonStep>(mouseSteps[0]).Hold);
    Assert.Equal(TimeSpan.FromMilliseconds(5), Assert.IsType<WaitStep>(mouseSteps[1]).Duration);
    Assert.Equal(ButtonActionKind.Up, Assert.IsType<MouseButtonStep>(mouseSteps[2]).Kind);

    var pixel = Assert.IsType<PixelWhenStep>(
        MacroActionTemplateFactory.CreateSteps(MacroActionTemplateKind.Pixel)[0]);
    Assert.Equal(3, pixel.ThenSteps.Count);
    Assert.Equal(TimeSpan.FromMilliseconds(5), Assert.IsType<WaitStep>(pixel.ThenSteps[1]).Duration);

    var move = Assert.IsType<MouseMoveStep>(MacroActionTemplateFactory.CreateSteps(MacroActionTemplateKind.MouseMove)[0]);
    Assert.Equal(MouseMoveMode.Relative, move.Mode);

    var windowActivate = Assert.IsType<WindowActivateStep>(
        MacroActionTemplateFactory.CreateSteps(MacroActionTemplateKind.WindowActivate)[0]);
    Assert.Equal("YuanShen.exe", windowActivate.ProcessName);
    Assert.Equal(TimeSpan.FromSeconds(3), windowActivate.Timeout);

    var ocrExtract = Assert.IsType<OcrExtractTextStep>(
        MacroActionTemplateFactory.CreateSteps(MacroActionTemplateKind.OcrExtractText)[0]);
    Assert.True(ocrExtract.UseRegex);
    Assert.Equal(1, ocrExtract.CaptureGroup);

    var ocrClick = Assert.IsType<OcrClickStep>(MacroActionTemplateFactory.CreateSteps(MacroActionTemplateKind.OcrClick)[0]);
    Assert.Equal(MouseButton.Left, ocrClick.Button);
    Assert.Equal(1, ocrClick.ClickCount);
    Assert.Equal(TimeSpan.FromMilliseconds(20), ocrClick.Hold);

    var text = Assert.IsType<TextStep>(MacroActionTemplateFactory.CreateSteps(MacroActionTemplateKind.Text)[0]);
    Assert.Equal("text", text.Text);
    var comment = Assert.IsType<CommentStep>(MacroActionTemplateFactory.CreateSteps(MacroActionTemplateKind.Comment)[0]);
    Assert.Equal("注释", comment.Text);

    var repeat = Assert.IsType<RepeatStep>(MacroActionTemplateFactory.CreateSteps(MacroActionTemplateKind.Loop)[0]);
    Assert.Equal(2, repeat.Count);
    Assert.Equal(0, repeat.Steps.Count);
    Assert.IsType<StopCurrentSequenceStep>(MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.StopCurrent));
    Assert.IsType<StopCurrentIterationStep>(MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.StopIteration));
    Assert.IsType<StopAllSequencesStep>(MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.StopAll));

    var document = new MacroDocument(
        Version: 1,
        Name: "templates",
        Steps:
        [
            delay,
            .. keySteps,
            .. mouseSteps,
            move,
            windowActivate,
            ocrExtract,
            ocrClick,
            text,
            comment,
            repeat
        ]);
    var roundTrip = McrxParser.Parse(McrxSerializer.Serialize(document));
    Assert.Equal(14, roundTrip.Steps.Count);
    Assert.False(roundTrip.Steps.OfType<KeyStep>().Any(step => step.Kind == KeyActionKind.Tap));
    Assert.False(roundTrip.Steps.OfType<MouseButtonStep>().Any(step => step.Kind == ButtonActionKind.Click));
}

static bool ContainsTapOrClick(IEnumerable<MacroStep> steps)
{
    foreach (var step in steps)
    {
        switch (step)
        {
            case KeyStep { Kind: KeyActionKind.Tap }:
            case MouseButtonStep { Kind: ButtonActionKind.Click }:
            case ConsumerStep { Kind: ButtonActionKind.Click }:
                return true;
            case RepeatStep repeat when ContainsTapOrClick(repeat.Steps):
                return true;
            case PixelWhenStep pixel when ContainsTapOrClick(pixel.ThenSteps):
                return true;
        }
    }

    return false;
}

static T GetPrivateField<T>(object target, string name)
{
    var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException($"Missing private field '{name}'.");
    return field.GetValue(target) is T value
        ? value
        : throw new InvalidOperationException($"Private field '{name}' has unexpected type.");
}

static void InvokePrivate(object target, string name)
{
    var method = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException($"Missing private method '{name}'.");
    method.Invoke(target, []);
}

static void EmbeddedConverterReportsSyntaxImportFailuresWithSourceLines()
{
    const string malformedJson = """
    {
      "version": 1,
      "name": "broken",
      "steps": [
        { "type": "key.down", "key": "A" },
        { "type": "wait", "ms": }
      ]
    }
    """;

    MacroImportException? jsonFailure = null;
    try
    {
        MacroConversionService.ImportToMcrx(new MacroImportRequest(malformedJson, "broken.mcrx"));
    }
    catch (MacroImportException ex)
    {
        jsonFailure = ex;
    }

    Assert.True(jsonFailure is not null);
    Assert.Equal(6, jsonFailure!.LineNumber);
    Assert.True(jsonFailure.ColumnNumber > 0);
    Assert.Contains("\"type\": \"wait\"", jsonFailure.SourceLine ?? string.Empty);
    Assert.Equal(MacroConversionFormat.MacroHidMcrx, jsonFailure.SourceFormat);

    const string malformedXml = """
    <Macro>
      <Name>broken</Name>
      <MacroEvents>
        <MacroEvent><Type>0</Type></MacroEvent>
      </MacroEventsX>
    </Macro>
    """;
    MacroImportException? xmlFailure = null;
    try
    {
        MacroConversionService.ImportToMcrx(new MacroImportRequest(
            malformedXml,
            "broken.xml",
            MacroConversionFormat.RazerSynapseXml));
    }
    catch (MacroImportException ex)
    {
        xmlFailure = ex;
    }

    Assert.True(xmlFailure is not null);
    Assert.True(xmlFailure!.LineNumber >= 5);
    Assert.True(xmlFailure.ColumnNumber > 0);
    Assert.Contains("MacroEventsX", xmlFailure.SourceLine ?? string.Empty);

    const string malformedGIMacros = """
    [
      ["wait", 10],
      ["kd", "A"
    ]
    """;
    MacroImportException? giFailure = null;
    try
    {
        MacroConversionService.ImportToMcrx(new MacroImportRequest(malformedGIMacros, "broken.json"));
    }
    catch (MacroImportException ex)
    {
        giFailure = ex;
    }

    Assert.True(giFailure is not null);
    Assert.Equal(MacroConversionFormat.GIMacrosJson, giFailure!.SourceFormat);
    Assert.True(giFailure.LineNumber >= 3);
    Assert.Contains("kd", giFailure.SourceLine ?? string.Empty);
}

static void EmbeddedConverterLocatesSemanticMcrxFailures()
{
    const string semanticFailure = """
    {
      "version": 1,
      "name": "semantic failure",
      "steps": [
        { "type": "not.real" }
      ]
    }
    """;

    MacroImportException? failure = null;
    try
    {
        MacroConversionService.ImportToMcrx(new MacroImportRequest(semanticFailure, "semantic.mcrx"));
    }
    catch (MacroImportException ex)
    {
        failure = ex;
    }

    Assert.True(failure is not null);
    Assert.Equal(5, failure!.LineNumber);
    Assert.Contains("not.real", failure.SourceLine ?? string.Empty);
    Assert.Contains("Unsupported macro step type", failure.Reason);
}

static void MacroLibraryStorePersistsEditLocks()
{
    var root = Path.Combine(Path.GetTempPath(), "macrohid-lock-tests", Guid.NewGuid().ToString("N"));
    try
    {
        var store = new MacroLibraryStore(root);
        var created = store.CreateMacro(new MacroDocument(
            1,
            "locked",
            PlaybackSettings.Default,
            [new WaitStep(TimeSpan.FromMilliseconds(1))]));
        var locked = store.SetMacroLocked(created.Id, true);

        Assert.True(locked.IsLocked);
        Assert.True(store.Load().Items.Single(item => item.Id == created.Id).IsLocked);
        Assert.Throws<InvalidOperationException>(() => store.SaveMacro(
            created.Id,
            new MacroDocument(1, "changed", PlaybackSettings.Default, [])));
        Assert.Throws<InvalidOperationException>(() => store.RenameMacro(created.Id, "changed"));
        Assert.Throws<InvalidOperationException>(() => store.DeleteMacro(created.Id));

        var copy = store.DuplicateMacro(created.Id, "editable copy");
        Assert.False(copy.IsLocked);
        store.SaveMacro(copy.Id, new MacroDocument(1, "editable copy", PlaybackSettings.Default, []));

        var unlocked = store.SetMacroLocked(created.Id, false);
        Assert.False(unlocked.IsLocked);
        store.RenameMacro(created.Id, "unlocked");
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static void ImportedConditionalMacrosExecuteThenActions()
{
    const string conditionalMacro = """
    {
      "version": 1,
      "name": "imported condition",
      "steps": [
        { "type": "wait", "ms": 30 },
        { "type": "key.down", "key": "A" }
      ],
      "conditions": [
        {
          "id": "imported-condition",
          "name": "pixel match",
          "startStep": 0,
          "endStep": 1,
          "startPath": "0",
          "endPath": "1",
          "type": "pixel",
          "x": 10,
          "y": 20,
          "r": 1,
          "g": 2,
          "b": 3,
          "then": [
            { "type": "key.down", "key": "B" }
          ]
        }
      ]
    }
    """;

    var imported = MacroConversionService.ImportToMcrx(new MacroImportRequest(conditionalMacro, "conditional.mcrx"));
    Assert.Single(imported.Document.EffectiveConditions);

    var matchingSink = new RecordingInputSink();
    using (var matchingExecutor = new MacroPlaybackExecutor(matchingSink, livePixelEvaluator: _ => true))
    {
        var result = matchingExecutor.RunAsync(
            imported.Document,
            new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.Live, NoWait: false),
            CancellationToken.None).GetAwaiter().GetResult();
        Assert.Equal(PlaybackRunStatus.Completed, result.Status);
    }

    Assert.True(matchingSink.Actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
    Assert.True(matchingSink.Actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None)));

    var nonMatchingSink = new RecordingInputSink();
    using (var nonMatchingExecutor = new MacroPlaybackExecutor(nonMatchingSink, livePixelEvaluator: _ => false))
    {
        nonMatchingExecutor.RunAsync(
            imported.Document,
            new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.Live, NoWait: false),
            CancellationToken.None).GetAwaiter().GetResult();
    }

    Assert.True(nonMatchingSink.Actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
    Assert.False(nonMatchingSink.Actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None)));
}

static void MacroStudioMacroLibrarySupportsExplorerMultiSelectAndViewModes()
{
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var mainWindowCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var displayModels = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "DisplayModels.cs"));
    var simplified = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));

    Assert.Contains("x:Name=\"ExplorerListView\"", libraryXaml);
    Assert.Contains("SelectionMode=\"Extended\"", libraryXaml);
    Assert.Contains("Background=\"Transparent\"", libraryXaml);
    Assert.Contains("Foreground=\"{DynamicResource PrimaryText}\"", libraryXaml);
    Assert.Contains("x:Name=\"ItemRoot\"", libraryXaml);
    Assert.Contains("Value=\"{DynamicResource Selection}\"", libraryXaml);
    Assert.Contains("x:Name=\"LibraryViewBox\"", libraryXaml);
    Assert.Contains("Tag=\"details\"", libraryXaml);
    Assert.Contains("Tag=\"list\"", libraryXaml);
    Assert.Contains("Tag=\"smallIcons\"", libraryXaml);
    Assert.Contains("Tag=\"largeIcons\"", libraryXaml);
    Assert.Contains("ExplorerListView.SelectAll()", libraryCode);
    Assert.Contains("ExplorerViewMenuItem", libraryXaml);
    Assert.Contains("ExplorerSortMenuItem", libraryXaml);
    Assert.Contains("ExplorerToggleLockMenuItem", libraryXaml);
    Assert.Contains("ExplorerRefreshMenuItem", libraryXaml);
    Assert.Contains("UpFolderButton", libraryXaml);
    Assert.Contains("ToolTip=\"返回上级\"", libraryXaml);
    Assert.Contains("AutomationProperties.Name", libraryXaml);
    Assert.Contains("ScrollViewer.IsDeferredScrollingEnabled=\"False\"", libraryXaml);
    Assert.Contains("ScrollViewer.PanningMode=\"Both\"", libraryXaml);
    Assert.Contains("PreviewMouseWheel=\"ExplorerListView_PreviewMouseWheel\"", libraryXaml);
    Assert.Contains("QueueExplorerHorizontalScroll", libraryCode);
    Assert.Contains("WM_MOUSEHWHEEL", libraryCode);
    Assert.Contains("GetSelectedExplorerNodes", libraryCode);
    Assert.Contains("ExplorerListView.SelectAll()", libraryCode);
    Assert.Contains("LibraryItemsDeleteRequested", libraryCode);
    Assert.Contains("MacroLockChanged", libraryCode);
    Assert.Contains("is not string[] macroIds", libraryCode);
    Assert.Contains("currentDatabaseFolder", libraryCode);
    Assert.Contains("LibraryPanel.LibraryItemsDeleteRequested += OnLibraryItemsDeleteRequested", mainWindowCode);
    Assert.Contains("LibraryPanel.MacroLockChanged += OnLibraryMacroLockChanged", mainWindowCode);
    Assert.Contains("ExplorerTypeText", displayModels);
    Assert.Contains("\"\\uE8B7\"", displayModels);
    Assert.Contains("<value>详细信息</value>", simplified);
    Assert.Contains("<value>大图标</value>", simplified);
}

static void MacroStudioLocksEveryMacroEditingSurface()
{
    var mainWindow = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var sequenceXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml"));
    var sequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "SequencePanel.xaml.cs"));
    var stepSequenceCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "StepSequencePanel.xaml.cs"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));
    var jsonCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "McrxJsonPanel.xaml.cs"));
    var playbackCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "PlaybackPanel.xaml.cs"));
    var actionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ActionPalettePanel.xaml.cs"));

    Assert.Contains("MacroLockButton", sequenceXaml);
    Assert.Contains("EditLockChanged", sequenceCode);
    Assert.Contains("SetMacroLocked", mainWindow);
    Assert.Contains("SequencePanelControl.SetReadOnly", mainWindow);
    Assert.Contains("ConditionPanel.SetReadOnly", mainWindow);
    Assert.Contains("JsonPanel.SetReadOnly", mainWindow);
    Assert.Contains("PlaybackPanelControl.SetReadOnly", mainWindow);
    Assert.Contains("ActionPalette.SetReadOnly", mainWindow);
    Assert.Contains("if (isReadOnly) return", stepSequenceCode);
    Assert.Contains("if (isReadOnly) return", conditionCode);
    Assert.Contains("MacroEditor.IsReadOnly", jsonCode);
    Assert.Contains("CaptureTriggerButton.IsEnabled = !value", playbackCode);
    Assert.Contains("BasicCommandGrid.IsEnabled = !value", actionCode);
}

static void MacroStudioScopesDeleteShortcutsAndPreservesImportedConditions()
{
    var mainWindow = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var libraryCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var libraryXaml = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml"));
    var conditionCode = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ConditionDirectivePanel.xaml.cs"));

    Assert.Contains("e.Key == Key.Delete && modifiers == ModifierKeys.None", libraryCode);
    Assert.Contains("modifiers == ModifierKeys.Control && e.Key == Key.D", libraryCode);
    Assert.Contains("modifiers == ModifierKeys.Control && e.Key == Key.N", libraryCode);
    Assert.Contains("InputGestureText=\"Delete\"", libraryXaml);
    Assert.Contains("SequencePanelControl.IsKeyboardFocusWithin", mainWindow);
    Assert.Contains("ConditionPanel.IsKeyboardFocusWithin", mainWindow);
    Assert.Contains("ConditionPanel.HasValidationErrors", mainWindow);
    Assert.Contains("public bool HasValidationErrors", conditionCode);
    Assert.Contains("SaveActiveEditorBeforeSwitch", mainWindow);
    Assert.Contains("autoSaveTimer.Stop()", mainWindow);

    var importIndex = mainWindow.IndexOf("private void OnImportApplied", StringComparison.Ordinal);
    var undoIndex = mainWindow.IndexOf("private void OnSequenceUndoApplied", StringComparison.Ordinal);
    Assert.True(importIndex >= 0 && undoIndex > importIndex);
    var importBody = mainWindow[importIndex..undoIndex];
    Assert.Contains("LoadMacroFromLibrary(item.Id)", importBody);
    var loadIndex = mainWindow.IndexOf("private void LoadMacroFromLibrary", StringComparison.Ordinal);
    var selectIndex = mainWindow.IndexOf("private void OnMacroSelected", StringComparison.Ordinal);
    Assert.True(loadIndex >= 0 && selectIndex > loadIndex);
    var loadBody = mainWindow[loadIndex..selectIndex];
    Assert.Contains("ConditionPanel.LoadConditions(document.EffectiveConditions)", loadBody);
    Assert.Contains("SequencePanelControl.SetConditionHighlights(document.EffectiveConditions", loadBody);
}

static void McrxRoundTripsWeakNetParallelAndTextConditions()
{
    var document = new MacroDocument(1, "weak-parallel",
    [
        new WeakNetStep("YuanShen.exe", WeakNetAction.Hold, TimeSpan.FromMilliseconds(1500)),
        new WeakNetStep("YuanShen.exe", WeakNetAction.Start, TimeSpan.FromSeconds(3), TimeSpan.FromMinutes(90)),
        new WeakNetStep("YuanShen.exe", WeakNetAction.Stop, TimeSpan.FromSeconds(3), TimeSpan.Zero),
        new TextWhenStep(ScreenRegion.FromRect(1, 2, 30, 40), "确认", [new CommentStep("hit")], Contains: false, UseRegex: true),
        new ParallelStep(
            new ParallelBranchStep("左", [new WaitStep(TimeSpan.FromMilliseconds(10))]),
            new ParallelBranchStep("右", [new CommentStep("right")]),
            TimeSpan.FromMilliseconds(2500))
    ]);

    var parsed = McrxParser.Parse(McrxSerializer.Serialize(document));
    var hold = Assert.IsType<WeakNetStep>(parsed.Steps[0]);
    Assert.Equal("YuanShen.exe", hold.ProcessName);
    Assert.Equal(WeakNetAction.Hold, hold.Action);
    Assert.Equal(1500, hold.Duration.TotalMilliseconds);
    Assert.Equal(TimeSpan.FromHours(1), hold.EffectiveTimeShift);
    var started = Assert.IsType<WeakNetStep>(parsed.Steps[1]);
    Assert.Equal(WeakNetAction.Start, started.Action);
    Assert.Equal(TimeSpan.FromMinutes(90), started.EffectiveTimeShift);
    Assert.Equal(TimeSpan.Zero, Assert.IsType<WeakNetStep>(parsed.Steps[2]).EffectiveTimeShift);
    var text = Assert.IsType<TextWhenStep>(parsed.Steps[3]);
    Assert.Equal("确认", text.ExpectedText);
    Assert.False(text.Contains);
    Assert.True(text.UseRegex);
    Assert.Equal(1, text.Region.TopLeft.X);
    Assert.Equal(40, text.Region.BottomRight.Y);
    Assert.Equal("hit", Assert.IsType<CommentStep>(text.ThenSteps[0]).Text);
    var parallel = Assert.IsType<ParallelStep>(parsed.Steps[4]);
    Assert.Equal(2500, parallel.Timeout?.TotalMilliseconds);
    Assert.Equal("左", parallel.Left.Name);
    Assert.Equal(10, Assert.IsType<WaitStep>(parallel.Left.Steps[0]).Duration.TotalMilliseconds);
    Assert.Equal("right", Assert.IsType<CommentStep>(parallel.Right.Steps[0]).Text);
}

static void ParallelBranchesAcceptInsertsAndRejectDeletingBranchHeader()
{
    var root = new List<MacroStep> { MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.Parallel) };
    var inserted = MacroStepTreeEditor.InsertAtPath(root, [0, 0], 0, [new CommentStep("left")]);
    inserted = MacroStepTreeEditor.InsertAtPath(inserted, [0, 1], 0, [new CommentStep("right")]).ToList();
    Assert.Equal("left", Assert.IsType<CommentStep>(Assert.IsType<ParallelBranchStep>(MacroStepTreeEditor.GetAtPath(inserted, [0, 0])).Steps[0]).Text);
    Assert.Equal("right", Assert.IsType<CommentStep>(Assert.IsType<ParallelBranchStep>(MacroStepTreeEditor.GetAtPath(inserted, [0, 1])).Steps[0]).Text);

    var afterDelete = MacroStepTreeEditor.DeleteAtPath(inserted, [0, 0]);
    Assert.True(MacroStepTreeEditor.GetAtPath(afterDelete, [0, 0]) is ParallelBranchStep { Steps.Count: 1 });
    Assert.True(MacroStepTreeEditor.GetAtPath(afterDelete, [0, 1]) is ParallelBranchStep { Steps.Count: 1 });

    var moved = MacroStepTreeEditor.MoveAtPath(inserted, [0, 1], [], 0);
    Assert.True(moved[0] is ParallelStep);
    Assert.Equal(1, moved.Count);
}

static void ParallelBranchesStartTogether()
{
    var submittedAt = new List<long>();
    var sink = new RecordingMacroSink(_ =>
    {
        lock (submittedAt)
        {
            submittedAt.Add(Stopwatch.GetTimestamp());
        }
    });
    var clock = new QpcHighResolutionClock();
    var runner = new ManagedMacroControlFlowRunner(
        sink,
        new QpcPlaybackDelayStrategy(clock, PrecisionMode.Balanced),
        clock,
        _ => false,
        null);
    var document = new MacroDocument(1, "parallel-join",
    [
        new ParallelStep(
            new ParallelBranchStep("a",
            [
                new KeyStep(KeyActionKind.Down, HidKey.A, HidModifier.None, TimeSpan.Zero),
                new WaitStep(TimeSpan.FromMilliseconds(300))
            ]),
            new ParallelBranchStep("b",
            [
                new KeyStep(KeyActionKind.Down, HidKey.B, HidModifier.None, TimeSpan.Zero),
                new WaitStep(TimeSpan.FromMilliseconds(40))
            ]))
    ]);
    uint sequence = 1;
    var submitted = 0;
    var watch = Stopwatch.StartNew();
    runner.Run(document, clock.GetTimestamp(), clock.Frequency, CancellationToken.None, false, ref sequence, ref submitted);
    watch.Stop();
    Assert.Equal(2, submittedAt.Count);
    var deltaMs = Math.Abs(submittedAt[0] - submittedAt[1]) * 1000.0 / Stopwatch.Frequency;
    Assert.True(deltaMs < 220);
    Assert.True(watch.ElapsedMilliseconds > 220);
    Assert.True(watch.ElapsedMilliseconds < 2000);
}

static void CancellingPlaybackStopsBothParallelBranches()
{
    var clock = new QpcHighResolutionClock();
    var runner = new ManagedMacroControlFlowRunner(
        new RecordingMacroSink(_ => { }),
        new QpcPlaybackDelayStrategy(clock, PrecisionMode.Balanced),
        clock,
        _ => false,
        null);
    var document = new MacroDocument(1, "parallel-cancel",
    [
        new ParallelStep(
            new ParallelBranchStep("a", [new WaitStep(TimeSpan.FromSeconds(2))]),
            new ParallelBranchStep("b", [new WaitStep(TimeSpan.FromSeconds(2))]))
    ]);
    using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
    uint sequence = 1;
    var submitted = 0;
    var watch = Stopwatch.StartNew();
    var cancelled = false;
    try
    {
        runner.Run(document, clock.GetTimestamp(), clock.Frequency, cancellation.Token, false, ref sequence, ref submitted);
    }
    catch (OperationCanceledException)
    {
        cancelled = true;
    }

    watch.Stop();
    Assert.True(cancelled);
    Assert.True(watch.ElapsedMilliseconds < 800);
}

static void PixelConditionInsideParallelBranchWaitsUntilItMatches()
{
    var calls = 0;
    var sink = new RecordingMacroSink(_ => { });
    var clock = new FakeHighResolutionClock(10_000_000);
    var runner = new ManagedMacroControlFlowRunner(
        sink,
        new ImmediatePlaybackDelayStrategy(clock),
        clock,
        _ => Interlocked.Increment(ref calls) >= 3,
        null);
    var document = new MacroDocument(1, "parallel-pixel",
    [
        new ParallelStep(
            new ParallelBranchStep("detect",
            [
                new PixelWhenStep(
                    new PixelCondition(new PixelCoordinate(CoordinateScope.Screen, 1, 2), new RgbColor(1, 2, 3), 0),
                    [new KeyStep(KeyActionKind.Down, HidKey.F, HidModifier.None, TimeSpan.Zero)],
                    PollInterval: TimeSpan.FromMilliseconds(5))
            ]),
            new ParallelBranchStep("other", []))
    ]);
    uint sequence = 1;
    var submitted = 0;
    runner.Run(document, clock.GetTimestamp(), clock.Frequency, CancellationToken.None, false, ref sequence, ref submitted);
    Assert.True(calls >= 3);
    Assert.Equal(1, sink.Actions.Count);
    Assert.Equal(HidKey.F, Assert.IsType<KeyInputAction>(sink.Actions[0]).Key);
}

static void WeakNetRejectsSystemProcessesAndStopIsIdempotent()
{
    Assert.True(WeakNetSession.IsDeniedProcess("svchost.exe"));
    Assert.True(WeakNetSession.IsDeniedProcess("lsass"));
    Assert.True(WeakNetSession.IsDeniedProcess(@"C:\Windows\System32\csrss.exe"));
    Assert.False(WeakNetSession.IsDeniedProcess("YuanShen.exe"));
    Assert.False(WeakNetSession.TryStart("svchost.exe", TimeSpan.FromHours(2), out var error));
    Assert.True(error?.Contains("svchost.exe", StringComparison.OrdinalIgnoreCase) == true);
    WeakNetSession.Stop();
    WeakNetSession.Stop();
    Assert.False(WeakNetSession.IsActive);
    Assert.False(SystemTimeShift.IsShifted);
}

static IReadOnlyList<InputAction> RunNestedConditionProbe(MacroStep? stop = null, bool gate = false)
{
    var matcher = new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0);
    IReadOnlyList<MacroStep> actions = stop is null
        ? [new KeyStep(KeyActionKind.Tap, HidKey.B, HidModifier.None, TimeSpan.Zero)]
        : [new KeyStep(KeyActionKind.Tap, HidKey.B, HidModifier.None, TimeSpan.Zero), stop];
    var child = new MacroDocument(1, "child", PlaybackSettings.Default,
        gate ? [new KeyStep(KeyActionKind.Tap, HidKey.C, HidModifier.None, TimeSpan.Zero)] : [],
        [new ConditionalDirective("child-condition", "child-condition", -1, -1, matcher, actions,
            WindowStart: TimeSpan.Zero, ExecutionMode: gate ? ConditionExecutionMode.GateMainSequence : ConditionExecutionMode.Parallel)],
        Kind: gate ? MacroKind.Normal : MacroKind.Condition);
    var parent = new MacroDocument(1, "parent",
        [new MacroCallStep("child"), new KeyStep(KeyActionKind.Tap, HidKey.A, HidModifier.None, TimeSpan.Zero)]);
    var sink = new RecordingInputSink();
    var executor = new MacroPlaybackExecutor(sink, livePixelEvaluator: _ => true, macroResolver: name => name == "child" ? child : null);
    using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(3));
    executor.RunAsync(parent, new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.Live,
        NoWait: false, PrecisionMode.Balanced), cancellation.Token).GetAwaiter().GetResult();
    return sink.Actions;
}

static void CallingConditionOnlyMacroRunsConditions()
{
    var actions = RunNestedConditionProbe();
    Assert.True(actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None)));
    Assert.True(actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
}
static void ConditionOnlyCallsRemainCancellable()
{
    var matcher = new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(1, 2, 3), 0);
    var child = new MacroDocument(1, "waiting-child", PlaybackSettings.Default, [],
        [new ConditionalDirective("wait", "wait", -1, -1, matcher, [], WindowStart: TimeSpan.Zero)], Kind: MacroKind.Condition);
    var parent = new MacroDocument(1, "parent", [new MacroCallStep("waiting-child")]);
    var sink = new RecordingInputSink();
    var executor = new MacroPlaybackExecutor(sink, livePixelEvaluator: _ => false, macroResolver: _ => child);
    using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(60));
    var result = executor.RunAsync(parent, new PlaybackExecutionOptions(PlaybackMode.FixedCount, 1, PixelEvaluationMode.Live,
        NoWait: false, PrecisionMode.Balanced), cancellation.Token).GetAwaiter().GetResult();
    Assert.True(result.Cancelled);
}
static void ImageSearchesHonourCancellation()
{
    using var cancellation = new CancellationTokenSource();
    cancellation.Cancel();
    Assert.Throws<OperationCanceledException>(() => TemplateMatchEngine.Match(ScreenRegion.FromRect(0, 0, 8, 8), [], cancellationToken: cancellation.Token));
    Assert.Throws<OperationCanceledException>(() => PixelHashEngine.ComputeHash(ScreenRegion.FromRect(0, 0, 8, 8), cancellationToken: cancellation.Token));
}
static void NestedConditionStopCurrentOnlyStopsChild()
{
    var actions = RunNestedConditionProbe(new StopCurrentSequenceStep());
    Assert.True(actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None)));
    Assert.True(actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
}
static void NestedConditionStopIterationPropagates()
{
    var actions = RunNestedConditionProbe(new StopCurrentIterationStep());
    Assert.True(actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None)));
    Assert.False(actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
}
static void NestedConditionStopAllPropagates()
{
    var actions = RunNestedConditionProbe(new StopAllSequencesStep());
    Assert.True(actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.B, HidModifier.None)));
    Assert.False(actions.Contains(new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None)));
}
static void PngTemplatesDecodeAndMatchActualPixels()
{
    var pixels = new byte[] { 0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255, 255, 255, 255, 255 };
    var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(2, 2, 96, 96,
        System.Windows.Media.PixelFormats.Bgra32, null, pixels, 8);
    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
    using var stream = new MemoryStream();
    encoder.Save(stream);
    var data = stream.ToArray();
    var decoded = WindowsPngDecoder.Decode(data);
    Assert.Equal(2, decoded.Width);
    Assert.Equal(2, decoded.Height);
    Assert.Equal(new RgbColor(255, 0, 0), decoded.Pixels[0]);
    Assert.Equal(new RgbColor(0, 255, 0), decoded.Pixels[1]);
    var match = TemplateMatchEngine.Match(ScreenRegion.FromRect(0, 0, 2, 2), data, 0.99, _ => decoded.Pixels);
    Assert.Equal(0, match.x);
    Assert.True(match.score > 0.99);
}
static void NestedConditionGatesRunBeforeBody()
{
    var actions = RunNestedConditionProbe(gate: true).OfType<KeyInputAction>().Where(a => a.Kind == KeyActionKind.Down).Select(a => a.Key).ToArray();
    Assert.Equal(HidKey.B, actions[0]);
    Assert.Equal(HidKey.C, actions[1]);
    Assert.Equal(HidKey.A, actions[2]);
}
static void PlaybackDependencySnapshotsStayStable()
{
    var calls = 0;
    var child = new MacroDocument(1, "child", []);
    var parent = new MacroDocument(1, "parent", [new MacroCallStep("child"), new MacroCallStep("child")]);
    using var snapshot = new PlaybackMacroSnapshot(parent, _ => { calls++; return child; });
    var original = PlaybackMacroSnapshot.Resolver!("child");
    child = child with { Steps = [new WaitStep(TimeSpan.FromSeconds(1))] };
    Assert.True(ReferenceEquals(original, PlaybackMacroSnapshot.Resolver!("child")));
    Assert.Equal(1, calls);
}
static void RecentRecognitionCacheCoalescesWork()
{
    var cache = new RecentEvaluationCache<string, int>(TimeSpan.FromSeconds(1));
    var computations = 0;
    var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(() => cache.Get("region-language", () =>
    {
        Interlocked.Increment(ref computations);
        Thread.Sleep(20);
        return 42;
    }))).ToArray();
    Task.WaitAll(tasks);
    Assert.Equal(1, computations);
    Assert.True(tasks.All(task => task.Result == 42));
}
static void ParallelWorkerLimitsReleaseLeases()
{
    using (var full = ParallelWorkerLease.Acquire(32))
        Assert.Throws<InvalidOperationException>(() => ParallelWorkerLease.Acquire(2));
    using var next = ParallelWorkerLease.Acquire(2);
}
static void ConditionActionPlansCacheOnlyStaticSteps()
{
    using var cache = new ConditionActionPlanCache();
    IReadOnlyList<MacroStep> steps = [new WaitStep(TimeSpan.FromMilliseconds(1))];
    var count = 0;
    CompiledPlaybackPlan Compile()
    {
        count++;
        return CompiledPlaybackPlan.Create(new MacroDocument(1, "static", steps), 1_000_000);
    }
    var first = ConditionActionPlanCache.Get(steps, Compile);
    Assert.True(ReferenceEquals(first, ConditionActionPlanCache.Get(steps, Compile)));
    Assert.Equal(1, count);
    Assert.False(ConditionActionPlanCache.CanCache([new WaitStep(TimeSpan.Zero, TimeSpan.FromMilliseconds(10))]));
    Assert.False(ConditionActionPlanCache.CanCache([new MacroCallStep("dynamic")]));
}

static void ConditionDisposalWaitsForEvaluator()
{
    using var entered = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    using var evaluator = new CompositeConditionEvaluator(pixelEvaluator: _ =>
    {
        entered.Set();
        release.Wait();
        return false;
    });
    var clock = new QpcHighResolutionClock();
    var directive = new ConditionalDirective("slow", "slow", 0, 1,
        new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(0, 0, 0), 0), [],
        WindowStart: TimeSpan.Zero, WindowEnd: TimeSpan.FromSeconds(5));
    var monitor = new ConditionMonitor(directive, evaluator, new RecordingInputSink(), null,
        clock.GetTimestamp(), clock.Frequency, PrecisionMode.Balanced);
    monitor.Activate();
    Assert.True(entered.Wait(TimeSpan.FromSeconds(2)));
    var disposal = Task.Run(() => monitor.Dispose());
    try { Assert.False(disposal.Wait(300)); }
    finally { release.Set(); }
    Assert.True(disposal.Wait(TimeSpan.FromSeconds(2)));
    monitor.Dispose();
}

static void ConditionWorkerFailuresAreReported()
{
    using var evaluated = new ManualResetEventSlim();
    using var evaluator = new CompositeConditionEvaluator(pixelEvaluator: _ =>
    {
        evaluated.Set();
        throw new InvalidOperationException("condition test failure");
    });
    var clock = new QpcHighResolutionClock();
    var directive = new ConditionalDirective("error", "error", 0, 1,
        new PixelMatcher(ScreenRegion.FromSinglePixel(0, 0), new RgbColor(0, 0, 0), 0), [],
        WindowStart: TimeSpan.Zero, WindowEnd: TimeSpan.FromSeconds(5));
    var monitor = new ConditionMonitor(directive, evaluator, new RecordingInputSink(), null,
        clock.GetTimestamp(), clock.Frequency, PrecisionMode.Balanced);
    monitor.Activate();
    Assert.True(evaluated.Wait(TimeSpan.FromSeconds(2)));
    Assert.Throws<InvalidOperationException>(() => monitor.Dispose());
    Assert.True(monitor.LastError is InvalidOperationException);
}

static void ProcessPrecisionRestoresAfterFinalLease()
{
    using var process = Process.GetCurrentProcess();
    var original = process.PriorityClass;
    var first = PrecisionPlaybackContext.Enter(PrecisionMode.ExtremeDuringPlayback);
    var second = PrecisionPlaybackContext.Enter(PrecisionMode.ExtremeDuringPlayback);
    var during = process.PriorityClass;
    first.Dispose();
    Assert.Equal(during, process.PriorityClass);
    second.Dispose();
    Assert.Equal(original, process.PriorityClass);
}

static void ClockRestoreIgnoresExternalChanges()
{
    var original = new DateTime(2026, 10, 10, 12, 0, 0);
    var wallClock = original;
    var elapsed = TimeSpan.Zero;
    var writes = 0;
    DateTime restored = default;
    SystemTimeShift.UseTestClock(() => wallClock, value =>
    {
        if (++writes == 2) throw new InvalidOperationException("temporary failure");
        restored = value;
    }, () => elapsed);
    try
    {
        SystemTimeShift.ShiftForwardOnce(TimeSpan.FromHours(1));
        wallClock = original.AddDays(-1);
        elapsed = TimeSpan.FromMinutes(3);
        Assert.Throws<InvalidOperationException>(() => SystemTimeShift.Restore());
        Assert.True(SystemTimeShift.IsShifted);
        elapsed = TimeSpan.FromMinutes(4);
        SystemTimeShift.Restore();
        Assert.Equal(original.AddMinutes(4), restored);
        Assert.False(SystemTimeShift.IsShifted);
    }
    finally { SystemTimeShift.ResetForTests(); }
}

static void WeakNetShiftsSystemClockForwardOneHourAndRestoresIt()
{
    var applied = new List<DateTime>();
    var now = new DateTime(2026, 10, 7, 12, 0, 0, DateTimeKind.Local);
    var elapsed = TimeSpan.Zero;
    SystemTimeShift.UseTestClock(() => now, applied.Add, () => elapsed);
    try
    {
        SystemTimeShift.ShiftForwardOnce(TimeSpan.Zero);
        Assert.Empty(applied);
        SystemTimeShift.ShiftForwardOnce(TimeSpan.FromMinutes(90));
        SystemTimeShift.ShiftForwardOnce(TimeSpan.FromHours(3));
        Assert.Equal(1, applied.Count);
        Assert.Equal(now.AddMinutes(90), applied[0]);
        now = now.AddMinutes(5);
        elapsed = TimeSpan.FromMinutes(5);
        SystemTimeShift.Restore();
        SystemTimeShift.Restore();
        Assert.Equal(2, applied.Count);
        Assert.Equal(now, applied[1]);
        Assert.False(SystemTimeShift.IsShifted);
    }
    finally
    {
        SystemTimeShift.ResetForTests();
    }
}

static void PlaybackEffectOwnershipIsolatesOtherMacros()
{
    using var first = new PlaybackEffectScope();
    Assert.True(PlaybackEffectScope.TryAcquire("network", out _));
    using (var second = new PlaybackEffectScope())
    {
        Assert.False(PlaybackEffectScope.TryAcquire("network", out var error));
        Assert.True(!string.IsNullOrWhiteSpace(error));
        Assert.False(PlaybackEffectScope.CanRelease("network"));
    }
    Assert.True(PlaybackEffectScope.CanRelease("network"));
}

static void FrameLockRetainsBackupAfterFailures()
{
    int reads = 0, restores = 0;
    FrameLockSession.TestReadBackup = _ => { reads++; return new(true, 144, 1, 1, true); };
    FrameLockSession.TestApplyFps = (_, _) => throw new InvalidOperationException("partial write");
    FrameLockSession.TestRestore = (_, backup) =>
    {
        Assert.Equal((uint)144, backup.Fps);
        if (++restores == 1) throw new InvalidOperationException("temporarily unavailable");
    };
    try
    {
        Assert.False(FrameLockSession.TryStart("Game", 30, out _));
        Assert.Throws<InvalidOperationException>(() => FrameLockSession.EndPlayback());
        Assert.True(FrameLockSession.TryStop("Game", out _));
        Assert.Equal(1, reads);
        Assert.Equal(2, restores);
    }
    finally { FrameLockSession.ResetForTests(); }
}

static void Ky3CardsRoundTrip()
{
    var start = Assert.IsType<YsrFpsToggleStep>(MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.Ky3FpsStart));
    var stop = Assert.IsType<YsrFpsToggleStep>(MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.Ky3FpsStop));
    Assert.Equal(FpsBackend.Ky3, start.Backend);
    Assert.Equal(YsrFpsAction.Stop, stop.Action);
    var doc = new MacroDocument(1, "ky3", [start, stop, new YsrFpsToggleStep(0, YsrFpsAction.Start, FpsBackend.Ky3)]);
    var restored = McrxParser.Parse(McrxSerializer.Serialize(doc));
    Assert.Equal(start, restored.Steps[0]);
    Assert.Equal(stop, restored.Steps[1]);
    Assert.Equal(doc.Steps[2], restored.Steps[2]);
    Assert.Equal(FpsBackend.Ysr, new YsrFpsToggleStep().Backend);
    Assert.Contains("ky3.fps.start", McrxSerializer.Serialize(doc));
    var legacy = McrxParser.Parse(McrxSerializer.Serialize(doc).Replace("ky3.fps.", "memory.fps."));
    Assert.Equal(start, legacy.Steps[0]);
}

static void Ky3SessionCleanup()
{
    GameMemoryFpsSession.ResetForTests();
    var fake = new FakeYsrChannel(151);
    GameMemoryFpsSession.TestOpenChannel = () => fake;
    try
    {
        using (var owner = new PlaybackEffectScope())
        {
            Assert.True(YsrFpsSession.TryApply(new(117, YsrFpsAction.Start, FpsBackend.Ky3), out _));
            Assert.True(YsrFpsSession.TryApply(new(0, YsrFpsAction.Start, FpsBackend.Ky3), out _));
            using (var other = new PlaybackEffectScope())
                Assert.False(GameMemoryFpsSession.TryStop(out _));
        }
        Assert.Equal(151, fake.Read());
        Assert.True(GameMemoryFpsSession.TryStop(out _));
    }
    finally { GameMemoryFpsSession.ResetForTests(); }
}

static void MemoryFpsReadWrite()
{
    nint buffer = Marshal.AllocHGlobal(16);
    try
    {
        Marshal.WriteInt32(buffer, 0, 1234); Marshal.WriteInt32(buffer, 4, 151); Marshal.WriteInt32(buffer, 8, 5678);
        using var memory = new WindowsGameFpsMemory(Environment.ProcessId);
        Assert.True(memory.IsAlive);
        using var channel = new GameMemoryFpsChannel(memory, buffer + 4);
        Assert.Equal(151, channel.Read());
        channel.Write(117); Assert.Equal(117, Marshal.ReadInt32(buffer, 4));
        channel.Write(0); Assert.Equal(999, channel.Read());
        ((IYsrFpsChannel)channel).Restore(151); Assert.Equal(151, channel.Read());
        Assert.Equal(1234, Marshal.ReadInt32(buffer, 0)); Assert.Equal(5678, Marshal.ReadInt32(buffer, 8));
        bool rejected = false;
        try { channel.Write(-1); } catch (ArgumentOutOfRangeException) { rejected = true; }
        Assert.True(rejected); Assert.Equal(151, channel.Read());
    }
    finally { Marshal.FreeHGlobal(buffer); }
}

static void MemoryFpsLocator()
{
    var bytes = new byte[0x900];
    void U16(int offset, ushort value) => BitConverter.GetBytes(value).CopyTo(bytes, offset);
    void U32(int offset, uint value) => BitConverter.GetBytes(value).CopyTo(bytes, offset);
    void Rel(int fileOffset, uint instructionRva, int instructionSize, uint targetRva)
        => BitConverter.GetBytes(checked((int)((long)targetRva - instructionRva - instructionSize))).CopyTo(bytes, fileOffset);
    U16(0, 0x5A4D); U32(0x3C, 0x80); U32(0x80, 0x4550); U16(0x84, 0x8664); U16(0x86, 2);
    U16(0x94, 240); U16(0x98, 0x20B); U32(0x98 + 56, 0x4000);
    int table = 0x188;
    U32(table + 8, 0x400); U32(table + 12, 0x1000); U32(table + 16, 0x400); U32(table + 20, 0x400); U32(table + 36, 0x60000020);
    table += 40;
    U32(table + 8, 0x100); U32(table + 12, 0x3000); U32(table + 16, 0x100); U32(table + 20, 0x800); U32(table + 36, 0xC0000040);
    byte[] set = [0xE8,0,0,0,0,0xE8,0,0,0,0,0x83,0xF8,0x1F,0x0F,0x9C,0x05,0,0,0,0,0x48,0x8B,0x05,0,0,0,0];
    byte[] get = [0xE8,0,0,0,0,0x85,0xC0,0x7E,0x0E,0xE8,0,0,0,0,0x0F,0x57,0xC0,0xF3,0x0F,0x2A,0xC0,0xEB,0x08];
    set.CopyTo(bytes, 0x420); Rel(0x421, 0x1020, 5, 0x1080);
    get.CopyTo(bytes, 0x460); Rel(0x461, 0x1060, 5, 0x1090);
    bytes[0x480] = 0xE9; Rel(0x481, 0x1080, 5, 0x1100);
    bytes[0x490] = 0xE9; Rel(0x491, 0x1090, 5, 0x1120);
    bytes[0x500] = 0x89; bytes[0x501] = 0x0D; Rel(0x502, 0x1100, 6, 0x3000); bytes[0x506] = 0xC3;
    bytes[0x520] = 0x8B; bytes[0x521] = 0x05; Rel(0x522, 0x1120, 6, 0x3000); bytes[0x526] = 0xC3;
    string good = Path.GetTempFileName(), bad = Path.GetTempFileName(), duplicate = Path.GetTempFileName();
    try
    {
        File.WriteAllBytes(good, bytes);
        var location = GameFpsLocator.Locate(good);
        Assert.Equal(0x3000u, location.FpsRva); Assert.Equal(0x1100u, location.SetterBodyRva);
        using var runtime = new FakeFpsProcessMemory();
        Array.Copy(bytes, 0x400, runtime.Bytes, 0x1000, 0x400);
        GameMemoryFpsChannel.ValidateRuntime(runtime, runtime.Base, location);
        // KY3-style relative setter detour and absolute getter detour.
        runtime.Bytes[0x1100] = 0xE9;
        BitConverter.GetBytes(0x8000 - 0x1100 - 5).CopyTo(runtime.Bytes, 0x1101);
        runtime.Bytes[0x1120] = 0xFF; runtime.Bytes[0x1121] = 0x25;
        BitConverter.GetBytes(0x1130 - 0x1120 - 6).CopyTo(runtime.Bytes, 0x1122);
        BitConverter.GetBytes((long)runtime.Base + 0x8010).CopyTo(runtime.Bytes, 0x1130);
        GameMemoryFpsChannel.ValidateRuntime(runtime, runtime.Base, location);
        bool unknownRejected = false;
        runtime.Bytes[0x1100] = 0xCC;
        try { GameMemoryFpsChannel.ValidateRuntime(runtime, runtime.Base, location); }
        catch (InvalidOperationException) { unknownRejected = true; }
        Assert.True(unknownRejected);
        runtime.Bytes[0x1100] = 0xE9;
        BitConverter.GetBytes(0x3000 - 0x1100 - 5).CopyTo(runtime.Bytes, 0x1101);
        unknownRejected = false;
        try { GameMemoryFpsChannel.ValidateRuntime(runtime, runtime.Base, location); }
        catch (InvalidOperationException) { unknownRejected = true; }
        Assert.True(unknownRejected); // A jump into writable data is not a valid hook.
        BitConverter.GetBytes(0x8000 - 0x1100 - 5).CopyTo(runtime.Bytes, 0x1101);
        runtime.Bytes[0x1020] = 0x90;
        unknownRejected = false;
        try { GameMemoryFpsChannel.ValidateRuntime(runtime, runtime.Base, location); }
        catch (InvalidOperationException) { unknownRejected = true; }
        Assert.True(unknownRejected); // Hook compatibility must not skip call-site validation.

        Rel(0x522, 0x1120, 6, 0x3004); File.WriteAllBytes(bad, bytes);
        bool rejected = false;
        try { GameFpsLocator.Locate(bad); } catch (InvalidOperationException) { rejected = true; }
        Assert.True(rejected);
        Rel(0x522, 0x1120, 6, 0x3000);
        set.CopyTo(bytes, 0x600); File.WriteAllBytes(duplicate, bytes);
        rejected = false;
        try { GameFpsLocator.Locate(duplicate); } catch (InvalidOperationException) { rejected = true; }
        Assert.True(rejected);
    }
    finally { File.Delete(good); File.Delete(bad); File.Delete(duplicate); }
}

static void YsrCardsRoundTrip()
{
    var start = Assert.IsType<YsrFpsToggleStep>(MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.YsrFpsStart));
    var stop = Assert.IsType<YsrFpsToggleStep>(MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.YsrFpsStop));
    Assert.Equal(117, start.ToggleFps);
    Assert.Equal(YsrFpsAction.Start, start.Action);
    Assert.Equal(YsrFpsAction.Stop, stop.Action);
    var doc = new MacroDocument(1, "ysr", [start, stop, new YsrFpsToggleStep(90)]);
    var parsed = McrxParser.Parse(McrxSerializer.Serialize(doc));
    for (var i = 0; i < 3; i++) Assert.Equal(doc.Steps[i], parsed.Steps[i]);
}

static void YsrRestoresOriginalFps()
{
    YsrFpsSession.ResetForTests();
    var fake = new FakeYsrChannel(151);
    YsrFpsSession.TestOpenChannel = () => fake;
    try
    {
        Assert.True(YsrFpsSession.TryApply(new(117, YsrFpsAction.Start), out _));
        Assert.True(YsrFpsSession.TryApply(new(90, YsrFpsAction.Start), out _));
        Assert.Equal(90, fake.Fps);
        Assert.True(YsrFpsSession.TryStop(out _));
        Assert.Equal(151, fake.Fps);
        Assert.True(fake.Disposed);
        Assert.True(YsrFpsSession.TryStop(out _));
    }
    finally { YsrFpsSession.ResetForTests(); }
}

static void YsrSharedMemoryProtocol()
{
    YsrFpsSession.ResetForTests();
    var name = "MacroHID-Test-" + Guid.NewGuid();
    using var mapping = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(name, 32);
    using var view = mapping.CreateViewAccessor();
    view.Write(0, 987654);
    view.Write(8, 151);
    YsrFpsSession.TestOpenChannel = () => YsrFpsSession.OpenTestMapping(name);
    try
    {
        Assert.True(YsrFpsSession.TryReadCurrent(out var current));
        Assert.Equal(151, current);
        Assert.True(YsrFpsSession.TryApply(new(117, YsrFpsAction.Start), out _));
        Assert.Equal(117, view.ReadInt32(8));
        view.Write(8, 151);
        Assert.True(SpinWait.SpinUntil(() => view.ReadInt32(8) == 117, 2000));
        Assert.True(YsrFpsSession.TryApply(new(117, YsrFpsAction.Stop), out _));
        Assert.Equal(151, view.ReadInt32(8));
        Assert.Equal(987654, view.ReadInt32(0));
    }
    finally { YsrFpsSession.ResetForTests(); }
}

static void YsrPlaybackRestoresOnCompletion()
{
    YsrFpsSession.ResetForTests();
    var fake = new FakeYsrChannel(151);
    YsrFpsSession.TestOpenChannel = () => fake;
    try
    {
        var executor = new MacroPlaybackExecutor(new RecordingInputSink());
        var doc = new MacroDocument(1, "ysr", [new YsrFpsToggleStep(117, YsrFpsAction.Start)]);
        var result = executor.RunAsync(doc, new PlaybackExecutionOptions(PlaybackMode.FixedCount, Count: 1, PixelEvaluationMode.MatchAll, NoWait: true), CancellationToken.None).GetAwaiter().GetResult();
        Assert.False(result.Cancelled);
        Assert.Equal(151, fake.Fps);
        Assert.True(fake.Disposed);
    }
    finally { YsrFpsSession.ResetForTests(); }
}

static void YsrOwnershipIsolatesMacros()
{
    YsrFpsSession.ResetForTests();
    var fake = new FakeYsrChannel(151);
    YsrFpsSession.TestOpenChannel = () => fake;
    try
    {
        using (var outer = new PlaybackEffectScope())
        {
            Assert.True(YsrFpsSession.TryApply(new(117, YsrFpsAction.Start), out _));
            using (var other = new PlaybackEffectScope())
            {
                Assert.False(YsrFpsSession.TryStop(out _));
                Assert.False(YsrFpsSession.TryApply(new(90, YsrFpsAction.Start), out _));
            }
            Assert.Equal(117, fake.Fps);
        }
        Assert.Equal(151, fake.Fps);
    }
    finally { YsrFpsSession.ResetForTests(); }
}

static void YsrRestoreFailureCanRetry()
{
    YsrFpsSession.ResetForTests();
    var fake = new FakeYsrChannel(151);
    YsrFpsSession.TestOpenChannel = () => fake;
    try
    {
        Assert.True(YsrFpsSession.TryApply(new(117, YsrFpsAction.Start), out _));
        fake.FailFps = 151;
        Assert.False(YsrFpsSession.TryStop(out _));
        Assert.False(fake.Disposed);
        fake.FailFps = null;
        Assert.True(YsrFpsSession.TryStop(out _));
        Assert.Equal(151, fake.Fps);
    }
    finally { YsrFpsSession.ResetForTests(); }
}

static void YsrCancellationRestoresFps()
{
    YsrFpsSession.ResetForTests();
    var fake = new FakeYsrChannel(151);
    YsrFpsSession.TestOpenChannel = () => fake;
    using var cancellation = new CancellationTokenSource();
    try
    {
        var executor = new MacroPlaybackExecutor(new RecordingInputSink());
        var doc = new MacroDocument(1, "ysr", [new YsrFpsToggleStep(117, YsrFpsAction.Start), new WaitStep(TimeSpan.FromSeconds(5))]);
        var task = executor.RunAsync(doc, new PlaybackExecutionOptions(PlaybackMode.FixedCount, Count: 1, PixelEvaluationMode.MatchAll, NoWait: false), cancellation.Token);
        var started = SpinWait.SpinUntil(() => Volatile.Read(ref fake.Fps) == 117, 2000);
        cancellation.Cancel();
        var result = task.GetAwaiter().GetResult();
        Assert.True(started);
        Assert.True(result.Cancelled);
        Assert.Equal(151, fake.Fps);
    }
    finally { cancellation.Cancel(); YsrFpsSession.ResetForTests(); }
}

static void YsrMissingConnectionFails()
{
    YsrFpsSession.ResetForTests();
    YsrFpsSession.TestOpenChannel = () => throw new FileNotFoundException();
    try
    {
        Assert.False(YsrFpsSession.TryApply(new(117, YsrFpsAction.Start), out var error));
        Assert.Contains("先通过解帧器启动游戏", error!);
        Assert.False(YsrFpsSession.TryApply(new(0, YsrFpsAction.Start), out _));
        Assert.False(YsrFpsSession.TryReadCurrent(out _));
    }
    finally { YsrFpsSession.ResetForTests(); }
}

static void FrameLockBacksUpOnceUpdatesFpsAndRestoresOnStop()
{
    var reads = new List<string>();
    var writes = new List<(string Name, int Fps)>();
    var restores = new List<(string Name, uint Fps)>();
    FrameLockSession.TestReadBackup = name =>
    {
        reads.Add(name);
        return new FrameLockProfileBackup(name == "Other.exe", name == "Other.exe" ? 30u : 0u, 0, 1, true);
    };
    FrameLockSession.TestApplyFps = (name, fps) => writes.Add((name, fps));
    FrameLockSession.TestRestore = (name, backup) => restores.Add((name, backup.Fps));
    try
    {
        Assert.True(FrameLockSession.TryStart("YuanShen", 60, out var error));
        Assert.True(error is null);
        Assert.True(FrameLockSession.TryStart("YuanShen.exe", 90, out error));
        Assert.True(error is null);
        Assert.Equal(1, reads.Count);
        Assert.Equal("YuanShen.exe", reads[0]);
        Assert.Equal(2, writes.Count);
        Assert.Equal(90, writes[1].Fps);
        Assert.True(FrameLockSession.TryStart("Other.exe", 30, out error));
        Assert.True(error is null);
        Assert.Equal("YuanShen.exe", restores[0].Name);
        Assert.Equal(0u, restores[0].Fps);
        Assert.True(FrameLockSession.TryStop("Missing.exe", out error));
        Assert.True(error is null);
        Assert.True(FrameLockSession.TryStop("Other.exe", out error));
        Assert.True(error is null);
        Assert.True(FrameLockSession.TryStop("Other.exe", out error));
        FrameLockSession.TryStart("YuanShen.exe", 45, out error);
        FrameLockSession.EndPlayback();
        Assert.Equal("YuanShen.exe", restores[^1].Name);
        Assert.True(FrameLockSession.TryStop("YuanShen.exe", out error));

        var document = new MacroDocument(1, "frame-lock",
        [
            new FrameLockStep("Game.exe", FrameLockAction.Start, 144),
            new FrameLockStep("Game.exe", FrameLockAction.Stop, 60)
        ]);
        var parsed = McrxParser.Parse(McrxSerializer.Serialize(document));
        var start = Assert.IsType<FrameLockStep>(parsed.Steps[0]);
        Assert.Equal(FrameLockAction.Start, start.Action);
        Assert.Equal(144, start.EffectiveFps);
        Assert.Equal(FrameLockAction.Stop, Assert.IsType<FrameLockStep>(parsed.Steps[1]).Action);

        var rtss = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "FrameLock", "FrameLockRtss.cs"));
        Assert.Contains("OriginalBytes", rtss);
        Assert.False(rtss.Contains("DeleteProfile", StringComparison.Ordinal));
    }
    finally
    {
        FrameLockSession.ResetForTests();
    }
}

static void Ky3FpsCardAcceptsTargetsBelowThirty()
{
    var written = new List<int>();
    GameMemoryFpsSession.ResetForTests();
    try
    {
        using var owner = new PlaybackEffectScope();
        var channel = new FakeYsrChannel(60);
        GameMemoryFpsSession.TestOpenChannel = () => channel;
        foreach (var target in new[] { 29, 15, 1 })
        {
            Assert.True(GameMemoryFpsSession.TryApply(new YsrFpsToggleStep(target, YsrFpsAction.Start, FpsBackend.Ky3), out var error));
            Assert.Equal(null, error);
            written.Add(channel.Fps);
        }

        Assert.Equal(1, written[^1]);
        Assert.False(GameMemoryFpsSession.TryApply(new YsrFpsToggleStep(1001, YsrFpsAction.Start, FpsBackend.Ky3), out var tooHigh));
        Assert.Contains("1–1000", tooHigh!);
        Assert.False(GameMemoryFpsSession.TryApply(new YsrFpsToggleStep(-5, YsrFpsAction.Start, FpsBackend.Ky3), out var negative));
        Assert.Contains("1–1000", negative!);
        Assert.True(GameMemoryFpsSession.TryStop(out _));
        Assert.Equal(60, channel.Fps);
    }
    finally
    {
        GameMemoryFpsSession.ResetForTests();
    }
}

static void WeakNetLimitsUploadOnly()
{
    var limit = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "WeakNet", "NetLimitSession.cs"));
    var divert = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "WeakNet", "WinDivertNative.cs"));
    var throttle = File.ReadAllText(Path.Combine("src", "shared", "MacroHid.Runtime", "WeakNet", "PacketThrottleService.cs"));
    var hint = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Resources", "Strings.zh-CN.resx"));
    Assert.Contains("RuleDir.Out", limit);
    Assert.DoesNotContain("RuleDir.Both", limit);
    Assert.Contains("outbound and !loopback", divert);
    Assert.Contains("!WinDivertNative.IsOutbound(address)", throttle);
    Assert.Contains("只限制上传，下载不限", hint);
}

static void NetLimitKeepsEditedByteRateAndDefaultsTo695()
{
    var created = Assert.IsType<NetLimitStep>(MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.NetLimitStart));
    Assert.Equal(NetLimitStep.DefaultBytesPerSecond, created.BytesPerSecond);
    Assert.Equal(695L, created.EffectiveBytesPerSecond);
    Assert.Equal(NetLimitEngine.BuiltIn, created.Engine);
    var limiter = Assert.IsType<NetLimitStep>(MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.NetLimiterStart));
    Assert.Equal(NetLimitEngine.NetLimiter, limiter.Engine);
    Assert.Equal(695L, limiter.EffectiveBytesPerSecond);
    var disconnect = Assert.IsType<WeakNetStep>(MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.WeakNetStart));
    // New disconnect cards deliberately leave the clock alone; clock shifting is a separate card.
    Assert.Equal(TimeSpan.Zero, disconnect.EffectiveTimeShift);
    var shift = Assert.IsType<ClockShiftStep>(MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.ClockShift));
    Assert.Equal(TimeSpan.FromHours(1), shift.EffectiveTimeShift);
    Assert.Equal(ClockShiftAction.Restore, Assert.IsType<ClockShiftStep>(MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.ClockRestore)).Action);

    long nextTick = 0;
    Assert.Equal(0L, BandwidthPacer.Charge(ref nextTick, 0, 695, 695, 1000));
    Assert.Equal(1000L, BandwidthPacer.Charge(ref nextTick, 0, 1390, 695, 1000));
    Assert.Equal(3000L, nextTick);

    var document = new MacroDocument(1, "net-limit",
    [
        new NetLimitStep("Game.exe", NetLimitAction.Start, 1200),
        new NetLimitStep("Game.exe", NetLimitAction.Stop, 50),
        new NetLimitStep("Game.exe", NetLimitAction.Start, 800, NetLimitEngine.NetLimiter),
        new ClockShiftStep(ClockShiftAction.Shift, TimeSpan.FromMinutes(90)),
        new ClockShiftStep(ClockShiftAction.Restore, TimeSpan.Zero)
    ]);
    var parsed = McrxParser.Parse(McrxSerializer.Serialize(document));
    var start = Assert.IsType<NetLimitStep>(parsed.Steps[0]);
    Assert.Equal(NetLimitAction.Start, start.Action);
    Assert.Equal(1200L, start.BytesPerSecond);
    Assert.Equal(1200L, start.EffectiveBytesPerSecond);
    Assert.Equal(NetLimitAction.Stop, Assert.IsType<NetLimitStep>(parsed.Steps[1]).Action);
    Assert.Equal(NetLimitEngine.BuiltIn, start.Engine);
    var external = Assert.IsType<NetLimitStep>(parsed.Steps[2]);
    Assert.Equal(NetLimitEngine.NetLimiter, external.Engine);
    Assert.Equal(800L, external.EffectiveBytesPerSecond);
    Assert.Equal(TimeSpan.FromMinutes(90), Assert.IsType<ClockShiftStep>(parsed.Steps[3]).EffectiveTimeShift);
    Assert.Equal(ClockShiftAction.Restore, Assert.IsType<ClockShiftStep>(parsed.Steps[4]).Action);
    Assert.Equal(695L, new NetLimitStep("Game.exe", NetLimitAction.Start, 0).EffectiveBytesPerSecond);

    uint applied = 0;
    var cleared = 0;
    NetLimitSession.TestApply = (_, bytes) => applied = bytes;
    NetLimitSession.TestClear = () => cleared++;
    try
    {
        Assert.False(NetLimitSession.TryStart("svchost.exe", 1200, out var error));
        Assert.Contains("svchost.exe", error ?? string.Empty);
        Assert.True(NetLimitSession.TryStart("YuanShen.exe", 1200, out error));
        Assert.True(error is null);
        Assert.Equal(1200u, applied);
        Assert.True(NetLimitSession.TryStart("YuanShen.exe", 800, out error));
        Assert.Equal(800u, applied);
        NetLimitSession.Stop();
        NetLimitSession.EndPlayback();
        Assert.Equal(2, cleared);
    }
    finally
    {
        NetLimitSession.ResetForTests();
    }
}

static void BackgroundWindowPostsInputAndCapturesThatWindow()
{
    Assert.Equal("Game.exe", BackgroundProcessSelection.Resolve("Game", "YuanShen.exe"));
    Assert.Equal("YuanShen.exe", BackgroundProcessSelection.Resolve("  ", "YuanShen.exe; notepad.exe"));
    Assert.True(BackgroundProcessSelection.RequiresUserChoice("", databaseIsGlobal: true, ""));
    Assert.False(BackgroundProcessSelection.RequiresUserChoice("", databaseIsGlobal: false, "YuanShen.exe"));
    Assert.False(BackgroundProcessSelection.RequiresUserChoice("Game.exe", databaseIsGlobal: true, ""));

    var posts = new List<BackgroundPostedMessage>();
    var clientCaptures = 0;
    var graphicsCaptures = 0;
    BackgroundWindowSession.TestResolve = name => name == "Missing.exe"
        ? default
        : name == "Minimized.exe"
            ? new BackgroundWindowLookup(true, true, 7, 0, 0, 0, 0)
            : new BackgroundWindowLookup(true, false, 42, 100, 50, 4, 2);
    BackgroundWindowSession.TestPost = posts.Add;
    BackgroundWindowSession.TestCaptureClient = _ =>
    {
        clientCaptures++;
        return new BackgroundClientImage(4, 2, new byte[4 * 2 * 4]);
    };
    BackgroundWindowSession.TestCaptureGraphics = _ =>
    {
        graphicsCaptures++;
        var pixels = new byte[4 * 2 * 4];
        pixels[4] = 0;
        pixels[5] = 255;
        pixels[6] = 0;
        pixels[7] = 255;
        pixels[0] = 0;
        pixels[1] = 0;
        pixels[2] = 255;
        pixels[3] = 255;
        return new BackgroundClientImage(4, 2, pixels);
    };

    try
    {
        using (BackgroundWindowSession.BeginScope(new PlaybackExecutionOptions(
            PlaybackMode.FixedCount, 1, PixelEvaluationMode.Skip, true)))
        {
            Assert.False(BackgroundWindowSession.IsActive);
        }

        Assert.False(BackgroundWindowSession.TryBegin("", out var emptyProcess));
        Assert.Contains("目标进程", emptyProcess ?? "");
        Assert.False(BackgroundWindowSession.TryBegin("Missing.exe", out var missing));
        Assert.Contains("目标窗口", missing ?? "");
        Assert.False(BackgroundWindowSession.TryBegin("Minimized.exe", out var minimized));
        Assert.Contains("最小化", minimized ?? "");

        Assert.True(BackgroundWindowSession.TryBegin("Game.exe", out var started));
        Assert.True(started is null);
        var injected = new List<(int X, int Y)>();
        BackgroundWindowSession.TestInjectRelative = (x, y) => injected.Add((x, y));
        BackgroundWindowInput.Submit(
        [
            new KeyInputAction(KeyActionKind.Down, HidKey.A, HidModifier.None),
            new MouseMoveInputAction(MouseMoveMode.Absolute, 101, 50),
            new MouseButtonInputAction(MouseButton.Left, ButtonActionKind.Down),
            new MouseMoveInputAction(MouseMoveMode.Relative, 2, 1),
            new TextInputAction("中")
        ]);
        Assert.Equal(BackgroundMessageKind.Activate, posts[0].Kind);
        Assert.Equal(BackgroundMessageKind.KeyDown, posts[1].Kind);
        Assert.Equal(0x41, posts[1].WParam);
        var moves = posts.Where(message => message.Kind == BackgroundMessageKind.MouseMove).ToArray();
        Assert.Equal(2, moves.Length);
        Assert.Equal(1, moves[0].ClientX);
        Assert.Equal(0, moves[0].ClientY);
        var click = posts.First(message => message.Kind == BackgroundMessageKind.MouseDown);
        Assert.Equal(1, click.ClientX);
        Assert.Equal(MouseButton.Left, click.Button);
        Assert.Equal(3, moves[1].ClientX);
        Assert.Equal(1, moves[1].ClientY);
        Assert.True(posts.Any(message => message.Kind == BackgroundMessageKind.Char && message.WParam == '中'));
        posts.Clear();
        injected.Clear();
        var plannedDrag = InputActionCompiler.Compile(new MacroDocument(1, "drag",
            [new MouseMoveStep(MouseMoveMode.Relative, 2400, 0, TimeSpan.Zero)]), 0, 1_000_000);
        BackgroundWindowInput.Submit(plannedDrag.Select(item => item.Action).ToArray());
        var longDrag = posts.Where(message => message.Kind == BackgroundMessageKind.MouseMove).ToArray();
        Assert.Equal(8, longDrag.Length);
        Assert.Equal(3 + 2400, longDrag[^1].ClientX);
        Assert.Equal(1, longDrag[^1].ClientY);
        Assert.Equal(2400, injected.Sum(delta => delta.X));
        Assert.Equal(longDrag.Length, injected.Count);

        posts.Clear();
        injected.Clear();
        BackgroundWindowInput.Submit([new MouseMoveInputAction(MouseMoveMode.Relative, int.MaxValue, int.MinValue)]);
        var extreme = posts.Single(message => message.Kind == BackgroundMessageKind.MouseMove);
        Assert.Equal(short.MaxValue, extreme.ClientX);
        Assert.Equal(short.MinValue, extreme.ClientY);
        Assert.Equal(unchecked((int)0x80007fff), extreme.LParam);
        Assert.Equal((int.MaxValue, int.MinValue), injected.Single());

        var first = ScreenCaptureService.CaptureRegion(ScreenRegion.FromRect(101, 50, 102, 51));
        Assert.True(first is not null);
        Assert.Equal(0, first![0]);
        Assert.Equal(255, first[1]);
        Assert.Equal(0, first[2]);
        _ = ScreenCaptureService.CaptureRegion(ScreenRegion.FromRect(100, 50, 101, 51));
        Assert.Equal(1, clientCaptures);
        Assert.Equal(2, graphicsCaptures);
        BackgroundWindowSession.EndPlayback();

        var document = new MacroDocument(
            1,
            "background",
            [new KeyStep(KeyActionKind.Down, HidKey.F13, HidModifier.None, TimeSpan.Zero)]);
        posts.Clear();
        var executor = new MacroPlaybackExecutor(new SendInputMacroSink());
        var result = executor.RunAsync(
            document,
            new PlaybackExecutionOptions(
                PlaybackMode.FixedCount,
                1,
                PixelEvaluationMode.Skip,
                NoWait: true,
                PrecisionMode.UltraLowJitter,
                BackgroundWindow: true,
                BackgroundProcess: "Game.exe"),
            CancellationToken.None).GetAwaiter().GetResult();
        Assert.Equal(PlaybackRunStatus.Completed, result.Status);
        Assert.Contains("background window input requires managed playback", result.InputStats?.NativeFallbackReason ?? "");
        Assert.True(posts.Any(message => message.Kind == BackgroundMessageKind.KeyDown));
        Assert.False(BackgroundWindowSession.IsActive);

        Assert.Throws<InvalidOperationException>(() => executor.RunAsync(
            document,
            new PlaybackExecutionOptions(
                PlaybackMode.FixedCount,
                1,
                PixelEvaluationMode.Skip,
                NoWait: true,
                BackgroundWindow: true,
                BackgroundProcess: "Missing.exe"),
            CancellationToken.None).GetAwaiter().GetResult());
        Assert.False(BackgroundWindowSession.IsActive);
    }
    finally
    {
        BackgroundWindowSession.ResetForTests();
    }

    var library = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroLibraryPanel.xaml.cs"));
    var basic = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "MacroBasicControlDialog.xaml.cs"));
    var mainWindow = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "MainWindow.xaml.cs"));
    var picker = File.ReadAllText(Path.Combine("src", "ui", "MacroStudio", "Controls", "ScreenPixelSampler.cs"));
    Assert.Contains("BackgroundProcessRequired", basic);
    Assert.Contains("IsGlobal", library);
    Assert.Contains("BackgroundProcessSelection.Resolve", mainWindow);
    Assert.Contains("!route.Background", mainWindow);
    Assert.Contains("TryCaptureVirtualScreen", picker);
}


static void ApplicationLogsAreResilient()
{
    string directory = Path.Combine(Path.GetTempPath(), "MacroHid-log-test-" + Guid.NewGuid());
    try
    {
        var writer = new RollingLogFile(directory, "concurrent");
        Parallel.For(0, 100, i => writer.Write("INFO", "Test", $"record-{i}"));
        var lines = File.ReadAllLines(Path.Combine(directory, "concurrent.log"));
        Assert.Equal(100, lines.Length);
        Assert.Equal(100, lines.Select(line => line[(line.LastIndexOf("record-", StringComparison.Ordinal))..]).Distinct().Count());

        var rotating = new RollingLogFile(directory, "rotating", 256);
        for (int i = 0; i < 20; i++) rotating.Write("ERROR", "Test", $"error-{i}: " + new string('x', 120));
        Assert.Equal(3, Directory.GetFiles(directory, "rotating.log*").Length);
        Assert.Contains("error-19", File.ReadAllText(Path.Combine(directory, "rotating.log")));
        Assert.Contains("error-18", File.ReadAllText(Path.Combine(directory, "rotating.log.1")));

        string blocked = Path.Combine(directory, "blocked");
        File.WriteAllText(blocked, "This file prevents directory creation.");
        new RollingLogFile(blocked, "cannot-write").Write("ERROR", "Test", "Must not throw");
        Assert.Equal("This file prevents directory creation.", File.ReadAllText(blocked));
    }
    finally
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }
}

static void FpsErrorsPreserveContext()
{
    foreach (bool fufu in new[] { false, true })
    {
        foreach (Exception failure in new Exception[]
        {
            new UnauthorizedAccessException("无法读取 DLL 文件：example.dll"),
            new System.ComponentModel.Win32Exception(5, "OpenProcess 被拒绝"),
            new System.ComponentModel.Win32Exception(299, "读取内存不完整")
        })
        {
            GameMemoryFpsSession.ResetForTests();
            FufuFpsSession.ResetForTests();
            try
            {
                using var owner = new PlaybackEffectScope();
                if (fufu) FufuFpsSession.TestOpenChannel = () => throw failure;
                else GameMemoryFpsSession.TestOpenChannel = () => throw failure;
                var step = new YsrFpsToggleStep(117, YsrFpsAction.Start, fufu ? FpsBackend.Fufu : FpsBackend.Ky3);
                string? error;
                bool applied = fufu ? FufuFpsSession.TryApply(step, out error) : GameMemoryFpsSession.TryApply(step, out error);
                Assert.False(applied);
                Assert.Contains(failure.Message, error!);
                if (failure is System.ComponentModel.Win32Exception native)
                    Assert.Contains($"Windows 错误码：{native.NativeErrorCode}", error!);
            }
            finally
            {
                GameMemoryFpsSession.ResetForTests();
                FufuFpsSession.ResetForTests();
            }
        }
    }
}

static void UnlockerChannels()
{
    nint buffer = Marshal.AllocHGlobal(16);
    try
    {
        Marshal.WriteInt32(buffer, 0, 1234); Marshal.WriteInt32(buffer, 4, 151); Marshal.WriteInt32(buffer, 8, 5678);
        using var memory = new WindowsGameFpsMemory(Environment.ProcessId);
        using var channel = new Ky3TargetChannel(memory, buffer + 4);
        channel.Write(117); Assert.Equal(117, channel.Read());
        ((IYsrFpsChannel)channel).Restore(151); Assert.Equal(151, channel.Read());
        Assert.Equal(1234, Marshal.ReadInt32(buffer, 0)); Assert.Equal(5678, Marshal.ReadInt32(buffer, 8));
        using var fufuMemory = new WindowsGameFpsMemory(Environment.ProcessId);
        using var fufu = new FufuMemoryTargetChannel(fufuMemory, buffer + 4);
        fufu.Write(117); Assert.Equal(117, fufu.Read());
        fufu.Write(0); Assert.Equal(999, fufu.Read());
        fufu.Restore(178); Assert.Equal(178, fufu.Read());
        fufu.Restore(10000); Assert.Equal(10000, fufu.Read());
        Assert.Equal(1234, Marshal.ReadInt32(buffer, 0)); Assert.Equal(5678, Marshal.ReadInt32(buffer, 8));
    }
    finally { Marshal.FreeHGlobal(buffer); }
    string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".ini");
    try
    {
        File.WriteAllText(file, "[FpsUnlock]\nValue=1\n[TargetFps]\nValue=151\n[Other]\nValue=42\n");
        using var channel = new FufuConfigTargetChannel(file);
        channel.Write(117); Assert.Equal(117, channel.Read());
        ((IYsrFpsChannel)channel).Restore(151); Assert.Equal(151, channel.Read());
        Assert.Contains("Value=42", File.ReadAllText(file));
    }
    finally { File.Delete(file); }
}
static void FufuCardsCleanup()
{
    var start = MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.FufuFpsStart);
    var stop = MacroActionTemplateFactory.CreateStep(MacroActionTemplateKind.FufuFpsStop);
    var doc = new MacroDocument(1, "fufu", [start, stop]);
    Assert.Equal(start, McrxParser.Parse(McrxSerializer.Serialize(doc)).Steps[0]);
    Assert.Contains("fufu.fps.start", McrxSerializer.Serialize(doc));
    FufuFpsSession.ResetForTests();
    var fake = new FakeYsrChannel(151); FufuFpsSession.TestOpenChannel = () => fake;
    try
    {
        using (var owner = new PlaybackEffectScope())
            Assert.True(YsrFpsSession.TryApply(new(117, YsrFpsAction.Start, FpsBackend.Fufu), out _));
        Assert.Equal(151, fake.Read());
    }
    finally { FufuFpsSession.ResetForTests(); }
}

sealed class FakeYsrChannel(int fps) : IYsrFpsChannel
{
    public int Fps = fps;
    public bool Disposed;
    public int? FailFps;
    public int Read() => Volatile.Read(ref Fps);
    public void Write(int value)
    {
        if (FailFps == value) throw new IOException("test write failed");
        Volatile.Write(ref Fps, value);
    }
    public void Dispose() => Disposed = true;
}

static class Assert
{
    public static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
        }
    }

    public static void True(bool value)
    {
        if (!value)
        {
            throw new InvalidOperationException("Expected true, got false.");
        }
    }

    public static void False(bool value)
    {
        if (value)
        {
            throw new InvalidOperationException("Expected false, got true.");
        }
    }

    public static void Empty<T>(IReadOnlyCollection<T> values)
    {
        if (values.Count != 0)
        {
            throw new InvalidOperationException($"Expected empty collection, got {values.Count} item(s).");
        }
    }

    public static void Single<T>(IReadOnlyCollection<T> values)
    {
        if (values.Count != 1)
        {
            throw new InvalidOperationException($"Expected single item, got {values.Count} item(s).");
        }
    }

    public static void Contains(string expected, string actual)
    {
        if (!actual.Contains(expected, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Expected '{actual}' to contain '{expected}'.");
        }
    }

    public static void DoesNotContain(string unexpected, string actual)
    {
        if (actual.Contains(unexpected, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Expected text to not contain '{unexpected}'.");
        }
    }

    public static void SequenceEqual(byte[] expected, byte[] actual)
    {
        if (!expected.SequenceEqual(actual))
        {
            throw new InvalidOperationException($"Expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}].");
        }
    }

    public static T IsType<T>(object value)
    {
        if (value is not T)
        {
            throw new InvalidOperationException($"Expected {typeof(T).Name}, got {value.GetType().Name}.");
        }

        return (T)value;
    }

    public static void Throws<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected exception {typeof(TException).Name}.");
    }
}

[StructLayout(LayoutKind.Sequential)]
readonly struct ProbeNativeBatch
{
    public ProbeNativeBatch(long dueTicks, uint inputOffset, uint inputCount, uint actionCount)
    {
        DueTicks = dueTicks;
        InputOffset = inputOffset;
        InputCount = inputCount;
        ActionCount = actionCount;
    }

    public readonly long DueTicks;
    public readonly uint InputOffset;
    public readonly uint InputCount;
    public readonly uint ActionCount;
}

[StructLayout(LayoutKind.Sequential)]
struct ProbeNativeRunOptions
{
    public int PrecisionMode;
    public int EnableCpuScan;
    public int OutlierThresholdUs;
    public int LoopStepCount;
    public long QpcFrequency;
    public int NativeEngineMode;
    public IntPtr OutlierEvents;
    public uint OutlierEventCapacity;
}

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int ProbeCreatePlanDelegate(
    IntPtr inputs,
    uint inputCount,
    [In] ProbeNativeBatch[] batches,
    uint batchCount,
    out IntPtr plan);

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int ProbeRunControlledDelegate(
    IntPtr plan,
    ref ProbeNativeRunOptions options,
    ref int cancelFlag,
    IntPtr playbackControl,
    IntPtr stats);

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate IntPtr ProbeCreateControlDelegate();

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate void ProbeControlCommandDelegate(IntPtr value);

sealed class ControlledPlaybackExecutor : IMacroPlaybackExecutor
{
    private readonly TaskCompletionSource<PlaybackRunResult> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public PlaybackExecutionOptions? LastOptions { get; private set; }

    public CancellationToken LastCancellationToken { get; private set; }

    public Task<PlaybackRunResult> RunAsync(
        MacroDocument document,
        PlaybackExecutionOptions options,
        CancellationToken cancellationToken)
    {
        LastOptions = options;
        LastCancellationToken = cancellationToken;
        return completion.Task;
    }

    public void Complete()
    {
        completion.TrySetResult(new PlaybackRunResult(PlaybackRunStatus.Completed, IterationsCompleted: 1, ActionsSubmitted: 0, Cancelled: false, InputStats: null));
    }
}

sealed class FailingPlaybackExecutor(Exception failure) : IMacroPlaybackExecutor
{
    public Task<PlaybackRunResult> RunAsync(
        MacroDocument document,
        PlaybackExecutionOptions options,
        CancellationToken cancellationToken)
    {
        return Task.FromException<PlaybackRunResult>(failure);
    }
}

sealed class TimestampedInputSink : IMacroInputSink
{
    public bool IsAvailable => true;
    public List<long> Downs { get; } = [];
    public void Submit(uint sequence, InputAction action)
    {
        if (action is KeyInputAction { Kind: KeyActionKind.Down }) Downs.Add(Stopwatch.GetTimestamp());
    }
    public InputSubmissionStats? GetStats() => null;
}
sealed class RecordingInputSink : IMacroInputSink
{
    public bool IsAvailable => true;

    public List<InputAction> Actions { get; } = [];

    public void Submit(uint sequence, InputAction action)
    {
        Actions.Add(action);
    }

    public InputSubmissionStats? GetStats()
    {
        return null;
    }
}

sealed class FailOnceInputSink : IMacroInputSink
{
    private readonly int failOnAttempt;

    public FailOnceInputSink(int failOnAttempt)
    {
        this.failOnAttempt = failOnAttempt;
    }

    public bool IsAvailable => true;
    public int Attempts { get; private set; }
    public List<InputAction> Actions { get; } = [];

    public void Submit(uint sequence, InputAction action)
    {
        Attempts++;
        if (Attempts == failOnAttempt)
        {
            throw new InvalidOperationException("Simulated input injection failure between KD and KU.");
        }

        Actions.Add(action);
    }

    public InputSubmissionStats? GetStats() => null;
}

sealed class CancellingInputSink : IMacroInputSink
{
    private readonly CancellationTokenSource cancellation;
    private readonly int cancelAfter;

    public CancellingInputSink(CancellationTokenSource cancellation, int cancelAfter)
    {
        this.cancellation = cancellation;
        this.cancelAfter = cancelAfter;
    }

    public bool IsAvailable => true;
    public List<InputAction> Actions { get; } = [];

    public void Submit(uint sequence, InputAction action)
    {
        Actions.Add(action);
        if (Actions.Count >= cancelAfter)
        {
            cancellation.Cancel();
        }
    }

    public InputSubmissionStats? GetStats() => null;
}

sealed class CancellingOnActionInputSink : IMacroInputSink
{
    private readonly object gate = new();
    private readonly CancellationTokenSource cancellation;
    private readonly InputAction target;
    private readonly int cancelAfterMatches;
    private readonly List<InputAction> actions = [];
    private int matches;

    public CancellingOnActionInputSink(
        CancellationTokenSource cancellation,
        InputAction target,
        int cancelAfterMatches)
    {
        this.cancellation = cancellation;
        this.target = target;
        this.cancelAfterMatches = cancelAfterMatches;
    }

    public bool IsAvailable => true;

    public IReadOnlyList<InputAction> Actions
    {
        get
        {
            lock (gate)
            {
                return actions.ToArray();
            }
        }
    }

    public void Submit(uint sequence, InputAction action)
    {
        lock (gate)
        {
            actions.Add(action);
            if (action == target && ++matches >= cancelAfterMatches)
            {
                cancellation.Cancel();
            }
        }
    }

    public InputSubmissionStats? GetStats() => null;
}

sealed class TimestampInputSink : IMacroInputSink
{
    private readonly object gate = new();
    private readonly List<(InputAction Action, long Timestamp)> entries = [];

    public bool IsAvailable => true;

    public IReadOnlyList<(InputAction Action, long Timestamp)> Entries
    {
        get
        {
            lock (gate)
            {
                return entries.ToArray();
            }
        }
    }

    public void Submit(uint sequence, InputAction action)
    {
        lock (gate)
        {
            entries.Add((action, Stopwatch.GetTimestamp()));
        }
    }

    public InputSubmissionStats? GetStats() => null;
}

sealed class CancellingDelayStrategy : IPlaybackDelayStrategy
{
    private readonly CancellationTokenSource cancellation;

    public CancellingDelayStrategy(CancellationTokenSource cancellation)
    {
        this.cancellation = cancellation;
    }

    public void WaitUntil(long dueTick, long qpcFrequency, CancellationToken cancellationToken, bool noWait)
    {
        cancellation.Cancel();
        cancellationToken.ThrowIfCancellationRequested();
    }
}

sealed class ScriptedConditionEvaluator : IConditionEvaluator
{
    private readonly Queue<bool> results;

    public ScriptedConditionEvaluator(IEnumerable<bool> scriptedResults)
    {
        results = new Queue<bool>(scriptedResults);
    }

    public int EvaluateCount { get; private set; }

    public bool Evaluate(IConditionMatcher matcher, CancellationToken cancellationToken = default)
    {
        EvaluateCount++;
        return results.Count > 0 && results.Dequeue();
    }
}

sealed class FakeHighResolutionClock : IHighResolutionClock
{
    private long timestamp;

    public FakeHighResolutionClock(long frequency)
    {
        Frequency = frequency;
    }

    public long Frequency { get; }

    public long GetTimestamp() => timestamp;

    public void Advance(long ticks) => timestamp += ticks;
}

sealed class RecordingMacroSink : IMacroInputSink
{
    private readonly Action<InputAction> onSubmit;

    public RecordingMacroSink(Action<InputAction> onSubmit)
    {
        this.onSubmit = onSubmit;
    }

    public List<InputAction> Actions { get; } = [];

    public bool IsAvailable => true;

    public void Submit(uint sequence, InputAction action)
    {
        Actions.Add(action);
        onSubmit(action);
    }

    public InputSubmissionStats? GetStats() => null;
}

sealed class ImmediatePlaybackDelayStrategy : IPlaybackDelayStrategy
{
    private readonly FakeHighResolutionClock clock;

    public ImmediatePlaybackDelayStrategy(FakeHighResolutionClock clock)
    {
        this.clock = clock;
    }

    public void WaitUntil(long dueTick, long qpcFrequency, CancellationToken cancellationToken, bool noWait)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (dueTick > clock.GetTimestamp())
        {
            clock.Advance(dueTick - clock.GetTimestamp());
        }
    }
}

sealed class FakeFpsProcessMemory : IGameFpsMemory
{
    public readonly byte[] Bytes = new byte[0x10000];
    public nint Base => 0x100000;
    public bool IsAlive => true;
    public byte[] Read(nint address, int size) => Bytes.AsSpan(checked((int)(address - Base)), size).ToArray();
    public void Write(nint address, byte[] data) => data.CopyTo(Bytes, checked((int)(address - Base)));
    public bool IsWritable(nint address, int size) => address - Base >= 0x3000 && address - Base + size <= 0x3100;
    public bool IsExecutable(nint address) => address - Base >= 0x1000 && address - Base < 0x2000 ||
        address - Base >= 0x8000 && address - Base < 0x8100;
    public void Dispose() { }
}
