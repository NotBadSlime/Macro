using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace MacroHid.Core;

public sealed record MacroLibraryItem(
    string Id,
    string Name,
    string Folder,
    string FileName,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<string>? Aliases = null,
    string GroupId = MacroLibraryStore.GlobalGroupId,
    bool IsLocked = false,
    MacroKind Kind = MacroKind.Normal)
{
    public bool IsConditionMacro => Kind == MacroKind.Condition;

    public bool MatchesReference(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return false;
        }

        var normalized = reference.Trim();
        return string.Equals(Id, normalized, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Name, normalized, StringComparison.CurrentCultureIgnoreCase)
            || (Aliases?.Any(alias => string.Equals(alias, normalized, StringComparison.OrdinalIgnoreCase)) == true)
            || MatchesNormalizedGuid(normalized);
    }

    private bool MatchesNormalizedGuid(string normalized)
    {
        if (!Guid.TryParse(normalized, out var parsed))
        {
            return false;
        }

        return MatchesGuid(Id, parsed)
            || (Aliases?.Any(alias => MatchesGuid(alias, parsed)) == true);
    }

    private static bool MatchesGuid(string? value, Guid parsed)
    {
        return Guid.TryParse(value, out var candidate) && candidate == parsed;
    }
}

public static class MacroLibraryResolver
{
    public static MacroLibraryItem? Resolve(
        IEnumerable<MacroLibraryItem> items,
        string? reference,
        string? preferredGroupId = null)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return null;
        }

        var matches = items.Where(item => item.MatchesReference(reference)).ToList();
        if (matches.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(preferredGroupId))
        {
            var preferred = matches.FirstOrDefault(item =>
                string.Equals(item.GroupId, preferredGroupId, StringComparison.OrdinalIgnoreCase));
            if (preferred is not null)
            {
                return preferred;
            }
        }

        return matches[0];
    }
}

public sealed record MacroLibraryGroup(
    string Id,
    string Name,
    string ProcessFilter,
    bool IsGlobal = false);

public sealed record MacroLibraryFolder(
    string GroupId,
    string Name);

public sealed record MacroLibrarySnapshot(
    IReadOnlyList<MacroLibraryItem> Items,
    string? SelectedMacroId,
    IReadOnlyList<string> Folders,
    IReadOnlyList<MacroLibraryGroup> Groups,
    IReadOnlyList<MacroLibraryFolder> GroupFolders);

public sealed partial class MacroLibraryStore
{
    public object SyncRoot { get; } = new();
    public const string GlobalGroupId = "global";

    private const string GlobalGroupName = "全局";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };

    private readonly string rootDirectory;
    private readonly string indexPath;
    private readonly bool shareWithFormalEdition;
    private (bool Set, string? Id) localSelection;

    public MacroLibraryStore(string rootDirectory) : this(rootDirectory, shareWithFormalEdition: false)
    {
    }

    public MacroLibraryStore(string rootDirectory, bool shareWithFormalEdition)
    {
        this.rootDirectory = rootDirectory;
        indexPath = Path.Combine(rootDirectory, "library.json");
        this.shareWithFormalEdition = shareWithFormalEdition;
    }

    public string RootDirectory => rootDirectory;
    public bool SharesFormalLibrary => shareWithFormalEdition;

    public static string GetDefaultRoot()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MacroHID", "MacroLibrary");
    }

    public MacroLibrarySnapshot Load()
    {
        lock (SyncRoot)
        {
            var index = LoadIndex();
            return new MacroLibrarySnapshot(
                index.Items.AsReadOnly(),
                shareWithFormalEdition && localSelection.Set
                    ? index.Items.FirstOrDefault(item => item.Id == localSelection.Id)?.Id
                    : index.SelectedMacroId,
                index.Folders.AsReadOnly(),
                index.Groups.AsReadOnly(),
                index.GroupFolders.AsReadOnly());
        }
    }

    public MacroLibraryItem CreateMacro(string name, string? folder = null, IReadOnlyList<MacroStep>? steps = null, string? groupId = null, MacroKind kind = MacroKind.Normal)
    {
        lock (SyncRoot)
        {
            var document = new MacroDocument(
                1,
                NormalizeName(name),
                PlaybackSettings.Default,
                steps ?? [],
                Conditions: kind == MacroKind.Condition ? [] : null,
                Kind: kind);
            return CreateMacro(document, folder, groupId: groupId);
        }
    }

    public MacroLibraryItem CreateMacro(MacroDocument document, string? folder = null, IReadOnlyList<string>? aliases = null, string? groupId = null)
    {
        lock (SyncRoot)
        {
            Directory.CreateDirectory(rootDirectory);

            var index = LoadIndex();
            var id = Guid.NewGuid().ToString("N");
            var normalizedGroupId = NormalizeGroupId(groupId);
            EnsureGroupExists(index, normalizedGroupId);
            var kind = document.Kind;
            var item = new MacroLibraryItem(
                id,
                NormalizeName(document.Name),
                NormalizeFolder(folder),
                CreateFileName(document.Name, id),
                DateTimeOffset.UtcNow,
                MergeAliases(aliases, document.Id),
                normalizedGroupId,
                IsLocked: false,
                Kind: kind);

            EnsureGroupFolder(index, item.GroupId, item.Folder);
            index.Items.Add(item);
            SetIndexSelection(index, item.Id);
            SaveIndex(index, item, document with { Name = item.Name, Kind = kind });
            return item;
        }
    }

    public MacroLibraryGroup CreateGroup(string name, string? processFilter = null)
    {
        lock (SyncRoot)
        {
            var index = LoadIndex();
            var group = new MacroLibraryGroup(
                Guid.NewGuid().ToString("N"),
                NormalizeName(name),
                NormalizeProcessFilter(processFilter));
            index.Groups.Add(group);
            SaveIndex(index);
            return group;
        }
    }

    public MacroLibraryGroup UpdateGroup(string id, string name, string? processFilter = null)
    {
        lock (SyncRoot)
        {
            var index = LoadIndex();
            var groupIndex = index.Groups.FindIndex(group => string.Equals(group.Id, id, StringComparison.OrdinalIgnoreCase));
            if (groupIndex < 0)
            {
                throw new KeyNotFoundException($"Macro group '{id}' was not found.");
            }

            var previous = index.Groups[groupIndex];
            var updated = previous with
            {
                Name = NormalizeName(name),
                ProcessFilter = previous.IsGlobal ? string.Empty : NormalizeProcessFilter(processFilter)
            };
            index.Groups[groupIndex] = updated;
            SaveIndex(index);
            return updated;
        }
    }

    public void DeleteGroup(string id)
    {
        lock (SyncRoot)
        {
            var index = LoadIndex();
            var group = FindGroup(index, id);
            if (group.IsGlobal)
            {
                return;
            }

            index.Groups.RemoveAll(candidate => string.Equals(candidate.Id, group.Id, StringComparison.OrdinalIgnoreCase));
            index.GroupFolders.RemoveAll(folder => string.Equals(folder.GroupId, group.Id, StringComparison.OrdinalIgnoreCase));
            for (var i = 0; i < index.Items.Count; i++)
            {
                if (!string.Equals(index.Items[i].GroupId, group.Id, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                index.Items[i] = index.Items[i] with
                {
                    GroupId = GlobalGroupId,
                    UpdatedAt = DateTimeOffset.UtcNow
                };
                EnsureGroupFolder(index, GlobalGroupId, index.Items[i].Folder);
            }

            SaveIndex(index);
        }
    }

    public void CreateFolder(string folder, string? groupId = null)
    {
        lock (SyncRoot)
        {
            var normalized = NormalizeFolder(folder);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return;
            }

            var index = LoadIndex();
            EnsureGroupFolder(index, NormalizeGroupId(groupId), normalized);
            SaveIndex(index);
        }
    }

    public MacroLibraryItem? TryGetItem(string id)
    {
        lock (SyncRoot)
        {
            var index = LoadIndex();
            return index.Items.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
        }
    }

    public MacroDocument ReadMacro(string id)
    {
        lock (SyncRoot)
        {
            var (item, content) = ReadCurrentMacro(id);
            return ParseCurrentMacro(item, content);
        }
    }

    public MacroDocument ReadMacro(string id, out MacroLibraryRevision revision)
    {
        lock (SyncRoot)
        {
            var (item, content) = ReadCurrentMacro(id);
            revision = CreateRevision(item, content);
            return ParseCurrentMacro(item, content);
        }
    }

    private (MacroLibraryItem Item, string Content) ReadCurrentMacro(string id)
    {
        var item = FindItem(LoadIndex(), id);
        var path = GetMacroPath(item);
        var content = shareWithFormalEdition ? ReadSharedFile(path) : File.ReadAllText(path);
        return (item, content ?? throw new FileNotFoundException("The selected macro file was not found.", path));
    }

    private static MacroDocument ParseCurrentMacro(MacroLibraryItem item, string content)
    {
        var document = McrxParser.Parse(content);
        // Prefer index kind when older .mcrx files omit kind.
        return document.Kind == item.Kind
            ? document
            : document with { Kind = item.Kind != MacroKind.Normal ? item.Kind : document.Kind };
    }

    public MacroLibraryItem SaveMacro(string id, MacroDocument document)
        => SaveMacroCore(id, document, null, out _);

    public MacroLibraryItem SaveMacro(string id, MacroDocument document, MacroLibraryRevision expectedRevision, out MacroLibraryRevision savedRevision)
        => SaveMacroCore(id, document, expectedRevision, out savedRevision);

    private MacroLibraryItem SaveMacroCore(string id, MacroDocument document, MacroLibraryRevision? expectedRevision, out MacroLibraryRevision savedRevision)
    {
        lock (SyncRoot)
        {
            var index = LoadIndex();
            var itemIndex = index.Items.FindIndex(item => item.Id == id);
            if (itemIndex < 0)
            {
                if (expectedRevision is not null) throw new MacroLibraryConflictException();
                throw new KeyNotFoundException($"Macro '{id}' was not found.");
            }

            var previous = index.Items[itemIndex];
            if (expectedRevision is not null && !MatchesRevision(previous, expectedRevision)) throw new MacroLibraryConflictException();
            EnsureMacroIsEditable(previous);
            var updated = previous with
            {
                Name = NormalizeName(document.Name),
                Kind = document.Kind,
                UpdatedAt = DateTimeOffset.UtcNow
            };
            if (previous.Name != updated.Name)
            {
                var renamedText = SaveRenamedMacro(index, itemIndex, updated, document, expectedRevision);
                savedRevision = CreateRevision(updated, renamedText);
                return updated;
            }
            index.Items[itemIndex] = updated;
            SetIndexSelection(index, updated.Id);
            var payload = document with { Name = updated.Name, Kind = updated.Kind };
            var text = SaveIndex(index, updated, payload, expectedRevision)!;
            savedRevision = CreateRevision(updated, text);
            return updated;
        }
    }

    public MacroLibraryItem RenameMacro(string id, string newName)
    {
        lock (SyncRoot)
        {
            var index = LoadIndex();
            var itemIndex = index.Items.FindIndex(item => item.Id == id);
            if (itemIndex < 0)
            {
                throw new KeyNotFoundException($"Macro '{id}' was not found.");
            }

            var previous = index.Items[itemIndex];
            EnsureMacroIsEditable(previous);
            var updated = previous with
            {
                Name = NormalizeName(newName),
                UpdatedAt = DateTimeOffset.UtcNow
            };
            if (previous.Name == updated.Name) return previous;
            var content = File.ReadAllText(GetMacroPath(previous));
            SaveRenamedMacro(index, itemIndex, updated, McrxParser.Parse(content), original: content);
            return updated;
        }
    }

    public MacroLibraryItem SetMacroLocked(string id, bool isLocked)
    {
        lock (SyncRoot)
        {
            var index = LoadIndex();
            var itemIndex = index.Items.FindIndex(item => item.Id == id);
            if (itemIndex < 0)
            {
                throw new KeyNotFoundException($"Macro '{id}' was not found.");
            }

            var previous = index.Items[itemIndex];
            if (previous.IsLocked == isLocked)
            {
                return previous;
            }

            var updated = previous with
            {
                IsLocked = isLocked,
                UpdatedAt = DateTimeOffset.UtcNow
            };
            index.Items[itemIndex] = updated;
            SaveIndex(index);
            return updated;
        }
    }

    public MacroLibraryItem DuplicateMacro(string id, string newName)
    {
        lock (SyncRoot)
        {
            var index = LoadIndex();
            var source = FindItem(index, id);
            var document = ReadMacro(id);
            return CreateMacro(
                document with { Name = NormalizeName(newName), Kind = source.Kind },
                source.Folder,
                aliases: source.Aliases,
                groupId: source.GroupId);
        }
    }

    public void DeleteMacro(string id)
    {
        lock (SyncRoot)
        {
            var index = LoadIndex();
            var item = FindItem(index, id);
            EnsureMacroIsEditable(item);
            index.Items.RemoveAll(candidate => candidate.Id == id);

            SetIndexSelection(index, index.Items.FirstOrDefault()?.Id);
            if (shareWithFormalEdition) SaveIndex(index);
            File.Delete(GetMacroPath(item));
            if (!shareWithFormalEdition) SaveIndex(index);
        }
    }

    public MacroLibraryItem MoveMacro(string id, string? folder, string? beforeMacroId = null, string? groupId = null)
    {
        lock (SyncRoot)
        {
            var index = LoadIndex();
            var itemIndex = index.Items.FindIndex(item => item.Id == id);
            if (itemIndex < 0)
            {
                throw new KeyNotFoundException($"Macro '{id}' was not found.");
            }

            var previous = index.Items[itemIndex];
            index.Items.RemoveAt(itemIndex);
            var normalizedGroupId = NormalizeGroupId(groupId ?? previous.GroupId);
            EnsureGroupExists(index, normalizedGroupId);
            var normalizedFolder = NormalizeFolder(folder);
            EnsureGroupFolder(index, normalizedGroupId, normalizedFolder);
            var updated = previous with
            {
                Folder = normalizedFolder,
                GroupId = normalizedGroupId,
                UpdatedAt = DateTimeOffset.UtcNow
            };
            index.Items.Insert(GetMoveInsertIndex(index, normalizedGroupId, normalizedFolder, beforeMacroId), updated);
            SaveIndex(index);
            return updated;
        }
    }

    public IReadOnlyList<MacroLibraryItem> ImportMacros(
        IReadOnlyList<MacroDocument> documents,
        string? folder = null,
        string? groupId = null,
        IReadOnlyDictionary<string, string>? extraReferenceMap = null)
    {
        lock (SyncRoot)
        {
            var created = new List<MacroLibraryItem>();
            var idMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var document in documents)
            {
                var item = CreateMacro(document, folder, groupId: groupId);
                if (!string.IsNullOrWhiteSpace(document.Id))
                {
                    idMap[document.Id] = item.Id;
                }

                if (!string.IsNullOrWhiteSpace(document.Name))
                {
                    idMap.TryAdd(document.Name.Trim(), item.Id);
                }

                created.Add(item);
            }

            var snapshot = Load();
            var targetGroupId = NormalizeGroupId(groupId);
            var createdIds = created.Select(item => item.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var item in snapshot.Items
                .Where(item => !createdIds.Contains(item.Id))
                .OrderBy(item => string.Equals(item.GroupId, targetGroupId, StringComparison.OrdinalIgnoreCase) ? 0 : 1))
            {
                idMap.TryAdd(item.Id, item.Id);
                foreach (var key in ExpandReferenceKeys(item.Id))
                {
                    idMap.TryAdd(key, item.Id);
                }
                foreach (var alias in item.Aliases ?? [])
                {
                    foreach (var key in ExpandReferenceKeys(alias))
                    {
                        idMap.TryAdd(key, item.Id);
                    }
                }
            }

            if (extraReferenceMap is not null)
            {
                foreach (var pair in extraReferenceMap)
                {
                    if (string.IsNullOrWhiteSpace(pair.Key) || idMap.ContainsKey(pair.Key))
                    {
                        continue;
                    }

                    var local = MacroLibraryResolver.Resolve(snapshot.Items, pair.Value, targetGroupId)
                        ?? MacroLibraryResolver.Resolve(snapshot.Items, pair.Key, targetGroupId);
                    var destination = local?.Id ?? pair.Value;
                    foreach (var key in ExpandReferenceKeys(pair.Key))
                    {
                        idMap.TryAdd(key, destination);
                    }
                }
            }

            foreach (var item in created)
            {
                var stored = ReadMacro(item.Id);
                var remapped = MacroCallRewriter.RemapReferences(stored, idMap);
                if (!ReferenceEquals(stored, remapped)
                    && !string.Equals(McrxSerializer.Serialize(stored), McrxSerializer.Serialize(remapped), StringComparison.Ordinal))
                {
                    SaveMacro(item.Id, remapped);
                }
            }

            return created;
        }
    }

    public MacroLibraryItem AddAliasesToMacro(string id, IReadOnlyList<string> aliases)
    {
        lock (SyncRoot)
        {
            var normalizedAliases = NormalizeAliases(aliases);
            if (normalizedAliases.Count == 0)
            {
                return FindItem(LoadIndex(), id);
            }

            var index = LoadIndex();
            var itemIndex = index.Items.FindIndex(item => item.Id == id);
            if (itemIndex < 0)
            {
                throw new KeyNotFoundException($"Macro '{id}' was not found.");
            }

            var existing = index.Items[itemIndex];
            var existingAliases = existing.Aliases ?? [];
            var updated = existing with
            {
                Aliases = NormalizeAliases([.. existingAliases, .. normalizedAliases]),
                UpdatedAt = DateTimeOffset.UtcNow
            };
            index.Items[itemIndex] = updated;
            SaveIndex(index);
            return updated;
        }
    }

    public void DeleteFolder(string folder, bool deleteMacros, string? groupId = null)
    {
        lock (SyncRoot)
        {
            var normalized = NormalizeFolder(folder);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return;
            }

            var index = LoadIndex();
            var normalizedGroupId = NormalizeGroupId(groupId);
            index.GroupFolders.RemoveAll(candidate =>
                string.Equals(candidate.GroupId, normalizedGroupId, StringComparison.OrdinalIgnoreCase)
                && string.Equals(candidate.Name, normalized, StringComparison.Ordinal));

            List<MacroLibraryItem> removed = [];
            if (deleteMacros)
            {
                removed = index.Items
                    .Where(item => string.Equals(item.GroupId, normalizedGroupId, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(item.Folder, normalized, StringComparison.Ordinal))
                    .ToList();
                if (!shareWithFormalEdition)
                {
                    foreach (var item in removed) File.Delete(GetMacroPath(item));
                }

                index.Items.RemoveAll(item => string.Equals(item.GroupId, normalizedGroupId, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(item.Folder, normalized, StringComparison.Ordinal));
                if (index.SelectedMacroId is not null && removed.Any(item => item.Id == index.SelectedMacroId))
                {
                    index.SelectedMacroId = index.Items.FirstOrDefault()?.Id;
                }
            }
            else
            {
                for (var i = 0; i < index.Items.Count; i++)
                {
                    if (string.Equals(index.Items[i].GroupId, normalizedGroupId, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(index.Items[i].Folder, normalized, StringComparison.Ordinal))
                    {
                        index.Items[i] = index.Items[i] with
                        {
                            Folder = string.Empty,
                            UpdatedAt = DateTimeOffset.UtcNow
                        };
                    }
                }
            }

            SaveIndex(index);
            if (shareWithFormalEdition)
            {
                foreach (var item in removed) File.Delete(GetMacroPath(item));
            }
        }
    }

    public void RenameFolder(string oldFolder, string newFolder, string? groupId = null)
    {
        lock (SyncRoot)
        {
            var oldName = NormalizeFolder(oldFolder);
            var newName = NormalizeFolder(newFolder);
            if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName) || string.Equals(oldName, newName, StringComparison.Ordinal))
            {
                return;
            }

            var index = LoadIndex();
            var normalizedGroupId = NormalizeGroupId(groupId);
            index.GroupFolders.RemoveAll(folder =>
                string.Equals(folder.GroupId, normalizedGroupId, StringComparison.OrdinalIgnoreCase)
                && string.Equals(folder.Name, oldName, StringComparison.Ordinal));
            EnsureGroupFolder(index, normalizedGroupId, newName);
            for (var i = 0; i < index.Items.Count; i++)
            {
                if (string.Equals(index.Items[i].GroupId, normalizedGroupId, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(index.Items[i].Folder, oldName, StringComparison.Ordinal))
                {
                    index.Items[i] = index.Items[i] with
                    {
                        Folder = newName,
                        UpdatedAt = DateTimeOffset.UtcNow
                    };
                }
            }

            SaveIndex(index);
        }
    }

    public void SetSelected(string? id)
    {
        lock (SyncRoot)
        {
            var index = LoadIndex();
            if (id is not null)
            {
                _ = FindItem(index, id);
            }

            if (shareWithFormalEdition)
            {
                localSelection = (true, id);
                return;
            }

            index.SelectedMacroId = id;
            SaveIndex(index);
        }
    }

    private MacroLibraryIndex LoadIndex()
    {
        if (shareWithFormalEdition) return ReadSharedIndex();
        Directory.CreateDirectory(rootDirectory);
        if (!File.Exists(indexPath))
        {
            var empty = new MacroLibraryIndex();
            NormalizeIndex(empty);
            return empty;
        }

        var source = File.ReadAllText(indexPath);
        var index = JsonSerializer.Deserialize<MacroLibraryIndex>(source, Options)
            ?? new MacroLibraryIndex();
        if (NormalizeIndex(index))
        {
            source = JsonSerializer.Serialize(index, Options);
            File.WriteAllText(indexPath, source);
        }

        index.SourceText = source;
        return index;
    }

    private static bool NormalizeIndex(MacroLibraryIndex index)
    {
        var changed = false;
        index.Items ??= [];
        index.Folders ??= [];
        index.Groups ??= [];
        index.GroupFolders ??= [];
        var migrateLegacyFolders = index.Groups.Count == 0 && index.GroupFolders.Count == 0;
        changed |= EnsureGlobalGroup(index);
        changed |= PruneDuplicateItems(index);

        foreach (var legacyFolder in migrateLegacyFolders ? index.Folders.ToList() : [])
        {
            changed |= EnsureGroupFolder(index, GlobalGroupId, legacyFolder);
        }

        for (var i = 0; i < index.Items.Count; i++)
        {
            var item = index.Items[i];
            var groupId = NormalizeGroupId(item.GroupId);
            if (!index.Groups.Any(group => string.Equals(group.Id, groupId, StringComparison.OrdinalIgnoreCase)))
            {
                groupId = GlobalGroupId;
            }

            if (!string.Equals(item.GroupId, groupId, StringComparison.Ordinal))
            {
                item = item with { GroupId = groupId };
                index.Items[i] = item;
                changed = true;
            }

            changed |= EnsureGroupFolder(index, item.GroupId, item.Folder);
        }

        changed |= SyncLegacyFolders(index);
        if (index.SelectedMacroId is not null
            && !index.Items.Any(item => string.Equals(item.Id, index.SelectedMacroId, StringComparison.OrdinalIgnoreCase)))
        {
            index.SelectedMacroId = index.Items.FirstOrDefault()?.Id;
            changed = true;
        }

        return changed;
    }

    private void SetIndexSelection(MacroLibraryIndex index, string? id)
    {
        if (shareWithFormalEdition) index.PendingLocalSelection = (true, id);
        else index.SelectedMacroId = id;
    }

    private string? SaveIndex(MacroLibraryIndex index, MacroLibraryItem? item = null, MacroDocument? document = null, MacroLibraryRevision? expectedRevision = null)
    {
        Directory.CreateDirectory(rootDirectory);
        NormalizeIndex(index);
        var catalog = JsonSerializer.Serialize(index, Options);
        var text = item is not null && document is not null ? McrxSerializer.Serialize(document with { Id = item.Id }) : null;
        if (shareWithFormalEdition)
        {
            WriteSharedIndex(index, catalog, item, text, expectedRevision);
            if (index.PendingLocalSelection.Set) localSelection = index.PendingLocalSelection;
        }
        else
        {
            if (item is not null && text is not null)
            {
                var path = GetMacroPath(item);
                if (expectedRevision is not null && (ReadSharedFile(path) is not { } existing || HashContent(existing) != expectedRevision.ContentHash))
                {
                    throw new MacroLibraryConflictException();
                }
                File.WriteAllText(path, text);
            }
            File.WriteAllText(indexPath, catalog);
        }

        return text;
    }

    private static IReadOnlyList<string> MergeAliases(IReadOnlyList<string>? aliases, string? identity)
    {
        if (string.IsNullOrWhiteSpace(identity))
        {
            return NormalizeAliases(aliases);
        }

        return NormalizeAliases([.. aliases ?? [], identity]);
    }

    private string GetMacroPath(MacroLibraryItem item)
    {
        if (shareWithFormalEdition && (string.IsNullOrWhiteSpace(item.FileName)
            || Path.GetFileName(item.FileName) != item.FileName
            || item.FileName.IndexOfAny(['/', '\\', ':']) >= 0
            || item.FileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || !Path.GetExtension(item.FileName).Equals(".mcrx", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException("The shared macro library contains an invalid document filename.");
        }
        return Path.Combine(rootDirectory, item.FileName);
    }

    private static MacroLibraryItem FindItem(MacroLibraryIndex index, string id)
    {
        return index.Items.FirstOrDefault(item => item.Id == id)
            ?? throw new KeyNotFoundException($"Macro '{id}' was not found.");
    }

    private static MacroLibraryGroup FindGroup(MacroLibraryIndex index, string id)
    {
        var normalized = NormalizeGroupId(id);
        return index.Groups.FirstOrDefault(group => string.Equals(group.Id, normalized, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Macro group '{id}' was not found.");
    }

    private static int GetMoveInsertIndex(MacroLibraryIndex index, string groupId, string folder, string? beforeMacroId)
    {
        if (!string.IsNullOrWhiteSpace(beforeMacroId))
        {
            var beforeIndex = index.Items.FindIndex(item =>
                string.Equals(item.Id, beforeMacroId, StringComparison.Ordinal)
                && string.Equals(item.GroupId, groupId, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.Folder, folder, StringComparison.Ordinal));
            if (beforeIndex >= 0)
            {
                return beforeIndex;
            }
        }

        var lastInFolderIndex = index.Items.FindLastIndex(item =>
            string.Equals(item.GroupId, groupId, StringComparison.OrdinalIgnoreCase)
            && string.Equals(item.Folder, folder, StringComparison.Ordinal));
        return lastInFolderIndex >= 0 ? lastInFolderIndex + 1 : index.Items.Count;
    }

    private static string NormalizeName(string? name)
    {
        return string.IsNullOrWhiteSpace(name) ? "Macro" : name.Trim();
    }

    private static string NormalizeFolder(string? folder)
    {
        return string.IsNullOrWhiteSpace(folder) ? string.Empty : folder.Trim();
    }

    private static string NormalizeProcessFilter(string? processFilter)
    {
        return string.IsNullOrWhiteSpace(processFilter) ? string.Empty : processFilter.Trim();
    }

    private static string NormalizeGroupId(string? groupId)
    {
        return string.IsNullOrWhiteSpace(groupId) ? GlobalGroupId : groupId.Trim();
    }

    private static IEnumerable<string> ExpandReferenceKeys(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            yield break;
        }

        var trimmed = value.Trim();
        yield return trimmed;
        if (!Guid.TryParse(trimmed, out var guid))
        {
            yield break;
        }

        yield return guid.ToString("D");
        yield return guid.ToString("N");
    }

    private static IReadOnlyList<string> NormalizeAliases(IReadOnlyList<string>? aliases)
    {
        if (aliases is null || aliases.Count == 0)
        {
            return [];
        }

        return aliases
            .Select(alias => alias.Trim())
            .Where(alias => !string.IsNullOrWhiteSpace(alias))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static bool EnsureGlobalGroup(MacroLibraryIndex index)
    {
        var existingIndex = index.Groups.FindIndex(group => string.Equals(group.Id, GlobalGroupId, StringComparison.OrdinalIgnoreCase));
        if (existingIndex >= 0)
        {
            var existing = index.Groups[existingIndex];
            var normalized = existing with
            {
                Id = GlobalGroupId,
                Name = string.IsNullOrWhiteSpace(existing.Name) ? GlobalGroupName : existing.Name,
                ProcessFilter = string.Empty,
                IsGlobal = true
            };
            if (Equals(existing, normalized))
            {
                return false;
            }

            index.Groups[existingIndex] = normalized;
            return true;
        }

        index.Groups.Insert(0, new MacroLibraryGroup(GlobalGroupId, GlobalGroupName, string.Empty, true));
        return true;
    }

    private static void EnsureMacroIsEditable(MacroLibraryItem item)
    {
        if (item.IsLocked)
        {
            throw new InvalidOperationException($"Macro '{item.Name}' is locked. Unlock it before making changes.");
        }
    }

    private static void EnsureGroupExists(MacroLibraryIndex index, string groupId)
    {
        EnsureGlobalGroup(index);
        if (index.Groups.Any(group => string.Equals(group.Id, groupId, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        throw new KeyNotFoundException($"Macro group '{groupId}' was not found.");
    }

    private static bool EnsureGroupFolder(MacroLibraryIndex index, string groupId, string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return false;
        }

        var normalizedGroupId = NormalizeGroupId(groupId);
        if (!index.GroupFolders.Any(candidate =>
            string.Equals(candidate.GroupId, normalizedGroupId, StringComparison.OrdinalIgnoreCase)
            && string.Equals(candidate.Name, folder, StringComparison.Ordinal)))
        {
            index.GroupFolders.Add(new MacroLibraryFolder(normalizedGroupId, folder));
            index.GroupFolders.Sort((left, right) =>
            {
                var groupCompare = string.Compare(left.GroupId, right.GroupId, StringComparison.OrdinalIgnoreCase);
                return groupCompare != 0
                    ? groupCompare
                    : string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
            });
            return true;
        }

        return false;
    }

    private static bool SyncLegacyFolders(MacroLibraryIndex index)
    {
        var folders = index.GroupFolders
            .Select(folder => folder.Name)
            .Concat(index.Items.Select(item => item.Folder))
            .Where(folder => !string.IsNullOrWhiteSpace(folder))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(folder => folder, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (index.Folders.SequenceEqual(folders, StringComparer.Ordinal))
        {
            return false;
        }

        index.Folders.Clear();
        index.Folders.AddRange(folders);
        return true;
    }

    private static bool PruneDuplicateItems(MacroLibraryIndex index)
    {
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var deduped = new List<MacroLibraryItem>(index.Items.Count);
        var changed = false;

        foreach (var item in index.Items)
        {
            if (string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.FileName))
            {
                changed = true;
                continue;
            }

            if (!seenIds.Add(item.Id) || !seenFileNames.Add(item.FileName))
            {
                changed = true;
                continue;
            }

            deduped.Add(item);
        }

        if (!changed)
        {
            return false;
        }

        index.Items.Clear();
        index.Items.AddRange(deduped);
        return true;
    }

    private static string CreateFileName(string name, string id)
    {
        var safeName = string.Join(
            "_",
            NormalizeName(name).Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (string.IsNullOrWhiteSpace(safeName))
        {
            safeName = "macro";
        }

        return $"{safeName}-{id}.mcrx";
    }

    private sealed class MacroLibraryIndex
    {
        public List<MacroLibraryItem> Items { get; set; } = [];

        public List<string> Folders { get; set; } = [];

        public List<MacroLibraryGroup> Groups { get; set; } = [];

        public List<MacroLibraryFolder> GroupFolders { get; set; } = [];

        public string? SelectedMacroId { get; set; }

        internal string? SourceText { get; set; }

        internal (bool Set, string? Id) PendingLocalSelection { get; set; }
    }
}
