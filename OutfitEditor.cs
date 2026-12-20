using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Character = CustomContentDefinition_PlayerCharacter;

namespace AlternativeOutfits;

// A separate draft keeps the native editor's unsaved fields, racial choices
// and sprite-scaler backups entirely outside an outfit save.
internal sealed class OutfitEditor : MonoBehaviour
{
    internal static bool Visible { get; private set; }
    private static readonly string[] Labels =
        { "Down", "Left", "Up", "Right", "Idle", "Unclothed", "Portrait", "Alt. portrait" };
    private readonly Image[] previews = new Image[8];
    private readonly Button[] resets = new Button[8];
    private readonly TextMeshProUGUI[] captions = new TextMeshProUGUI[8];
    private Outfit draft = null!;
    private Character character = null!;
    private EditorDropdown host = null!;
    private TMP_InputField nameField = null!;
    private TextMeshProUGUI status = null!;
    private Button toggle = null!, expressions = null!, placementReset = null!;
    private TextMeshProUGUI descriptions = null!;
    private string modelPath = "";
    private int yaw;
    private bool renderingModel;
    private Button rotateLeft = null!, rotateRight = null!;
    private TextMeshProUGUI rotationLabel = null!;
    private bool confirming;
    private CanvasGroup menu = null!;
    private CanvasGroup? creation;
    private float creationAlpha;
    private bool creationRaycasts;

    internal static void Open(EditorDropdown host, Character c, Outfit draft, bool existing)
    {
        var root = UI.Box(host.transform.parent, "Outfit editor", 0, 0, 0, 0, new Color(0, 0, 0, 0.72f));
        // The native expression window is another child of MainMenuUI and
        // must remain above this draft, just as it is above CreateCustom.
        root.SetSiblingIndex(host.transform.GetSiblingIndex() + 1);
        UI.Fill(root);
        var panel = UI.Center(UI.Box(root, "Alternative Outfits", 0, 0, 1098, 650, UI.Background));
        var editor = panel.gameObject.AddComponent<OutfitEditor>();
        panel.gameObject.AddComponent<CanvasGroup>();
        try
        {
            editor.draft = draft;
            editor.host = host;
            editor.menu = MainMenuUI.Instance.GetComponent<CanvasGroup>();
            editor.character = c;
            editor.Build(existing);
            // Hiding the native editor normally reopens character selection
            // panels (including QOL Char Selector). Keep the entire selector
            // covered until this draft returns control to the native editor.
            var selector = MainMenuUI.Instance.characterSelectionUI.transform.parent;
            if (!root.IsChildOf(selector) && selector.TryGetComponent<CanvasGroup>(out var group))
            {
                editor.creation = group;
                editor.creationAlpha = group.alpha;
                editor.creationRaycasts = group.blocksRaycasts;
                group.alpha = 0;
                group.blocksRaycasts = false;
            }
            Visible = true;
            host.gameObject.SetActive(false);
        }
        catch { UI.Dismiss(root); throw; }
    }

    private void Build(bool existing)
    {
        UI.Label(transform, (existing ? "Edit outfit" : "New outfit") + "   /   " + character.customContentName,
            22, 12, 550, 48, 29, true, true);
        nameField = UI.Input(transform, "Outfit name", 608, 13, 468, 44);
        nameField.text = draft.Name;
        nameField.onValueChanged.AddListener(_ => { if (confirming) Refresh(); });
        AddSlot(Slot.Portrait, 22, 76, 326, 372);
        for (int i = 0; i < 6; i++)
            AddSlot((Slot)i, 364 + i % 4 * 180, 76 + i / 4 * 193, 172, 179);
        AddSlot(Slot.Alternate, 724, 269, 172, 179);

        UI.Button(transform, "Import GLB", 904, 269, 172, 49, ImportModel);
        rotationLabel = UI.Label(transform, "Rotate GLB", 904, 321, 172, 27, 18);
        rotateLeft = UI.Button(transform, "Left", 904, 350, 83, 39, () => RenderModel(modelPath, yaw - 90), 18);
        rotateRight = UI.Button(transform, "Right", 993, 350, 83, 39, () => RenderModel(modelPath, yaw + 90), 18);
        rotateLeft.name = "Rotate Left";
        rotateRight.name = "Rotate Right";
        descriptions = UI.Caption(UI.Button(transform, "Descriptions", 904, 399, 172, 49, () => Run(() =>
        {
            Refresh();
            DescriptionEditor.Open(GetComponent<CanvasGroup>(), draft, Refresh);
        }), 19));
        UI.Button(transform, "Set offset", 22, 464, 196, 45, SetOffset);
        placementReset = UI.Button(transform, "Reset", 224, 464, 124, 45, () =>
        {
            draft.CustomPlacement = false;
            Refresh();
        });
        toggle = UI.Button(transform, "Expressions", 364, 464, 286, 45, () =>
        {
            draft.ExpressionsEnabled = !draft.ExpressionsEnabled;
            Refresh();
        });
        expressions = UI.Button(transform, "Edit expressions", 658, 464, 418, 45, EditExpressions);
        status = UI.Label(transform, "", 24, 514, 1050, 58, 19);
        status.enableWordWrapping = true;
        if (existing) UI.Button(transform, "Delete", 22, 581, 166, 48, Delete);
        UI.Button(transform, "Cancel", 385, 581, 179, 48, Close);
        UI.Button(transform, "Save", 574, 581, 206, 48, () => Save(false));
        UI.Button(transform, "Save and wear", 790, 581, 286, 48, () => Save(true));
        Refresh();
    }

    private void AddSlot(Slot slot, float x, float y, float width, float height)
    {
        int i = (int)slot;
        var tile = UI.Box(transform, Labels[i], x, y, width, height, UI.Well);
        var pick = tile.gameObject.AddComponent<Button>();
        pick.targetGraphic = tile.GetComponent<Image>();
        pick.onClick.AddListener(() => FilePicker(".png", path =>
        {
            draft.Import(slot, path);
            Refresh();
        }));
        previews[i] = UI.Preview(tile, 6, 32, width - 12, height - 74);
        captions[i] = UI.Label(tile, Labels[i], 4, 1, width - 8, 28, 19);
        resets[i] = UI.Button(tile, "Use base", 5, height - 37, width - 10, 33, () =>
        {
            draft.Set(slot, null);
            Refresh();
        }, 17);
        // Let inherited slots open the picker from their footer as well.
        UI.Label(tile, "Choose PNG", 5, height - 37, width - 10, 33, 17, true).transform.SetAsFirstSibling();
    }

    private void Refresh()
    {
        confirming = false;
        for (int i = 0; i < previews.Length; i++)
        {
            bool inherits = draft.Images[i] == null;
            UI.Show(previews[i], draft.Image((Slot)i, character, character.allowedSexes[0]));
            resets[i].gameObject.SetActive(!inherits);
            captions[i].text = Labels[i] + (inherits ? " (base)" : "");
            captions[i].color = inherits ? UI.Ink : UI.Gold;
        }
        placementReset.interactable = draft.CustomPlacement;
        descriptions.text = draft.Descriptions == null ? "Descriptions" : "Edit descriptions";
        UI.Caption(toggle).text = draft.ExpressionsEnabled ? "Expressions on" : "Expressions off";
        expressions.interactable = draft.ExpressionsEnabled;
        UI.Caption(expressions).text = $"Edit expressions   ({draft.Expressions.Count} custom)";
        rotateLeft.interactable = rotateRight.interactable = modelPath.Length != 0;
        if (modelPath.Length != 0)
        {
            rotationLabel.text = $"Rotate GLB   {yaw}°";
            rotationLabel.color = UI.Gold;
            status.text = "Each turn replaces all four movement sprites. To rotate again after saving, reimport the GLB.";
            return;
        }
        status.text = draft.ExpressionsEnabled
            ? "Select an image to replace it. Empty slots and missing expressions use the base character."
            : "Empty slots use the base character. Turn expressions on to use your custom and inherited expressions.";
    }

    private void Run(Action action)
    {
        try { action(); }
        catch (Exception ex) { Fail(ex); }
    }

    private void Fail(Exception ex)
    {
        confirming = false;
        Plugin.Log.LogWarning(ex);
        menu.interactable = menu.blocksRaycasts = true;
        menu.alpha = 1;
        var panel = GetComponent<CanvasGroup>();
        panel.interactable = true;
        panel.alpha = 1;
        status.text = ex.Message;
    }

    private void FilePicker(string extension, Action<string> accept) => Run(() =>
    {
        confirming = false;
        menu.interactable = false;
        FilePickerUI.GetFileSelection(s => s.EndsWith(extension, StringComparison.OrdinalIgnoreCase), path =>
        {
            if (this == null || !isActiveAndEnabled) return;
            menu.interactable = true;
            if (path != "Exit") Run(() => accept(path));
        });
        // DrawFolder catches IO errors internally and never calls back.
        if (!GenericListUI.Instance.gameObject.activeSelf && !menu.interactable)
            throw new IOException("Could not open the image folder. Choose an accessible folder and retry.");
    });

    private void ImportModel() => FilePicker(".glb", path => RenderModel(path, yaw));

    private async void RenderModel(string path, int nextYaw)
    {
        if (renderingModel) return;
        confirming = false;
        if (!File.Exists(path))
        {
            status.text = "GLB file not found. Import it again to rotate the model.";
            return;
        }
        renderingModel = true;
        try
        {
            menu.interactable = false;
            status.text = "Rendering movement sprites...";
            // Use the base creator's horizontal rotation and keep the character upright.
            nextYaw %= 360;
            var sprites = await SpinningItemManager.Instance.GenerateDirectionalSprites(path, new Vector3(0, nextYaw, 0), 0.475f);
            if (this == null || !isActiveAndEnabled || sprites == null || sprites.Count != 4 || sprites.Any(s => s == null))
            {
                // Release only the renderer's new sprites if the draft closed or the render failed.
                using var unused = new Outfit();
                if (sprites != null) foreach (var sprite in sprites) unused.Adopt(sprite);
                if (this != null && isActiveAndEnabled) status.text = "Could not render all four directions. Try another GLB.";
                return;
            }
            modelPath = path;
            yaw = nextYaw;
            for (int i = 0; i < 4; i++)
            {
                draft.Adopt(sprites[i]);
                draft.Set((Slot)i, sprites[i]);
            }
            Refresh();
        }
        catch (Exception ex) { if (this != null) Fail(ex); }
        finally
        {
            renderingModel = false;
            if (menu != null) menu.interactable = true;
        }
    }

    private void SetOffset() => Run(() =>
    {
        menu.alpha = 0;
        menu.blocksRaycasts = false;
        var positioner = DialogSpriteOffsetUI.Instance;
        positioner.SetSprite(draft.Image(Slot.Portrait, character, default));
        positioner.Open(draft.Placement(character), draft.CustomPlacement ? draft.Scale : character.assets.dialogSpriteScale,
            (offset, scale) =>
            {
                menu.alpha = 1;
                menu.blocksRaycasts = true;
                if (this == null) return;
                draft.CustomPlacement = true;
                draft.Offset = offset;
                draft.Scale = scale;
                Refresh();
            });
    });

    private void EditExpressions() => Run(() =>
    {
        var previous = draft.Expressions.ToArray();
        var window = CallbackWindow.GetSingletone(CallbackWindowSingletonID.CustomFacialExpressionsUI);
        window.GetComponent<CustomFacialExpressionsUI>().SetTarget(
            draft.Image(Slot.Portrait, character, default), draft.Expressions);
        var panel = GetComponent<CanvasGroup>();
        panel.interactable = false;
        panel.alpha = 0;
        window.Open(() =>
        {
            if (panel != null) { panel.interactable = true; panel.alpha = 1; }
            if (this == null) return;
            draft.SyncExpressions(previous);
            Refresh();
        });
    });

    private void Delete()
    {
        if (!confirming)
        {
            status.text = $"Delete {draft.Name} and clear its assignments? Click Delete again to confirm.";
            confirming = true;
            return;
        }
        Run(() => { Wardrobes.Delete(draft); Close(); });
    }

    private void Save(bool wear) => Run(() =>
    {
        draft.Name = nameField.text;
        Wardrobes.Save(character, draft);
        if (wear)
        {
            try { Wardrobes.Change(character.customContentName, choices => choices.Default = draft.Id); }
            catch (Exception ex) { throw new IOException("Outfit saved, but the default could not be changed. " + ex.Message, ex); }
        }
        Close();
    });

    private void Close()
    {
        host.gameObject.SetActive(true);
        UI.Dismiss(transform.parent);
    }

    private void OnDisable()
    {
        Visible = false;
        if (creation == null) return;
        creation.alpha = creationAlpha;
        creation.blocksRaycasts = creationRaycasts;
        creation = null;
    }
    private void OnDestroy() => draft?.Dispose();
}
