using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using HarmonyLib;
using NpcDefinition = CustomContentDefinition_NPC;

namespace AlternativeOutfits;

internal sealed class OutfitDescriptions
{
    internal const int PlayerLimit = 400, PublicLimit = 400, PrivateLimit = 600;
    // The input component still applies the native character filter in both modes.
    internal static readonly bool Advisory = Harmony.HasAnyPatches("renegadex.silverpine.charactertextlimits");
    private const int MaxBytes = 1024 * 1024;
    internal readonly string Physical, Public, Private;

    private OutfitDescriptions(string physical, string visible, string personal)
    {
        Physical = physical;
        Public = visible;
        Private = personal;
    }

    internal static OutfitDescriptions? Create(string physical, string visible, string personal)
    {
        var result = new OutfitDescriptions(physical.Trim(), visible.Trim(), personal.Trim());
        if (result.Physical == "" && result.Public == "" && result.Private == "") return null;
        result.Validate();
        return result;
    }

    internal void Validate(bool importing = false)
    {
        // An existing NPC can inherit both descriptions. Once one is overridden
        // the native editor requires a complete, independently valid pair.
        if (Public != "" || Private != "")
        {
            if (Public == "") throw new InvalidDataException("Enter the public NPC description or clear both NPC fields.");
            if (Private == "") throw new InvalidDataException("Enter the private NPC description or clear both NPC fields.");
            if (!Public.ContainsAll("%NAME%", "%SEX%", "%SPECIES%"))
                throw new InvalidDataException("The public NPC description must include %NAME%, %SEX% and %SPECIES%.");
            if (!Private.ContainsAll("%NAME%", "%SEX%", "%SPECIES%"))
                throw new InvalidDataException("The private NPC description must include %NAME%, %SEX% and %SPECIES%.");
        }

        Check(Physical, "Player", PlayerLimit);
        Check(Public, "Public NPC", PublicLimit);
        Check(Private, "Private NPC", PrivateLimit);

        void Check(string text, string label, int limit)
        {
            // Never silently cut an existing extended description on import.
            if (!importing && !Advisory && text.Length > limit)
                throw new InvalidDataException($"{label} description exceeds {limit} characters.");
            if (text.Length > MaxBytes || Regex.IsMatch(text, "[^a-zA-Z0-9.,!?%() _'\"-]"))
                throw new InvalidDataException($"Invalid {label} description. Use the character editor's supported text.");
        }
    }

    internal void Write(BinaryWriter writer)
    {
        writer.Write(Physical);
        writer.Write(Public);
        writer.Write(Private);
    }

    internal static OutfitDescriptions Read(BinaryReader reader)
    {
        var text = new OutfitDescriptions(Wardrobes.ReadText(reader, MaxBytes),
            Wardrobes.ReadText(reader, MaxBytes), Wardrobes.ReadText(reader, MaxBytes));
        text.Validate(importing: true);
        return text;
    }

    // Match MainMenuUI.SetPlayerProperties. Player characters have neither
    // an NPC species field nor separate public and private perspectives.
    internal string? ForPlayer(Player player)
    {
        if (Physical.Length == 0) return null;
        var pronouns = player.pronouns;
        var text = Physical.Replace("%SEX%", player.sex.ToNameString());
        text = Regex.Replace(text, "(^|[.!?] )(%HE%|%HIM%|%HIS%)", match =>
        {
            var word = match.Groups[2].Value switch
            {
                "%HE%" => pronouns.He(),
                "%HIM%" => pronouns.Him(),
                _ => pronouns.His()
            };
            return match.Groups[1].Value + word.ToUpperFirstLetter();
        });
        return text.Replace("%HE%", pronouns.He()).Replace("%HIM%", pronouns.Him()).Replace("%HIS%", pronouns.His());
    }
}

// Replace just the template reads, including the native override-presence tests.
// Silverpine still expands variables for the actual speaker and adds occupation,
// extra description providers, privacy filtering and personality in its own code.
[HarmonyPatch(typeof(NeuralNPC), nameof(NeuralNPC.GetFinalCharacterDescription))]
internal static class NpcDescriptionPatch
{
    private static OutfitDescriptions? Current(NpcDefinition npc)
    {
        var key = npc.customPlayerCharacterDefinitionName;
        if (!npc.enabled || string.IsNullOrEmpty(key)) return null;
        var text = OutfitRuntime.Worn(key)?.Descriptions;
        return text != null && text.Public.Length != 0 ? text : null;
    }

    private static string Visible(NpcDefinition npc) => Current(npc)?.Public ?? npc.publicCharacterDescription;
    private static string Personal(NpcDefinition npc) => Current(npc)?.Private ?? npc.privateCharacterDescription;

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var visible = AccessTools.Field(typeof(NpcDefinition), nameof(NpcDefinition.publicCharacterDescription));
        var personal = AccessTools.Field(typeof(NpcDefinition), nameof(NpcDefinition.privateCharacterDescription));
        foreach (var instruction in instructions)
        {
            if (instruction.LoadsField(visible) || instruction.LoadsField(personal))
            {
                string method = instruction.LoadsField(visible) ? nameof(Visible) : nameof(Personal);
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(NpcDescriptionPatch), method);
            }
            yield return instruction;
        }
    }
}
