using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using MacroHid.Core;
using MacroStudio;
using MacroStudio.Controls;
using MacroStudio.Services;

internal static class SubmacroRenameTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    public static void NestedCalls()
    {
        var item = new MacroLibraryItem("child-id", "Child", "", "child.mcrx", DateTimeOffset.UtcNow);
        var document = new MacroDocument(1, "Parent", PlaybackSettings.Default,
            [new RepeatStep(2, [new MacroCallStep(" Child ")]), new MacroCallStep("Child 2")],
            [new ConditionalDirective("test", "test", 0, 0,
                new PixelMatcher(ScreenRegion.FromSinglePixel(1, 1), new RgbColor(0, 0, 0), 0),
                [new MacroCallStep("child")])]);
        var bound = MacroCallRewriter.BindNamedCalls(document, item);
        if (((MacroCallStep)((RepeatStep)bound.Steps[0]).Steps.Single()).Macro != item.Id
            || ((MacroCallStep)bound.EffectiveConditions.Single().ThenSteps.Single()).Macro != item.Id
            || ((MacroCallStep)bound.Steps[1]).Macro != "Child 2"
            || !ReferenceEquals(bound, MacroCallRewriter.BindNamedCalls(bound, item)))
            throw new Exception("Wrong legacy call binding");
    }

    public static void LibraryRename()
    {
        var root = Directory.CreateTempSubdirectory("MacroHID-library-rename-");
        try
        {
            var store = new MacroLibraryStore(root.FullName, shareWithFormalEdition: true);
            var group = store.CreateGroup("另一个分组");
            var child = store.CreateMacro("子宏");
            var other = store.CreateMacro(child.Name, groupId: group.Id);
            var first = store.CreateMacro("主宏 A", steps: [new MacroCallStep(" 子宏 "), new MacroCallStep(child.Id)]);
            var second = store.CreateMacro(new MacroDocument(1, "主宏 B", PlaybackSettings.Default,
                [new RepeatStep(2, [new ParallelStep(
                    new ParallelBranchStep("L", [new MacroCallStep(child.Name)]),
                    new ParallelBranchStep("R", [new MacroCallStep(child.Name)]))])],
                [new ConditionalDirective("test", "test", 0, 0,
                    new PixelMatcher(ScreenRegion.FromSinglePixel(1, 1), new RgbColor(0, 0, 0), 0),
                    [new MacroCallStep(child.Name)])]));
            store.SetMacroLocked(second.Id, true);
            var isolated = store.CreateMacro("其他主宏", steps: [new MacroCallStep(other.Name)], groupId: group.Id);
            var unchanged = File.ReadAllText(Path.Combine(root.FullName, isolated.FileName));
            var idOnly = store.CreateMacro("ID", steps: [new MacroCallStep(child.Id)], groupId: group.Id);
            var fallback = store.CreateMacro("新名字", groupId: group.Id);
            var crossGroup = store.CreateMacro("跨组调用", steps: [new MacroCallStep(fallback.Name)]);
            store.RenameMacro(child.Id, "新名字");
            if (((MacroCallStep)store.ReadMacro(crossGroup.Id).Steps.Single()).Macro != fallback.Id)
                throw new Exception("Rename shadowed a cross-group call");
            store.CreateMacro("子宏");
            var fresh = new MacroLibraryStore(root.FullName, shareWithFormalEdition: true);
            foreach (var parent in new[] { first, second, idOnly })
            {
                if (!MacroCallReferenceCollector.Collect(fresh.ReadMacro(parent.Id)).SequenceEqual([child.Id]))
                    throw new Exception("Library rename did not bind every call in " + parent.Name);
            }
            var snapshot = fresh.Load();
            if (!snapshot.Items.Single(item => item.Id == second.Id).IsLocked
                || snapshot.Items.Single(item => item.Id == idOnly.Id).UpdatedAt != idOnly.UpdatedAt
                || File.ReadAllText(Path.Combine(root.FullName, isolated.FileName)) != unchanged)
                throw new Exception("Lock, ID-only or same-name caller changed");
            var later = fresh.CreateMacro("新增旧式引用", steps: [new MacroCallStep("新名字")]);
            fresh.SaveMacro(child.Id, fresh.ReadMacro(child.Id) with { Name = "再次改名" });
            if (((MacroCallStep)fresh.ReadMacro(later.Id).Steps.Single()).Macro != child.Id
                || MacroLibraryExportBundles.FromItems(fresh, fresh.Load(), [first, second, later])
                    .Dependencies.Single().Item.Name != "再次改名")
                throw new Exception("Editor save or export lost the original target");
        }
        finally
        {
            root.Delete(true);
        }
    }

    public static void LibraryRenameRollback()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Directory.CreateTempSubdirectory("MacroHID-rename-rollback-");
        try
        {
            var store = new MacroLibraryStore(root.FullName, shareWithFormalEdition: true);
            var child = store.CreateMacro("原名");
            store.CreateMacro("主宏", steps: [new MacroCallStep(child.Name)]);
            var before = root.GetFiles().ToDictionary(file => file.FullName, file => File.ReadAllText(file.FullName));
            using (File.Open(Path.Combine(root.FullName, "library.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                try
                {
                    store.RenameMacro(child.Id, "新名");
                    throw new Exception("An occupied catalog must prevent rename");
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            if (!SpinWait.SpinUntil(() => root.GetFiles().Length == before.Count, TimeSpan.FromSeconds(1))
                || before.Any(pair => File.ReadAllText(pair.Key) != pair.Value))
                throw new Exception("Failed rename left modified or staged files");
        }
        finally
        {
            root.Delete(true);
        }
    }

    internal static async Task RunAsync()
    {
        LocalizationService.SetLanguage("zh-CN", persist: false);
        var root = Directory.CreateTempSubdirectory("MacroHID-rename-");
        var store = new MacroLibraryStore(root.FullName, shareWithFormalEdition: true);
        var child = store.CreateMacro("旧子宏", steps: [new WaitStep(TimeSpan.FromMilliseconds(10))]);
        var parent = store.CreateMacro("主宏", steps: [new MacroCallStep(child.Name), new MacroCallStep(child.Id)]);
        store.SetSelected(parent.Id);
        var main = new MainWindow(store, true)
            { ShowActivated = false, ShowInTaskbar = false, Left = -20000, Top = -20000 };
        var editor = main.SequencePanelControl;
        var sequence = editor.StepSequenceControl;
        void Enter(int index)
        {
            var row = sequence.StepList.Items[index];
            typeof(StepSequencePanel).GetMethod("TryRequestOpenReferencedMacro", Private)!.Invoke(sequence, [row]);
            if (store.Load().SelectedMacroId != child.Id) throw new Exception("Opened wrong child");
        }
        void RenameAndReturn(string name)
        {
            editor.MacroNameBox.Text = name;
            editor.MacroNameBox.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
            sequence.ReturnPreviousMacroButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if (store.ReadMacro(child.Id).Name != name || editor.MacroName != parent.Name)
                throw new Exception("Rename or return failed");
            var labels = sequence.StepList.Items.Cast<StepDisplayItem>().Select(row => row.Table.Parameter).ToArray();
            Console.WriteLine($"Saved {name}, parent rows: {string.Join(", ", labels)}");
            if (labels.Length != 2 || labels.Any(label => !label.Contains(name)))
                throw new Exception("Stale submacro label after return");
            var snapshot = store.Load();
            var saved = store.ReadMacro(parent.Id);
            var playback = ((Func<string, MacroDocument?> Resolver, string Fingerprint))
                typeof(MainWindow).GetMethod("CaptureResolver", Private)!.Invoke(main, [saved, parent.Id])!;
            foreach (var step in saved.Steps.Cast<MacroCallStep>())
            {
                if (step.Macro != child.Id || playback.Resolver(step.Macro)?.Name != name
                    || MacroLibraryResolver.Resolve(snapshot.Items, step.Macro, parent.GroupId)?.Id != child.Id)
                    throw new Exception("Saved call no longer resolves to the child");
            }
        }
        try
        {
            main.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Enter(0);
            RenameAndReturn("新子宏");
            var replacement = store.CreateMacro("旧子宏");
            var bundle = MacroLibraryExportBundles.FromItems(store, store.Load(), [parent]);
            if (bundle.Dependencies.Single().Item.Id != child.Id
                || bundle.Primary.Single().Document.Steps.Cast<MacroCallStep>().Any(step => step.Macro != "新子宏"))
                throw new Exception("Export used the old name or included the wrong dependency");
            var picker = new StepEditorPanel();
            picker.Initialize(new MacroEditorState(store) { SelectedMacroId = parent.Id });
            picker.ShowStep(new MacroCallStep(child.Id));
            if (picker.MacroTargetBox.Text != "新子宏"
                || picker.BuildEditedStep(new MacroCallStep("")) is not MacroCallStep configured || configured.Macro != child.Id)
                throw new Exception("Picker must display the current name and save the ID");
            picker.MacroTargetBox.Text = replacement.Name;
            if (((MacroCallStep)picker.BuildEditedStep(new MacroCallStep(""))).Macro != replacement.Id)
                throw new Exception("Editing a target ignored the typed name");
            Console.WriteLine("PASS picker, export and reused old name");
            Enter(1);
            RenameAndReturn("再次改名");
            Enter(0);
            Console.WriteLine("PASS submacro rename, saved reference, return and re-entry");
            var unopened = store.CreateMacro("未打开的主宏", steps: [new MacroCallStep("再次改名")]);
            var panel = main.LibraryPanel;
            var node = (MacroLibraryTreeNode)typeof(MacroLibraryPanel).GetMethod("CreateMacroNode", Private)!
                .Invoke(panel, [store.Load().Items.Single(item => item.Id == child.Id)])!;
            typeof(MacroLibraryPanel).GetMethod("BeginRename", Private)!.Invoke(panel, [node]);
            node.RenameText = "宏库直接改名";
            typeof(MacroLibraryPanel).GetMethod("CommitRename", Private)!.Invoke(panel, [node]);
            typeof(MainWindow).GetMethod("OnMacroSelected", Private)!.Invoke(main, [unopened.Id]);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (editor.MacroName != unopened.Name || !sequence.StepList.Items.Cast<StepDisplayItem>().Single()
                    .Table.Parameter.Contains("宏库直接改名"))
                throw new Exception("Library rename left an unopened caller stale");
            Enter(0);
            Console.WriteLine("PASS library rename, unopened caller label and navigation");
        }
        finally
        {
            main.Close();
            root.Delete(true);
        }
    }
}
