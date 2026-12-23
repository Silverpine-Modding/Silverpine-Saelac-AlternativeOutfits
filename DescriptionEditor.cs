using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using NpcDefinition = CustomContentDefinition_NPC;

namespace AlternativeOutfits;

internal sealed class DescriptionEditor : MonoBehaviour
{
    private TMP_InputField physical = null!, visible = null!, personal = null!;
    private Button copyNpc = null!;
    private TextMeshProUGUI status = null!;
    private CanvasGroup host = null!;
    private Outfit draft = null!;
    private Action refresh = null!;

    internal static void Open(CanvasGroup host, Outfit draft, Action refresh)
    {
        var panel = UI.Center(UI.Box(host.transform.parent, "Outfit descriptions", 0, 0, 1098, 650, UI.Background));
        try
        {
            var editor = panel.gameObject.AddComponent<DescriptionEditor>();
            editor.host = host;
            editor.draft = draft;
            editor.refresh = refresh;
            editor.Build();
            host.alpha = 0;
            host.interactable = host.blocksRaycasts = false;
        }
        catch { UI.Dismiss(panel); throw; }
    }

    private void Build()
    {
        UI.Label(transform, "Character descriptions", 24, 10, 450, 44, 30, true, true);
        UI.Label(transform, OutfitDescriptions.Advisory ? "CharacterTextLimits is on. Red counts are advisory."
            : "Leave the player field or both NPC fields blank to inherit.", 477, 14, 597, 38, 18);
        var text = draft.Descriptions;
        physical = Field("Player physical description", "Use the base player description", text?.Physical,
            OutfitDescriptions.PlayerLimit, 58, 100, "Optional variables include %SEX%, %HE%, %HIM% and %HIS%.");
        visible = Field("Public NPC description", "Use each NPC's public description", text?.Public,
            OutfitDescriptions.PublicLimit, 198, 100, "Other NPCs see this description.");
        personal = Field("Private NPC description", "Use each NPC's private description", text?.Private,
            OutfitDescriptions.PrivateLimit, 338, 140, "Only the NPC's own AI sees this description.");
        status = UI.Label(transform, "", 24, 518, 1050, 58, 18, false, true);
        status.enableWordWrapping = true;
        Hint();
        UI.Button(transform, "Use base for all", 24, 581, 220, 48, () =>
        {
            physical.text = visible.text = personal.text = "";
            Hint();
        });
        copyNpc = UI.Button(transform, "Copy from NPC", 256, 581, 334, 48, CopyFromNpc);
        UI.Button(transform, "Cancel", 632, 581, 171, 48, Close);
        UI.Button(transform, "Apply to draft", 815, 581, 259, 48, Apply);
    }

    private TMP_InputField Field(string title, string hint, string? value, int limit, int y, int height, string note)
    {
        UI.Label(transform, title, 24, y, 337, 35, 21, true, true);
        UI.Label(transform, note, 365, y, 582, 35, 17, false, true);
        var counter = UI.Label(transform, "", 949, y, 125, 35, 19);
        counter.alignment = TextAlignmentOptions.MidlineRight;
        var field = UI.Input(transform, hint, 24, y + 35, 1050, height, multiline: true);
        field.name = title;
        // Set the original text before enabling limits to avoid truncating a
        // longer file simply by opening it on a different installation.
        field.SetTextWithoutNotify(value ?? "");
        var constraint = field.gameObject.AddComponent<InputFieldConstraint>();
        constraint.constraintType = InputFieldConstraint.ConstraintType.CharacterDescription;
        constraint.characterLimit = OutfitDescriptions.Advisory ? 0 : limit;
        void Count(string s)
        {
            counter.text = $"{s.Length}/{limit}";
            counter.color = s.Length > limit ? new Color(1, .4f, .4f) : UI.Ink;
        }
        Count(field.text);
        constraint.OnValueChanged = s => { Count(s); Hint(); };
        return field;
    }

    private bool CanCopy(NpcDefinition npc) =>
        npc != null && npc.customPlayerCharacterDefinitionName == draft.customContentName &&
        !string.IsNullOrWhiteSpace(npc.publicCharacterDescription) &&
        !string.IsNullOrWhiteSpace(npc.privateCharacterDescription);

    private void CopyFromNpc()
    {
        // Read the saved templates, before the game expands variables or applies an outfit.
        var sources = NpcDefinition.loaded.Where(pair => CanCopy(pair.Value))
            .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase).ToList();
        if (sources.Count == 0)
        {
            status.color = UI.Gold;
            status.text = $"No NPC linked to {draft.customContentName} has both descriptions to copy.";
            return;
        }

        var labels = sources.Select(pair => pair.Value.enabled ? pair.Key : pair.Key + " (disabled)").ToList();
        if (sources.Count == 1) { Copy(0); return; }

        // The list opens upward across the help line. Keep the prompt beside it.
        var previous = (status.text, status.color);
        UI.Dropdown((RectTransform)transform, copyNpc, labels, Copy,
            () => (status.text, status.color) = previous);
        status.color = UI.Gold;
        status.text = "Choose an NPC.";

        void Copy(int index)
        {
            var source = sources[index];
            if (!NpcDefinition.loaded.TryGetValue(source.Key, out var npc) || npc != source.Value || !CanCopy(npc))
            {
                status.color = UI.Gold;
                status.text = "That NPC changed. Select Copy from NPC again.";
                return;
            }
            SetTemplate(visible, npc.publicCharacterDescription);
            SetTemplate(personal, npc.privateCharacterDescription);
            status.color = UI.Ink;
            status.text = $"Copied both descriptions from {labels[index]}. Every NPC wearing the saved outfit will use this text.";
        }
    }

    private static void SetTemplate(TMP_InputField field, string text)
    {
        // Loading text through the typing filter could silently trim an extended
        // template. Show the whole source and its counter, then validate on Apply.
        field.SetTextWithoutNotify(text);
        field.GetComponent<InputFieldConstraint>().OnValueChanged(field.text);
    }

    private void Hint()
    {
        status.color = UI.Ink;
        status.text = "Fill both NPC fields or leave both blank. Each needs %NAME%, %SEX% and %SPECIES%. " +
            "You can also use %PLAYER_NAME%, %HE%, %HIM% and %HIS%.";
    }

    private void Apply()
    {
        try { draft.Descriptions = OutfitDescriptions.Create(physical.text, visible.text, personal.text); }
        catch (InvalidDataException ex)
        {
            status.color = UI.Gold;
            status.text = ex.Message;
            return;
        }
        Close();
    }

    private void Close()
    {
        UI.Dismiss(transform);
        host.alpha = 1;
        host.interactable = host.blocksRaycasts = true;
        refresh();
    }
}
