using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Silverpine.ModdingTools;
using UnityEngine;
using UnityEngine.UI;
using Character = CustomContentDefinition_PlayerCharacter;

namespace AlternativeOutfits;

[BepInPlugin(Id, "Alternative Outfits", "1.4.0")]
[BepInDependency(Silverpine.ModdingTools.Plugin.PluginGuid, "1.9.3")]
public sealed class Plugin : BaseUnityPlugin
{
    public const string Id = "Saelac.Silverpine.AlternativeOutfits";
    internal static ManualLogSource Log = null!;

    private void Awake()
    {
        Log = Logger;
        new Harmony(Id).PatchAll(typeof(Plugin).Assembly);
        ModdingToolsMenu.RegisterSession(Id + ".main", "Alternative Outfits",
            (_, session) => SelectionWindow.Open(session, false), 325);
        InventoryModTools.RegisterSession(Id + ".game", "Alternative Outfits",
            (_, session) => SelectionWindow.Open(session, true), 325);
        Logger.LogInfo("Alternative Outfits registered for character editing, main menu and gameplay.");
        // Silverpine destroys BepInEx hosts during bootstrap. Hooks live for the
        // process and the scene owns the UI and weather watcher.
    }

    internal static void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex) { Log.LogError(ex); }
    }
}

[HarmonyPatch]
internal static class Hooks
{
    [HarmonyPostfix, HarmonyPatch(typeof(MainMenuUI), "Awake")]
    private static void BuildMenu(MainMenuUI __instance, Button ___createCustomButton)
    {
        UI.Template = ___createCustomButton;
        __instance.gameObject.AddComponent<CharacterPreview>();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CustomPlayerCharacterDefinitionEditorUI), "SetForEdit")]
    private static void Edit(CustomPlayerCharacterDefinitionEditorUI __instance, Character __0, bool __runOriginal)
    {
        if (__runOriginal && __instance.gameObject.activeSelf)
            Plugin.Guard(() => EditorDropdown.Attach(__instance, __0));
    }

    [HarmonyPrefix, HarmonyPatch(typeof(CustomPlayerCharacterDefinitionEditorUI), "Close")]
    private static void CloseEditor(CustomPlayerCharacterDefinitionEditorUI __instance) =>
        __instance.GetComponent<EditorDropdown>()?.Clear();

    [HarmonyPostfix, HarmonyPatch(typeof(WorldInfoManager), "Awake")]
    private static void Watch(WorldInfoManager __instance) => __instance.gameObject.AddComponent<OutfitRuntime>();

    [HarmonyPostfix, HarmonyPatch(typeof(MainMenuUI), "SetPlayerProperties")]
    private static void PlayerReady(bool ___customCharacter, string ___defaultCharacterName, bool __runOriginal)
    {
        if (__runOriginal) Plugin.Guard(() => OutfitRuntime.StartWorld(___customCharacter ? ___defaultCharacterName : null));
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CustomNPCManager), "SpawnInNPCs")]
    private static void Spawned(bool __runOriginal)
    {
        if (__runOriginal) Plugin.Guard(OutfitRuntime.NpcsReady);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Character), "PurgeLargeAssets")]
    private static void Purged(Character __instance) => OutfitRuntime.Purge(__instance.customContentName);

    // Native dialogue code copies the definition's references after claiming
    // them. Bind only the recipient, preserving the original for saves, the
    // character editor and the game's orphan collector.
    [HarmonyPostfix, HarmonyPatch(typeof(NeuralNPC), "Awake")]
    private static void AttachDialogue(NeuralNPC __instance) =>
        __instance.OnBeforeDialogBegins += () => OutfitRuntime.BindDialogue(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(NeuralNPC), nameof(NeuralNPC.GetDialogSprite))]
    private static void Portrait(NeuralNPC __instance, ref Sprite ___currentExpression)
    {
        OutfitRuntime.BindDialogue(__instance);
        if (__instance.isNude && __instance.dialogNudeSprite != null && ___currentExpression != null &&
            OutfitRuntime.HasOutfit(__instance) && !Outfit.Fits(___currentExpression, __instance.dialogNudeSprite))
            ___currentExpression = null!;
    }

    [HarmonyPrefix, HarmonyPriority(Priority.First), HarmonyPatch(typeof(Player), nameof(Player.GetDialogSprite))]
    private static void PlayerPortrait(Player __instance)
    {
        if (__instance.currentExpression != null && __instance.nudeDialogSprite != null &&
            OutfitRuntime.PlayerHasOutfit && __instance.IsNude() &&
            !Outfit.Fits(__instance.currentExpression, __instance.nudeDialogSprite))
            __instance.currentExpression = null;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(NeuralNPC), "QueryExpression")]
    private static void Expressions(NeuralNPC __instance, bool player)
    {
        if (!player) OutfitRuntime.BindDialogue(__instance);
    }
}

internal sealed class OutfitRuntime : MonoBehaviour
{
    private static readonly Dictionary<string, Outfit> active = new();
    private static readonly Dictionary<string, List<NeuralNPC>> actors = new();
    private static readonly Dictionary<NeuralNPC, string> owners = new();
    private static readonly AccessTools.FieldRef<NeuralNPC, Sprite> Dialog =
        AccessTools.FieldRefAccess<NeuralNPC, Sprite>("dialogSprite");
    private static readonly AccessTools.FieldRef<NeuralNPC, Sprite> Expression =
        AccessTools.FieldRefAccess<NeuralNPC, Sprite>("currentExpression");
    private static readonly AccessTools.FieldRef<NeuralNPC, List<Sprite>> Faces =
        AccessTools.FieldRefAccess<NeuralNPC, List<Sprite>>("expressionSprites");
    private static readonly Action<Player> RefreshClothing = AccessTools.MethodDelegate<Action<Player>>(
        AccessTools.Method(typeof(Player), "UpdateClothedSprite"));
    internal static string? PlayerKey { get; private set; }
    internal static bool PlayerHasOutfit => PlayerKey != null && active.ContainsKey(PlayerKey);
    internal static bool HasOutfit(NeuralNPC npc) => owners.TryGetValue(npc, out var key) && active.ContainsKey(key);
    internal static bool InDialogue => DialogBox.Instance != null && DialogBox.Instance.isOpen;
    internal static bool InUse(string key) => actors.ContainsKey(key);
    internal static Outfit? Worn(string owner) => active.TryGetValue(owner, out var art) ? art : null;
    private static bool inWorld, spawned;
    private static string? basePlayerDescription, appliedPlayerDescription;
    private static GameObject? menuRoot;
    private static int npcCount;
    private static Season season;
    private static WeatherName weather;
    private static int revision;

    internal static void StartWorld(string? key)
    {
        ResetWorld();
        PlayerKey = key;
        menuRoot = MainMenuUI.Instance.transform.parent.gameObject;
        if (key != null) actors[key] = new();
        inWorld = true;
        // On Continue the world can deserialize after MainMenuUI. Wait for
        // the actual saved conditions before decoding the player's outfit.
        if (!SerializationManager.loadingSave) Refresh(forceNpcs: true);
    }

    internal static void NpcsReady()
    {
        if (!inWorld) return;
        actors.Clear();
        owners.Clear();
        if (PlayerKey != null) actors[PlayerKey] = new();
        npcCount = NeuralNPC.neuralNPCs.Count;
        foreach (var npc in NeuralNPC.neuralNPCs.Values)
        {
            if (npc == null || CharacterOf(npc) is not string key) continue;
            if (!actors.TryGetValue(key, out var group)) actors[key] = group = new();
            group.Add(npc);
            owners[npc] = key;
        }
        spawned = true;
        Refresh(forceNpcs: true);
        foreach (var key in active.Keys.Except(actors.Keys).ToArray())
        {
            active[key].Dispose();
            active.Remove(key);
        }
    }

    private static void ResetWorld()
    {
        basePlayerDescription = appliedPlayerDescription = null;
        foreach (var outfit in active.Values) outfit.Dispose();
        active.Clear();
        owners.Clear();
        actors.Clear();
        menuRoot = null;
        PlayerKey = null;
        inWorld = spawned = false;
    }

    private void OnDestroy() => ResetWorld();

    private void LateUpdate()
    {
        if (!inWorld || SerializationManager.loadingSave) return;
        if (menuRoot != null && menuRoot.activeSelf)
        {
            if (Player.Instance != null) ApplyPlayerText(Player.Instance, null);
            ResetWorld();
            return;
        }
        var world = WorldInfoManager.Instance;
        if (world == null || !spawned) return;
        if (npcCount != NeuralNPC.neuralNPCs.Count)
        {
            if (!InDialogue) Plugin.Guard(NpcsReady);
            return;
        }
        if (season != world.currentSeason || weather != world.currentWeatherName || revision != Wardrobes.Revision)
            Refresh();
    }

    private static string? CharacterOf(NeuralNPC npc)
    {
        bool custom = npc.IsCustomNPC();
        string name;
        if (custom)
        {
            if (!npc.TryGetComponent<CustomNPCHandler>(out var handler)) return null;
            name = handler.customContentName;
        }
        else name = npc.GetFinalName();
        if (!string.IsNullOrEmpty(name) && CustomContentDefinition_NPC.loaded.TryGetValue(name, out var def) &&
            def.enabled && (def.overrideExisting || custom) &&
            !string.IsNullOrEmpty(def.customPlayerCharacterDefinitionName) &&
            Character.loaded.ContainsKey(def.customPlayerCharacterDefinitionName))
            return def.customPlayerCharacterDefinitionName;
        return null;
    }

    internal static void Refresh(bool forceNpcs = false, string? only = null)
    {
        // The live menu and weather watcher use the same guard. An async
        // expression query may still own references to the old outfit.
        if (!inWorld || (!forceNpcs && InDialogue)) return;
        var world = WorldInfoManager.Instance;
        bool worldChanged = season != world.currentSeason || weather != world.currentWeatherName;
        bool conditionsOnly = !forceNpcs && revision == Wardrobes.Revision;
        if (conditionsOnly && !worldChanged) return;
        if (worldChanged || revision + 1 != Wardrobes.Revision) only = null;
        season = world.currentSeason;
        weather = world.currentWeatherName;
        revision = Wardrobes.Revision;
        foreach (var pair in actors)
        {
            string key = pair.Key;
            if (only != null && key != only) continue;
            var choices = Wardrobes.Get(key);
            if (conditionsOnly && (!choices.Automatic || choices.Rules.Count == 0)) continue;
            try { Apply(key, pair.Value, forceNpcs); }
            catch (Exception ex) { Plugin.Log.LogError($"Failed to update outfit for {key}. {ex}"); }
        }
    }

    private static void Apply(string key, List<NeuralNPC> group, bool forceNpcs)
    {
        if (!Character.loaded.TryGetValue(key, out var c)) return;
        var previous = Worn(key);
        string id = Wardrobes.Pick(key, season, weather);
        bool same = id == (previous?.Id ?? Choices.Base);
        if (same && (!forceNpcs || previous == null)) return;
        Outfit? look = previous;
        if (!same)
        {
            look = null;
            if (id != Choices.Base)
            {
                var candidate = new Outfit(key, id);
                candidate.Ensure(key == PlayerKey ? Parts.Dialogue : Parts.World);
                if (!candidate.Failed) look = candidate;
                else candidate.Dispose();
            }
            if (look == null) active.Remove(key);
            else active[key] = look;
        }
        var art = look ?? Outfit.Base;
        bool changed = !ReferenceEquals(look, previous);
        if (changed && key == PlayerKey)
        {
            try { ApplyPlayer(c, art); }
            catch (Exception ex) { Plugin.Log.LogError($"Failed to update player art for {key}. {ex}"); }
        }
        foreach (var npc in group)
        {
            try
            {
                if (npc == null || !npc.TryGetComponent(out EntityMover mover)) continue;
                SetMovement(c, art, mover);
                mover.nonDirectionalSprite = art.Image(Slot.Idle, c, npc.sex);
                mover.HandleDirectionalSprite(mover.currentVisualDirection);
                if (Dialog(npc) != null) SetDialogue(npc, c, art);
                else PlacePortrait(npc, c, art);
            }
            catch (Exception ex) { Plugin.Log.LogError($"Failed to update NPC art for {key}. {ex}"); }
        }
        if (changed) previous?.Dispose();
    }

    private static void SetMovement(Character c, Outfit outfit, EntityMover mover)
    {
        mover.downSprite = outfit.Image(Slot.Down, c, default);
        mover.leftSprite = outfit.Image(Slot.Left, c, default);
        mover.upSprite = outfit.Image(Slot.Up, c, default);
        mover.rightSprite = outfit.Image(Slot.Right, c, default);
    }

    // Preserve the game's already expanded text. Never write back to the
    // menu/save template, or overwrite another mod's change on release.
    private static void ApplyPlayerText(Player player, string? text)
    {
        if (text != null)
        {
            if (appliedPlayerDescription == null || player.characterDescription != appliedPlayerDescription)
                basePlayerDescription = player.characterDescription;
            player.characterDescription = text;
        }
        else if (appliedPlayerDescription != null && player.characterDescription == appliedPlayerDescription)
            player.characterDescription = basePlayerDescription!;
        appliedPlayerDescription = text;
    }

    private static void ApplyPlayer(Character c, Outfit art)
    {
        var player = Player.Instance;
        ApplyPlayerText(player, art.Descriptions?.ForPlayer(player));
        player.clothedDialogSprite = art.Image(Slot.Portrait, c, player.sex);
        player.nudeDialogSprite = art.Image(Slot.Alternate, c, player.sex);
        player.expressionSprites = art.Faces(c);
        player.currentExpression = player.cacheProtectedSprite = null;
        player.dialogSpriteOffset = art.Placement(c);
        player.dialogSpriteScale = art.CustomPlacement ? art.Scale : c.assets.dialogSpriteScale;
        player.smallSprite = art.Image(Slot.Idle, c, player.sex);
        player.nudeSmallSprite = art.Image(Slot.Unclothed, c, player.sex);
        SetMovement(c, art, player.entityMover);
        RefreshClothing(player);
    }

    internal static void BindDialogue(NeuralNPC npc)
    {
        if (active.Count == 0 || !owners.TryGetValue(npc, out var key) ||
            !active.TryGetValue(key, out var art) || Dialog(npc) == null ||
            !Character.loaded.TryGetValue(key, out var c)) return;
        // A fresh native claim always assigns the base expression list.
        if (!ReferenceEquals(Faces(npc), c.assets.expressionSprites)) return;
        try { SetDialogue(npc, c, art); }
        catch (Exception ex) { Plugin.Log.LogError($"Failed to bind dialogue art for {key}. {ex}"); }
    }

    private static void PlacePortrait(NeuralNPC npc, Character c, Outfit art)
    {
        Vector2 offset = art.Placement(c);
        npc.dialogSpriteOffset = new Vector2(177 - offset.x, offset.y);
        npc.dialogSpriteScale = art.CustomPlacement ? art.Scale : c.assets.dialogSpriteScale;
    }

    private static void SetDialogue(NeuralNPC npc, Character c, Outfit art)
    {
        if (art != Outfit.Base) art.Ensure(Parts.Dialogue);
        PlacePortrait(npc, c, art);
        Dialog(npc) = art.Image(Slot.Portrait, c, npc.sex)!;
        npc.dialogNudeSprite = art.Image(Slot.Alternate, c, npc.sex);
        Faces(npc) = art.Faces(c);
        Expression(npc) = null!;
        npc.cacheProtectedSprite = null;
    }

    internal static void Purge(string key)
    {
        if (active.TryGetValue(key, out var outfit)) outfit.ReleaseLarge();
    }
}
