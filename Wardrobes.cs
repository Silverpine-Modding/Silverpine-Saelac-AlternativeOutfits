using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;
using Character = CustomContentDefinition_PlayerCharacter;

namespace AlternativeOutfits;

internal sealed class Choices
{
    public const string Base = "base";
    public string Default = Base;
    public bool Automatic = true;
    public Dictionary<string, string> Rules = new();

    internal string Resolve(Season? season, WeatherName weather, Func<string, bool> available)
    {
        if (Automatic)
        {
            if (weather != WeatherName.None && Rules.TryGetValue(weather.ToString(), out string wet) && available(wet)) return wet;
            if (season.HasValue && Rules.TryGetValue(season.Value.ToString(), out string seasonal) && available(seasonal)) return seasonal;
        }
        return available(Default) ? Default : Base;
    }

    internal Choices Copy() => new() { Default = Default, Automatic = Automatic, Rules = new(Rules) };
}

internal static class Wardrobes
{
    private static readonly Dictionary<string, Choices> cached = new();
    private static readonly char[] InvalidChars = Path.GetInvalidFileNameChars();
    private static readonly Dictionary<string, (DateTime modified, long size, Outfit header)> headers = new();
    private static readonly Dictionary<(string owner, string id), string> paths = new();
    internal static int Revision { get; private set; }

    private static string Folder(string owner)
    {
        if (string.IsNullOrWhiteSpace(owner) || owner.IndexOfAny(InvalidChars) >= 0)
            throw new InvalidDataException("Invalid character name.");
        return Path.GetFullPath(Path.Combine(Application.persistentDataPath, "AlternativeOutfits", "PlayerCharacter_" + owner));
    }

    private static void CheckId(string id)
    {
        if (id.Length != 32 || !Guid.TryParseExact(id, "N", out _))
            throw new InvalidDataException("Invalid outfit ID.");
    }

    private static string NamedPath(Outfit outfit)
    {
        CheckId(outfit.Id);
        var safe = new string(outfit.Name.Select(c => Array.IndexOf(InvalidChars, c) >= 0 ? '_' : c).ToArray());
        safe = safe.TrimEnd(' ', '.');
        if (safe.Length == 0) safe = "Outfit";
        return Path.Combine(Folder(outfit.customContentName), $"Outfit_{safe}_{outfit.Id}.silc");
    }

    // Assignments use the embedded ID. A cold lookup (e.g. Continue before
    // opening the menus) needs only a filename search, never an image read.
    internal static string PathFor(string owner, string id)
    {
        CheckId(id);
        var key = (owner, id);
        if (paths.TryGetValue(key, out var known) && File.Exists(known)) return known;
        var folder = Folder(owner);
        if (Directory.Exists(folder))
        {
            var named = Directory.EnumerateFiles(folder, "Outfit_*_" + id + ".silc").FirstOrDefault();
            if (named != null) return paths[key] = named;
        }
        return Path.Combine(folder, "Outfit_" + id + ".silc");
    }

    internal static Choices Get(string owner)
    {
        if (cached.TryGetValue(owner, out var value)) return value;
        var choices = new Choices();
        try
        {
            var path = Path.Combine(Folder(owner), "selection.json");
            if (File.Exists(path))
            {
                var saved = JsonConvert.DeserializeObject<Choices>(File.ReadAllText(path));
                if (saved?.Rules != null && saved.Default != null) choices = saved;
            }
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"Cannot read outfit choices for {owner}. {ex.Message}"); }
        return cached[owner] = choices;
    }

    internal static string Pick(string owner, Season? season, WeatherName weather)
    {
        return Get(owner).Resolve(season, weather, id => id == Choices.Base ||
            (Guid.TryParseExact(id, "N", out _) && File.Exists(PathFor(owner, id))));
    }

    internal static void Change(string owner, Action<Choices> edit)
    {
        var original = Get(owner);
        var choices = original.Copy();
        edit(choices);
        if (choices.Automatic == original.Automatic && choices.Default == original.Default &&
            choices.Rules.Count == original.Rules.Count &&
            choices.Rules.All(kv => original.Rules.TryGetValue(kv.Key, out var value) && kv.Value == value)) return;
        Atomic(Path.Combine(Folder(owner), "selection.json"), stream =>
        {
            using var writer = new StreamWriter(stream);
            writer.Write(JsonConvert.SerializeObject(choices, Formatting.Indented));
        });
        cached[owner] = choices;
        Revision++;
    }

    internal static List<Outfit> List(string owner)
    {
        var result = new List<Outfit>();
        var folder = Folder(owner);
        if (!Directory.Exists(folder)) return result;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Snapshot the names before moving legacy files. Prefer an existing
        // named file if a user copied a second copy of the same ID here.
        foreach (var file in new DirectoryInfo(folder).GetFiles("Outfit_*.silc").OrderByDescending(f => f.Name.Length))
        {
            string path = file.FullName;
            try
            {
                var stem = Path.GetFileNameWithoutExtension(file.Name);
                var id = stem.Substring(stem.LastIndexOf('_') + 1);
                CheckId(id);
                if (seen.Contains(id)) continue;
                if (!headers.TryGetValue(path, out var entry) || entry.modified != file.LastWriteTimeUtc || entry.size != file.Length)
                {
                    var header = new Outfit(owner, id);
                    using var stream = file.OpenRead();
                    ReadStream(stream, Parts.Header, header);
                    headers[path] = entry = (file.LastWriteTimeUtc, file.Length, header);
                }
                if (stem.Length == "Outfit_".Length + 32)
                {
                    var named = NamedPath(entry.header);
                    try
                    {
                        File.Move(path, named);
                        headers.Remove(path);
                        path = named;
                        headers[path] = entry;
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        Plugin.Log.LogWarning($"Kept the original outfit filename. {ex.Message}");
                    }
                }
                seen.Add(id);
                paths[(owner, id)] = path;
                result.Add(entry.header);
            }
            catch (Exception ex) { Plugin.Log.LogWarning($"Skipped {path}. {ex.Message}"); }
        }
        return result.OrderBy(o => o.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // Stream only the requested prefix of the native 1.7.3 SILC envelope.
    // Avoid Type.GetType/Activator for external files and avoid allocating
    // whole compressed archives just to list names or load walking sprites.
    internal static void Read(Outfit outfit, Parts parts)
    {
        using var file = File.OpenRead(PathFor(outfit.customContentName, outfit.Id));
        ReadStream(file, parts, outfit);
    }

    private static Outfit ReadStream(FileStream file, Parts parts, Outfit? target = null)
    {
        using var envelope = new BinaryReader(file, Encoding.UTF8, leaveOpen: true);
        if (envelope.ReadByte() != 3 || ReadText(envelope) != "version" || envelope.ReadByte() != 3)
            throw new InvalidDataException("Invalid SILC header.");
        ReadText(envelope);
        if (ReadText(envelope) != "hash" || envelope.ReadByte() != 2 || envelope.ReadInt32() != -1 ||
            ReadText(envelope) != "definition" || envelope.ReadByte() != 7 ||
            envelope.ReadInt32() != file.Length - file.Position)
            throw new InvalidDataException("Choose an Alternative Outfits SILC. This file is a different definition or is incomplete.");
        using var reader = new BinaryReader(new BrotliStream(file, CompressionMode.Decompress, leaveOpen: true));
        if (ReadText(reader) != typeof(Outfit).FullName) throw new InvalidDataException("Choose an Alternative Outfits SILC.");
        int version = reader.ReadInt32();
        if (version != 1 && version != 2) throw new InvalidDataException("Unsupported outfit version.");
        string owner = ReadText(reader), id = ReadText(reader);
        CheckId(id);
        if (target != null && (target.customContentName != owner || target.Id != id))
            throw new InvalidDataException("Outfit owner or ID does not match.");
        target ??= new Outfit(owner, id);
        target.Read(reader, parts, version);
        return target;
    }

    // BinaryWriter uses 7-bit UTF-8 byte lengths. Check the bound before
    // allocating, including for longer text saved with CharacterTextLimits.
    internal static string ReadText(BinaryReader reader, int maxBytes = 1024)
    {
        int n = 0;
        for (int shift = 0; ; shift += 7)
        {
            int b = reader.ReadByte();
            n |= (b & 127) << shift;
            if (n > maxBytes || shift > 14) throw new InvalidDataException("Invalid outfit text length.");
            if (b < 128) break;
        }
        byte[] bytes = reader.ReadBytes(n);
        if (bytes.Length != n) throw new EndOfStreamException();
        return Encoding.UTF8.GetString(bytes);
    }

    // Match SILCFile.Serialize's three VersionSafeStorage entries. Stream
    // directly to the temporary file instead of copying the PNG collection
    // into both a MemoryStream and a second full-size byte array.
    private static void Write(Stream stream, Outfit outfit)
    {
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write((byte)3);
        writer.Write("version"); writer.Write((byte)3); writer.Write(Application.version);
        writer.Write("hash"); writer.Write((byte)2); writer.Write(-1);
        writer.Write("definition"); writer.Write((byte)7);
        long sizeAt = stream.Position;
        writer.Write(0);
        using (var brotli = new BrotliStream(stream, System.IO.Compression.CompressionLevel.NoCompression, leaveOpen: true))
        using (var body = new BinaryWriter(brotli))
            TypeSerializationUtility.SerializeWithType(outfit, body);
        int length = checked((int)(stream.Position - sizeAt - sizeof(int)));
        stream.Position = sizeAt;
        writer.Write(length);
    }

    internal static void Save(Character character, Outfit outfit)
    {
        if (character.customContentName != outfit.customContentName)
            throw new InvalidDataException("This outfit belongs to a different character.");
        outfit.Validate(character);
        string owner = outfit.customContentName;
        var existing = List(owner);
        if (existing.Any(o => o.Id != outfit.Id && o.Name.Equals(outfit.Name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("An outfit with that name already exists.");
        string path = NamedPath(outfit);
        string? previous = existing.Any(o => o.Id == outfit.Id) ? PathFor(owner, outfit.Id) : null;
        Atomic(path, stream => Write(stream, outfit), replace: previous == path, renameFrom: previous == path ? null : previous);
        if (previous != null) headers.Remove(previous);
        headers.Remove(path);
        paths[(owner, outfit.Id)] = path;
        Revision++;
    }

    internal static string Inbox => Path.Combine(Application.persistentDataPath, "AlternativeOutfits", "Imports");

    // Never trust the name of a downloaded file or the currently highlighted
    // roster row. Only a loaded player-character SILC can supply a destination.
    private static void CheckDestination(Outfit outfit)
    {
        string owner = outfit.customContentName;
        if (!Character.loaded.TryGetValue(owner, out var character) || character.customContentName != owner)
            throw new InvalidDataException($"Install the player character “{owner}” first, then try again.");
        var installed = List(owner);
        if (installed.Any(o => o.Id == outfit.Id) || File.Exists(PathFor(owner, outfit.Id)))
            throw new InvalidDataException($"This outfit is already installed for {owner}. No files were replaced.");
        if (installed.Any(o => o.Name.Equals(outfit.Name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException($"{owner} already has an outfit named “{outfit.Name}”. Rename it before importing.");
    }

    internal static Outfit Inspect(string source)
    {
        if (!Path.GetExtension(source).Equals(".silc", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose an outfit SILC file.");
        using var stream = File.OpenRead(source);
        var header = ReadStream(stream, Parts.Header);
        CheckDestination(header);
        return header;
    }

    internal static void Import(string source, Outfit expected)
    {
        // Validate and copy from the same read-only handle. Recheck identity
        // in case the selected file changed after the user saw the preview.
        using var stream = File.OpenRead(source);
        var outfit = ReadStream(stream, Parts.Import);
        if (outfit.customContentName != expected.customContentName || outfit.Id != expected.Id || outfit.Name != expected.Name)
            throw new InvalidDataException("The file changed. Select it again to confirm its destination.");
        CheckDestination(outfit);
        string path = NamedPath(outfit);
        stream.Position = 0;
        Atomic(path, output => stream.CopyTo(output), replace: false);
        headers.Remove(path);
        paths[(outfit.customContentName, outfit.Id)] = path;
        Revision++;
    }

    internal static void Delete(Outfit outfit)
    {
        var owner = outfit.customContentName;
        string path = PathFor(owner, outfit.Id);
        string pending = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + ".tmp");
        // A locked file must not lose its assignments. Likewise, restore
        // the file if its updated selection could not be committed.
        File.Move(path, pending);
        try
        {
            Change(owner, choices =>
            {
                if (choices.Default == outfit.Id) choices.Default = Choices.Base;
                foreach (var key in choices.Rules.Where(kv => kv.Value == outfit.Id).Select(kv => kv.Key).ToArray())
                    choices.Rules.Remove(key);
            });
        }
        catch { File.Move(pending, path); throw; }
        headers.Remove(path);
        paths.Remove((owner, outfit.Id));
        Revision++;
        RemoveStaged(pending);
    }

    private static void RemoveStaged(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) { Plugin.Log.LogWarning($"Could not remove {path}. {ex.Message}"); }
    }

    private static void Atomic(string path, Action<Stream> write, bool replace = true, string? renameFrom = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var temp = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = File.Open(temp, FileMode.CreateNew, FileAccess.Write)) write(stream);
            if (renameFrom != null)
            {
                // The completed write can be committed even for case-only
                // changes on Windows. Restore the prior name if it fails.
                var backup = temp + ".previous";
                File.Move(renameFrom, backup);
                try { File.Move(temp, path); }
                catch { File.Move(backup, renameFrom); throw; }
                RemoveStaged(backup);
            }
            else if (replace && File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
