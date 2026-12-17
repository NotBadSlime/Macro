using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MacroHid.Core;
using MacroStudio;
using MacroStudio.Controls;
using MacroStudio.Services;

// Opt-in only. Uses the actual Windows listener and wait-only documents. No input is sent.
internal static class ListeningUiAudit
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    public static void Run() => RunOnDispatcher(CheckAsync);

    internal static void RunOnDispatcher(Func<Task> check)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (var theme in new[] { "LightTheme", "SharedStyles" })
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    { Source = new Uri($"/MacroStudio;component/Themes/{theme}.xaml", UriKind.Relative) });
            app.Dispatcher.BeginInvoke(new Action(async () =>
            {
                try { await check(); }
                catch (Exception ex) { error = ex; }
                finally { app.Shutdown(); }
            }));
            app.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) throw new InvalidOperationException("UI audit failed", error);
    }

    private static async Task CheckAsync()
    {
        LocalizationService.SetLanguage("zh-CN", persist: false);
        var root = Directory.CreateTempSubdirectory("MacroHID-listening-");
        var library = new MacroLibraryStore(root.FullName);
        MacroLibraryItem Add(string name, string key, string? folder = null) => library.CreateMacro(
            new MacroDocument(1, name, PlaybackSettings.Default with { Trigger = McrxParser.ParseHotkeyGesture(key) },
                [new WaitStep(TimeSpan.FromMilliseconds(100))]), folder);
        var first = Add("Test A", "F21");
        var nested = Add("Test B", "F22", "Folder");
        var duplicate = Add("Test C", "F21");
        library.SetSelected(first.Id);
        var main = new MainWindow(library, true)
            { ShowActivated = false, ShowInTaskbar = false, Left = -20000, Top = -20000 };
        var panel = main.LibraryPanel;
        object? Call(string method, params object[] args) =>
            typeof(MainWindow).GetMethod(method, Private)!.Invoke(main, args);
        static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        MacroLibraryTreeNode[] Rows() => panel.ExplorerListView.Items.Cast<MacroLibraryTreeNode>().ToArray();
        async Task Expect(string label, params string[] expected)
        {
            for (var attempt = 0; attempt < 250; attempt++)
            {
                await Task.Delay(20);
                var rows = Rows();
                if (rows.Length != expected.Length || !rows.All(n => n.ListenState?.IsListening == true
                    && n.Item != null && expected.Contains(n.Item.Id) && n.ListeningBadgeVisibility == Visibility.Visible)) continue;
                Console.WriteLine($"PASS {label} ({rows.Length})");
                return;
            }
            throw new InvalidOperationException($"{label}: {main.StatusText.Text}, {string.Join(", ", Rows().Select(n => n.Title))}");
        }

        try
        {
            // Never register the user's normal colour sampler or emergency key during this audit.
            typeof(MainWindow).GetField("coreHotkeysSuspended", Private)!.SetValue(main, true);
            typeof(MainWindow).GetField("runtimePrecisionSettings", Private)!.SetValue(main,
                RuntimePrecisionSettings.Default with { ColorSampleHotkey = "F24" });
            main.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            typeof(MacroLibraryPanel).GetMethod("EnterDatabaseView", Private)!.Invoke(panel, [MacroLibraryStore.GlobalGroupId]);
            Call("OnMacroSelected", first.Id);
            panel.ListeningFilterButton.IsChecked = true;
            await Expect("configured shortcuts are idle");
            Click(main.PlaybackPanelControl.StartListeningButton);
            await Expect("listen to the editor while filtered", first.Id);
            Click(main.PauseListeningButton);
            await Expect("pause removes live rows");
            panel.AllMacrosFilterButton.IsChecked = true;
            if (Rows().Single(n => n.Item?.Id == first.Id).ListenState?.IsPaused != true)
                throw new InvalidOperationException("Missing paused badge");
            panel.ListeningFilterButton.IsChecked = true;
            Click(main.PauseListeningButton);
            await Expect("resume", first.Id);
            Call("OnStartListeningGroups", (object)new[] { MacroLibraryStore.GlobalGroupId });
            await Expect("group conflict keeps one F21 and nested F22", duplicate.Id, nested.Id);
            for (var index = 0; index < panel.LibraryViewBox.Items.Count; ++index)
            {
                panel.LibraryViewBox.SelectedIndex = index;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                panel.UpdateLayout();
                var view = ((ComboBoxItem)panel.LibraryViewBox.SelectedItem).Tag.ToString();
                var visibleBadges = FindText(panel.ExplorerListView)
                    .Where(block => block.IsVisible && block.Text.StartsWith("监听中", StringComparison.Ordinal))
                    .Select(block => block.Text).ToList();
                if (!visibleBadges.Any(t => t.Contains("F21")) || !visibleBadges.Any(t => t.Contains("F22")))
                    throw new InvalidOperationException($"Missing live badges in {view}: {string.Join(", ", visibleBadges)}");
                if (view != "details" && panel.ExplorerListView.Template.FindName("PART_ScrollViewer", panel.ExplorerListView)
                    is ScrollViewer { ScrollableWidth: > 0 })
                    throw new InvalidOperationException($"Horizontal overflow in {view}");
                Console.WriteLine($"PASS visible badges in {view}");
                if (Environment.GetEnvironmentVariable("MACROHID_LISTENING_PREVIEW") is { Length: > 0 } path)
                {
                    Directory.CreateDirectory(path);
                    var bitmap = new RenderTargetBitmap((int)panel.ActualWidth, (int)panel.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(panel);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    using var stream = File.Create(Path.Combine(path, $"listeners-{view}.png"));
                    png.Save(stream);
                }
            }
            panel.MacroSearchBox.Text = "F22";
            await Expect("search active listener by key", nested.Id);
            panel.MacroSearchBox.Clear();
            panel.MacroSearchBox.Text = "Folder";
            await Expect("search by folder", nested.Id);
            panel.MacroSearchBox.Clear();
            panel.AllMacrosFilterButton.IsChecked = true;
            var folder = Rows().Single(node => node.IsFolder);
            if (folder.ListenState?.ListeningCount != 1) throw new InvalidOperationException("Missing folder count");
            typeof(MacroLibraryPanel).GetMethod("OpenExplorerNode", Private)!.Invoke(panel, [folder]);
            panel.ListeningFilterButton.IsChecked = true;
            await Expect("folder scope", nested.Id);
            Click(panel.UpFolderButton);
            await Expect("back to root", duplicate.Id, nested.Id);
            Call("OnMacroSelected", duplicate.Id);
            Click(main.PauseListeningButton);
            Click(main.PlaybackPanelControl.StopListeningButton);
            Click(main.PauseListeningButton);
            await Expect("stopped while paused stays stopped", nested.Id);
            Call("OnStopListeningGroups", (object)new[] { MacroLibraryStore.GlobalGroupId });
            await Expect("stop group");
            panel.AllMacrosFilterButton.IsChecked = true;
        }
        finally
        {
            Call("OnStopListeningAll");
            main.Close();
            root.Delete(true);
        }
    }

    private static IEnumerable<TextBlock> FindText(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); ++i)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is TextBlock text) yield return text;
            foreach (var nested in FindText(child)) yield return nested;
        }
    }
}
