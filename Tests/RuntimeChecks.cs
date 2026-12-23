using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using AlternativeOutfits;
using BepInEx;
using HarmonyLib;
using Silverpine.ModdingTools;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Character = CustomContentDefinition_PlayerCharacter;
using Object = UnityEngine.Object;
using Mod = AlternativeOutfits.Plugin;

[BepInPlugin("local.altoutfits.test", "Isolated outfit checks", "1.0.0")]
[BepInDependency(Mod.Id)]
public sealed partial class RuntimeChecks : BaseUnityPlugin
{
    private static string root;
    private static string report;
    private static int decodes;
    private static Vector3 renderedRotation;
    private static string owner;
    private static string id;
    private const string PlayerText = "A %SEX% traveler in a red cloak. %HE% keeps a map in %HIS% pocket.";
    private const string PublicText = "%NAME% is a %SEX% %SPECIES% wearing a blue scarf. %HE% travels with %PLAYER_NAME%.";
    private const string PrivateText = "%NAME% is a %SEX% %SPECIES%. %HIS% blue scarf hides a silver key.";
    private static void Measure(string operation, Action callback)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        callback();
        watch.Stop();
        File.AppendAllText(report, $"MEASURE {operation} {watch.Elapsed.TotalMilliseconds:F1} ms\n");
    }

    private void Awake()
    {
        root = Paths.GameRootPath;
        if (Path.GetFullPath(Application.persistentDataPath) != Path.Combine(root, "TestData") ||
            File.ReadAllText(Path.Combine(root, "quit-to-menu-test.instance")).Trim() != "Isolated Alternative Outfits test")
        { Application.Quit(4); throw new InvalidOperationException("Requires an isolated copy."); }
        report = Path.Combine(root, "report.txt");
        File.WriteAllText(report, "Isolated outfit test\n");
        Application.runInBackground = true;
        var h = new Harmony("local.altoutfits.test");
        h.Patch(AccessTools.Method(typeof(InferenceServerSetupHandler), "SetUp"), prefix: new HarmonyMethod(typeof(RuntimeChecks), nameof(Skip)));
        h.Patch(AccessTools.Method(typeof(Outfit), "Decode"), prefix: new HarmonyMethod(typeof(RuntimeChecks), nameof(Decoded)));
        h.Patch(AccessTools.Method(typeof(SpinningItemManager), "GenerateDirectionalSprites"),
            prefix: new HarmonyMethod(typeof(RuntimeChecks), nameof(RecordRotation)));
        h.Patch(AccessTools.Method(typeof(MainMenuUI), "LoadCustomContentDefinitions"), postfix: new HarmonyMethod(typeof(RuntimeChecks), nameof(Run)));
    }

    private static bool Skip() => false;
    private static void Decoded() => decodes++;
    private static void RecordRotation(Vector3 __1) => renderedRotation = __1;
    private static T Field<T>(object value, string field) => (T)AccessTools.Field(value.GetType(), field).GetValue(value);
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        File.AppendAllText(report, "OK " + label + "\n");
    }
    private static async Task Frames(int n = 4) { while (n-- > 0) await Task.Yield(); }
    private static async Task Wait(Func<bool> ready, string label)
    {
        float start = Time.realtimeSinceStartup;
        while (!ready())
        {
            if (Time.realtimeSinceStartup - start > 40) throw new TimeoutException(label);
            await Task.Yield();
        }
    }
    private static async Task Capture(string label)
    {
        await Frames();
        // Hidden windows have a black swapchain. Render the live hierarchy offscreen.
        var canvas = Object.FindObjectOfType<SelectionWindow>()?.GetComponentInParent<Canvas>().rootCanvas
                     ?? MainMenuUI.Instance.GetComponentInParent<Canvas>().rootCanvas;
        string path = Path.Combine(root, label);
        var camera = new GameObject("Temporary capture").AddComponent<Camera>();
        var rt = new RenderTexture(Screen.width, Screen.height, 24);
        var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        var nodes = canvas.GetComponentsInChildren<Transform>(true);
        var layers = nodes.Select(n => n.gameObject.layer).ToArray();
        var mode = canvas.renderMode;
        var old = canvas.worldCamera;
        var distance = canvas.planeDistance;
        try
        {
            foreach (var node in nodes) node.gameObject.layer = 30;
            camera.cullingMask = 1 << 30;
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.29f, .32f, .22f);
            camera.targetTexture = rt;
            camera.transform.position = new Vector3(0, 0, -2000);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 8;
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = rt;
            image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            image.Apply();
            File.WriteAllBytes(path + ".png", image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            canvas.renderMode = mode;
            canvas.worldCamera = old;
            canvas.planeDistance = distance;
            for (int i = 0; i < nodes.Length; i++)
                if (nodes[i]) nodes[i].gameObject.layer = layers[i];
            camera.targetTexture = null;
            rt.Release();
            Object.Destroy(rt); Object.Destroy(image); Object.Destroy(camera.gameObject);
        }
        await Frames();
    }
    private static void Click(Component parent, string name)
    {
        var target = parent.GetComponentsInChildren<Button>().First(b => b.name == name);
        if (!target.IsInteractable()) throw new Exception("Not interactable: " + name);
        target.onClick.Invoke();
    }
    private static void CheckHit(Button button)
    {
        Canvas.ForceUpdateCanvases();
        var r = (RectTransform)button.transform;
        var system = EventSystem.current;
        var pointer = new PointerEventData(system) { position = RectTransformUtility.WorldToScreenPoint(null, r.TransformPoint(r.rect.center)) };
        var hits = new List<RaycastResult>();
        system.RaycastAll(pointer, hits);
        Check(button.IsInteractable() && hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == button,
            button.name + " receives pointer clicks. Top hit " + (hits.FirstOrDefault().gameObject?.name ?? "none"));
    }
    private static string Hash(string path)
    {
        using var sha = SHA256.Create();
        return Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(path)));
    }

    private static void CheckArchive()
    {
        var header = Wardrobes.List(owner).Single();
        Check(ReferenceEquals(header, Wardrobes.List(owner).Single()), "Unchanged outfit headers are reused.");
        var broken = Wardrobes.PathFor(owner, Guid.NewGuid().ToString("N"));
        int before = decodes;
        File.WriteAllBytes(broken, new byte[] { 3, 255, 255 });
        try
        {
            Check(Wardrobes.List(owner).Single().Id == id && decodes == before,
                "A malformed SILC header cannot hide valid outfits or trigger image decoding.");
        }
        finally { File.Delete(broken); }
        int revision = Wardrobes.Revision;
        Wardrobes.Change(owner, settings => settings.Default = id);
        Check(Wardrobes.Revision == revision, "Reapplying the same selection skips the write and refresh.");
        using var file = new BinaryReader(File.OpenRead(Wardrobes.PathFor(owner, id)));
        var envelope = new VersionSafeStorage();
        envelope.Deserialize(file);
        if (!envelope.TryCreateBinaryReader("definition", out var data)) throw new InvalidDataException("No SILC definition.");
        using (data)
        using (var decoded = new BinaryReader(new BrotliStream(data.BaseStream, CompressionMode.Decompress)))
            Check(envelope.GetString("version", "") == Application.version && envelope.GetInt("hash", 0) == -1 &&
                decoded.ReadString() == typeof(Outfit).FullName && decoded.ReadInt32() == 2, "Native SILC reader accepts the streamed description archive.");
    }

    private static void CheckRollback(Outfit extra)
    {
        string path = Wardrobes.PathFor(owner, extra.Id);
        string settings = Path.Combine(Path.GetDirectoryName(path), "selection.json");
        bool failed = false;
        File.Move(settings, settings + ".backup");
        try
        {
            Directory.CreateDirectory(settings);
            try { Wardrobes.Delete(extra); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { failed = true; }
        }
        finally
        {
            if (Directory.Exists(settings)) Directory.Delete(settings);
            File.Move(settings + ".backup", settings);
        }
        Check(failed && File.Exists(path) && Wardrobes.Get(owner).Rules["Snow"] == extra.Id &&
            !Directory.EnumerateFiles(Path.GetDirectoryName(path), "*.tmp").Any(),
            "Failed assignment write restored the outfit, preserved its rule and left no temporary files.");
    }

    private static async Task<OutfitEditor> CheckModel(OutfitEditor editor, List<Sprite> registered)
    {
        string model = Path.Combine(Application.dataPath, "sample.glb");
        if (!File.Exists(model)) return editor;
        var draft = Field<Outfit>(editor, "draft");
        Button Control(string name) => editor.GetComponentsInChildren<Button>().Single(b => b.name == name);
        bool RotationDisabled() => !Control("Rotate Left").IsInteractable() && !Control("Rotate Right").IsInteractable();
        Check(RotationDisabled(), "Rotation stays disabled until a GLB is selected.");
        var portraitPath = Path.Combine(Application.dataPath, "sample.png");
        File.WriteAllBytes(portraitPath, Field<Character>(editor, "character").assets.dialogSprite.texture.EncodeToPNG());
        draft.Import(Slot.Portrait, portraitPath);
        var portrait = draft.Images[(int)Slot.Portrait];
        Click(editor, "Import GLB");
        await Frames();
        var button = GenericListUI.Instance.GetComponentsInChildren<Button>()
            .First(b => b.GetComponentsInChildren<TextMeshProUGUI>().Any(t => t.text == "sample.glb"));
        button.onClick.Invoke();
        await Wait(() => MainMenuUI.Instance.GetComponent<CanvasGroup>().interactable, "GLB rendering");
        await Frames();
        var frames = draft.Images.Take(4).ToArray();
        Check(renderedRotation == Vector3.zero && frames.All(s => s && !registered.Contains(s)),
            "GLB import assigned all four directions to the outfit draft at the native starting angle.");
        bool Matches(Color32[][] expected) => Enumerable.Range(0, 4).All(i =>
            draft.Images[i].texture.GetPixels32().SequenceEqual(expected[i]));
        var original = frames.Select(s => s.texture.GetPixels32()).ToArray();
        Check(editor.GetComponentsInChildren<Button>().Count(b => b.name.StartsWith("Rotate ")) == 2,
            "The GLB controls offer only left and right rotation.");
        async Task Turn(string name, int y)
        {
            var previous = frames;
            var textures = previous.Select(s => s.texture).ToArray();
            CheckHit(Control(name));
            Click(editor, name);
            await Wait(() => MainMenuUI.Instance.GetComponent<CanvasGroup>().interactable, name);
            await Frames();
            frames = draft.Images.Take(4).ToArray();
            Check(renderedRotation == new Vector3(0, y, 0) && frames.All(s => s && !registered.Contains(s)) &&
                Field<TextMeshProUGUI>(editor, "rotationLabel").text.EndsWith(y + "°") &&
                previous.All(s => !s) && textures.All(t => !t) && draft.Images[(int)Slot.Portrait] == portrait && portrait,
                name + " renders four upright views at Y " + y + ", frees old frames and keeps the portrait.");
        }
        await Turn("Rotate Left", -90);
        Check(!Matches(original), "Turning the GLB changes the rendered pixels.");
        await Turn("Rotate Right", 0);
        Check(Matches(original), "Opposite rotations restore the original images.");
        foreach (int direction in new[] { 1, -1 })
        {
            for (int i = 1; i <= 4; i++)
                await Turn(direction > 0 ? "Rotate Right" : "Rotate Left", direction * i * 90 % 360);
            Check(Matches(original), "Four turns " + (direction > 0 ? "right" : "left") + " return to neutral.");
        }
        await Turn("Rotate Left", -90);
        var rotated = frames.Select(s => s.texture.GetPixels32()).ToArray();
        await Capture("rotation");
        File.Move(model, model + ".held");
        try
        {
            Click(editor, "Rotate Right");
            await Frames();
            Check(frames.SequenceEqual(draft.Images.Take(4)) && Field<int>(editor, "yaw") == renderedRotation.y &&
                Field<TextMeshProUGUI>(editor, "status").text.Contains("not found") && Control("Save").IsInteractable(),
                "Missing GLB leaves the previous angle and sprites available for saving.");
            CheckHit(Control("Save"));
            Click(editor, "Save");
            await Frames();
            Check(frames.All(s => !s) && !portrait, "Closing the GLB draft releases its generated art.");
            var host = CustomPlayerCharacterDefinitionEditorUI.Instance;
            Click(host, "Alternative Outfits");
            Click(host, "Test copy");
            await Frames();
            editor = Object.FindObjectOfType<OutfitEditor>();
            draft = Field<Outfit>(editor, "draft");
            Check(RotationDisabled() && Matches(rotated) && draft.Images[(int)Slot.Portrait],
                "Reopening the SILC without its source model restores all four rotated views and the portrait.");
        }
        finally { File.Move(model + ".held", model); }
        frames = draft.Images.Take(4).ToArray();
        Click(editor.transform.Find("Portrait"), "Use base");
        foreach (string name in new[] { "Down", "Left", "Up", "Right" })
            Click(editor.transform.Find(name), "Use base");
        await Frames();
        Check(frames.All(s => !s) && draft.Images.All(s => !s), "Use base released all four generated textures.");
        return editor;
    }
    private static async Task CheckDescriptions(OutfitEditor editor, Outfit draft)
    {
        CheckHit(editor.GetComponentsInChildren<Button>().Single(b => b.name == "Descriptions"));
        Click(editor, "Descriptions");
        await Frames();
        var panel = Object.FindObjectOfType<DescriptionEditor>();
        var physical = Field<TMP_InputField>(panel, "physical");
        var visible = Field<TMP_InputField>(panel, "visible");
        var personal = Field<TMP_InputField>(panel, "personal");
        var original = Field<TMP_InputField>(CustomPlayerCharacterDefinitionEditorUI.Instance, "descriptionInputField");
        var native = original.GetComponent<InputFieldConstraint>();
        bool unlimited = File.Exists(Path.Combine(Paths.PluginPath, "CharacterTextLimits.dll"));
        Check(OutfitDescriptions.Advisory == unlimited && native.constraintType == InputFieldConstraint.ConstraintType.CharacterDescription &&
            native.characterLimit == (unlimited ? 0 : 400), $"Native player constraint is {native.constraintType} with limit {native.characterLimit}.");
        string sample = "travel\t    gear:# /+<>and\nrain.";
        string baseText = original.text;
        original.text = physical.text = visible.text = personal.text = sample;
        Check(physical.text == original.text && physical.text == visible.text && visible.text == personal.text &&
            physical.text.StartsWith("Travel gear"), "All description fields match the game's character and whitespace filter.");
        original.text = baseText;
        physical.text = visible.text = personal.text = new string('a', 725);
        Check(physical.text.Length == (unlimited ? 725 : 400) && visible.text.Length == (unlimited ? 725 : 400) &&
            personal.text.Length == (unlimited ? 725 : 600), "Player, public and private input limits follow the installed editor.");
        if (unlimited)
        {
            var text = OutfitDescriptions.Create(physical.text, PublicText + visible.text, PrivateText + new string('b', 600) + personal.text);
            Check(text.Physical.Length == 725 && text.Public.EndsWith(visible.text) && text.Private.EndsWith(personal.text),
                "CharacterTextLimits accepts extended descriptions with the required variables.");
            var character = Character.loaded[owner];
            using var extended = new Outfit { customContentName = owner, Name = "Extended", Descriptions = text };
            Wardrobes.Save(character, extended);
            using var restored = new Outfit(owner, extended.Id);
            Wardrobes.Read(restored, Parts.Editor);
            Check(restored.Descriptions.Physical == text.Physical && restored.Descriptions.Public == text.Public &&
                restored.Descriptions.Private == text.Private, "Extended descriptions survive a SILC round trip without truncation.");
            Wardrobes.Delete(extended);
            Check(panel.GetComponentsInChildren<TextMeshProUGUI>().Count(t => t.text.StartsWith("725/") && t.color.g < .5f) == 3,
                "Extended description counters turn red.");
        }
        Click(panel, "Use base for all");
        Check(physical.text == "" && visible.text == "" && personal.text == "", "Use base clears all fields.");
        physical.text = PlayerText;
        visible.text = PublicText;
        Click(panel, "Apply to draft");
        Check(panel.isActiveAndEnabled && draft.Descriptions == null && Field<TextMeshProUGUI>(panel, "status").text.Contains("private"),
            "Public-only NPC text is rejected without altering the draft.");
        personal.text = PrivateText;
        visible.text = "";
        Click(panel, "Apply to draft");
        Check(panel.isActiveAndEnabled && draft.Descriptions == null && Field<TextMeshProUGUI>(panel, "status").text.Contains("public"),
            "Private-only NPC text is rejected without altering the draft.");
        foreach (string variable in new[] { "%NAME%", "%SEX%", "%SPECIES%" })
        {
            visible.text = PublicText.Replace(variable, variable.ToLowerInvariant());
            personal.text = PrivateText;
            Click(panel, "Apply to draft");
            Check(panel.isActiveAndEnabled && Field<TextMeshProUGUI>(panel, "status").text.Contains("public"),
                "Public description requires " + variable);
            visible.text = PublicText;
            personal.text = PrivateText.Replace(variable, "");
            Click(panel, "Apply to draft");
            Check(panel.isActiveAndEnabled && Field<TextMeshProUGUI>(panel, "status").text.Contains("private"),
                "Private description requires " + variable);
        }
        await CheckNpcCopy(panel, draft);
        CheckHit(panel.GetComponentsInChildren<Button>().Single(b => b.name == "Apply to draft"));
        await Capture("descriptions");
        Click(panel, "Apply to draft");
        await Frames();
        Check(draft.Descriptions.Physical == PlayerText && draft.Descriptions.Public == PublicText &&
            draft.Descriptions.Private == PrivateText, "Three independent descriptions were applied to the draft.");
        Click(editor, "Descriptions");
        await Frames();
        panel = Object.FindObjectOfType<DescriptionEditor>();
        Click(panel, "Copy from NPC");
        Check(Field<TMP_InputField>(panel, "visible").text == CustomContentDefinition_NPC.loaded["Alexia"].publicCharacterDescription &&
            draft.Descriptions.Public == PublicText, "Copying over existing outfit text waits for Apply to draft.");
        Click(panel, "Cancel");
        await Frames();
        Check(draft.Descriptions.Physical == PlayerText && draft.Descriptions.Public == PublicText &&
            draft.Descriptions.Private == PrivateText, "Cancelling copied descriptions preserves the original draft.");
    }

    private static async void Run(MainMenuUI __instance, Task __result)
    {
        try
        {
            await __result;
            var menu = __instance;
            await Wait(() => Field<List<string>>(menu, "customContentErrors") == null, "startup");
            await Wait(() => !BlackScreen.Instance.IsActive(), "menu fade");
            await Frames();
            var c = Character.loaded["Example Custom Character"];
            owner = c.customContentName;
            var path = Path.Combine(Application.persistentDataPath, "Definitions", "PlayerCharacter_" + owner + ".silc");
            string before = Hash(path);
            var old = Wardrobes.List(owner);
            Check(decodes == 0, "Startup and outfit listing decoded no outfit images (" + old.Count + " saved).");
            if (old.Count != 0)
            {
                Check(Wardrobes.Get(owner).Default != Choices.Base, "Saved outfit selection persisted across launch.");
                using var prior = new Outfit(owner, old.First().Id);
                Wardrobes.Read(prior, Parts.Editor);
                Check(prior.Images[0] && prior.Images[6] && prior.Expressions.Count > 0,
                    "Reopened previous release or previous run with intact artwork.");
                Check(prior.Descriptions == null || (prior.Descriptions.Physical == PlayerText && prior.Descriptions.Public == PublicText &&
                    prior.Descriptions.Private == PrivateText), prior.Descriptions == null
                    ? "Legacy artwork-only outfit loads with inherited descriptions."
                    : "All three descriptions survived restarting the game.");
                foreach (var item in old) Wardrobes.Delete(item);
            }
            Wardrobes.Change(owner, rules => { rules.Automatic = true; rules.Rules.Clear(); });
            var selector = menu.characterSelectionUI;
            Field<Button>(menu, "newGameButton").onClick.Invoke();
            var row = selector.GetComponentsInChildren<CharacterField>(true).Single(f => f.customCharacter && f.defaultCharacterName == owner);
            selector.SetIndex(row.transform.GetSiblingIndex());
            await Frames();
            Field<Button>(menu, "editCustomButton").onClick.Invoke();
            var editor = CustomPlayerCharacterDefinitionEditorUI.Instance;
            await Frames();
            Check(!selector.transform.parent.GetComponentsInChildren<Button>().Any(b => b.name.StartsWith("Outfit   /")),
                "Quick selector stays hidden during character editing.");
            CheckHit(editor.GetComponentsInChildren<Button>().Single(b => b.name == "Alternative Outfits"));
            Click(editor, "Alternative Outfits");
            await Capture("dropdown");
            var popup = editor.transform.Find("Dismiss outfit dropdown");
            CheckHit(popup.GetComponentsInChildren<Button>().Single(b => b.name == "Create New"));
            Check(popup.GetComponentsInChildren<Button>().Count(b => b.transform != popup) == 1, "Empty wardrobe contains only Create New.");
            Click(popup, "Create New");
            await Frames();
            var edit = Object.FindObjectOfType<OutfitEditor>();
            var draft = Field<Outfit>(edit, "draft");
            var listPanel = selector.transform.parent.Find("Character Selection List");
            Check(listPanel && !listPanel.gameObject.activeInHierarchy, "The character list stays hidden while the outfit editor is open.");
            CheckHit(edit.GetComponentsInChildren<Button>().Single(b => b.name == "Portrait"));
            CheckHit(edit.GetComponentsInChildren<Button>().Single(b => b.name == "Save and wear"));
            Field<TMP_InputField>(edit, "nameField").text = "Travel";
            string file = Path.Combine(Application.dataPath, "sample.png");
            File.WriteAllBytes(file, c.assets.leftSprite.texture.EncodeToPNG());
            Click(edit, "Down");
            await Frames();
            var png = GenericListUI.Instance.GetComponentsInChildren<Button>()
                .First(b => b.GetComponentsInChildren<TextMeshProUGUI>().Any(t => t.text == "sample.png"));
            CheckHit(png);
            png.onClick.Invoke();
            await Frames();
            Check(draft.Images[0] != null, "Native picker assigned a PNG.");
            File.WriteAllBytes(file, c.assets.dialogSprite.texture.EncodeToPNG());
            draft.Import(Slot.Portrait, file);
            Click(edit, "Set offset");
            await Frames();
            Check(DialogSpriteOffsetUI.Instance.gameObject.activeInHierarchy, "Native position editor opened.");
            CheckHit(Field<Button>(DialogSpriteOffsetUI.Instance, "confirmButton"));
            DialogSpriteOffsetUI.Instance.Close();
            await Frames();
            Check(draft.CustomPlacement, "Outfit captured the portrait position.");
            // Exercise the expression editor on a separate draft list.
            Click(edit, "Edit expressions");
            await Frames();
            var faces = CallbackWindow.GetSingletone(CallbackWindowSingletonID.CustomFacialExpressionsUI);
            Check(faces.gameObject.activeInHierarchy, "Native expression editor opened.");
            File.WriteAllBytes(file, c.assets.expressionSprites[0].texture.EncodeToPNG());
            var add = faces.GetComponentsInChildren<Button>()
                .First(b => b.GetComponentsInChildren<TextMeshProUGUI>().Any(t => t.text == "Add New"));
            add.onClick.Invoke();
            await Frames();
            GenericListUI.Instance.GetComponentsInChildren<Button>()
                .First(b => b.GetComponentsInChildren<TextMeshProUGUI>().Any(t => t.text == "sample.png")).onClick.Invoke();
            await Frames();
            var imported = draft.Expressions.Single();
            imported.name = c.assets.expressionSprites[0].name;
            CheckHit(Field<Button>(faces, "closeButton"));
            Field<Button>(faces, "closeButton").onClick.Invoke();
            await Frames();
            var registered = (List<Sprite>)AccessTools.Field(typeof(CustomPlayerCharacterDefinitionSpriteLoader), "loadedSprites").GetValue(null);
            Check(imported != null && !registered.Contains(imported), "New expression moved from the game's orphan list to the draft.");
            Click(edit, "Expressions");
            Check(!draft.ExpressionsEnabled, "Per-outfit expression toggle.");
            await CheckDescriptions(edit, draft);
            await Capture("editor");
            Click(edit, "Save and wear");
            await Frames();
            Check(imported == null && c.assets.expressionSprites[0] != null, "Closing the draft freed only its own expression texture.");
            Check(editor.gameObject.activeSelf && Hash(path) == before && !Directory.GetFiles(Path.GetDirectoryName(path), "Outfit_*.silc").Any(),
                "Saving the outfit did not rewrite the base character or register an extra game definition.");
            id = Wardrobes.List(owner).Single().Id;
            Check(Wardrobes.Get(owner).Default == id, "Save and wear assigned the outfit.");
            CheckArchive();
            CheckLegacyName();
            Click(editor, "Alternative Outfits");
            Click(editor, "Travel");
            await Frames();
            edit = Object.FindObjectOfType<OutfitEditor>();
            draft = Field<Outfit>(edit, "draft");
            Check(draft.Descriptions.Physical == PlayerText && draft.Descriptions.Public == PublicText &&
                draft.Descriptions.Private == PrivateText, "Outfit SILC round trip kept the player, public and private descriptions distinct.");
            Check(draft.Images.Count(s => s != null) == 2 && !draft.ExpressionsEnabled && draft.CustomPlacement &&
                draft.Image(Slot.Right, c, default) == c.assets.rightSprite && draft.Faces(c).Count == 0, "Sparse SILC round trip and slot fallback.");
            Click(edit, "Expressions");
            Check(draft.Faces(c).Count == c.assets.expressionSprites.Count &&
                (!draft.Expressions.Any() || draft.Faces(c).First() == draft.Expressions[0]), "Expression override by name plus inherited base expressions.");
            Measure("Resave same PNGs", () => Click(edit, "Save"));
            await Frames();
            Click(editor, "Alternative Outfits");
            Click(editor, "Create New");
            await Frames();
            edit = Object.FindObjectOfType<OutfitEditor>();
            Field<TMP_InputField>(edit, "nameField").text = "Test copy";
            edit = await CheckModel(edit, registered);
            Click(edit, "Save");
            await Frames();
            var extra = Wardrobes.List(owner).Single(o => o.Name == "Test copy");
            CheckRename(c, extra);
            using (var legacy = new Outfit(owner, extra.Id))
            {
                Wardrobes.Read(legacy, Parts.World);
                Check(legacy.Descriptions == null, "An outfit with no description inherits all three fields.");
            }
            Check(Wardrobes.Get(owner).Default == id, "Saving a second outfit keeps the default unchanged.");
            Wardrobes.Change(owner, settings => settings.Rules["Snow"] = extra.Id);
            CheckRollback(extra);
            Click(editor, "Alternative Outfits");
            Click(editor, "Test copy");
            await Frames();
            edit = Object.FindObjectOfType<OutfitEditor>();
            Click(edit, "Delete");
            Check(File.Exists(Wardrobes.PathFor(owner, extra.Id)), "Deleting an outfit requires confirmation.");
            Field<TMP_InputField>(edit, "nameField").text = "Renamed";
            Click(edit, "Delete");
            Check(File.Exists(Wardrobes.PathFor(owner, extra.Id)), "Editing a draft cancels a pending deletion.");
            Click(edit, "Delete");
            await Frames();
            Check(Wardrobes.List(owner).Single().Id == id && !Wardrobes.Get(owner).Rules.ContainsKey("Snow"),
                "Confirmed deletion clears only the removed outfit and its assignments.");
            Click(editor, "BackButton");
            await Capture("selector");
            Check(listPanel.gameObject.activeInHierarchy, "Returning to character selection restores the character list.");
            Check(row.GetComponentInChildren<ImageAnimator>().sprites[0] != c.assets.downSprite &&
                row.transform.Find("CharacterSprite").GetComponent<Image>().sprite != c.assets.dialogSprite,
                "Selection preview uses movement and portrait overrides.");
            Field<Button>(menu, "backButton").onClick.Invoke();
            await Frames();
            int count = decodes;
            var mainButton = menu.GetComponentsInChildren<Button>(true).First(b => b.name == "ModdingToolsButton");
            mainButton.onClick.Invoke();
            await Frames();
            var ctl = mainButton.transform.parent.GetComponent("MenuController");
            // In a hidden launch Unity may skip IMGUI between synthetic clicks.
            var snapshot = AccessTools.Method(typeof(ModdingToolsMenu), "Snapshot").Invoke(null, null);
            AccessTools.Field(ctl.GetType(), "lastSnapshot").SetValue(ctl, snapshot);
            var entries = (IDictionary)AccessTools.Field(typeof(ModdingToolsMenu), "Entries").GetValue(null);
            var itemEntry = entries[Mod.Id + ".main"];
            Check(Field<string>(itemEntry, "Label") == "Alternative Outfits", "Main menu has the named entry.");
            AddFoxCharacters(c);
            var names = Enumerable.Range(0, 129 - Character.loaded.Count).Select(i => $"Trial {i:000}").ToArray();
            foreach (var name in names) Character.loaded.Add(name, c);
            Measure("Open settings with 129 characters", () =>
                AccessTools.Method(ctl.GetType(), "OpenTool").Invoke(ctl, new[] {itemEntry}));
            await Capture("settings");
            var win = Object.FindObjectOfType<SelectionWindow>();
            var roster = win.transform.Find("Characters/Roster");
            File.AppendAllText(report, $"MEASURE roster buttons {roster.childCount}\n");
            Check(roster.childCount <= 14, "Only visible and partially visible character rows are created.");
            var scroll = roster.parent.GetComponent<ScrollRect>();
            var rowButton = roster.GetComponentsInChildren<Button>().Last();
            var pointer = new PointerEventData(EventSystem.current) { eligibleForClick = true, pointerPress = rowButton.gameObject };
            rowButton.GetComponent<ChoiceRow>().OnPointerDown(pointer);
            scroll.verticalNormalizedPosition = 0;
            await Frames();
            Check(!pointer.eligibleForClick && roster.GetComponentsInChildren<Button>().Any(b => b.name == names.Last()),
                "Scrolled to the last character and cancelled a click on a recycled row.");
            var input = win.GetComponentInChildren<TMP_InputField>();
            input.text = "   trial 037  ";
            Check(roster.GetComponentsInChildren<Button>().Single().name == "Trial 037", "Search finds an off-screen character.");
            input.text = "no results";
            Check(roster.GetComponentsInChildren<Button>().Length == 0, "No stale rows after an empty search.");
            input.text = "";
            await Frames();
            CheckHit(roster.GetComponentsInChildren<Button>().First(b => b.name == "Trial 000"));
            var many = Enumerable.Range(1, 60).Select(i => $"Look {i:00}").ToList();
            int selected = -1;
            UI.Dropdown((RectTransform)win.transform, Field<Button>(win, "normal"), many, i => selected = i);
            await Frames();
            var choices = win.transform.Find("Dismiss outfit dropdown").GetComponentInChildren<ScrollRect>();
            choices.verticalNormalizedPosition = 0;
            await Frames();
            Check(choices.content.childCount <= 9, "Long dropdown uses a bounded number of buttons.");
            CheckHit(choices.content.GetComponentsInChildren<Button>().Single(b => b.name == "Look 60"));
            Click(choices.content, "Look 60");
            Check(selected == 59, "Scrolled dropdown returns the correct option.");
            await Frames();
            await CheckImportWindow(win, c, path);
            Character.loaded.Remove("FoxA");
            Character.loaded.Remove("FoxB");
            foreach (var name in names) Character.loaded.Remove(name);
            if (Field<string>(win, "owner") != owner) Click(win, owner);
            Check(decodes == count, "Opening Modding Tools did not decode wardrobe images.");
            var rules = Field<Dictionary<string, Button>>(win, "rules");
            Check(rules.Count == 11, "Four seasons and seven weather types available.");
            CheckHit(rules["Rain"]);
            rules["Rain"].onClick.Invoke();
            await Frames();
            CheckHit(win.transform.Find("Dismiss outfit dropdown").GetComponentsInChildren<Button>().Single(b => b.name == "Base"));
            Click(win.transform.Find("Dismiss outfit dropdown"), "Base");
            Check(Wardrobes.Get(owner).Rules["Rain"] == Choices.Base, "Weather override saved from the shared screen.");
            Click(win, "Close");
            await Frames();
            AccessTools.Method(ctl.GetType(), "CloseMenu").Invoke(ctl, null);
            await Frames();
            await Gameplay(menu, row, c, path);
            Check(before == Hash(path), "Original character file unchanged at end of run.");
            File.AppendAllText(report, "PASS\n");
            Application.Quit(0);
        }
        catch (Exception ex) { File.AppendAllText(report, "FAIL " + ex + "\n"); Application.Quit(2); }
    }

    private static void CheckNpcDescriptions(NeuralNPC npc)
    {
        string visible = npc.GetFinalCharacterDescription(false);
        string personal = npc.GetFinalCharacterDescription(true);
        Check(visible.Contains(npc.GetFinalName()) && visible.Contains(npc.species) && visible.Contains("blue scarf") &&
            visible.Contains(Player.Instance.playerName) && !visible.Contains("silver key") && !visible.Contains("red cloak") &&
            !visible.Contains("%") && visible.Contains("Personality:"), "NPC public context expands variables and omits private and player details.");
        Check(personal.Contains("silver key") && !personal.Contains("travels with") && !personal.Contains("red cloak") &&
            !personal.Contains("%") && personal.Contains("Personality:"), "NPC private context uses only the private template and native additions.");
    }

    private static void CheckBuiltInNpc()
    {
        var npc = NeuralNPC.neuralNPCs.Values.First(n => !n.IsCustomNPC() && !CustomContentDefinition_NPC.loaded.ContainsKey(n.GetFinalName()));
        var key = npc.GetFinalName();
        var def = new CustomContentDefinition_NPC { customContentName = key, enabled = true, overrideExisting = true,
            customPlayerCharacterDefinitionName = owner };
        CustomContentDefinition_NPC.loaded.Add(key, def);
        try
        {
            CheckNpcDescriptions(npc);
            Check(def.publicCharacterDescription == "" && def.privateCharacterDescription == "",
                "A built-in NPC with no base overrides keeps its original definition intact.");
        }
        finally { CustomContentDefinition_NPC.loaded.Remove(key); }
    }

    private static async Task Gameplay(MainMenuUI menu, CharacterField row, Character c, string path)
    {
        // One NPC shares the player art. A separate NPC uses its own independent
        // character SILC so its portrait can be unloaded while the player is live.
        if (!Character.loaded.TryGetValue("GuestArt", out var second))
        {
            second = (Character)SILCFile.LoadFromPath(path).GetDefinition();
            second.customContentName = "GuestArt";
            second.characterFieldGameObject = menu.characterSelectionUI.transform.GetChild(0).gameObject;
            second.characterSelectionUI = menu.characterSelectionUI;
            new SILCFile(second).SaveToDefinitionsFolder();
            second.Load();
        }
        foreach (var item in Wardrobes.List(second.customContentName)) Wardrobes.Delete(item);
        var alt = new Outfit { customContentName = second.customContentName, Name = "Raincoat", ExpressionsEnabled = false };
        alt.Images[(int)Slot.Down] = second.assets.leftSprite;
        alt.Images[(int)Slot.Portrait] = second.assets.dialogSprite;
        Wardrobes.Save(second, alt);
        Wardrobes.Change(second.customContentName, rules => rules.Default = alt.Id);
        Wardrobes.Change(owner, rules => rules.Rules.Clear());
        var npc = CustomContentDefinition_NPC.loaded["Alexia"];
        string nativePlayer = c.description, nativePublic = npc.publicCharacterDescription, nativePrivate = npc.privateCharacterDescription;
        npc.enabled = true;
        npc.customPlayerCharacterDefinitionName = owner;
        var other = (CustomContentDefinition_NPC)SILCFile.LoadFromPath(Path.Combine(Application.persistentDataPath, "Definitions", "NPC_Alexia.silc")).GetDefinition();
        other.customContentName = "OutfitGuest";
        other.customPlayerCharacterDefinitionName = second.customContentName;
        other.enabled = true;
        other.Load();
        bool started = false;
        menu.OnCharacterCreationFinished += () => started = true;
        Field<Button>(menu, "newGameButton").onClick.Invoke();
        menu.characterSelectionUI.SetIndex(row.transform.GetSiblingIndex());
        Field<TMP_InputField>(menu, "nameInputField").text = "Tester";
        Field<Button>(menu, "finishButton").onClick.Invoke();
        await Wait(() => started && !menu.IsOpen() && !BlackScreen.Instance.IsActive(), "new game");
        await Frames();
        var player = Player.Instance;
        var first = CustomNPCHandler.customNPCHandlers.Single(n => n.customContentName == "Alexia").GetComponent<NeuralNPC>();
        var guest = CustomNPCHandler.customNPCHandlers.Single(n => n.customContentName == "OutfitGuest").GetComponent<NeuralNPC>();
        var mover = first.GetComponent<EntityMover>();
        string playerText = $"A {player.sex.ToNameString()} traveler in a red cloak. {player.pronouns.He().ToUpperFirstLetter()} keeps a map in {player.pronouns.His()} pocket.";
        Check(player.characterDescription == playerText, "Player uses only the physical description with native pronoun and sex expansion.");
        CheckNpcDescriptions(first);
        CheckBuiltInNpc();
        var participants = NeuralNPC.multiDialogParticipants;
        try
        {
            NeuralNPC.multiDialogParticipants = new List<NeuralNPC> { guest, first };
            var context = (string)AccessTools.Method(typeof(NeuralNPC), "GetNPCRelationshipString").Invoke(guest, null);
            Check(context.Contains("blue scarf") && !context.Contains("silver key") && !context.Contains("red cloak"),
                "Another NPC's assembled relationship context uses only the public description.");
        }
        finally { NeuralNPC.multiDialogParticipants = participants; }
        var self = await (Task<string>)AccessTools.Method(typeof(NeuralNPC), "GetEnvironmentString").Invoke(first, new object[] { true });
        Check(self.Contains("silver key") && !self.Contains("travels with"), "The NPC's own environment context receives the private description.");
        Check(c.description == nativePlayer && npc.publicCharacterDescription == nativePublic && npc.privateCharacterDescription == nativePrivate &&
            Field<string>(menu, "characterDescription") == nativePlayer, "Base templates and the player's saved template remain unchanged.");
        int textDecodes = decodes;
        Check(!guest.GetFinalCharacterDescription(false).Contains("blue scarf") && !guest.GetFinalCharacterDescription(true).Contains("silver key")
            && decodes == textDecodes, "An unrelated NPC inherits its own descriptions without decoding dialogue images.");
        Check(player.entityMover.downSprite != c.assets.downSprite && mover.downSprite == player.entityMover.downSprite &&
            player.entityMover.rightSprite == c.assets.rightSprite && player.clothedDialogSprite != c.assets.dialogSprite,
            "New game applied one shared outfit to player and NPC with independent slot fallback.");
        var looks = (Dictionary<string, Outfit>)AccessTools.Field(typeof(OutfitRuntime), "active").GetValue(null);
        c.ClaimLargeAssets(first.gameObject);
        AccessTools.Field(typeof(NeuralNPC), "dialogSprite").SetValue(first, c.assets.dialogSprite);
        AccessTools.Field(typeof(NeuralNPC), "expressionSprites").SetValue(first, c.assets.expressionSprites);
        Check(first.GetDialogSprite() == player.clothedDialogSprite && Field<List<Sprite>>(first, "expressionSprites") == player.expressionSprites,
            "The player and NPC reuse the portrait and expression list for a shared SILC.");
        first.ReleaseLargeAssets();
        Check(player.clothedDialogSprite && looks[owner].Loaded == Parts.Dialogue,
            "Releasing one claim leaves the shared player's images intact.");
        Check(!player.clothedDialogSprite.texture.isReadable && player.entityMover.downSprite.texture.isReadable,
            "Retained readable world pixels but released runtime portrait CPU pixels.");
        var face = player.expressionSprites.First();
        var merged = DialogSpriteExpressionMerger.GenerateMerged(player.clothedDialogSprite, face);
        Check(merged != player.clothedDialogSprite && merged.texture.width == face.texture.width,
            "Native expression merger handles GPU-only portrait and overlay.");
        DialogSpriteExpressionMerger.ClearCache(true);
        Check(looks[second.customContentName].Loaded == Parts.World, "NPC movement loaded with no portraits or expressions.");
        var archive = Wardrobes.PathFor(alt.customContentName, alt.Id);
        File.Move(archive, archive + ".held");
        try
        {
            second.ClaimLargeAssets(guest.gameObject);
            AccessTools.Field(typeof(NeuralNPC), "dialogSprite").SetValue(guest, second.assets.dialogSprite);
            AccessTools.Field(typeof(NeuralNPC), "expressionSprites").SetValue(guest, second.assets.expressionSprites);
            Check(guest.GetDialogSprite() == second.assets.dialogSprite && looks[alt.customContentName].Failed,
                "A temporarily missing archive falls back to the NPC's base portrait.");
            guest.ReleaseLargeAssets();
        }
        finally { File.Move(archive + ".held", archive); }
        second.ClaimLargeAssets(guest.gameObject);
        AccessTools.Field(typeof(NeuralNPC), "dialogSprite").SetValue(guest, second.assets.dialogSprite);
        AccessTools.Field(typeof(NeuralNPC), "expressionSprites").SetValue(guest, second.assets.expressionSprites);
        Check(guest.GetDialogSprite() != second.assets.dialogSprite && Field<List<Sprite>>(guest, "expressionSprites").Count == 0,
            "Next dialogue recovered the outfit and its expression switch.");
        guest.ReleaseLargeAssets();
        Check(looks[second.customContentName].Loaded == Parts.World && looks[second.customContentName].Images[6] == null,
            "Final release dropped portrait textures while preserving movement.");
        if (DialogBox.Instance.isOpen) DialogBox.Instance.CloseBox();
        var world = WorldInfoManager.Instance;
        Sprite original = player.clothedDialogSprite;
        DialogBox.Instance.isOpen = true;
        try
        {
            Wardrobes.Change(owner, rules => rules.Default = Choices.Base);
            OutfitRuntime.Refresh(only: owner);
            await Frames();
            Check(original && player.clothedDialogSprite == original && mover.downSprite != c.assets.downSprite,
                "An open dialogue retains its artwork across a manual change.");
            Check(player.characterDescription == playerText && first.GetFinalCharacterDescription(true).Contains("silver key"),
                "Text stays in sync with artwork while changes are deferred.");
        }
        finally { DialogBox.Instance.isOpen = false; }
        await Frames();
        Check(!original && player.clothedDialogSprite == c.assets.dialogSprite && mover.downSprite == c.assets.downSprite,
            "Closing dialogue applies the pending change and frees old art.");
        string basePlayer = player.characterDescription;
        Check(!basePlayer.Contains("red cloak") && !first.GetFinalCharacterDescription(false).Contains("blue scarf") &&
            !first.GetFinalCharacterDescription(true).Contains("silver key"), "Returning to Base restores all original descriptions.");
        using (var onlyPlayer = new Outfit { customContentName = owner, Name = "Player only",
            Descriptions = OutfitDescriptions.Create("A traveler carrying a book.", "", "") })
        {
            Wardrobes.Save(c, onlyPlayer);
            Wardrobes.Change(owner, rules => rules.Default = onlyPlayer.Id);
            await Frames();
            Check(player.characterDescription == "A traveler carrying a book." && !first.GetFinalCharacterDescription(false).Contains("blue scarf") &&
                player.entityMover.downSprite == c.assets.downSprite, "Player-only text needs no variables and leaves NPCs and inherited images alone.");
            Wardrobes.Delete(onlyPlayer);
        }
        using (var onlyNpc = new Outfit { customContentName = owner, Name = "NPC only",
            Descriptions = OutfitDescriptions.Create("", PublicText, PrivateText) })
        {
            Wardrobes.Save(c, onlyNpc);
            Wardrobes.Change(owner, rules => rules.Default = onlyNpc.Id);
            await Frames();
            Check(player.characterDescription == basePlayer && first.GetFinalCharacterDescription(true).Contains("silver key") &&
                first.GetFinalCharacterDescription(false).Contains("blue scarf"), "NPC-only overrides restore the base player description.");
            Wardrobes.Delete(onlyNpc);
        }
        Wardrobes.Change(owner, rules => rules.Default = id);
        await Frames();
        var unchanged = player.clothedDialogSprite;
        int before = decodes;
        world.currentWeatherName = WeatherName.Fog;
        await Frames();
        Check(before == decodes && unchanged == player.clothedDialogSprite, "Unmatched weather changes do not decode new artwork.");
        Wardrobes.Change(owner, rules => { rules.Rules["Winter"] = Choices.Base; rules.Rules["Rain"] = id; });
        world.currentSeason = Season.Winter;
        world.currentWeatherName = WeatherName.Clear;
        await Frames();
        Check(player.entityMover.downSprite == c.assets.downSprite && mover.downSprite == c.assets.downSprite,
            "Season rule restores the base player and NPC.");
        Check(player.characterDescription == basePlayer && !first.GetFinalCharacterDescription(true).Contains("silver key"),
            "Seasonal Base restores the original text.");
        world.currentWeatherName = WeatherName.Rain;
        await Frames();
        Check(player.entityMover.downSprite != c.assets.downSprite && player.entityMover.downSprite == mover.downSprite,
            "Weather takes priority and refreshes live sprites.");
        Check(player.characterDescription == playerText && first.GetFinalCharacterDescription(false).Contains("blue scarf"),
            "Weather restores the outfit descriptions with the images.");
        if (!PauseMenuManager.Instance.open) PauseMenuManager.Instance.Toggle();
        InventoryUI.Instance.OnRootEnabled();
        await Frames();
        Check(InventoryModTools.TryOpen(Mod.Id + ".game"), "Inventory Mods opens Alternative Outfits.");
        await Capture("game");
        var win = Object.FindObjectOfType<SelectionWindow>();
        await CheckLiveImport(win, second);
        CheckHit(Field<Button>(win, "normal"));
        Click(win, "Automatic");
        var normal = Field<Button>(win, "normal");
        normal.onClick.Invoke();
        Click(win.transform.Find("Dismiss outfit dropdown"), "Base");
        Check(mover.downSprite == c.assets.downSprite && player.clothedDialogSprite == c.assets.dialogSprite, "Live change immediately restores original art.");
        Check(Field<TextMeshProUGUI>(win, "current").text.EndsWith("Wearing Base"), "Live menu shows the actual worn outfit.");
        await Frames();
        normal.onClick.Invoke();
        Click(win.transform.Find("Dismiss outfit dropdown"), "Travel");
        Check(mover.downSprite != c.assets.downSprite && player.clothedDialogSprite != c.assets.dialogSprite, "Live change reapplies an outfit.");
        Click(win, "Close");
        await Frames();
        if (PauseMenuManager.Instance.open) PauseMenuManager.Instance.Toggle();
        Wardrobes.Change(owner, rules => rules.Automatic = true);
        await Frames();
        var save = AccessTools.DeclaredMethod(typeof(SaveUI), "Save");
        save.Invoke(SaveUI.Instance, new[] { Enum.Parse(save.GetParameters()[0].ParameterType, "Quicksave") });
        world.currentWeatherName = WeatherName.Clear;
        await Frames();
        Check(player.entityMover.downSprite == c.assets.downSprite, "Changed the live weather away from the saved outfit.");
        before = decodes;
        bool loaded = false;
        SerializationManager.OnFinishedLoadingSave += () => loaded = true;
        SaveUI.Instance.Continue();
        await Wait(() => loaded && !BlackScreen.Instance.IsActive(), "Continue");
        await Frames();
        Check(world.currentWeatherName == WeatherName.Rain && Player.Instance.entityMover.downSprite != c.assets.downSprite &&
            Player.Instance.clothedDialogSprite != c.assets.dialogSprite, "Save and Continue restored the saved weather and its outfit.");
        Check(decodes - before == 4, $"Continue decoded each required image once ({decodes - before} of 4).");
        var restored = CustomNPCHandler.customNPCHandlers.Single(n => n.customContentName == "Alexia").GetComponent<NeuralNPC>();
        Check(Player.Instance.characterDescription == playerText && restored.GetFinalCharacterDescription(true).Contains("silver key") &&
            !restored.GetFinalCharacterDescription(false).Contains("silver key"), "Continue restores the correct descriptions and privacy.");
        var worn = Player.Instance.clothedDialogSprite;
        var step = Player.Instance.entityMover.downSprite;
        if (DialogBox.Instance.isOpen) DialogBox.Instance.CloseBox();
        if (!PauseMenuManager.Instance.open) PauseMenuManager.Instance.Toggle();
        InventoryUI.Instance.OnRootEnabled();
        await Wait(() => GameObject.Find("Quit to Main Menu")?.GetComponent<Button>()?.IsInteractable() == true, "return button");
        GameObject.Find("Quit to Main Menu").GetComponent<Button>().onClick.Invoke();
        await Frames();
        var modal = GameObject.Find("Quit to Main Menu Confirmation Canvas");
        modal.GetComponentsInChildren<Button>().Single(b => b.GetComponentInChildren<TextMeshProUGUI>().text == "Quit to Main Menu").onClick.Invoke();
        await Wait(() => menu.IsOpen() && !BlackScreen.Instance.IsActive(), "return to menu");
        await Frames(30);
        Check(looks.Count == 0 && !worn && !step && OutfitRuntime.PlayerKey == null, "Returning to the main menu releases all live outfits.");
        Check(Player.Instance.characterDescription != playerText, "Returning to the menu clears the outfit's player description.");
        Field<Button>(menu, "newGameButton").onClick.Invoke();
        menu.characterSelectionUI.SetIndex(row.transform.GetSiblingIndex());
        await Frames();
        Check(row.transform.Find("CharacterSprite").GetComponent<Image>().sprite != c.assets.dialogSprite &&
            row.GetComponentInChildren<ImageAnimator>().sprites[0] != c.assets.downSprite, "The returned selector can load a fresh outfit preview.");
    }
}
