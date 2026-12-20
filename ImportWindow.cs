using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlternativeOutfits;

// Use the tool's own canvas so the same picker works over both the title
// screen and paused inventory, without taking over the game's file picker.
internal sealed class ImportWindow : MonoBehaviour
{
    private static string? lastFolder;
    private readonly List<string> labels = new();
    private FileSystemInfo[] entries = Array.Empty<FileSystemInfo>();
    private string folder = "";
    private string? source;
    private Outfit? selected;
    private ChoiceRows rows = null!;
    private TMP_InputField path = null!;
    private Button confirm = null!, up = null!;
    private TextMeshProUGUI status = null!, summary = null!;
    private Action<Outfit> imported = null!;

    internal static void Open(Transform parent, Action<Outfit> imported)
    {
        var panel = UI.Box(parent, "Import browser", 0, 0, 0, 0, UI.Background);
        UI.Fill(panel);
        try
        {
            var browser = panel.gameObject.AddComponent<ImportWindow>();
            browser.imported = imported;
            browser.Build();
        }
        catch { UI.Dismiss(panel); throw; }
    }

    private void Build()
    {
        UI.Label(transform, "Import outfit", 24, 12, 500, 52, 34, true, true);
        UI.Button(transform, "Cancel", 1034, 17, 172, 44, () => UI.Dismiss(transform));
        path = UI.Input(transform, "Paste an outfit SILC or folder path", 24, 81, 1046, 48);
        path.characterLimit = 0;
        path.textComponent.fontSizeMax = 20;
        path.textComponent.fontSizeMin = 14;
        path.textComponent.enableAutoSizing = true;
        UI.Button(transform, "Go", 1082, 81, 124, 48, () => Browse(path.text));
        up = UI.Button(transform, "Up", 24, 145, 105, 44, () => Browse(Path.GetDirectoryName(folder)));
        UI.Button(transform, "Imports", 141, 145, 161, 44, () => Browse(Wardrobes.Inbox));
        UI.Button(transform, "Downloads", 314, 145, 179, 44, () =>
            Browse(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")));
        UI.Button(transform, "Game folder", 505, 145, 190, 44, () => Browse(BepInEx.Paths.GameRootPath));
        summary = UI.Label(transform, "", 707, 145, 499, 44, 19);
        summary.alignment = TextAlignmentOptions.MidlineRight;

        var viewport = UI.Box(transform, "Files", 24, 205, 1182, 438, UI.Well);
        viewport.gameObject.AddComponent<RectMask2D>();
        var scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = UI.Rect(viewport, "Entries", 0, 0, 1182, 1);
        scroll.horizontal = false;
        scroll.scrollSensitivity = 48;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        UI.Scrollbar(scroll, 1166, 4, 430);
        rows = new ChoiceRows(scroll, labels, i => Browse(entries[i].FullName), 48, 4, 1158, leftAlign: true);
        status = UI.Label(transform, "", 24, 652, 927, 76, 22, true, true);
        status.enableWordWrapping = true;
        UI.Label(transform, "The file identifies its character. Importing keeps your existing outfits, default and rules.",
            24, 728, 925, 48, 19, false, true);
        confirm = UI.Button(transform, "Import", 968, 677, 238, 64, Import);
        path.onValueChanged.AddListener(_ => Clear("Choose Go to open the entered path."));
        path.onSubmit.AddListener(Browse);
        Browse(Directory.Exists(lastFolder) ? lastFolder! : Wardrobes.Inbox);
    }

    private void Clear(string message)
    {
        source = null;
        selected = null;
        confirm.interactable = false;
        rows.Highlight("");
        status.text = message;
    }

    private void Browse(string input)
    {
        Clear("");
        try
        {
            string value = input.Trim().Trim('"');
            if (value.Length == 0) throw new InvalidDataException("Enter a folder or outfit SILC path.");
            string full = Path.GetFullPath(Path.Combine(folder, value));
            if (full == Path.GetFullPath(Wardrobes.Inbox)) Directory.CreateDirectory(full);
            if (File.Exists(full))
            {
                path.SetTextWithoutNotify(full);
                selected = Wardrobes.Inspect(full);
                source = full;
                if (string.Equals(Path.GetDirectoryName(full), folder, StringComparison.OrdinalIgnoreCase))
                    rows.Highlight(Path.GetFileName(full));
                status.text = $"Outfit   /   {selected.Name}\nCharacter   /   {selected.customContentName}";
                confirm.interactable = true;
                return;
            }

            var directory = new DirectoryInfo(full);
            var files = directory.EnumerateFiles().Where(f => f.Extension.Equals(".silc", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            entries = files.Cast<FileSystemInfo>().Concat(directory.EnumerateDirectories()
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)).ToArray();
            lastFolder = folder = directory.FullName;
            path.SetTextWithoutNotify(folder);
            up.interactable = directory.Parent != null;
            labels.Clear();
            foreach (var entry in entries) labels.Add(entry is DirectoryInfo ? "[Folder]    " + entry.Name : entry.Name);
            rows.Reset();
            summary.text = files.Length == 1 ? "1 SILC file" : $"{files.Length} SILC files";
            status.text = files.Length == 0 ? "No SILC files here. Browse to a folder or paste a file path above."
                : "Select an outfit SILC to check its character before importing.";
        }
        catch (Exception ex) { Clear(Message(ex)); }
    }

    private static string Message(Exception ex) => ex switch
    {
        EndOfStreamException => "This file is incomplete. Choose a complete outfit SILC.",
        InvalidDataException => ex.Message,
        _ => "Could not access the file or folder. " + ex.Message
    };

    private void Import()
    {
        if (selected == null || source == null) return;
        try { Wardrobes.Import(source, selected); }
        catch (Exception ex) { Clear(Message(ex)); return; }
        UI.Dismiss(transform);
        imported(selected);
    }
}
