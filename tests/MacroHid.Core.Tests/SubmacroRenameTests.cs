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
        }
        finally
        {
            main.Close();
            root.Delete(true);
        }
    }
}
