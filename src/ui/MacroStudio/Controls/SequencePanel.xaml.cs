using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MacroHid.Core;
using MacroStudio.Services;

namespace MacroStudio.Controls;

public partial class SequencePanel : UserControl
{
    private const int MaxUndoDepth = 64;

    private MacroEditorState? state;
    private bool updatingMacroName;
    private bool isReadOnly;
    private bool isRecording;
    private bool? compactHeader;
    private long scheduledCount;
    private IReadOnlyList<ConditionalDirective> startupGates = [];
    private int conditionCount;
    private string? waitingGateName;
    private string? waitingGateId;
    private string editorText = string.Empty;
    private MacroDocument? parsedDocument;
    private Dictionary<string, MacroDocument?> estimateCache = new(StringComparer.OrdinalIgnoreCase);
    private MacroLibrarySnapshot? estimateLibrary;
    private readonly List<string> undoStack = [];
    private readonly List<string> redoStack = [];
    private readonly Dictionary<string, StepSequencePanel.ViewState> historyViews = [];

    private bool updatingLibraryPath;
    private string committedLibraryPath = string.Empty;

    public event Action? SaveLibraryRequested;
    public event Action? RunNowRequested;
    public event Action<bool>? EditorTabRequested;
    public event Action<string>? StartupGateRequested;
    public event Action? ShowActionsRequested;
    public event Action? StopRequested;
    public event Action<MacroRecordingMode>? RecordingStartRequested;
    public event Action? RecordingStopRequested;
    public event Action<int>? StepSelectionChanged;
    public event Action<MacroActionTemplateKind, string, int>? ActionTemplateDropped;
    public event Action<string, string, int>? MacroLibraryDropped;
    public event Action? UndoApplied;
    public event Action? RedoApplied;
    public event Action? DocumentEdited;
    public event Action? SequenceActivated;
    public event Action<string>? EditorTextChanged;
    public event Action<bool>? EditLockChanged;
    public event Action<string>? OpenReferencedMacroRequested;
    public event Action? ReturnPreviousMacroRequested;
    public event Action<string>? LibraryPathNavigateRequested;

    public SequencePanel()
    {
        InitializeComponent();
        SizeChanged += (_, e) => ApplyHeaderDensity(e.NewSize);
        StepSequenceControl.AddActionRequested += () => ShowActionsRequested?.Invoke();
    }

    public string EditorText
    {
        get => editorText;
        set
        {
            var normalized = value ?? string.Empty;
            if (string.Equals(editorText, normalized, StringComparison.Ordinal))
            {
                return;
            }

            editorText = normalized;
            parsedDocument = null;
            EditorTextChanged?.Invoke(editorText);
        }
    }

    public int SelectedStepIndex
    {
        get => StepSequenceControl.SelectedStepIndex;
        set => StepSequenceControl.SelectedStepIndex = value;
    }

    public IReadOnlyList<int> SelectedStepPath => StepSequenceControl.SelectedStepPath;
    public string MacroName => MacroNameBox.Text.Trim();
    public bool CanUndo => undoStack.Count > 0;
    public bool CanRedo => redoStack.Count > 0;
    public bool IsReadOnly => isReadOnly;

    public void Initialize(MacroEditorState editorState)
    {
        state = editorState;
        StepSequenceControl.Initialize(editorState);
        StepSequenceControl.SetMacroResolvers(ResolveMacroDisplayName, ResolveMacroForEstimate);
        StepSequenceControl.BeforeStepsChanged += CaptureUndoSnapshot;
        StepSequenceControl.StepsChanged += OnStepSequenceStepsChanged;
        StepSequenceControl.StepSelectionChanged += index => StepSelectionChanged?.Invoke(index);
        StepSequenceControl.ActionTemplateDropped += (kind, parentPath, insertIndex) => ActionTemplateDropped?.Invoke(kind, parentPath, insertIndex);
        StepSequenceControl.MacroLibraryDropped += (macroId, parentPath, insertIndex) => MacroLibraryDropped?.Invoke(macroId, parentPath, insertIndex);
        StepSequenceControl.UndoRequested += UndoLastChange;
        StepSequenceControl.RedoRequested += RedoLastChange;
        StepSequenceControl.ClearRequested += ClearAllSteps;
        StepSequenceControl.Activated += () => SequenceActivated?.Invoke();
        StepSequenceControl.OpenReferencedMacroRequested += reference => OpenReferencedMacroRequested?.Invoke(reference);
        StepSequenceControl.ReturnPreviousMacroRequested += () => ReturnPreviousMacroRequested?.Invoke();
    }

    internal void ConfigureConditionActionTiming(ConditionDirectivePanel panel) =>
        panel.SetActionMacroResolvers(ResolveMacroDisplayName, ResolveMacroForEstimate);

    internal void RefreshMacroReferences(ConditionDirectivePanel panel)
    {
        estimateCache.Clear();
        estimateLibrary = state?.LibrarySnapshot;
        if (parsedDocument is not { } document || MacroCallReferenceCollector.Collect(document).Count == 0)
            return;

        DurationText.Text = FormatDurationRange(MacroDurationEstimator.EstimateSteps(document.Steps, ResolveMacroForEstimate));
        StepSequenceControl.RefreshMacroReferences();
        panel.RefreshActionMacroReferences();
    }

    public void ApplyLocalization()
    {
        SaveLabel.Text = L("SaveLibrary");
        UpdateEditorTabLabels();
        RefreshStartupGateButton();
        RunNowHeaderButton.Content = L("RunNow");
        AddStepActionButton.Content = "＋ " + L("StudioAddAction");
        RunNowHeaderButton.ToolTip = L("RunNowOnceHint");
        StopHeaderButton.Content = L("Stop");
        StandaloneConditionLabel.Text = L("ConditionMacroFileType");
        RecordInputButton.Content = L(isRecording ? "StopRecording" : "StartRecording");
        RecordInputButton.ToolTip = L("RecordingHelp");
        RecordingStatusText.Text = isRecording ? L("RecordingActive") : string.Empty;
        NameLabelText.Text = L("Name");
        LibraryPathLabelText.Text = L("LibraryPath");
        LibraryPathBox.ToolTip = L("LibraryPathHelp");
        ScheduledStepsLabelText.Text = L("StudioSequenceRows");
        RefreshStepCount();
        DurationLabelText.Text = L("Duration");
        DelayAdjustSection.Header = L("SequenceDelayTools");
        DelayAdjustLabel.Text = L("DelayAdjustLabel");
        DelayAdjustBox.ToolTip = L("DelayAdjustHelp");
        DelayFloorLabel.Text = L("DelayFloorLabel");
        DelayFloorBox.ToolTip = L("DelayFloorHelp");
        DelayAdjustButton.Content = L("DelayAdjustButton");
        DelayAdjustButton.ToolTip = L("DelayAdjustButtonHelp");
        RefreshLockButton();
        StepSequenceControl.ApplyLocalization();
    }

    internal void SetConditionEditor(ConditionDirectivePanel? panel, bool standalone)
    {
        ConditionEditorHost.Content = panel;
        var showingConditions = panel is not null;
        var sequenceVisibility = showingConditions ? Visibility.Collapsed : Visibility.Visible;
        MainStepsHost.Visibility = sequenceVisibility;
        SequenceStats.Visibility = standalone ? Visibility.Collapsed : Visibility.Visible;
        AddStepActionButton.Visibility = sequenceVisibility;
        RecordInputButton.Visibility = sequenceVisibility;
        DelayAdjustSection.Visibility = sequenceVisibility;
        ConditionEditorHost.Visibility = showingConditions ? Visibility.Visible : Visibility.Collapsed;
        StandaloneConditionLabel.Visibility = standalone ? Visibility.Visible : Visibility.Collapsed;
        EditorTabs.Visibility = standalone ? Visibility.Collapsed : Visibility.Visible;
        MainSequenceTab.IsChecked = !showingConditions;
        ConditionsTab.IsChecked = showingConditions;
    }

    internal void SetStartupGateWait(string? name, string? id)
    {
        waitingGateName = name;
        waitingGateId = id;
        RefreshStartupGateButton();
    }

    private void UpdateEditorTabLabels()
    {
        MainSequenceTab.Content = L("StudioMainSequenceTab");
        ConditionsTab.Content = LocalizationService.Format("StudioConditionsTabCount", conditionCount);
    }

    private void RefreshStartupGateButton()
    {
        StartupGateButton.Visibility = waitingGateName is not null || startupGates.Count > 0
            ? Visibility.Visible : Visibility.Collapsed;
        StartupGateButton.IsEnabled = waitingGateName is null || waitingGateId is not null;
        if (waitingGateName is not null)
        {
            StartupGateHeaderText.Text = LocalizationService.Format("StudioWaitingForGate", waitingGateName);
            StartupGateButton.ToolTip = StartupGateHeaderText.Text;
            return;
        }

        StartupGateHeaderText.Text = startupGates.Count switch
        {
            0 => string.Empty,
            1 => LocalizationService.Format("StudioStartupGate", StartupGateName(startupGates[0])),
            _ => LocalizationService.Format("StudioStartupGateCount", StartupGateName(startupGates[0]), startupGates.Count - 1)
        };
        StartupGateButton.ToolTip = startupGates.Count == 0 ? null :
            L("StudioStartupGatesHelp") + "\n" + string.Join("\n", startupGates.Select(StartupGateName));
    }

    internal static string StartupGateName(ConditionalDirective gate) =>
        string.IsNullOrWhiteSpace(gate.Name) ? L("PlaybackUnnamedStartupGate") : gate.Name;

    private void EditorTab_Click(object sender, RoutedEventArgs e)
    {
        var showConditions = ReferenceEquals(sender, ConditionsTab);
        MainSequenceTab.IsChecked = !showConditions;
        ConditionsTab.IsChecked = showConditions;
        EditorTabRequested?.Invoke(showConditions);
    }

    private void StartupGateButton_Click(object sender, RoutedEventArgs e)
    {
        var conditionId = waitingGateId ?? startupGates.FirstOrDefault()?.Id;
        if (conditionId is not null) StartupGateRequested?.Invoke(conditionId);
    }

    private void RefreshLockButton()
    {
        LockLabel.Text = L(isReadOnly ? "UnlockMacro" : "LockMacro");
        MacroLockButton.ToolTip = LockLabel.Text + "\n" + L(isReadOnly ? "UnlockMacroHelp" : "LockMacroHelp");
        LockGlyph.Data = Geometry.Parse(isReadOnly
            ? "M2,7 H14 V15 H2 Z M5,7 V4 A3,3 0 0 1 11,4 V7 M8,10 V12"
            : "M2,7 H14 V15 H2 Z M5,7 V4 A3,3 0 0 1 11,4 M8,10 V12");
    }

    public void SetReadOnly(bool value)
    {
        isReadOnly = value;
        MacroLockButton.IsChecked = value;
        RefreshLockButton();
        MacroNameBox.IsReadOnly = value;
        SaveLibraryButton.IsEnabled = !value;
        AddStepActionButton.IsEnabled = !value;
        RecordInputButton.IsEnabled = isRecording || !value;
        DelayAdjustBox.IsEnabled = !value;
        DelayFloorBox.IsEnabled = !value;
        DelayAdjustButton.IsEnabled = !value;
        StepSequenceControl.SetReadOnly(value);
    }

    public void SetLibraryPath(string path)
    {
        committedLibraryPath = path ?? string.Empty;
        updatingLibraryPath = true;
        try
        {
            LibraryPathBox.Text = committedLibraryPath;
        }
        finally
        {
            updatingLibraryPath = false;
        }
    }

    private void LibraryPathBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        CommitLibraryPath();
        e.Handled = true;
    }

    private void LibraryPathBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!updatingLibraryPath)
        {
            CommitLibraryPath();
        }
    }

    private void CommitLibraryPath()
    {
        var path = LibraryPathBox.Text.Trim();
        if (string.Equals(path, committedLibraryPath, StringComparison.Ordinal))
        {
            return;
        }

        LibraryPathNavigateRequested?.Invoke(path);
    }

    public void SetRecordingState(bool recording, int inputCount = 0)
    {
        isRecording = recording;
        MacroLockButton.IsEnabled = !recording;
        RecordInputButton.Content = L(recording ? "StopRecording" : "StartRecording");
        RecordInputButton.ToolTip = L("RecordingHelp");
        RecordInputButton.IsEnabled = recording || !isReadOnly;
        RecordingStatusText.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
        RecordingStatusText.Text = recording
            ? (inputCount > 0
                ? LocalizationService.Format("RecordingCaptured", inputCount)
                : L("RecordingActive"))
            : string.Empty;
    }

    public void SetEditorDocument(MacroDocument document)
    {
        EditorText = McrxSerializer.Serialize(document);
        parsedDocument = document;
        ValidateCurrentMacro();
        UpdateUndoButtonState();
    }

    public void SetParsedDocument(string text, MacroDocument document)
    {
        EditorText = text;
        parsedDocument = document;
        ValidateCurrentMacro();
    }

    public void CaptureUndoSnapshot()
    {
        if (isReadOnly) return;
        var current = EditorText;
        if (string.IsNullOrWhiteSpace(current))
        {
            return;
        }

        if (undoStack.Count > 0 && string.Equals(undoStack[^1], current, StringComparison.Ordinal))
        {
            return;
        }

        historyViews[current] = StepSequenceControl.CaptureViewState();
        PushSnapshot(undoStack, current);
        foreach (var key in historyViews.Keys.Where(key => !undoStack.Contains(key) && !redoStack.Contains(key)).ToArray()) historyViews.Remove(key);
        redoStack.Clear();

        UpdateUndoButtonState();
    }

    public void ClearUndoHistory()
    {
        undoStack.Clear();
        redoStack.Clear();
        historyViews.Clear();
        UpdateUndoButtonState();
    }

    public void UndoLastChange()
    {
        if (isReadOnly) return;
        if (undoStack.Count == 0)
        {
            return;
        }

        var previous = undoStack[^1];
        undoStack.RemoveAt(undoStack.Count - 1);
        historyViews[EditorText] = StepSequenceControl.CaptureViewState();
        PushSnapshot(redoStack, EditorText);
        EditorText = previous;
        ValidateCurrentMacro();
        if (historyViews.TryGetValue(previous, out var view)) StepSequenceControl.RestoreViewState(view);
        UpdateUndoButtonState();
        UndoApplied?.Invoke();
    }

    public void RedoLastChange()
    {
        if (isReadOnly) return;
        if (redoStack.Count == 0)
        {
            return;
        }

        var next = redoStack[^1];
        redoStack.RemoveAt(redoStack.Count - 1);
        historyViews[EditorText] = StepSequenceControl.CaptureViewState();
        PushSnapshot(undoStack, EditorText);
        EditorText = next;
        ValidateCurrentMacro();
        if (historyViews.TryGetValue(next, out var view)) StepSequenceControl.RestoreViewState(view);
        UpdateUndoButtonState();
        RedoApplied?.Invoke();
    }

    public void ValidateCurrentMacro()
    {
        try
        {
            var document = GetCurrentDocument();
            estimateCache.Clear();
            estimateLibrary = state?.LibrarySnapshot;
            scheduledCount = MacroScheduler.CountScheduledSteps(document.Steps);

            updatingMacroName = true;
            MacroNameBox.Text = document.Name;
            updatingMacroName = false;
            conditionCount = document.EffectiveConditions.Count;
            startupGates = document.EffectiveConditions.Where(condition =>
                condition.ExecutionMode == ConditionExecutionMode.GateMainSequence).ToArray();
            UpdateEditorTabLabels();
            RefreshStartupGateButton();
            DurationText.Text = FormatDurationRange(MacroDurationEstimator.EstimateSteps(document.Steps, ResolveMacroForEstimate));
            StepSequenceControl.SetSteps(document.Steps);
            RefreshStepCount();
        }
        catch (Exception ex)
        {
            updatingMacroName = true;
            MacroNameBox.Text = string.Empty;
            updatingMacroName = false;
            StepCountText.Text = "0";
            SequenceStats.ToolTip = null;
            DurationText.Text = "0 ms";
            // Preserve the last valid sequence during incomplete edits.
            // Keep the JSON text as the source of truth and surface parse errors in the status row.
            StepSequenceControl.SetTitle(ex.Message);
        }
    }

    public MacroDocument GetCurrentDocument() => parsedDocument ??= McrxParser.Parse(EditorText);

    private void RefreshStepCount()
    {
        // Rows include waits and nested edits. Scheduling expands repeats and excludes waits.
        StepCountText.Text = StepSequenceControl.RowCount.ToString(CultureInfo.CurrentCulture);
        SequenceStats.ToolTip = LocalizationService.Format("StudioSequenceSummaryHelp", scheduledCount);
    }

    private void ApplyHeaderDensity(Size space)
    {
        var compact = space.Width < 540 || space.Height < 650;
        var usable = space.Width - (compact ? 34 : 48);
        StartupGateButton.MaxWidth = Math.Clamp(usable - 355, 112, 244);
        SaveLabel.Visibility = LockLabel.Visibility = usable < 520 ? Visibility.Collapsed : Visibility.Visible;
        if (compactHeader == compact) return;
        compactHeader = compact;
        SequenceRoot.Margin = compact ? new Thickness(17, 8, 17, 8) : new Thickness(24, 12, 24, 10);
        MacroNameBox.Height = compact ? 38 : 48;
        MacroNameBox.FontSize = compact ? 24 : 30;
        RunNowHeaderButton.MinWidth = compact ? 76 : 88;
        AddStepActionButton.MinWidth = compact ? 71 : 82;
        StopHeaderButton.MinWidth = compact ? 45 : 56;
        RecordInputButton.MinWidth = compact ? 76 : 92;
        foreach (Control command in SequenceHeaderCommands.Children)
        {
            command.Height = compact ? 31 : 34;
        }
    }

    public void SetRunNowHint(bool continuous) =>
        RunNowHeaderButton.ToolTip = L(continuous ? "RunNowConfiguredModeHint" : "RunNowOnceHint");

    public IReadOnlyList<StepChoice> GetStepChoices() => StepSequenceControl.GetStepChoices();

    public void InsertSteps(IReadOnlyList<MacroStep> stepsToInsert) => StepSequenceControl.InsertSteps(stepsToInsert);
    public void InsertStepsAt(IReadOnlyList<MacroStep> stepsToInsert, int insertIndex) => StepSequenceControl.InsertStepsAt(stepsToInsert, insertIndex);
    public void InsertStepsAtPath(IReadOnlyList<MacroStep> stepsToInsert, string parentPathText, int insertIndex) => StepSequenceControl.InsertStepsAtPath(stepsToInsert, parentPathText, insertIndex);
    public bool HandleExplorerShortcut(Key key, ModifierKeys modifiers) => StepSequenceControl.HandleExplorerShortcut(key, modifiers);
    public bool SelectAllSteps() => StepSequenceControl.SelectAllSteps();
    public bool CopySelectedStepsToClipboard() => StepSequenceControl.CopySelectedStepsToClipboard();
    public bool CutSelectedStepsToClipboard() => StepSequenceControl.CutSelectedStepsToClipboard();
    public bool PasteStepsFromClipboard() => StepSequenceControl.PasteStepsFromClipboard();
    public void MoveSelectedStep(int offset) => StepSequenceControl.MoveSelectedStep(offset);
    public void MoveSelectedSteps(int offset) => StepSequenceControl.MoveSelectedSteps(offset);
    public void DeleteSelectedStep() => StepSequenceControl.DeleteSelectedStep();
    public void DeleteStepAtIndex(int stepIndex) => StepSequenceControl.DeleteStepAtIndex(stepIndex);
    public void DeleteStepAtPath(IReadOnlyList<int> stepPath) => StepSequenceControl.DeleteStepAtPath(stepPath);
    public void DuplicateStepAtIndex(int stepIndex) => StepSequenceControl.DuplicateStepAtIndex(stepIndex);
    public void DuplicateStepAtPath(IReadOnlyList<int> stepPath) => StepSequenceControl.DuplicateStepAtPath(stepPath);
    public void ApplyEditedStep(MacroStep newStep) => StepSequenceControl.ApplyEditedStep(newStep);
    public void CloseInlineStepEditorOnExternalPointerDown(DependencyObject? source) => StepSequenceControl.CloseInlineStepEditorOnExternalPointerDown(source);
    public void SetConditionHighlights(IReadOnlyList<ConditionalDirective>? conditions, Func<int, Brush>? colorSelector = null) => StepSequenceControl.SetConditionHighlights(conditions, colorSelector);
    public void HighlightSingleCondition(int conditionIndex, ConditionalDirective? directive, Brush? color = null) => StepSequenceControl.HighlightSingleCondition(conditionIndex, directive, color);
    public void SetCanReturnPreviousMacro(bool canReturn) => StepSequenceControl.SetCanReturnPreviousMacro(canReturn);

    public void ClearAllSteps()
    {
        if (isReadOnly) return;
        var document = GetCurrentDocument();
        if (document.Steps.Count == 0 && document.EffectiveConditions.Count == 0)
        {
            return;
        }

        var confirmed = DialogOwnerService.MessageBoxSafe(
            Window.GetWindow(this),
            L("ClearAllConfirm"),
            L("ClearAll"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirmed != MessageBoxResult.Yes)
        {
            return;
        }

        CaptureUndoSnapshot();
        SetEditorDocument(document with
        {
            Steps = [],
            Conditions = []
        });
        RaiseDocumentEdited();
    }

    public void ApplyMacroName(string name)
    {
        if (isReadOnly) return;
        var document = GetCurrentDocument();
        if (string.Equals(document.Name, name, StringComparison.Ordinal)) return;
        CaptureUndoSnapshot();
        SetEditorDocument(document with { Name = name });
        RaiseDocumentEdited();
    }

    private void OnStepSequenceStepsChanged()
    {
        if (isReadOnly) return;
        var document = GetCurrentDocument();
        var edited = document with { Steps = StepSequenceControl.Steps };
        EditorText = McrxSerializer.Serialize(edited);
        parsedDocument = edited;
        ValidateCurrentMacro();
        RaiseDocumentEdited();
    }

    private string ResolveMacroDisplayName(string value)
    {
        return ResolveLibraryItem(value)?.Name ?? value;
    }

    private MacroDocument? ResolveMacroForEstimate(string reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return null;
        }

        reference = reference.Trim();
        try
        {
            var current = GetCurrentDocument();
            if (string.Equals(current.Name, reference, StringComparison.CurrentCultureIgnoreCase)
                || string.Equals(current.Id, reference, StringComparison.OrdinalIgnoreCase))
            {
                return current;
            }
        }
        catch
        {
            // Keep estimating from library references when the editor text is invalid.
        }

        if (estimateCache.TryGetValue(reference, out var cached)) return cached;
        var item = ResolveLibraryItem(reference);
        if (item is null || state is null) return estimateCache[reference] = null;
        if (estimateCache.TryGetValue(item.Id, out cached)) return estimateCache[reference] = cached;

        try
        {
            return estimateCache[reference] = estimateCache[item.Id] = state.LibraryStore.ReadMacro(item.Id);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException
            or System.Text.Json.JsonException or FormatException or KeyNotFoundException or InvalidOperationException)
        {
            return estimateCache[reference] = estimateCache[item.Id] = null;
        }
    }

    private MacroLibraryItem? ResolveLibraryItem(string? reference)
    {
        if (state is null || string.IsNullOrWhiteSpace(reference))
        {
            return null;
        }

        var snapshot = estimateLibrary ?? state.LibrarySnapshot;
        var preferredGroupId = snapshot.Items.FirstOrDefault(item =>
            string.Equals(item.Id, state.SelectedMacroId, StringComparison.OrdinalIgnoreCase))?.GroupId;
        return MacroLibraryResolver.Resolve(snapshot.Items, reference, preferredGroupId);
    }

    private void DelayAdjustBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        ApplyDelayAdjustment();
        e.Handled = true;
    }

    private void DelayAdjustButton_Click(object sender, RoutedEventArgs e) => ApplyDelayAdjustment();

    private void ApplyDelayAdjustment()
    {
        if (isReadOnly)
        {
            return;
        }

        if (!TryReadMilliseconds(DelayAdjustBox.Text, out var milliseconds))
        {
            DelayAdjustStatusText.Text = L("DelayAdjustInvalid");
            return;
        }

        if (!TryReadMilliseconds(DelayFloorBox.Text, out var floorMilliseconds) || floorMilliseconds < 0)
        {
            DelayAdjustStatusText.Text = L("DelayFloorInvalid");
            return;
        }

        MacroDocument document;
        try
        {
            document = McrxParser.Parse(EditorText);
        }
        catch (Exception ex)
        {
            DelayAdjustStatusText.Text = ex.Message;
            return;
        }

        var adjusted = DelayBatchAdjustment.Shift(
            document.Steps,
            TimeSpan.FromMilliseconds(milliseconds),
            TimeSpan.FromMilliseconds(floorMilliseconds));
        if (adjusted.DelayCount == 0)
        {
            DelayAdjustStatusText.Text = L("DelayAdjustNone");
            return;
        }

        if (adjusted.AdjustedCount == 0)
        {
            DelayAdjustStatusText.Text = L("DelayAdjustUnchanged");
            return;
        }

        CaptureUndoSnapshot();
        SetEditorDocument(document with { Steps = adjusted.Steps });
        RaiseDocumentEdited();
        DelayAdjustStatusText.Text = LocalizationService.Format("DelayAdjustApplied", adjusted.AdjustedCount);
    }

    private static bool TryReadMilliseconds(string text, out double milliseconds)
    {
        var trimmed = text.Trim();
        return double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out milliseconds)
            || double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out milliseconds);
    }

    private void SaveLibrary_Click(object sender, RoutedEventArgs e) => SaveLibraryRequested?.Invoke();
    private void MacroLockButton_Click(object sender, RoutedEventArgs e) => EditLockChanged?.Invoke(MacroLockButton.IsChecked == true);
    private void RunNow_Click(object sender, RoutedEventArgs e) => RunNowRequested?.Invoke();

    private void AddStepAction_Click(object sender, RoutedEventArgs e) => ShowActionsRequested?.Invoke();
    private void Stop_Click(object sender, RoutedEventArgs e) => StopRequested?.Invoke();
    private void RecordInputButton_Click(object sender, RoutedEventArgs e)
    {
        if (isRecording)
        {
            RecordingStopRequested?.Invoke();
        }
        else if (!isReadOnly)
        {
            RecordingModeMenu.Show(RecordInputButton, mode => RecordingStartRequested?.Invoke(mode));
        }
    }

    public void FocusMacroNameEditor()
    {
        var requestedDocument = parsedDocument;
        Dispatcher.BeginInvoke(() =>
        {
            if (isReadOnly || !ReferenceEquals(requestedDocument, parsedDocument)) return;
            MacroNameBox.Focus();
            MacroNameBox.SelectAll();
        }, DispatcherPriority.Input);
    }

    private void MacroNameBox_LostFocus(object sender, RoutedEventArgs e) => ApplyNameFromBox();

    private void MacroNameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && parsedDocument is { } document)
        {
            MacroNameBox.Text = document.Name;
            Keyboard.ClearFocus();
            e.Handled = true;
            return;
        }
        if (e.Key != Key.Enter) return;
        if (Keyboard.Modifiers == ModifierKeys.Alt)
        {
            e.Handled = true;
            return;
        }

        ApplyNameFromBox();
        Keyboard.ClearFocus();
        e.Handled = true;
    }

    private void ApplyNameFromBox()
    {
        if (updatingMacroName) return;
        var name = MacroNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            if (parsedDocument is { } current) MacroNameBox.Text = current.Name;
            return;
        }
        try { ApplyMacroName(name); }
        catch (Exception ex) { StepSequenceControl.SetTitle(ex.Message); }
    }

    private static string FormatDuration(TimeSpan duration)
    {
        return duration.TotalSeconds >= 1 ? $"{duration.TotalSeconds:0.###} s" : $"{duration.TotalMilliseconds:0.###} ms";
    }

    private static string FormatDurationRange(MacroDurationRange range)
    {
        return range.Min == range.Max
            ? FormatDuration(range.Max)
            : string.Join(" ~ ", [FormatDuration(range.Min), FormatDuration(range.Max)]);
    }

    internal event Action<bool, bool>? EditHistoryChanged;

    private void UpdateUndoButtonState()
    {
        StepSequenceControl.SetCanUndo(CanUndo);
        StepSequenceControl.SetCanRedo(CanRedo);
        EditHistoryChanged?.Invoke(CanUndo, CanRedo);
    }

    private static void PushSnapshot(List<string> stack, string snapshot)
    {
        if (string.IsNullOrWhiteSpace(snapshot)
            || (stack.Count > 0 && string.Equals(stack[^1], snapshot, StringComparison.Ordinal)))
        {
            return;
        }

        stack.Add(snapshot);
        if (stack.Count > MaxUndoDepth)
        {
            stack.RemoveAt(0);
        }
    }

    private void RaiseDocumentEdited()
    {
        DocumentEdited?.Invoke();
    }

    private static string L(string key) => LocalizationService.Get(key);
}
