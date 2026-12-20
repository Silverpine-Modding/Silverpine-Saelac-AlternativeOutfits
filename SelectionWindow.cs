using System;
using System.Collections.Generic;
using System.Linq;
using Silverpine.ModdingTools;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Character = CustomContentDefinition_PlayerCharacter;

namespace AlternativeOutfits;

internal sealed class SelectionWindow : ModToolBehaviour
{
    private const float Width = 1230, Height = 800;
    private readonly List<string> roster = new(), filtered = new();
    private ChoiceRows rows = null!;
    private readonly Dictionary<string, Button> rules = new();
    private List<Outfit> outfits = new();
    private string owner = "";
    private bool live;
    private Outfit? shown;
    private Season season;
    private WeatherName weather;
    private Vector2 lastSize;
    private TextMeshProUGUI heading = null!, status = null!, count = null!, current = null!;
    private Button normal = null!, automatic = null!;
    private Image icon = null!;
    private TMP_InputField search = null!;
    private GameObject root = null!;

    internal static void Open(ModToolSession session, bool live)
    {
        var overlay = ModUi.CreateOverlayCanvas("Alternative Outfits");
        try
        {
            var shield = UI.Box(overlay.transform, "Backdrop", 0, 0, 0, 0, new Color(0, 0, 0, 0.76f));
            UI.Fill(shield);
            var panel = UI.Center(UI.Box(shield, "Outfit selections", 0, 0, Width, Height, UI.Background));
            var window = panel.gameObject.AddComponent<SelectionWindow>();
            window.root = overlay;
            window.live = live;
            window.AttachSession(session);
            window.Build();
            session.EscapeHandler = () =>
            {
                var importer = panel.Find("Import browser");
                if (importer != null) { UI.Dismiss(importer); return true; }
                var popup = panel.Find("Dismiss outfit dropdown");
                if (popup == null) return false;
                UI.Dismiss(popup);
                return true;
            };
        }
        catch { Destroy(overlay); throw; }
    }

    private void LateUpdate()
    {
        if (live && owner.Length != 0)
        {
            var world = WorldInfoManager.Instance;
            if (world != null && (season != world.currentSeason || weather != world.currentWeatherName ||
                shown != OutfitRuntime.Worn(owner))) Refresh();
        }
        var area = ((RectTransform)root.transform).rect.size;
        if (lastSize == area) return;
        lastSize = area;
        float scale = Mathf.Clamp01(Mathf.Min((area.x - 20) / Width, (area.y - 20) / Height));
        transform.localScale = new Vector3(scale, scale, 1);
    }

    private void Build()
    {
        UI.Label(transform, "Alternative Outfits", 25, 12, 680, 52, 34, true, true);
        UI.Button(transform, "Import outfit", 785, 17, 235, 44, () => ImportWindow.Open(transform, Imported));
        UI.Button(transform, "Close", 1034, 17, 172, 44, () =>
        {
            ReleaseSession();
            UI.Dismiss(root.transform);
        });
        search = UI.Input(transform, "Find a character...", 24, 82, 332, 44);
        count = UI.Label(transform, "", 24, 735, 332, 40, 19);
        var viewport = UI.Box(transform, "Characters", 24, 138, 332, 590, UI.Well);
        viewport.gameObject.AddComponent<RectMask2D>();
        var content = UI.Rect(viewport, "Roster", 0, 0, 332, 1);
        var scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 52;
        UI.Scrollbar(scroll, 316, 4, 582);
        string? player = live ? OutfitRuntime.PlayerKey : null;
        roster.AddRange(Character.loaded.Keys.OrderByDescending(n => n == player).ThenBy(n => n, StringComparer.OrdinalIgnoreCase));
        filtered.AddRange(roster);
        rows = new ChoiceRows(scroll, filtered, i => Select(filtered[i]), 48, 4, 308);
        search.onValueChanged.AddListener(Filter);
        count.text = $"{filtered.Count} of {roster.Count} characters";

        UI.Box(transform, "Selection", 380, 82, 826, 142, UI.Well);
        icon = UI.Preview(transform, 392, 94, 118, 118);
        heading = UI.Label(transform, "", 530, 92, 660, 40, 28, true, true);
        current = UI.Label(transform, "", 530, 134, 660, 38, 22, false, true);
        UI.Label(transform, "Applies to the player and NPCs sharing this character.", 530, 172, 660, 38, 19, false, true);

        UI.Label(transform, "Default outfit", 385, 242, 179, 48, 22, true, true);
        normal = UI.Drop(transform, "Base", 567, 242, 344, 48, () => Options(false), i => Assign(null, i));
        automatic = UI.Button(transform, "Automatic", 932, 242, 274, 48, () => Change(c => c.Automatic = !c.Automatic));
        UI.Label(transform, "Season", 385, 312, 380, 40, 25, true, true);
        UI.Label(transform, "Weather", 801, 312, 380, 40, 25, true, true);
        int row = 0;
        foreach (Season season in Enum.GetValues(typeof(Season))) AddRule(season.ToString(), 385, row++);
        row = 0;
        foreach (WeatherName weather in Enum.GetValues(typeof(WeatherName)))
            if (weather != WeatherName.None) AddRule(weather.ToString(), 801, row++);
        var help = UI.Label(transform, "Weather takes priority over season. Inherit uses the next matching rule, then the default. Base always uses original art.",
            385, 568, 385, 124, 19, false, true);
        help.enableWordWrapping = true;
        status = UI.Label(transform, "", 380, 714, 826, 68, 19, true, true);
        status.enableWordWrapping = true;
        if (roster.Count > 0) Select(roster[0]);
        else
        {
            heading.text = "No character SILCs loaded";
            status.text = "Create and save a custom player character first.";
            normal.interactable = automatic.interactable = false;
            foreach (var button in rules.Values) button.interactable = false;
        }
    }

    private void AddRule(string key, int x, int row)
    {
        int y = 355 + 50 * row;
        UI.Label(transform, key, x, y, 146, 44, 20, false, true);
        rules[key] = UI.Drop(transform, "Inherit", x + 147, y, 254, 44, () => Options(true), i => Assign(key, i));
    }

    private void Imported(Outfit item)
    {
        search.text = "";
        Select(item.customContentName);
        rows.Reveal(filtered.IndexOf(item.customContentName));
        if (live) OutfitRuntime.Refresh(only: item.customContentName);
        if (owner != item.customContentName) return;
        Refresh();
        status.text = $"Imported {item.Name} for {owner}. Your default and rules are unchanged.";
    }

    private void Filter(string search)
    {
        search = search.Trim();
        filtered.Clear();
        foreach (string name in roster)
            if (name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0) filtered.Add(name);
        rows.Reset();
        count.text = $"{filtered.Count} of {roster.Count} characters";
    }

    private void Select(string key)
    {
        // Do not redirect the previous character's controls to a new owner
        // until loading the new list succeeds.
        try { outfits = Wardrobes.List(key); }
        catch (Exception ex)
        {
            if (owner.Length == 0)
            {
                normal.interactable = automatic.interactable = false;
                foreach (var button in rules.Values) button.interactable = false;
            }
            status.text = ex.Message;
            return;
        }
        owner = key;
        rows.Highlight(owner);
        heading.text = owner;
        Refresh();
    }

    private List<string> Options(bool withInherit)
    {
        var result = new List<string>();
        if (withInherit) result.Add("Inherit");
        result.Add("Base");
        result.AddRange(outfits.Select(o => o.Name));
        return result;
    }

    private void Assign(string? key, int index) => Change(c =>
    {
        if (key != null)
        {
            if (index == 0) { c.Rules.Remove(key); return; }
            index--;
        }
        var id = index == 0 ? Choices.Base : outfits[index - 1].Id;
        if (key == null) c.Default = id;
        else c.Rules[key] = id;
    });

    private void Change(Action<Choices> edit)
    {
        try
        {
            Wardrobes.Change(owner, edit);
            if (live) OutfitRuntime.Refresh(only: owner);
            Refresh();
            if (live && OutfitRuntime.InDialogue)
                status.text = "Saved. Outfit changes will take effect when the dialogue closes.";
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError(ex);
            status.text = ex.Message;
        }
    }

    private string Display(string id) => id == Choices.Base ? "Base" : outfits.Find(o => o.Id == id)?.Name ?? "Unavailable";

    private void Refresh()
    {
        var choices = Wardrobes.Get(owner);
        var c = Character.loaded[owner];
        shown = live ? OutfitRuntime.Worn(owner) : null;
        var small = shown?.Images[(int)Slot.Idle];
        if (small == null) small = shown?.Images[(int)Slot.Down];
        if (small == null) small = c.assets.smallSprite != null ? c.assets.smallSprite : c.assets.downSprite;
        UI.Show(icon, small);
        if (live)
        {
            var world = WorldInfoManager.Instance;
            season = world.currentSeason;
            weather = world.currentWeatherName;
            var outfit = OutfitRuntime.InUse(owner) ? "Wearing " + Display(shown?.Id ?? Choices.Base)
                : "Selected " + Display(Wardrobes.Pick(owner, season, weather));
            current.text = $"{season}   /   {weather}   /   {outfit}";
        }
        else current.text = "Default   /   " + Display(choices.Default);
        UI.Caption(normal).text = Display(choices.Default);
        UI.Caption(automatic).text = choices.Automatic ? "Automatic on" : "Automatic off";
        foreach (var pair in rules)
        {
            UI.Caption(pair.Value).text = choices.Rules.TryGetValue(pair.Key, out var value) ? Display(value) : "Inherit";
            pair.Value.interactable = choices.Automatic && (outfits.Count != 0 || choices.Rules.ContainsKey(pair.Key));
        }
        normal.interactable = outfits.Count != 0 || choices.Default != Choices.Base;
        automatic.interactable = normal.interactable || choices.Rules.Count != 0;
        status.text = outfits.Count == 0
            ? "No outfits yet. In character creation, edit this character and choose Alternative Outfits, then Create New."
            : "Changes save immediately for this character across all games. Turn Automatic off to wear the default in any weather.";
    }
}
