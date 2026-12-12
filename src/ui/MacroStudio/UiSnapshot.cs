using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MacroHid.Core;
using MacroStudio.Controls;
using MacroStudio.Services;

namespace MacroStudio;

/// <summary>
/// Development aid: <c>MacroStudio.exe --ui-snapshot &lt;dir&gt; [lang]</c> renders the settings dialogs and the themed
/// message dialog, and the workspace in both themes. The workspace uses a temporary example library and no hooks.
/// </summary>
internal static class UiSnapshot
{
    public static bool TryRun(App app, string[] args)
    {
        var at = Array.IndexOf(args, "--ui-snapshot");
        if (at < 0 || at + 1 >= args.Length) return false;
        var directory = Path.GetFullPath(args[at + 1]);
        LocalizationService.Initialize();
        if (at + 2 < args.Length) LocalizationService.SetLanguage(args[at + 2], persist: false);
        Directory.CreateDirectory(directory);
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
        {
            try
            {
                var studioLibrary = CreateStudioLibrary(directory);
                var listenerLibrary = CreateListenerLibrary(directory);
                // Real data for the latency chart (no system change; quiet-core avoidance is not applied here).
                MacroHid.Runtime.SystemLatencyCheck.Run(60, applyQuietCores: false);
                foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark })
                {
                    ThemeService.ApplyTheme(theme);
                    var suffix = theme == AppTheme.Dark ? "dark" : "light";
                    Render(new MainWindow(studioLibrary, isWorkspacePreview: true) { Width = 1380, Height = 846 },
                        Path.Combine(directory, $"workspace-{suffix}.png"), CheckWideWorkspace);
                    Render(new MainWindow(listenerLibrary, isWorkspacePreview: true) { Width = 1150, Height = 795 },
                        Path.Combine(directory, $"listeners-{suffix}.png"), w => CheckListeners((MainWindow)w, listenerLibrary, theme));
                    if (theme == AppTheme.Dark)
                    {
                        Render(new MainWindow(studioLibrary, isWorkspacePreview: true) { Width = 1040, Height = 660 },
                            Path.Combine(directory, "workspace-compact-dark.png"), CheckCompactWorkspace);
                        Render(new MainWindow(studioLibrary, isWorkspacePreview: true) { Width = 1280, Height = 790 },
                            Path.Combine(directory, "command-search-dark.png"), DemonstrateCommandSearch);
                        Render(new MainWindow(studioLibrary, isWorkspacePreview: true) { Width = 1380, Height = 846 },
                            Path.Combine(directory, "workspace-other-tools-dark.png"), DemonstrateOtherTools);
                        Render(new MainWindow(studioLibrary, isWorkspacePreview: true) { Width = 1380, Height = 846 },
                            Path.Combine(directory, "workspace-step-edit-dark.png"), VerifyStepEdit);
                    }
                    var settings = RuntimePrecisionSettings.Default;
                    Render(new LatencyCheckDialog(), Path.Combine(directory, $"latency-{suffix}.png"));
                    Render(new MacroBasicControlDialog(settings), Path.Combine(directory, $"basic-{suffix}.png"));
                    var invalid = new MacroBasicControlDialog(settings);
                    invalid.ZeroGapHoldBox.Text = "-3";
                    Render(invalid, Path.Combine(directory, $"basic-invalid-{suffix}.png"));
                    Render(new AdvancedSettingsDialog(settings), Path.Combine(directory, $"advanced-{suffix}.png"));
                    Render(new GlobalCommandDialog(), Path.Combine(directory, $"global-command-{suffix}.png"));
                    Render(new PrecisionControlDialog(settings with { Precision = MacroHid.Core.PrecisionMode.UltraLowJitter }),
                        Path.Combine(directory, $"precision-{suffix}.png"));
                    Render(new PlaybackVersionDialog(settings), Path.Combine(directory, $"version-{suffix}.png"));
                    Render(new PlaybackVersionDialog(settings with { PlaybackVersion = "1.4.0" }),
                        Path.Combine(directory, $"version-legacy-{suffix}.png"));
                    Render(ThemedMessageDialog.Create(null, LocalizationService.Get("SnapshotSampleMessage"),
                            LocalizationService.Get("MacroBasicControl"), MessageBoxButton.OKCancel, MessageBoxImage.Warning),
                        Path.Combine(directory, $"message-{suffix}.png"));
                    var palette = new ActionPalettePanel();
                    palette.ApplyLocalization();
                    Render(new Window { Width = 400, Height = 760, Content = palette, WindowStyle = WindowStyle.None,
                            Background = (Brush)Application.Current.FindResource("InspectorBackground") },
                        Path.Combine(directory, $"palette-{suffix}.png"));
                    var playback = new PlaybackPanel();
                    playback.ApplyLocalization();
                    playback.SetPlaybackControls(MacroHid.Core.PlaybackSettings.Default with
                    {
                        Mode = MacroHid.Core.PlaybackMode.ToggleLoop,
                        RunAsDaemon = true
                    });
                    Render(new Window { Width = 400, Height = 400, Content = playback, WindowStyle = WindowStyle.None,
                            Background = (Brush)Application.Current.FindResource("InspectorBackground") },
                        Path.Combine(directory, $"playback-{suffix}.png"));
                }
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(directory, "error.txt"), ex.ToString());
            }
            finally
            {
                app.Shutdown();
            }
        });
        return true;
    }

    private static MacroLibraryStore CreateStudioLibrary(string directory)
    {
        var store = new MacroLibraryStore(Path.Combine(directory, ".workspace-example"));
        if (store.Load().Items.Count > 0) return store;
        var simplified = LocalizationService.CurrentCulture.Name == "zh-CN";
        var traditional = LocalizationService.CurrentCulture.Name == "zh-TW";
        var document = McrxParser.Parse("""
            { "version": 1, "name": "Capture workspace", "steps": [
                { "type": "key.tap", "key": "PrintScreen", "holdMs": 35 },
                { "type": "wait", "ms": 240 },
                { "type": "mouse.move", "mode": "relative", "x": 25, "y": -10, "durationMs": 0 },
                { "type": "key.tap", "key": "V", "modifiers": ["LeftCtrl"], "holdMs": 32 },
                { "type": "wait", "ms": 120 },
                { "type": "key.text", "text": "MacroHID" },
                { "type": "key.tap", "key": "S", "modifiers": ["LeftCtrl"], "holdMs": 32 }
            ] }
            """);
        var first = store.CreateMacro(document with
        {
            Name = simplified ? "工作区截图" : traditional ? "工作區截圖" : "Capture workspace"
        });
        store.CreateMacro(simplified ? "窗口排列" : traditional ? "視窗排列" : "Arrange windows");
        store.CreateMacro(simplified ? "素材归档" : traditional ? "素材封存" : "Archive assets");
        store.SetSelected(first.Id);
        return store;
    }

    private static MacroLibraryStore CreateListenerLibrary(string directory)
    {
        var store = new MacroLibraryStore(Path.Combine(directory, ".listener-example"));
        if (store.Load().Items.Count != 0) return store;
        var cn = LocalizationService.CurrentCulture.Name == "zh-CN";
        var tw = LocalizationService.CurrentCulture.Name == "zh-TW";
        MacroLibraryItem Add(string name, string trigger, string? folder = null) =>
            store.CreateMacro(new MacroDocument(1, name, PlaybackSettings.Default with
                { Trigger = McrxParser.ParseHotkeyGesture(trigger) },
                [new MouseMoveStep(MouseMoveMode.Relative, 540, -160, TimeSpan.FromMilliseconds(224)) { CurveOffset = 85 },
                 new WaitStep(TimeSpan.FromMilliseconds(205)),
                 new MouseMoveStep(MouseMoveMode.Relative, -540, 160, TimeSpan.FromMilliseconds(180)) { CurveOffset = -65 }]), folder);
        var first = Add(cn ? "指针移动" : tw ? "指標移動" : "Pointer move", "X1");
        Add(cn ? "切换页面" : tw ? "切換頁面" : "Switch page", "F7");
        Add(cn ? "整理窗口" : tw ? "整理視窗" : "Arrange windows", "X2", cn ? "常用" : tw ? "常用" : "Favorites");
        Add(cn ? "保存副本" : tw ? "儲存副本" : "Save copy", "F8");
        store.SetSelected(first.Id);
        return store;
    }

    private static void CheckListeners(MainWindow main, MacroLibraryStore store, AppTheme theme)
    {
        var panel = main.LibraryPanel;
        var states = store.Load().Items.ToDictionary(item => item.Id, item =>
        {
            var trigger = store.ReadMacro(item.Id).Playback.Trigger!.ToString();
            return new MacroLibraryListenState(trigger is "X1" or "X2", trigger == "F8", trigger, "", "");
        });
        MacroLibraryTreeNode[] Rows() => panel.ExplorerListView.Items.Cast<MacroLibraryTreeNode>().ToArray();
        panel.SetListeningStates(states);
        if (!Rows().Any(n => n.IsFolder && n.ListenState?.ListeningCount == 1)
            || !Rows().Any(n => n.ExplorerTriggerText == "F7" && n.ListeningBadgeVisibility == Visibility.Collapsed))
            throw new InvalidOperationException("Folder counts or idle shortcuts are incorrect.");
        panel.ListeningFilterButton.IsChecked = true;
        if (Rows().Length != 2 || Rows().Any(n => n.Item is null || n.ListenState?.IsListening != true))
            throw new InvalidOperationException("The live filter must include nested listeners only.");
        panel.MacroSearchBox.Text = "X2";
        if (Rows().Single().ExplorerTriggerText != "X2") throw new InvalidOperationException("Listener search failed.");
        panel.MacroSearchBox.Clear();
        panel.SetListeningStates(states.ToDictionary(pair => pair.Key, pair => pair.Value with
            { IsPaused = pair.Value.IsListening, IsListening = false }));
        if (Rows().Length != 0 || panel.ConditionFilterEmptyText.Visibility != Visibility.Visible)
            throw new InvalidOperationException("Paused listeners still appear as live.");
        panel.AllMacrosFilterButton.IsChecked = true;
        if (!Rows().Any(n => n.ListenState?.IsPaused == true && n.Item is not null && n.ListeningBadgeVisibility == Visibility.Visible))
            throw new InvalidOperationException("Paused status was lost.");
        panel.SetListeningStates(states);
        if (theme == AppTheme.Dark) panel.ListeningFilterButton.IsChecked = true;
        main.SequencePanelControl.SelectedStepIndex = 0;
        main.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
        main.UpdateLayout();
        if (main.WorkspaceStepInspector.Editor.TrajectoryPreview.Visibility != Visibility.Visible
            || main.SequencePanelControl.StepCountText.Text != "3")
            throw new InvalidOperationException("Expected a path preview and three displayed rows.");
    }

    private static void CheckCompactWorkspace(Window window)
    {
        var main = (MainWindow)window;
        Click(main.PlaybackRightToolButton);
        main.UpdateLayout();
        var rightDock = main.RightDockContent;
        var end = rightDock.TranslatePoint(new Point(rightDock.ActualWidth, 0), main.AppShellRoot);
        if (end.X > main.AppShellRoot.ActualWidth - main.DockHost.Margin.Right + 1 || rightDock.ActualWidth <= 0 ||
            !main.InspectorTabsFrame.IsVisible || !main.PlaybackToolChrome.IsVisible || main.PropertiesToolChrome.IsVisible)
        {
            throw new InvalidOperationException("The compact inspector could not switch to the playback pane.");
        }

        Click(main.ActionRightToolButton);
        if (!main.ActionPaletteToolChrome.IsVisible || main.PlaybackToolChrome.IsVisible)
            throw new InvalidOperationException("The compact action library tab did not open.");
        Click(main.PropertiesRightToolButton);
        if (!main.PropertiesToolChrome.IsVisible || main.ActionPaletteToolChrome.IsVisible)
            throw new InvalidOperationException("The compact properties tab did not open.");
        main.SequencePanelControl.SelectedStepIndex = 0;
    }

    private static void CheckWideWorkspace(Window window)
    {
        var main = (MainWindow)window;
        if (main.InspectorTabsFrame.IsVisible || !main.PropertiesToolChrome.IsVisible ||
            !main.ActionPaletteToolChrome.IsVisible || !main.PlaybackToolChrome.IsVisible ||
            Grid.GetColumn(main.ActionPaletteToolChrome) != 1 || Grid.GetRow(main.PlaybackToolChrome) != 1)
        {
            throw new InvalidOperationException("The wide workspace did not arrange the properties, actions and playback panes together.");
        }
        main.SequencePanelControl.SelectedStepIndex = 0;
    }

    private static void DemonstrateCommandSearch(Window window)
    {
        var main = (MainWindow)window;
        main.OpenCommandPalette();
        var query = (TextBox)main.CommandPalette.FindName("QueryBox");
        query.Text = "json";
        var results = (ListBox)main.CommandPalette.FindName("CommandList");
        if (results.Items.Count != 1)
        {
            throw new InvalidOperationException("Command search did not find the JSON editor.");
        }
        query.Clear();
    }

    private static void DemonstrateOtherTools(Window window)
    {
        var main = (MainWindow)window;
        Click(main.ConditionWorkspaceButton);
        main.UpdateLayout();
        if (!main.ConditionPanel.IsVisible || !main.StandaloneConditionSettingsChrome.IsVisible ||
            main.ActionPaletteToolChrome.IsVisible)
            throw new InvalidOperationException("The Conditions shortcut did not open the condition editor.");
        Click(main.JsonWorkspaceButton);
        main.UpdateLayout();
        if (!main.JsonToolChrome.IsVisible || main.BottomDockContent.ActualHeight <= 0)
            throw new InvalidOperationException("The JSON shortcut did not open the MCRX editor.");
    }

    private static void VerifyStepEdit(Window window)
    {
        var main = (MainWindow)window;
        var sequence = main.SequencePanelControl;
        var waitIndex = sequence.GetCurrentDocument().Steps
            .Select((step, index) => (step, index))
            .First(pair => pair.step is WaitStep).index;
        sequence.SelectedStepIndex = waitIndex;
        main.UpdateLayout();
        main.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
        var inspector = main.WorkspaceStepInspector;
        if (!inspector.ApplyButton.IsEnabled || !inspector.Editor.DelayMsBox.IsVisible)
            throw new InvalidOperationException("The docked inspector did not show the selected delay.");
        inspector.Editor.DelayMsBox.Text = "42";
        Click(inspector.ApplyButton);
        if (sequence.GetCurrentDocument().Steps[waitIndex] is not WaitStep changed ||
            changed.Duration != TimeSpan.FromMilliseconds(42) || !sequence.CanUndo)
            throw new InvalidOperationException("The docked step editor did not apply the change with undo support.");
        sequence.UndoLastChange();
        if (sequence.GetCurrentDocument().Steps[waitIndex] is not WaitStep undone ||
            undone.Duration == TimeSpan.FromMilliseconds(42))
            throw new InvalidOperationException("The docked edit could not be undone.");
        main.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
        sequence.SetReadOnly(true);
        main.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
        if (inspector.ApplyButton.IsEnabled || inspector.RemoveButton.IsEnabled)
            throw new InvalidOperationException("The step inspector allowed edits while locked.");
        sequence.SetReadOnly(false);
        if (!sequence.StepSequenceControl.StepRedoButton.IsEnabled)
            throw new InvalidOperationException("Unlocking lost the redo history.");
    }

    private static void Click(System.Windows.Controls.Primitives.ButtonBase button) =>
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    private static void Render(Window window, string path, Action<Window>? prepare = null)
    {
        window.ShowActivated = false;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -20000;
        window.Top = -20000;
        window.Show();
        window.UpdateLayout();
        prepare?.Invoke(window);
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
        var content = (FrameworkElement)window.Content;
        var dpi = VisualTreeHelper.GetDpi(window);
        var width = (int)Math.Ceiling(content.ActualWidth * dpi.DpiScaleX);
        var height = (int)Math.Ceiling(content.ActualHeight * dpi.DpiScaleY);
        var bitmap = new RenderTargetBitmap(width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var backdrop = new DrawingVisual();
        using (var context = backdrop.RenderOpen())
        {
            // A neutral page behind the rounded transparent dialog, like the app window would be.
            context.DrawRectangle((Brush)Application.Current.FindResource("PageBackground"), null,
                new Rect(0, 0, content.ActualWidth, content.ActualHeight));
        }
        bitmap.Render(backdrop);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var file = File.Create(path)) encoder.Save(file);
        window.Close();
    }
}
