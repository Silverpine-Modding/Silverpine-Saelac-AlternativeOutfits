using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AlternativeOutfits;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Character = CustomContentDefinition_PlayerCharacter;
using Object = UnityEngine.Object;

public sealed partial class RuntimeChecks
{
    private static void CheckLegacyName()
    {
        string named = Wardrobes.PathFor(owner, id);
        string legacy = Path.Combine(Path.GetDirectoryName(named), "Outfit_" + id + ".silc");
        Check(Path.GetFileName(named) == "Outfit_Travel_" + id + ".silc", "Saved filename includes the outfit name and stable ID.");
        string hash = Hash(named);
        int before = decodes;
        File.Move(named, legacy);
        Check(Wardrobes.Pick(owner, null, WeatherName.None) == id, "Legacy ID-only filenames still resolve on cold load.");
        var header = Wardrobes.List(owner).Single();
        Check(!File.Exists(legacy) && File.Exists(named) && Hash(named) == hash && header.Id == id &&
            decodes == before && Wardrobes.Get(owner).Default == id,
            "Listing a legacy outfit migrates its name without rewriting bytes or losing the default.");
    }

    private static void CheckRename(Character c, Outfit extra)
    {
        string first = Wardrobes.PathFor(owner, extra.Id);
        Wardrobes.Change(owner, rules => rules.Rules["Winter"] = extra.Id);
        using var draft = new Outfit(owner, extra.Id);
        Wardrobes.Read(draft, Parts.Editor);
        draft.Name = "Occupied";
        string occupied = Path.Combine(Path.GetDirectoryName(first), "Outfit_Occupied_" + extra.Id + ".silc");
        Directory.CreateDirectory(occupied);
        bool blocked = false;
        try { Wardrobes.Save(c, draft); }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { blocked = true; }
        finally { Directory.Delete(occupied); }
        Check(blocked && File.Exists(first) && Wardrobes.List(owner).Single(o => o.Id == extra.Id).Name == "Test copy",
            "A failed rename restores the previous filename and data.");
        draft.Name = "Trail / Rain: Day_1";
        Wardrobes.Save(c, draft);
        string second = Wardrobes.PathFor(owner, extra.Id);
        Check(!File.Exists(first) && File.Exists(second) && Path.GetFileName(second) == $"Outfit_Trail _ Rain_ Day_1_{extra.Id}.silc" &&
            Wardrobes.List(owner).Single(o => o.Id == extra.Id).Name == draft.Name,
            "Rename sanitizes the filename only and leaves a single copy.");
        draft.Name = "trail / Rain: Day_1";
        Wardrobes.Save(c, draft);
        Check(Directory.EnumerateFiles(Path.GetDirectoryName(first), "*_" + extra.Id + ".silc").Single().Contains("Outfit_trail"),
            "Case-only changes rename the file on Windows.");
        draft.Name = "Test copy";
        Wardrobes.Save(c, draft);
        Check(File.Exists(first) && Wardrobes.Pick(owner, Season.Winter, WeatherName.Clear) == extra.Id &&
            Wardrobes.Get(owner).Default == id, "Renaming preserves season assignments and the default.");
    }

    private static void AddFoxCharacters(Character example)
    {
        foreach (string name in new[] { "FoxA", "FoxB" })
        {
            Character.loaded.Add(name, new Character { customContentName = name, assets = example.assets });
            foreach (var file in Wardrobes.List(name)) Wardrobes.Delete(file);
        }
    }

    private static string WriteFixture(Outfit outfit, string fileName)
    {
        Directory.CreateDirectory(Wardrobes.Inbox);
        string file = Path.Combine(Wardrobes.Inbox, fileName);
        using var writer = new BinaryWriter(File.Create(file));
        new SILCFile(outfit).Serialize(writer);
        return file;
    }

    private static async Task CheckImportWindow(SelectionWindow window, Character example, string playerSilc)
    {
        using var fox = new Outfit { customContentName = "FoxB", Name = "Winter coat", ExpressionsEnabled = false,
            Descriptions = OutfitDescriptions.Create(PlayerText, PublicText, PrivateText) };
        fox.Images[(int)Slot.Down] = example.assets.downSprite;
        // The parallel loader already released the example's large art.
        // Use small, resident PNGs so preparing this fixture needs no claim.
        fox.Images[(int)Slot.Portrait] = example.assets.leftSprite;
        fox.Expressions.Add(example.assets.rightSprite);
        string source = WriteFixture(fox, "Outfit_FoxA.silc");
        string missing = WriteFixture(new Outfit { customContentName = "FoxC", Name = "Missing coat" }, "Unknown.silc");
        string other = WriteFixture(new Outfit { customContentName = "FoxA", Name = "Other" }, "Other.silc");
        string duplicate = WriteFixture(new Outfit { customContentName = "FoxB", Name = "WINTER COAT" }, "Duplicate.silc");
        int before = decodes;
        var expected = Wardrobes.Inspect(source);
        var broken = Path.Combine(Wardrobes.Inbox, "Incomplete.silc");
        var contents = File.ReadAllBytes(source);
        File.WriteAllBytes(broken, contents.Take(contents.Length - 10).ToArray());
        bool rejected = false;
        try { Wardrobes.Import(broken, expected); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected && Wardrobes.List("FoxB").Count == 0, "A truncated download leaves no installed file.");
        var search = Field<TMP_InputField>(window, "search");
        search.text = "FoxA";
        Click(window, "FoxA");
        Check(Field<string>(window, "owner") == "FoxA", "FoxA is selected and the search hides FoxB.");
        CheckHit(window.GetComponentsInChildren<Button>().Single(b => b.name == "Import outfit"));
        Click(window, "Import outfit");
        await Frames();
        var browser = Object.FindObjectOfType<ImportWindow>();
        var confirm = Field<Button>(browser, "confirm");
        var status = Field<TextMeshProUGUI>(browser, "status");
        var path = Field<TMP_InputField>(browser, "path");
        Click(browser, Path.GetFileName(missing));
        Check(!confirm.interactable && status.text.Contains("FoxC"), "A missing character is identified and cannot be redirected to FoxA.");
        path.text = playerSilc;
        Click(browser, "Go");
        Check(!confirm.interactable, "A regular player SILC cannot be imported as an outfit.");
        Click(browser, "Imports");
        CheckHit(browser.GetComponentsInChildren<Button>().Single(b => b.name == Path.GetFileName(source)));
        Click(browser, Path.GetFileName(source));
        Check(confirm.interactable && status.text.Contains("Winter coat") && status.text.Contains("FoxB"),
            "A renamed file advertising FoxA previews the embedded owner FoxB.");
        CheckHit(confirm);
        await Capture("import");
        File.Copy(other, source, true);
        Click(browser, "Import");
        Check(!confirm.interactable && status.text.Contains("changed") && Wardrobes.List("FoxA").Count == 0,
            "Replacing a previewed file cannot redirect the confirmed import.");
        WriteFixture(fox, Path.GetFileName(source));
        string hash = Hash(source);
        Click(browser, Path.GetFileName(source));
        Click(browser, "Import");
        await Frames();
        Check(Wardrobes.List("FoxA").Count == 0 && Wardrobes.List("FoxB").Single().Id == fox.Id &&
            Field<string>(window, "owner") == "FoxB" && search.text == "",
            "With FoxA selected the outfit went only to FoxB and the menu switched to FoxB.");
        string installed = Wardrobes.PathFor("FoxB", fox.Id);
        Check(Path.GetFileName(installed) == $"Outfit_Winter coat_{fox.Id}.silc" && Hash(installed) == hash &&
            Hash(source) == hash && Wardrobes.Get("FoxB").Default == Choices.Base && before == decodes,
            "Import preserves the source bytes, creates a named copy and decodes no images.");
        Click(window, "Import outfit");
        await Frames();
        browser = Object.FindObjectOfType<ImportWindow>();
        confirm = Field<Button>(browser, "confirm");
        status = Field<TextMeshProUGUI>(browser, "status");
        Click(browser, Path.GetFileName(source));
        Check(!confirm.interactable && status.text.Contains("already installed"), "Duplicate ID cannot overwrite an installed outfit.");
        Click(browser, Path.GetFileName(duplicate));
        Check(!confirm.interactable && status.text.Contains("already has") && Hash(installed) == hash, "Duplicate name keeps the installed file intact.");
        Click(browser, "Cancel");
        await Frames();
        search.text = owner;
        Click(window, owner);
        search.text = "";
        Check(Field<string>(window, "owner") == owner, "The character roster remains usable after cancelling import.");
        Wardrobes.Delete(Wardrobes.List("FoxB").Single());
    }

    private static async Task CheckLiveImport(SelectionWindow window, Character target)
    {
        using var sample = new Outfit { customContentName = target.customContentName, Name = "Green hood" };
        string source = WriteFixture(sample, "Outfit_" + sample.Id + ".silc");
        string current = Wardrobes.Get(target.customContentName).Default;
        int before = decodes;
        Click(window, "Import outfit");
        await Frames();
        var browser = Object.FindObjectOfType<ImportWindow>();
        Field<TMP_InputField>(browser, "path").text = "\"" + source + "\"";
        Click(browser, "Go");
        CheckHit(Field<Button>(browser, "confirm"));
        Click(browser, "Import");
        await Frames();
        Check(Field<string>(window, "owner") == target.customContentName && Wardrobes.List(target.customContentName).Any(o => o.Id == sample.Id) &&
            Wardrobes.Get(target.customContentName).Default == current && decodes == before, "The live menu imports a legacy art-only SILC from a pasted path and preserves the default.");
        Wardrobes.Delete(sample);
        Click(window, owner);
    }
}
