using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AlternativeOutfits;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using NpcDefinition = CustomContentDefinition_NPC;

public sealed partial class RuntimeChecks
{
    private static async Task CheckNpcCopy(DescriptionEditor panel, Outfit draft)
    {
        var player = Field<TMP_InputField>(panel, "physical");
        var visible = Field<TMP_InputField>(panel, "visible");
        var personal = Field<TMP_InputField>(panel, "personal");
        var status = Field<TextMeshProUGUI>(panel, "status");
        var copy = panel.GetComponentsInChildren<Button>().Single(b => b.name == "Copy from NPC");
        CheckHit(copy);
        Transform Popup() => panel.transform.Find("Dismiss outfit dropdown");
        bool Matches(string a, string b) => visible.text == a && personal.text == b &&
            player.text == PlayerText && draft.Descriptions == null;
        bool Counted(string value, int limit) => panel.GetComponentsInChildren<TextMeshProUGUI>()
            .Any(t => t.text == $"{value.Length}/{limit}" && (t.color.g < .5f) == (value.Length > limit));

        int before = decodes;
        var loaded = NpcDefinition.loaded;
        var example = loaded["Alexia"];
        string originalPublic = example.publicCharacterDescription, originalPrivate = example.privateCharacterDescription;
        var other = new NpcDefinition { customContentName = "Mirel", overrideExisting = true,
            customPlayerCharacterDefinitionName = owner, enabled = true };
        var foreign = new NpcDefinition { customContentName = "Briar", customPlayerCharacterDefinitionName = owner + " B",
            publicCharacterDescription = PublicText, privateCharacterDescription = PrivateText };
        // Only the isolated menu sees these temporary definitions. Keep its real Alexia template intact.
        try
        {
            NpcDefinition.loaded = new Dictionary<string, NpcDefinition> { ["Briar"] = foreign, ["Mirel"] = other };
            visible.text = "Draft public";
            personal.text = "Draft private";
            Click(panel, "Copy from NPC");
            Check(!Popup() && status.text.Contains(owner) && Matches("Draft public", "Draft private"),
                "An unrelated SILC and a blank NPC override cannot replace either field.");
            other.publicCharacterDescription = PublicText;
            Click(panel, "Copy from NPC");
            Check(!Popup() && Matches("Draft public", "Draft private"), "An incomplete pair preserves both draft fields.");

            other.privateCharacterDescription = PrivateText.Replace("%SEX%", "");
            Click(panel, "Copy from NPC");
            Click(panel, "Apply to draft");
            Check(panel.isActiveAndEnabled && draft.Descriptions == null && status.text.Contains("private"),
                "Copied NPC text still requires all native variables before applying.");

            other.publicCharacterDescription = PublicText.PadRight(438, 'x');
            other.privateCharacterDescription = PrivateText.PadRight(635, 'y');
            Click(panel, "Copy from NPC");
            Check(Matches(other.publicCharacterDescription, other.privateCharacterDescription) &&
                Counted(visible.text, 400) && Counted(personal.text, 600),
                "Copy preserves long templates in full and updates both length warnings.");
            if (!OutfitDescriptions.Advisory)
            {
                Click(panel, "Apply to draft");
                Check(panel.isActiveAndEnabled && draft.Descriptions == null && status.text.Contains("400"),
                    "Native limits still apply to extended NPC templates.");
            }

            other.publicCharacterDescription = other.privateCharacterDescription = "";
            NpcDefinition.loaded.Add("Alexia", example);
            Click(panel, "Copy from NPC");
            Check(!Popup() && Matches(originalPublic, originalPrivate) && status.text.Contains("Alexia") &&
                Counted(visible.text, 400) && Counted(personal.text, 600),
                "A single matching NPC copies its base templates and counters without changing the player field.");
            other.publicCharacterDescription = PublicText;
            other.privateCharacterDescription = PrivateText;
            string previousStatus = status.text;
            Click(panel, "Copy from NPC");
            await Frames();
            var popup = Popup();
            var labels = popup.GetComponentsInChildren<ChoiceRow>().Select(row => row.name).ToArray();
            Check(labels.SequenceEqual(new[] { "Alexia (disabled)", "Mirel" }) && Matches(originalPublic, originalPrivate),
                "The sorted picker lists only linked sources and identifies disabled definitions.");
            CheckHit(popup.GetComponentsInChildren<Button>().Single(b => b.name == "Mirel"));
            await Capture("npc-picker");
            popup.GetComponent<Button>().onClick.Invoke();
            Check(!Popup() && Matches(originalPublic, originalPrivate) && status.text == previousStatus,
                "Dismissing the NPC picker restores the prompt and preserves all fields.");

            Click(panel, "Copy from NPC");
            other.customPlayerCharacterDefinitionName = foreign.customPlayerCharacterDefinitionName;
            Click(Popup(), "Mirel");
            Check(!Popup() && Matches(originalPublic, originalPrivate) && status.text.Contains("changed"),
                "A stale choice cannot copy from an NPC relinked to another character.");
            other.customPlayerCharacterDefinitionName = owner;
            Click(panel, "Copy from NPC");
            Click(Popup(), "Mirel");
            Check(!Popup() && Matches(PublicText, PrivateText) && status.text.Contains("Mirel") &&
                Counted(visible.text, 400) && Counted(personal.text, 600),
                "Choosing an override copies both unexpanded templates into only the NPC fields.");
            visible.text = PublicText + " Edited.";
            Check(other.publicCharacterDescription == PublicText && other.privateCharacterDescription == PrivateText &&
                example.publicCharacterDescription == originalPublic && example.privateCharacterDescription == originalPrivate,
                "Editing copied text leaves both source NPC definitions unchanged.");
            Click(panel, "Copy from NPC");
            Click(Popup(), "Mirel");
            Check(Matches(PublicText, PrivateText) && decodes == before, "Copying NPC text requires no outfit image decodes.");
        }
        finally { NpcDefinition.loaded = loaded; }
    }
}
