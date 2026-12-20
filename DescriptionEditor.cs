using System;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlternativeOutfits;

internal sealed class DescriptionEditor : MonoBehaviour
{
    private TMP_InputField physical = null!, visible = null!, personal = null!;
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
