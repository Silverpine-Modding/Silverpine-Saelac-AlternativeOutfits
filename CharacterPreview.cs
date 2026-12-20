using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Character = CustomContentDefinition_PlayerCharacter;
using Editor = CustomPlayerCharacterDefinitionEditorUI;

namespace AlternativeOutfits;

// SwitchSelectionUI enables every field briefly while changing the index.
// Inspect only the final visible selection, never the individual OnEnable calls.
internal sealed class CharacterPreview : MonoBehaviour
{
    private CharacterField? field;
    private GameObject? lastSelection;
    private Character? character;
    private Outfit? preview;
    private Button? dropdown;
    private int revision;
    private CanvasGroup? creation;
    private List<Outfit> options = new();

    private void LateUpdate()
    {
        var menu = MainMenuUI.Instance;
        if (menu == null || menu.characterSelectionUI == null) return;
        var selector = menu.characterSelectionUI;
        if (creation == null) creation = selector.transform.parent.GetComponent<CanvasGroup>();
        var selected = creation != null && creation.alpha > 0 && !OutfitEditor.Visible &&
            (Editor.Instance == null || !Editor.Instance.gameObject.activeSelf) ? selector.GetSelected() : null;
        if (selected == null) selected = null; // Normalize a destroyed Unity object.
        if (ReferenceEquals(selected, lastSelection) && revision == Wardrobes.Revision) return;
        Clear();
        lastSelection = selected;
        revision = Wardrobes.Revision;
        if (selected == null || !selected.TryGetComponent<CharacterField>(out var current) || !current.customCharacter ||
            !Character.loaded.TryGetValue(current.defaultCharacterName, out character)) return;
        field = current;
        Plugin.Guard(Show);
    }

    private void Show()
    {
        var owner = character!.customContentName;
        string id = Wardrobes.Pick(owner, null, WeatherName.None);
        if (id != Choices.Base)
        {
            preview = new Outfit(owner, id);
            preview.Ensure(Parts.Preview);
            Apply(preview);
        }
        if (dropdown == null)
            dropdown = UI.Drop(creation!.transform, "Outfit", 738, -47, 354, 42, Options, Choose);
        dropdown.name = UI.Caption(dropdown).text = "Outfit   /   " +
            (preview?.Failed == true ? "Base (unavailable)" : preview?.Name ?? "Base");
        dropdown.gameObject.SetActive(true);
    }

    private List<string> Options()
    {
        options = Wardrobes.List(character!.customContentName);
        var labels = options.Select(o => o.Name).ToList();
        if (labels.Count > 0) labels.Insert(0, "Base");
        labels.Add("Create New");
        return labels;
    }

    private void Choose(int index)
    {
        if (character == null) return;
        if (index == (options.Count == 0 ? 0 : options.Count + 1))
        {
            var editor = Editor.Instance;
            editor.Open();
            editor.SetForEdit(character);
            if (editor.gameObject.activeSelf) editor.GetComponent<EditorDropdown>()?.Open(null);
        }
        else Wardrobes.Change(character.customContentName, rules => rules.Default =
            index == 0 ? Choices.Base : options[index - 1].Id);
    }

    private void Apply(Outfit art)
    {
        var portrait = field!.transform.Find("CharacterSprite");
        if (portrait != null) portrait.GetComponent<Image>().sprite = art.Image(Slot.Portrait, character!, default);
        var animator = field.GetComponentInChildren<ImageAnimator>(true);
        if (animator != null)
        {
            animator.sprites = art.Directions(character!);
            animator.ResetAnimation();
        }
    }

    private void Clear()
    {
        if (preview != null && field != null && character != null) Apply(Outfit.Base);
        preview?.Dispose();
        preview = null;
        if (dropdown != null && dropdown.gameObject.activeSelf)
        {
            UI.Dismiss(dropdown.transform.parent.Find("Dismiss outfit dropdown"));
            dropdown.gameObject.SetActive(false);
        }
        options.Clear();
        lastSelection = null;
        field = null;
        character = null;
    }

    private void OnDisable() => Clear();
}

internal sealed class EditorDropdown : MonoBehaviour
{
    private Character character = null!;
    private Button? dropdown;
    private List<Outfit> options = new();

    internal static void Attach(Editor editor, Character c)
    {
        var host = editor.GetComponent<EditorDropdown>() ?? editor.gameObject.AddComponent<EditorDropdown>();
        host.Clear();
        host.character = c;
        host.dropdown = UI.Drop(editor.transform, "Alternative Outfits", 367, -47, 364, 42,
            () =>
            {
                host.options = Wardrobes.List(c.customContentName);
                return host.options.Select(o => o.Name).Append("Create New").ToList();
            }, i => host.Open(i == host.options.Count ? null : host.options[i]));
    }

    internal void Open(Outfit? source)
    {
        var draft = source == null ? new Outfit { customContentName = character.customContentName }
            : new Outfit(character.customContentName, source.Id);
        try
        {
            if (source != null)
            {
                Wardrobes.Read(draft, Parts.Editor);
            }
            OutfitEditor.Open(this, character, draft, source != null);
        }
        catch (System.Exception ex)
        {
            draft.Dispose();
            Plugin.Log.LogError(ex);
            UpperNotificationUI.Instance.OneOff("Could not open outfit. " + ex.Message);
        }
    }

    internal void Clear()
    {
        UI.Dismiss(transform.Find("Dismiss outfit dropdown"));
        if (dropdown != null) UI.Dismiss(dropdown.transform);
        dropdown = null;
        options.Clear();
        character = null!;
    }
}
