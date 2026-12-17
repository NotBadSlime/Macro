using System.Text.Json;

namespace MacroHid.Core;

public sealed partial class MacroLibraryStore
{
    // Both inline library rename and saving an edited title end here. Resolve against
    // the OLD catalog: the new name may also shadow a caller's cross-group fallback.
    private string SaveRenamedMacro(MacroLibraryIndex index, int itemIndex, MacroLibraryItem updated,
        MacroDocument document, MacroLibraryRevision? expectedRevision = null, string? original = null)
    {
        var previous = index.Items[itemIndex];
        var childPath = GetMacroPath(previous);
        original ??= File.ReadAllText(childPath);
        if (expectedRevision is not null && HashContent(original) != expectedRevision.ContentHash)
            throw new MacroLibraryConflictException();

        var future = index.Items.ToArray();
        future[itemIndex] = updated;
        var byGroup = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var changes = new List<RenameWrite>();

        Dictionary<string, string> Bindings(string group)
        {
            if (byGroup.TryGetValue(group, out var cached)) return cached;
            var map = new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);
            foreach (var name in new[] { previous.Name, updated.Name })
            {
                var target = MacroLibraryResolver.Resolve(index.Items, name, group);
                if (target is null || string.Equals(target.Id, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (target.Id == previous.Id || MacroLibraryResolver.Resolve(future, name, group)?.Id != target.Id)
                    map[name] = target.Id;
            }
            return byGroup[group] = map;
        }

        for (var i = 0; i < index.Items.Count; i++)
        {
            if (i == itemIndex) continue;
            var caller = index.Items[i];
            var map = Bindings(caller.GroupId);
            if (map.Count == 0) continue;
            var path = GetMacroPath(caller);
            var content = File.ReadAllText(path);
            if (!content.Contains("macro.call", StringComparison.OrdinalIgnoreCase) && !content.Contains(@"\u")) continue;
            var source = McrxParser.Parse(content);
            if (!MacroCallReferenceCollector.Collect(source).Any(map.ContainsKey)) continue;

            // Only maintain the reference, never change the caller's edit lock or selection.
            var bound = MacroCallRewriter.RemapReferences(source, map);
            changes.Add(new RenameWrite(path, content, McrxSerializer.Serialize(bound)));
            future[i] = caller with { UpdatedAt = updated.UpdatedAt };
        }

        var payload = MacroCallRewriter.RemapReferences(document, Bindings(previous.GroupId));
        var text = McrxSerializer.Serialize(payload with { Id = updated.Id, Name = updated.Name });
        index.Items = future.ToList();
        SetIndexSelection(index, updated.Id);
        changes.Add(new RenameWrite(childPath, original, text));
        changes.Add(new RenameWrite(indexPath, index.SourceText!, JsonSerializer.Serialize(index, Options)));
        PublishRename(changes);
        if (index.PendingLocalSelection.Set) localSelection = index.PendingLocalSelection;
        return text;
    }

    private sealed record RenameWrite(string Path, string Original, string Content)
    {
        public string Stage { get; } = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path)!, $".rename-{Guid.NewGuid():N}.tmp");
        public string Backup => Stage + ".rollback";
    }

    // Publish caller IDs first (valid under both names), child next and catalog last.
    // A sharing violation or concurrent edit must not leave a half-renamed library.
    private static void PublishRename(List<RenameWrite> changes)
    {
        var published = new Stack<RenameWrite>();
        try
        {
            foreach (var change in changes)
                File.WriteAllText(change.Stage, change.Content);
            foreach (var change in changes)
            {
                using var reader = new StreamReader(new FileStream(change.Path, FileMode.Open,
                    FileAccess.Read, FileShare.Read | FileShare.Delete));
                if (reader.ReadToEnd() != change.Original)
                    throw new MacroLibraryConflictException();
                File.Replace(change.Stage, change.Path, change.Backup);
                published.Push(change);
            }
        }
        catch (Exception failure)
        {
            var errors = new List<Exception> { failure };
            while (published.TryPop(out var change))
            {
                // Never overwrite a subsequent edit; retain the backup if recovery fails.
                try
                {
                    if (File.ReadAllText(change.Path) != change.Content)
                        throw new IOException($"Concurrent change; original retained at {change.Backup}");
                    File.Move(change.Backup, change.Path, overwrite: true);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    errors.Add(error);
                }
            }
            if (errors.Count > 1) throw new AggregateException(errors);
            throw;
        }
        finally
        {
            foreach (var change in changes) DeleteTemporary(change.Stage);
        }
        foreach (var change in changes) DeleteTemporary(change.Backup);
    }

    private static void DeleteTemporary(string path)
    {
        // A scanner may briefly hold a newly created file. Cleanup errors after
        // publication must not report a failed rename that actually succeeded.
        for (var attempt = 0; ; attempt++)
        {
            try { File.Delete(path); return; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (attempt == 4)
                {
                    System.Diagnostics.Trace.TraceWarning("Could not remove {0}: {1}", path, error.Message);
                    return;
                }
                Thread.Sleep(25);
            }
        }
    }
}
