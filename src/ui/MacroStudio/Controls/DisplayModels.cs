using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using MacroHid.Core;
using MacroStudio.Services;

namespace MacroStudio.Controls;

public sealed class BoolToThicknessConverter : IValueConverter
{
    public static readonly BoolToThicknessConverter Instance = new();
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is Visibility v && v == Visibility.Visible)
            return new Thickness(1.5);
        return new Thickness(0);
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class MacroLibraryListEntry
{
    private static readonly Brush MacroBrush = AccentPalette.Green;
    private static readonly Brush ConditionMacroBrush = AccentPalette.Orange;

    private MacroLibraryListEntry(MacroLibraryItem? item, string title, string subtitle, string icon, Brush accent, FontWeight weight)
    {
        Item = item;
        Title = title;
        Subtitle = subtitle;
        Icon = icon;
        Accent = accent;
        Weight = weight;
    }

    public MacroLibraryItem? Item { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public string Icon { get; }
    public Brush Accent { get; }
    public FontWeight Weight { get; }

    public static MacroLibraryListEntry Header(string title)
    {
        return new MacroLibraryListEntry(null, title, string.Empty, "F", Brushes.Gray, FontWeights.SemiBold);
    }

    public static MacroLibraryListEntry Macro(MacroLibraryItem item)
    {
        return Macro(item, null);
    }

    public static MacroLibraryListEntry Macro(MacroLibraryItem item, MacroDocument? document)
    {
        var kind = document?.Kind == MacroKind.Condition || item.IsConditionMacro
            ? MacroKind.Condition
            : MacroKind.Normal;
        var subtitle = item.UpdatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        if (kind == MacroKind.Condition)
        {
            subtitle = $"{LocalizationService.Get("ConditionMacroFileType")} · {subtitle}";
        }
        else if (document?.Playback.Trigger is { } trigger)
        {
            subtitle = $"{trigger} · {FormatPlaybackMode(document.Playback)} · {subtitle}";
        }

        var accent = kind == MacroKind.Condition ? ConditionMacroBrush : MacroBrush;
        return new MacroLibraryListEntry(item, item.Name, subtitle, "M", accent, FontWeights.Normal);
    }

    private static string FormatPlaybackMode(PlaybackSettings settings)
    {
        return settings.Mode switch
        {
            PlaybackMode.ToggleLoop => LocalizationService.Get("ModeToggleLoop"),
            PlaybackMode.HoldLoop => LocalizationService.Get("ModeHoldLoop"),
            PlaybackMode.FixedCount => FormatFixedCountMode(settings.Count),
            _ => settings.Mode.ToString()
        };
    }

    private static string FormatFixedCountMode(int count)
    {
        var label = LocalizationService.Get("ModeFixedCount");
        return label.Contains('N', StringComparison.Ordinal)
            ? label.Replace("N", count.ToString(CultureInfo.CurrentCulture), StringComparison.Ordinal)
            : string.Format(CultureInfo.CurrentCulture, "{0}: {1}", label, count);
    }
}

public sealed record MacroLibraryListenState(
    bool IsListening,
    bool IsConflict,
    string Trigger,
    string Mode,
    string GroupProcessFilter,
    int ListeningCount = 0,
    int CandidateCount = 0,
    bool IsGroupSummary = false,
    bool IsPaused = false)
{
    public string BadgeText
    {
        get
        {
            if (IsGroupSummary && ListeningCount > 0)
                return $"{LocalizationService.Get("Listening")} {ListeningCount}/{CandidateCount}";
            if (IsListening) return LocalizationService.Get("Listening");
            if (IsPaused) return LocalizationService.Get("LibraryPaused");
            if (IsConflict) return LocalizationService.Get("LibraryConflict");
            return string.Empty;
        }
    }

    public Brush BadgeBrush
    {
        get
        {
            if (IsGroupSummary && ListeningCount > 0) return AccentPalette.Blue;
            if (IsListening) return AccentPalette.Green;
            if (IsPaused) return AccentPalette.Gray;
            if (IsConflict) return AccentPalette.Red;
            return Brushes.Transparent;
        }
    }
}

public enum MacroLibraryDropIndicator
{
    None,
    Before,
    After,
    Into
}

public sealed class MacroLibraryTreeNode : INotifyPropertyChanged
{
    private static readonly Brush GroupBrush = AccentPalette.Blue;
    private static readonly Brush FolderBrush = AccentPalette.Gray;

    private MacroLibraryTreeNode(
        MacroLibraryGroup? group,
        MacroLibraryItem? item,
        string groupId,
        string folderName,
        string title,
        string subtitle,
        string icon,
        Brush accent,
        FontWeight weight,
        MacroLibraryListenState? listenState,
        bool isManagerSelected,
        IReadOnlyList<MacroLibraryTreeNode> children)
    {
        ProcessGroup = group;
        Item = item;
        GroupId = groupId;
        FolderName = folderName;
        Title = title;
        Subtitle = subtitle;
        Icon = icon;
        Accent = accent;
        Weight = weight;
        ListenState = listenState;
        IsManagerSelected = isManagerSelected;
        Children = children;
        RenameText = title;
    }

    public MacroLibraryGroup? ProcessGroup { get; }
    public MacroLibraryItem? Item { get; }
    public string GroupId { get; }
    public string FolderName { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public string Icon { get; }
    public Brush Accent { get; }
    public FontWeight Weight { get; }
    public MacroLibraryListenState? ListenState { get; }
    public bool IsManagerSelected { get; }
    public Visibility GroupSelectionVisibility => IsGroup ? Visibility.Visible : Visibility.Collapsed;
    public string ListeningBadgeText => ListenState?.BadgeText ?? string.Empty;
    public string ListeningDetail => string.Join("  ·  ", new[] { ListeningBadgeText, ExplorerTriggerText }
        .Where(text => text.Length > 0));
    public string ExplorerToolTip => string.Join("\n", new[] { Title, FolderName, Subtitle }
        .Where(text => !string.IsNullOrWhiteSpace(text)).Distinct());
    public Brush ListeningBadgeBrush => ListenState?.BadgeBrush ?? Brushes.Transparent;
    public Visibility ListeningBadgeVisibility => string.IsNullOrWhiteSpace(ListeningBadgeText)
        ? Visibility.Collapsed
        : Visibility.Visible;
    public Visibility LockVisibility => Item?.IsLocked == true ? Visibility.Visible : Visibility.Collapsed;
    public string LockToolTip => LocalizationService.Get("MacroLockedReadOnly");
    public bool IsConditionMacro { get; private init; }
    public Visibility ConditionBadgeVisibility => IsConditionMacro ? Visibility.Visible : Visibility.Collapsed;
    public string ExplorerTypeText => IsFolder
        ? LocalizationService.Get("FileFolderType")
        : IsConditionMacro
            ? LocalizationService.Get("ConditionMacroFileType")
            : LocalizationService.Get("MacroFileType");
    public string ExplorerModifiedText => Item is null
        ? string.Empty
        : Item.UpdatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture);
    public string ExplorerTriggerText => ListenState?.Trigger ?? string.Empty;
    public string ExplorerModeText => ListenState?.Mode ?? string.Empty;
    public Visibility ManagerSelectionDotVisibility => IsGroup && IsManagerSelected
        ? Visibility.Visible
        : Visibility.Collapsed;
    public Brush StatusStripBrush => ListenState?.BadgeBrush ?? Brushes.Transparent;
    public Visibility StatusStripVisibility => ListeningBadgeVisibility;
    public IReadOnlyList<MacroLibraryTreeNode> Children { get; }
    public bool IsGroup => ProcessGroup is not null;
    public bool IsFolder => ProcessGroup is null && Item is null;
    public bool IsExpanded { get; set; }
    public bool IsSelected { get; set; }
    public Visibility DropBeforeVisibility => DropIndicator == MacroLibraryDropIndicator.Before
        ? Visibility.Visible
        : Visibility.Collapsed;
    public Visibility DropAfterVisibility => DropIndicator == MacroLibraryDropIndicator.After
        ? Visibility.Visible
        : Visibility.Collapsed;
    public Visibility DropIntoVisibility => DropIndicator == MacroLibraryDropIndicator.Into
        ? Visibility.Visible
        : Visibility.Collapsed;

    private MacroLibraryDropIndicator dropIndicator;
    public MacroLibraryDropIndicator DropIndicator
    {
        get => dropIndicator;
        set
        {
            if (dropIndicator == value) return;
            dropIndicator = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DropBeforeVisibility));
            OnPropertyChanged(nameof(DropAfterVisibility));
            OnPropertyChanged(nameof(DropIntoVisibility));
        }
    }

    private string renameText = string.Empty;
    public string RenameText
    {
        get => renameText;
        set
        {
            if (renameText == value) return;
            renameText = value;
            OnPropertyChanged();
        }
    }

    private bool isRenaming;
    public bool IsRenaming
    {
        get => isRenaming;
        set
        {
            if (isRenaming == value) return;
            isRenaming = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public static MacroLibraryTreeNode Folder(string title, IReadOnlyList<MacroLibraryTreeNode> children)
    {
        return Folder(MacroLibraryStore.GlobalGroupId, title, children);
    }

    public static MacroLibraryTreeNode Folder(string groupId, string title, IReadOnlyList<MacroLibraryTreeNode> children)
    {
        var active = children.Count(child => child.ListenState?.IsListening == true);
        var paused = children.Any(child => child.ListenState?.IsPaused == true);
        var summary = active == 0 && !paused ? null : new MacroLibraryListenState(
            active > 0, false, "", "", "", active, children.Count, IsGroupSummary: true, IsPaused: active == 0 && paused);
        return new MacroLibraryTreeNode(null, null, groupId, title, title, LocalizationService.Format("FolderItemCount", children.Count), "\uE8B7", FolderBrush, FontWeights.SemiBold, summary, false, children);
    }

    public static MacroLibraryTreeNode Group(
        MacroLibraryGroup group,
        IReadOnlyList<MacroLibraryTreeNode> children,
        MacroLibraryListenState? listenState = null,
        bool isManagerSelected = false)
    {
        var activation = group.IsGlobal || string.IsNullOrWhiteSpace(group.ProcessFilter)
            ? LocalizationService.Get("AllProcesses")
            : group.ProcessFilter;
        var subtitle = LocalizationService.Format("ProcessGroupDatabaseSummary", activation);
        return new MacroLibraryTreeNode(group, null, group.Id, string.Empty, group.Name, subtitle, "\uE8B7", GroupBrush, FontWeights.SemiBold, listenState, isManagerSelected, children);
    }

    public static MacroLibraryTreeNode Macro(MacroLibraryItem item, MacroDocument? document, MacroLibraryListenState? listenState = null)
    {
        var entry = MacroLibraryListEntry.Macro(item, document);
        var subtitle = entry.Subtitle;
        if (listenState is not null)
        {
            var parts = new[] { listenState.BadgeText, listenState.GroupProcessFilter, listenState.Trigger, listenState.Mode, subtitle }
                .Where(part => !string.IsNullOrWhiteSpace(part));
            subtitle = string.Join(" · ", parts);
        }

        return new MacroLibraryTreeNode(null, item, item.GroupId, item.Folder, entry.Title, subtitle, "\uE8A5", entry.Accent, entry.Weight, listenState, false, [])
        {
            IsConditionMacro = item.IsConditionMacro || document?.IsConditionMacro == true
        };
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

public enum StepDisplayKind
{
    Normal,
    LoopStart,
    LoopEnd,
    ConditionStart,
    ConditionEnd,
    GroupStart,
    GroupEnd,
    Delay
}

public sealed partial class StepDisplayItem : INotifyPropertyChanged
{
    private static readonly Brush GreenBrush = AccentPalette.Green;
    private static readonly Brush BlueBrush = AccentPalette.Blue;
    private static readonly Brush OrangeBrush = AccentPalette.Orange;
    private static readonly Brush PinkBrush = AccentPalette.Pink;
    private static readonly Brush RedBrush = AccentPalette.Red;
    private static readonly Brush GrayBrush = AccentPalette.Gray;
    private static readonly Brush LoopBrush = AccentPalette.Loop;

    private StepDisplayItem(
        int index,
        IReadOnlyList<int> stepPath,
        string actionIndicator,
        string title,
        string badge,
        Brush accentBrush,
        StepDisplayKind kind,
        int indent,
        MacroActionTemplateKind appearanceKind,
        Geometry? iconGeometry = null)
    {
        Index = index;
        StepPath = stepPath.ToArray();
        StepPathText = FormatPath(StepPath);
        IconGeometry = iconGeometry ?? ActionIcons.For(appearanceKind);
        ActionIndicator = actionIndicator;
        Title = title;
        Badge = badge;
        AccentBrush = accentBrush;
        Kind = kind;
        Indent = indent;
        AppearanceKind = appearanceKind;
        LeftMargin = new Thickness(indent * 20, 0, 0, 0);
        var appearance = ActionAppearanceService.GetBrushes(appearanceKind);
        ActionForeground = appearance.Text;
        IconBrush = appearance.Icon;
        BackgroundBrush = appearance.Background;
    }

    public int Index { get; private set; }
    public IReadOnlyList<int> StepPath { get; private set; }
    public string StepPathText { get; private set; }
    public Geometry IconGeometry { get; private set; }
    public string ActionIndicator { get; private set; }
    public string Title { get; private set; }
    public string Badge { get; private set; }
    public Brush AccentBrush { get; private set; }
    public Brush ActionForeground { get; private set; }
    public Brush IconBrush { get; private set; }
    public Brush BackgroundBrush { get; private set; }
    public StepDisplayKind Kind { get; private set; }
    public int Indent { get; private set; }
    public MacroActionTemplateKind AppearanceKind { get; private set; }
    public Thickness LeftMargin { get; private set; }
    public bool IsStructural => Kind is StepDisplayKind.LoopStart or StepDisplayKind.LoopEnd or StepDisplayKind.ConditionStart or StepDisplayKind.ConditionEnd or StepDisplayKind.GroupStart or StepDisplayKind.GroupEnd;
    public bool IsContainerEnd => Kind is StepDisplayKind.LoopEnd or StepDisplayKind.ConditionEnd;
    public bool IsConditionEndpoint { get; set; }
    public List<Brush> ConditionBars { get; set; } = [];
    public int ExecutionOrdinal { get; set; } = -1;
    public string StepNumberLabel { get; set; } = string.Empty;

    public event PropertyChangedEventHandler? PropertyChanged;
    internal long Identity { get; set; }
    internal void NotifyAppearanceChanged() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    internal void UpdateFrom(StepDisplayItem other)
    {
        bool changed = false;
        if (!Equals(Index, other.Index)) { Index = other.Index; changed = true; }
        if (!StepPath.SequenceEqual(other.StepPath)) { StepPath = other.StepPath; changed = true; }
        if (!Equals(StepPathText, other.StepPathText)) { StepPathText = other.StepPathText; changed = true; }
        if (Table != other.Table) { Table = other.Table; changed = true; }
        if (!Equals(IconGeometry, other.IconGeometry)) { IconGeometry = other.IconGeometry; changed = true; }
        if (!Equals(ActionIndicator, other.ActionIndicator)) { ActionIndicator = other.ActionIndicator; changed = true; }
        if (!Equals(Title, other.Title)) { Title = other.Title; changed = true; }
        if (!Equals(Badge, other.Badge)) { Badge = other.Badge; changed = true; }
        if (!Equals(AccentBrush, other.AccentBrush)) { AccentBrush = other.AccentBrush; changed = true; }
        if (!Equals(ActionForeground, other.ActionForeground)) { ActionForeground = other.ActionForeground; changed = true; }
        if (!Equals(IconBrush, other.IconBrush)) { IconBrush = other.IconBrush; changed = true; }
        if (!Equals(BackgroundBrush, other.BackgroundBrush)) { BackgroundBrush = other.BackgroundBrush; changed = true; }
        if (!Equals(Kind, other.Kind)) { Kind = other.Kind; changed = true; }
        if (!Equals(Indent, other.Indent)) { Indent = other.Indent; changed = true; }
        if (!Equals(AppearanceKind, other.AppearanceKind)) { AppearanceKind = other.AppearanceKind; changed = true; }
        if (!Equals(LeftMargin, other.LeftMargin)) { LeftMargin = other.LeftMargin; changed = true; }
        if (ExecutionOrdinal != other.ExecutionOrdinal || StepNumberLabel != other.StepNumberLabel) changed = true;
        ExecutionOrdinal = other.ExecutionOrdinal;
        StepNumberLabel = other.StepNumberLabel;
        if (changed) NotifyAppearanceChanged();
    }

    public static void AssignExecutionOrdinals(IList<StepDisplayItem> items)
    {
        var ordinal = 0;
        foreach (var item in items)
        {
            if (item.StepPath.Count > 0
                && !item.IsContainerEnd
                && item.AppearanceKind != MacroActionTemplateKind.Comment)
            {
                item.ExecutionOrdinal = ordinal;
                item.StepNumberLabel = $"#{ordinal + 1}";
                ordinal++;
            }
            else
            {
                item.ExecutionOrdinal = -1;
                item.StepNumberLabel = string.Empty;
            }
        }
    }

    public static List<StepDisplayItem> FlattenWithExecutionOrdinals(
        IReadOnlyList<MacroStep> steps,
        Func<string, string>? macroNameResolver = null,
        Func<string, MacroDocument?>? macroDocumentResolver = null)
    {
        var items = FlattenSteps(steps, macroNameResolver: macroNameResolver);
        AssignExecutionOrdinals(items);
        AssignTableCells(steps, items, macroNameResolver, macroDocumentResolver);
        return items;
    }

    public static StepDisplayItem? FindByPath(
        IEnumerable<StepDisplayItem> items,
        IReadOnlyList<int> stepPath,
        bool preferContainerEnd = false)
    {
        var pathText = FormatPath(stepPath);
        StepDisplayItem? startOrNormal = null;
        StepDisplayItem? end = null;
        foreach (var item in items)
        {
            if (!string.Equals(item.StepPathText, pathText, StringComparison.Ordinal))
            {
                continue;
            }

            if (item.IsContainerEnd)
            {
                end = item;
                continue;
            }

            startOrNormal ??= item;
        }

        return preferContainerEnd ? end ?? startOrNormal : startOrNormal ?? end;
    }

    public static List<StepDisplayItem> FlattenSteps(
        IReadOnlyList<MacroStep> steps,
        int indent = 0,
        IReadOnlyList<int>? parentPath = null,
        Func<string, string>? macroNameResolver = null)
    {
        var result = new List<StepDisplayItem>();
        var basePath = parentPath?.ToArray() ?? [];
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            var stepPath = basePath.Concat([i]).ToArray();
            if (step is RepeatStep repeat)
            {
                result.Add(new StepDisplayItem(i, stepPath, "", $"启动循环:  {repeat.Count}", FormatDuration(EstimateStepDuration(repeat)), LoopBrush, StepDisplayKind.LoopStart, indent, MacroActionTemplateKind.Loop));
                result.AddRange(FlattenSteps(repeat.Steps, indent + 1, stepPath, macroNameResolver));
                result.Add(new StepDisplayItem(i, stepPath, "", $"结束循环:  {repeat.Count}", "", LoopBrush, StepDisplayKind.LoopEnd, indent, MacroActionTemplateKind.Loop));
            }
            else if (step is PixelWhenStep pixel)
            {
                var desc = $"像素条件 ({pixel.Condition.Coordinate.X},{pixel.Condition.Coordinate.Y})";
                result.Add(new StepDisplayItem(i, stepPath, "", desc, "", PinkBrush, StepDisplayKind.ConditionStart, indent, MacroActionTemplateKind.Pixel));
                result.AddRange(FlattenSteps(pixel.ThenSteps, indent + 1, stepPath, macroNameResolver));
                result.Add(new StepDisplayItem(i, stepPath, "", "结束条件", "", PinkBrush, StepDisplayKind.ConditionEnd, indent, MacroActionTemplateKind.Pixel));
            }
            else if (step is TextWhenStep textWhen)
            {
                var desc = $"文字条件 \"{TrimText(textWhen.ExpectedText)}\"";
                result.Add(new StepDisplayItem(i, stepPath, "", desc, "", PinkBrush, StepDisplayKind.ConditionStart, indent, MacroActionTemplateKind.TextWhen));
                result.AddRange(FlattenSteps(textWhen.ThenSteps, indent + 1, stepPath, macroNameResolver));
                result.Add(new StepDisplayItem(i, stepPath, "", "结束条件", "", PinkBrush, StepDisplayKind.ConditionEnd, indent, MacroActionTemplateKind.TextWhen));
            }
            else if (step is ParallelStep parallel)
            {
                var timeout = parallel.Timeout is { } value && value > TimeSpan.Zero
                    ? FormatDuration(value)
                    : string.Empty;
                result.Add(new StepDisplayItem(i, stepPath, "", LocalizationService.Get("ParallelStart"), timeout, LoopBrush, StepDisplayKind.GroupStart, indent, MacroActionTemplateKind.Parallel));
                result.AddRange(FlattenSteps(parallel.Branches, indent + 1, stepPath, macroNameResolver));
                result.Add(new StepDisplayItem(i, stepPath, "", LocalizationService.Get("ParallelEnd"), "", LoopBrush, StepDisplayKind.GroupEnd, indent, MacroActionTemplateKind.Parallel));
            }
            else if (step is ParallelBranchStep branch)
            {
                result.Add(new StepDisplayItem(i, stepPath, "", branch.Name, "", LoopBrush, StepDisplayKind.LoopStart, indent, MacroActionTemplateKind.Parallel));
                result.AddRange(FlattenSteps(branch.Steps, indent + 1, stepPath, macroNameResolver));
                result.Add(new StepDisplayItem(i, stepPath, "", LocalizationService.Format("ParallelBranchEnd", branch.Name), "", LoopBrush, StepDisplayKind.LoopEnd, indent, MacroActionTemplateKind.Parallel));
            }
            else
            {
                result.Add(FromStep(i, step, indent, stepPath, macroNameResolver));
            }
        }
        return result;
    }

    public static StepDisplayItem FromStep(
        int index,
        MacroStep step,
        int indent = 0,
        IReadOnlyList<int>? stepPath = null,
        Func<string, string>? macroNameResolver = null)
    {
        var path = stepPath?.ToArray() ?? [index];
        return step switch
        {
            KeyStep key => new StepDisplayItem(index, path, GetKeyIndicator(key), DescribeKey(key), FormatDuration(key.Hold), GreenBrush, StepDisplayKind.Normal, indent, MacroActionTemplateKind.Keyboard),
            TextStep text => new StepDisplayItem(index, path, "", $"文本: \"{TrimText(text.Text)}\"", "", BlueBrush, StepDisplayKind.Normal, indent, MacroActionTemplateKind.Text),
            CommentStep comment => new StepDisplayItem(index, path, "", $"注释: {TrimText(comment.Text)}", "", GrayBrush, StepDisplayKind.Normal, indent, MacroActionTemplateKind.Comment),
            MouseMoveStep move => new StepDisplayItem(index, path, "↗", $"移动 ({move.X}, {move.Y})", FormatDuration(move.Duration), OrangeBrush, StepDisplayKind.Normal, indent, MacroActionTemplateKind.MouseMove),
            MouseButtonStep button => new StepDisplayItem(index, path, GetMouseIndicator(button), DescribeMouseButton(button), FormatDuration(button.Hold), OrangeBrush, StepDisplayKind.Normal, indent, MacroActionTemplateKind.MouseButton),
            MouseWheelStep wheel => new StepDisplayItem(index, path, "⟳", $"滚轮 V={wheel.Vertical} H={wheel.Horizontal}", "", BlueBrush, StepDisplayKind.Normal, indent, MacroActionTemplateKind.MouseWheel),
            WindowActivateStep window => new StepDisplayItem(
                index,
                path,
                "↗",
                $"切换到窗口: {window.ProcessName}",
                string.IsNullOrWhiteSpace(window.WindowTitle) ? string.Empty : TrimText(window.WindowTitle),
                GreenBrush,
                StepDisplayKind.Normal,
                indent,
                MacroActionTemplateKind.WindowActivate),
            OcrExtractTextStep extract => new StepDisplayItem(
                index,
                path,
                "→",
                extract.UseRegex
                    ? $"OCR 获取文本: /{TrimText(extract.Pattern)}/"
                    : string.IsNullOrWhiteSpace(extract.Pattern)
                        ? "OCR 获取全部文本"
                        : $"OCR 获取文本: \"{TrimText(extract.Pattern)}\"",
                extract.KeepDigitsOnly ? "过滤 → 仅数字" : "剪贴板",
                BlueBrush,
                StepDisplayKind.Normal,
                indent,
                MacroActionTemplateKind.OcrExtractText),
            OcrClickStep ocr => new StepDisplayItem(
                index,
                path,
                "⌖",
                ocr.UseRegex
                    ? $"OCR 点击: /{TrimText(ocr.ExpectedText)}/"
                    : $"OCR 点击: \"{TrimText(ocr.ExpectedText)}\"",
                ocr.ClickCount > 1 ? $"{ocr.ClickCount} 次" : string.Empty,
                PinkBrush,
                StepDisplayKind.Normal,
                indent,
                MacroActionTemplateKind.OcrClick),
            ConsumerStep consumer => new StepDisplayItem(index, path, GetConsumerIndicator(consumer), $"媒体 {consumer.Control}", FormatDuration(consumer.Hold), PinkBrush, StepDisplayKind.Normal, indent, MacroActionTemplateKind.Keyboard, ActionIcons.Media),
            WaitStep wait => new StepDisplayItem(index, path, "", FormatWait(wait), "", GrayBrush, StepDisplayKind.Delay, indent, MacroActionTemplateKind.Delay),
            MacroCallStep macro => new StepDisplayItem(index, path, "▶", $"调用宏: {ResolveMacroDisplayName(macro.Macro, macroNameResolver)}", "", GreenBrush, StepDisplayKind.Normal, indent, MacroActionTemplateKind.Macro),
            StopCurrentSequenceStep => new StepDisplayItem(index, path, "", "停止本层宏动作", "外层继续", OrangeBrush, StepDisplayKind.Normal, indent, MacroActionTemplateKind.StopCurrent),
            StopCurrentIterationStep => new StepDisplayItem(index, path, "", "停止本轮播放", "下一轮", OrangeBrush, StepDisplayKind.Normal, indent, MacroActionTemplateKind.StopIteration),
            StopAllSequencesStep => new StepDisplayItem(index, path, "", "停止本次播放", "立即停止", RedBrush, StepDisplayKind.Normal, indent, MacroActionTemplateKind.StopAll),
            NetLimitStep limit => new StepDisplayItem(
                index,
                path,
                "",
                limit.Action == NetLimitAction.Stop
                    ? LocalizationService.Get(limit.Engine == NetLimitEngine.NetLimiter ? "AddNetLimiterStop" : "AddNetLimitStop")
                    : $"{LocalizationService.Get(limit.Engine == NetLimitEngine.NetLimiter ? "AddNetLimiterStart" : "AddNetLimitStart")}: {limit.ProcessName}",
                limit.Action == NetLimitAction.Stop ? string.Empty : $"{limit.EffectiveBytesPerSecond} B/s",
                BlueBrush,
                StepDisplayKind.Normal,
                indent,
                limit.Action == NetLimitAction.Stop
                    ? limit.Engine == NetLimitEngine.NetLimiter ? MacroActionTemplateKind.NetLimiterStop : MacroActionTemplateKind.NetLimitStop
                    : limit.Engine == NetLimitEngine.NetLimiter ? MacroActionTemplateKind.NetLimiterStart : MacroActionTemplateKind.NetLimitStart),
            ClockShiftStep clock => new StepDisplayItem(
                index,
                path,
                "",
                clock.Action == ClockShiftAction.Restore
                    ? LocalizationService.Get("AddClockRestore")
                    : LocalizationService.Get("AddClockShift"),
                clock.Action == ClockShiftAction.Restore || clock.EffectiveTimeShift <= TimeSpan.Zero
                    ? string.Empty
                    : FormatTimeShift(clock.EffectiveTimeShift),
                OrangeBrush,
                StepDisplayKind.Normal,
                indent,
                clock.Action == ClockShiftAction.Restore
                    ? MacroActionTemplateKind.ClockRestore
                    : MacroActionTemplateKind.ClockShift),
            WeakNetStep weak => new StepDisplayItem(
                index,
                path,
                "",
                weak.Action == WeakNetAction.Stop
                    ? LocalizationService.Get("AddWeakNetStop")
                    : $"{LocalizationService.Get("AddWeakNetStart")}: {weak.ProcessName}",
                FormatWeakNetDetail(weak),
                OrangeBrush,
                StepDisplayKind.Normal,
                indent,
                weak.Action == WeakNetAction.Stop
                    ? MacroActionTemplateKind.WeakNetStop
                    : MacroActionTemplateKind.WeakNetStart),
            FrameLockStep frame => new StepDisplayItem(
                index,
                path,
                "",
                frame.Action == FrameLockAction.Stop
                    ? $"{LocalizationService.Get("AddFrameLockStop")}: {frame.ProcessName}"
                    : $"{LocalizationService.Get("AddFrameLockStart")}: {frame.ProcessName}",
                frame.Action == FrameLockAction.Stop ? string.Empty : $"{frame.EffectiveFps} FPS",
                OrangeBrush,
                StepDisplayKind.Normal,
                indent,
                frame.Action == FrameLockAction.Stop
                    ? MacroActionTemplateKind.FrameLockStop
                    : MacroActionTemplateKind.FrameLockStart),
            YsrFpsToggleStep ysr => new StepDisplayItem(
                index,
                path,
                "",
                LocalizationService.Get(ysr.Backend == FpsBackend.Fufu ? (ysr.Action == YsrFpsAction.Stop ? "AddFufuFpsStop" : "AddFufuFpsStart") : ysr.Backend == FpsBackend.Ky3 ? (ysr.Action == YsrFpsAction.Stop ? "AddKy3FpsStop" : "AddKy3FpsStart") : (ysr.Action switch { YsrFpsAction.Start => "AddYsrFpsStart", YsrFpsAction.Stop => "AddYsrFpsStop", _ => "AddYsrFpsToggle" })),
                ysr.Action == YsrFpsAction.Stop ? "恢复原帧率" : $"{ysr.ToggleFps} FPS",
                OrangeBrush,
                StepDisplayKind.Normal,
                indent,
                ysr.Backend == FpsBackend.Fufu ? (ysr.Action == YsrFpsAction.Stop ? MacroActionTemplateKind.FufuFpsStop : MacroActionTemplateKind.FufuFpsStart) : ysr.Backend == FpsBackend.Ky3 ? (ysr.Action == YsrFpsAction.Stop ? MacroActionTemplateKind.Ky3FpsStop : MacroActionTemplateKind.Ky3FpsStart) : (ysr.Action switch { YsrFpsAction.Start => MacroActionTemplateKind.YsrFpsStart, YsrFpsAction.Stop => MacroActionTemplateKind.YsrFpsStop, _ => MacroActionTemplateKind.YsrFpsToggle })),
            _ => new StepDisplayItem(index, path, "", step.GetType().Name, "", GrayBrush, StepDisplayKind.Normal, indent, MacroActionTemplateKind.Delay, ActionIcons.Warning)
        };
    }

    public static StepDisplayItem Error(string message)
    {
        return new StepDisplayItem(-1, [], "", message, "", RedBrush, StepDisplayKind.Normal, 0, MacroActionTemplateKind.StopAll, ActionIcons.Warning);
    }

    private static string FormatPath(IReadOnlyList<int> path) => string.Join(".", path);

    private static string GetKeyIndicator(KeyStep key) => key.Kind switch
    {
        KeyActionKind.Down => "↓",
        KeyActionKind.Up => "↑",
        KeyActionKind.Tap => "↕",
        _ => ""
    };

    private static string GetMouseIndicator(MouseButtonStep button) => button.Kind switch
    {
        ButtonActionKind.Down => "↓",
        ButtonActionKind.Up => "↑",
        ButtonActionKind.Click => "↕",
        _ => ""
    };

    private static string GetConsumerIndicator(ConsumerStep consumer) => consumer.Kind switch
    {
        ButtonActionKind.Down => "↓",
        ButtonActionKind.Up => "↑",
        _ => "↕"
    };

    private static string DescribeKey(KeyStep key)
    {
        var modifiers = FormatModifiers(key.Modifiers);
        var action = key.Kind switch
        {
            KeyActionKind.Down => "按下",
            KeyActionKind.Up => "抬起",
            _ => "单击"
        };
        return $"{modifiers}{key.Key}{action}";
    }

    private static string DescribeMouseButton(MouseButtonStep button)
    {
        var btnName = button.Button switch
        {
            MouseButton.Left => "左键",
            MouseButton.Right => "右键",
            MouseButton.Middle => "滚轮",
            MouseButton.X1 => "鼠标按键 4",
            MouseButton.X2 => "鼠标按键 5",
            MouseButton.Button6 => "鼠标按键 6",
            MouseButton.Button7 => "鼠标按键 7",
            MouseButton.Button8 => "鼠标按键 8",
            _ => button.Button.ToString()
        };
        var action = button.Kind switch
        {
            ButtonActionKind.Down => "按下",
            ButtonActionKind.Up => "抬起",
            ButtonActionKind.Click => "单击",
            _ => ""
        };
        var coordinate = button.HasCoordinate ? $" @{button.X},{button.Y}" : string.Empty;
        return $"{btnName}{action}{coordinate}";
    }

    private static string FormatModifiers(HidModifier modifiers)
    {
        if (modifiers == HidModifier.None)
        {
            return string.Empty;
        }

        var parts = new List<string>();
        if ((modifiers & (HidModifier.LeftCtrl | HidModifier.RightCtrl)) != 0)
        {
            parts.Add("Ctrl");
        }

        if ((modifiers & (HidModifier.LeftShift | HidModifier.RightShift)) != 0)
        {
            parts.Add("Shift");
        }

        if ((modifiers & (HidModifier.LeftAlt | HidModifier.RightAlt)) != 0)
        {
            parts.Add("Alt");
        }

        if ((modifiers & (HidModifier.LeftGui | HidModifier.RightGui)) != 0)
        {
            parts.Add("Win");
        }

        return string.Join("+", parts) + "+";
    }

    private static string TrimText(string value) => value.Length <= 24 ? value : $"{value[..21]}...";

    private static string ResolveMacroDisplayName(string value, Func<string, string>? macroNameResolver)
    {
        var fallback = string.IsNullOrWhiteSpace(value) ? "未选择" : value;
        var resolved = macroNameResolver?.Invoke(value);
        return string.IsNullOrWhiteSpace(resolved) ? fallback : resolved;
    }

    private static string FormatWeakNetDetail(WeakNetStep step)
    {
        var action = step.Action switch
        {
            WeakNetAction.Start => LocalizationService.Get("WeakNetStart"),
            WeakNetAction.Stop => LocalizationService.Get("WeakNetStop"),
            _ => FormatDuration(step.EffectiveDuration)
        };
        if (step.Action == WeakNetAction.Stop || step.EffectiveTimeShift <= TimeSpan.Zero)
        {
            return action;
        }

        var shift = FormatTimeShift(step.EffectiveTimeShift);
        return string.IsNullOrEmpty(action) ? shift : $"{action} · {shift}";
    }

    private static string FormatTimeShift(TimeSpan shift)
    {
        var hours = (int)shift.TotalHours;
        var minutes = shift.Minutes;
        if (hours > 0 && minutes > 0)
        {
            return $"+{hours}h{minutes}m";
        }

        return hours > 0 ? $"+{hours}h" : $"+{minutes}m";
    }

    private static string FormatDuration(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero) return "";
        return duration.TotalSeconds >= 1 ? $"{duration.TotalSeconds:0.###}s" : $"{duration.TotalMilliseconds:0.###}ms";
    }

    private static string FormatWait(WaitStep wait)
    {
        if (wait.IsRandom && wait.MaxDuration is { } max)
        {
            return $"{FormatDuration(wait.MinDuration)}-{FormatDuration(max)}";
        }

        return FormatDuration(wait.Duration);
    }

    private static TimeSpan EstimateStepDuration(MacroStep step) => step switch
    {
        KeyStep key => key.Hold,
        MouseMoveStep move => move.Duration,
        MouseButtonStep button => button.Hold,
        OcrClickStep ocr => TimeSpan.FromTicks(
            ocr.Hold.Ticks * Math.Clamp(ocr.ClickCount, 1, 3)
            + ocr.Interval.Ticks * Math.Max(0, Math.Clamp(ocr.ClickCount, 1, 3) - 1)),
        ConsumerStep consumer => consumer.Hold,
        WaitStep wait => wait.MaxDuration ?? wait.Duration,
        RepeatStep repeat => TimeSpan.FromTicks(repeat.Steps.Sum(s => EstimateStepDuration(s).Ticks) * Math.Max(1, repeat.Count)),
        PixelWhenStep pixel => TimeSpan.FromTicks(pixel.ThenSteps.Sum(s => EstimateStepDuration(s).Ticks)),
        TextWhenStep textWhen => TimeSpan.FromTicks(textWhen.ThenSteps.Sum(s => EstimateStepDuration(s).Ticks)),
        ParallelBranchStep branch => TimeSpan.FromTicks(branch.Steps.Sum(s => EstimateStepDuration(s).Ticks)),
        ParallelStep parallel => TimeSpan.FromTicks(Math.Max(
            parallel.Left.Steps.Sum(s => EstimateStepDuration(s).Ticks),
            parallel.Right.Steps.Sum(s => EstimateStepDuration(s).Ticks))),
        WeakNetStep weak when weak.Action == WeakNetAction.Hold => weak.EffectiveDuration,
        _ => TimeSpan.Zero
    };
}
