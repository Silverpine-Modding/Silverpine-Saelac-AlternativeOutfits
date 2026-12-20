using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Character = CustomContentDefinition_PlayerCharacter;
using Object = UnityEngine.Object;

namespace AlternativeOutfits;

// The order is also the on-disk order. Put world sprites first so walking
// around never requires a read through the portrait or expression payloads.
internal enum Slot { Down, Left, Up, Right, Idle, Unclothed, Portrait, Alternate }
internal enum Parts { Header, World, Preview, Dialogue, Editor, Import }

internal sealed class Outfit : CustomContentDefinition, IDisposable
{
    internal string Id;
    internal Outfit() { Id = Guid.NewGuid().ToString("N"); }
    internal Outfit(string owner, string id) { customContentName = owner; Id = id; }
    internal static readonly Outfit Base = new("", Choices.Base);
    internal string Name = "";
    internal OutfitDescriptions? Descriptions;
    internal bool ExpressionsEnabled = true;
    internal bool CustomPlacement;
    internal Vector2 Offset;
    internal float Scale = 1;
    internal readonly Sprite?[] Images = new Sprite?[8];
    internal readonly List<Sprite> Expressions = new();
    private readonly HashSet<Sprite> owned = new();
    // Only a draft retains the source bytes. The editor changes names,
    // references and placement, never pixels within an existing sprite.
    private Dictionary<Sprite, byte[]>? sources;
    private List<Sprite>? runtimeFaces;
    internal Parts Loaded { get; private set; }
    internal bool Failed { get; private set; }

    internal Sprite? Image(Slot slot, Character c, Sex sex)
    {
        var image = Images[(int)slot];
        if (image != null) return image;
        return slot switch
        {
            Slot.Down => c.assets.downSprite,
            Slot.Left => c.assets.leftSprite,
            Slot.Up => c.assets.upSprite,
            Slot.Right => c.assets.rightSprite,
            Slot.Idle => c.assets.smallSprite,
            Slot.Unclothed => c.smallNudeSprites.TryGetValue(sex, out var small) ? small : c.assets.smallSprite,
            Slot.Portrait => c.assets.dialogSprite,
            _ => c.dialogNudeSprite
        };
    }

    internal Sprite[] Directions(Character c) => new[] {
        Image(Slot.Down, c, default)!, Image(Slot.Left, c, default)!,
        Image(Slot.Up, c, default)!, Image(Slot.Right, c, default)!
    };

    internal Vector2 Placement(Character c) => CustomPlacement ? Offset :
        new Vector2(c.assets.dialogSpriteOffsetX, c.assets.dialogSpriteOffsetY);

    internal static bool Fits(Sprite image, Sprite? portrait) => portrait != null &&
        image.texture.width == portrait.texture.width && image.texture.height <= portrait.texture.height;

    private static string Key(string name)
    {
        return name.Substring(name.LastIndexOf('_') + 1).Trim().ToUpperFirstLetter().SpaceCamelCase();
    }

    internal List<Sprite> Faces(Character c)
    {
        if (this == Base) return c.assets.expressionSprites;
        if (runtimeFaces != null) return runtimeFaces;
        var result = new List<Sprite>();
        // Silverpine shares the expression list between all users of a
        // character until the last release. Never cache editable drafts.
        if (Loaded == Parts.Dialogue) runtimeFaces = result;
        if (!ExpressionsEnabled) return result;
        var portrait = Image(Slot.Portrait, c, default);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Silverpine matches expressions by the last component of the sprite name.
        // A partial expression set replaces only matching base expressions.
        foreach (var sprite in Expressions.Concat(c.assets.expressionSprites))
            if (sprite != null && Fits(sprite, portrait) && names.Add(Key(sprite.name))) result.Add(sprite);
        return result;
    }

    private void ValidateName()
    {
        Name = Name.Trim();
        if (Name.Length == 0 || Name.Length > 40 || Name.Any(char.IsControl) || Name.Contains('<') || Name.Contains('>'))
            throw new InvalidDataException("Enter an outfit name of 1 to 40 characters.");
        if (new[] { "Base", "Inherit", "Create New" }.Contains(Name, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a different outfit name.");
    }

    internal void Validate(Character c)
    {
        ValidateName();
        ValidatePlacement();
        Descriptions?.Validate();
        if (Expressions.Count > 16) throw new InvalidDataException("Use at most 16 custom expressions.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var face in Expressions)
        {
            if (face == null || face.name.Length > 256 || Key(face.name).Length == 0 || !names.Add(Key(face.name)))
                throw new InvalidDataException("Use a different, nonempty name for each expression.");
            if (ExpressionsEnabled && !Fits(face, Image(Slot.Portrait, c, default)))
                throw new InvalidDataException($"Check the size of {face.name} against the portrait.");
        }
    }

    private void ValidatePlacement()
    {
        if (!(Scale > 0 && Scale <= 10) || !(Math.Abs(Offset.x) < 100000 && Math.Abs(Offset.y) < 100000))
            throw new InvalidDataException("Invalid portrait position or scale.");
    }

    // Keep the original payload for art-only outfits. Version 2 places
    // descriptions after the common header and before the first image.
    public override void Serialize(BinaryWriter writer)
    {
        writer.Write(Descriptions == null ? 1 : 2);
        writer.Write(customContentName);
        writer.Write(Id);
        writer.Write(Name);
        writer.Write(ExpressionsEnabled);
        writer.Write(CustomPlacement);
        writer.Write(Offset.x);
        writer.Write(Offset.y);
        writer.Write(Scale);
        Descriptions?.Write(writer);
        foreach (var image in Images) WriteImage(writer, image);
        writer.Write(Expressions.Count);
        foreach (var face in Expressions)
        {
            writer.Write(face.name);
            WriteImage(writer, face);
        }
    }

    private void WriteImage(BinaryWriter writer, Sprite? sprite)
    {
        if (sprite == null) { writer.Write(0); return; }
        if (sources == null || !sources.TryGetValue(sprite, out var bytes))
        {
            bytes = sprite.texture.EncodeToPNG();
            CheckPng(bytes);
        }
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }

    internal void Read(BinaryReader reader, Parts parts, int version)
    {
        Name = Wardrobes.ReadText(reader);
        ExpressionsEnabled = reader.ReadBoolean();
        CustomPlacement = reader.ReadBoolean();
        Offset = new Vector2(reader.ReadSingle(), reader.ReadSingle());
        Scale = reader.ReadSingle();
        ValidateName();
        ValidatePlacement();
        if (parts == Parts.Header) return;
        Descriptions = version == 2 ? OutfitDescriptions.Read(reader) : null;
        byte[]? scratch = null;
        if (parts == Parts.Import)
        {
            InspectImages(reader, ref scratch);
            return;
        }
        int count = parts == Parts.World ? 6 : parts == Parts.Preview ? 7 : 8;
        for (int i = 0; i < count; i++)
        {
            int length = ReadLength(reader);
            if (length == 0) continue;
            if (Images[i] != null || (parts == Parts.Preview && (i == (int)Slot.Idle || i == (int)Slot.Unclothed)))
            {
                Skip(reader, length, ref scratch);
                continue;
            }
            Images[i] = Decode(ReadImage(reader, length), (Slot)i, ((Slot)i).ToString(), parts);
        }
        if (parts >= Parts.Dialogue && (ExpressionsEnabled || parts == Parts.Editor))
        {
            int n = reader.ReadInt32();
            if (n < 0 || n > 16) throw new InvalidDataException("Invalid expression count.");
            for (int i = 0; i < n; i++)
            {
                var name = Wardrobes.ReadText(reader);
                if (string.IsNullOrWhiteSpace(name) || name.Length > 256)
                    throw new InvalidDataException("Invalid expression name.");
                Expressions.Add(Decode(ReadImage(reader, ReadLength(reader)), Slot.Portrait, name, parts));
            }
        }
        Loaded = parts;
    }

    // Check every slot (including disabled expressions) without creating
    // textures or keeping full PNGs in memory. Import never changes the bytes.
    private void InspectImages(BinaryReader reader, ref byte[]? scratch)
    {
        (int width, int height) portrait = default;
        for (int i = 0; i < Images.Length; i++)
        {
            int length = ReadLength(reader);
            if (length == 0) continue;
            var size = InspectPng(reader, length, ref scratch);
            if (i == (int)Slot.Portrait) portrait = size;
        }
        int count = reader.ReadInt32();
        if (count < 0 || count > 16) throw new InvalidDataException("Invalid expression count.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < count; i++)
        {
            string name = Wardrobes.ReadText(reader);
            string key = Key(name);
            if (name.Length > 256 || key.Length == 0 || !names.Add(key))
                throw new InvalidDataException("Invalid or duplicate expression name.");
            var face = InspectPng(reader, ReadLength(reader), ref scratch);
            if (ExpressionsEnabled && portrait.width != 0 && (face.width != portrait.width || face.height > portrait.height))
                throw new InvalidDataException("Expression dimensions do not match this outfit's portrait.");
        }
        if (reader.BaseStream.ReadByte() != -1) throw new InvalidDataException("Unexpected trailing outfit data.");
    }

    private static (int width, int height) InspectPng(BinaryReader reader, int length, ref byte[]? scratch)
    {
        if (length < 45) throw new InvalidDataException("Incomplete outfit image.");
        var header = reader.ReadBytes(33);
        CheckPng(header);
        Skip(reader, length - 45, ref scratch);
        if (reader.ReadUInt32() != 0 || reader.ReadUInt64() != 0x826042AE444E4549UL)
            throw new InvalidDataException("Missing PNG end marker.");
        return (Dimension(header, 16), Dimension(header, 20));
    }

    private const int MaxImage = 128 * 1024 * 1024;
    private static int ReadLength(BinaryReader reader)
    {
        int length = reader.ReadInt32();
        if (length < 0 || length > MaxImage) throw new InvalidDataException("Invalid PNG length.");
        return length;
    }

    private static byte[] ReadImage(BinaryReader reader, int length)
    {
        var data = reader.ReadBytes(length);
        if (data.Length != length) throw new EndOfStreamException();
        return data;
    }

    private static void Skip(BinaryReader reader, int n, ref byte[]? buffer)
    {
        buffer ??= new byte[8192];
        while (n > 0)
        {
            int read = reader.Read(buffer, 0, Math.Min(n, buffer.Length));
            if (read == 0) throw new EndOfStreamException();
            n -= read;
        }
    }

    private static int Dimension(byte[] png, int i) => png[i] << 24 | png[i+1] << 16 | png[i+2] << 8 | png[i+3];

    private static void CheckPng(byte[] png)
    {
        if (png == null || png.Length < 33 || png.Length > MaxImage ||
            BitConverter.ToUInt64(png, 0) != 0x0A1A0A0D474E5089UL ||
            BitConverter.ToUInt64(png, 8) != 0x524448490D000000UL)
            throw new InvalidDataException("Choose a valid PNG up to 128 MB.");
        int limit = Mathf.Min(8192, SystemInfo.maxTextureSize);
        for (int i = 16; i <= 20; i += 4)
        {
            int size = Dimension(png, i);
            if (size < 1 || size > limit) throw new InvalidDataException($"PNG dimensions must be 1 to {limit} pixels.");
        }
    }

    internal void Import(Slot slot, string path)
    {
        if (new FileInfo(path).Length > MaxImage) throw new InvalidDataException("PNG exceeds 128 MB.");
        var sprite = Decode(File.ReadAllBytes(path), slot, Path.GetFileNameWithoutExtension(path), Parts.Editor);
        Set(slot, sprite);
    }

    internal void Set(Slot slot, Sprite? sprite)
    {
        var old = Images[(int)slot];
        Images[(int)slot] = sprite;
        if (old != sprite) Free(old);
    }

    // GLB frames and newly picked facial overlays are registered with
    // Silverpine's orphan collector. Move only the exact new sprites to
    // this draft, so closing it can release them without a global sweep
    // (which would also delete unsaved art in the native character editor).
    private static readonly System.Reflection.FieldInfo NativeSprites =
        AccessTools.Field(typeof(CustomPlayerCharacterDefinitionSpriteLoader), "loadedSprites");

    internal void Adopt(Sprite sprite)
    {
        if (sprite != null && NativeSprites?.GetValue(null) is List<Sprite> native && native.Remove(sprite))
            owned.Add(sprite);
    }

    internal void SyncExpressions(Sprite[] previous)
    {
        foreach (var sprite in previous)
            if (!Expressions.Contains(sprite)) Free(sprite);
        foreach (var sprite in Expressions)
            if (Array.IndexOf(previous, sprite) < 0) Adopt(sprite);
    }

    // Do not register these with the base sprite loader. Its orphan collector
    // only understands native definitions and would destroy a live override.
    private Sprite Decode(byte[] png, Slot slot, string name, Parts parts)
    {
        CheckPng(png);
        bool world = slot < Slot.Portrait;
        Texture2D texture = new(2, 2, TextureFormat.RGBA32, false);
        try
        {
            // Silverpine reads pixels from world sprites (e.g. Bioluminescence).
            // Full-rect preview and dialogue art only needs a GPU copy.
            if (!texture.LoadImage(png, markNonReadable: !world && parts != Parts.Editor))
                throw new InvalidDataException("Failed to decode " + name);
            texture.filterMode = world ? FilterMode.Point : FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.name = "Outfit_" + name;
            var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, world ? 16f / texture.height : 0.5f), 32, 0,
                world ? SpriteMeshType.Tight : SpriteMeshType.FullRect);
            sprite.name = name;
            owned.Add(sprite);
            if (parts == Parts.Editor) (sources ??= new())[sprite] = png;
            return sprite;
        }
        catch { Object.Destroy(texture); throw; }
    }

    internal void Ensure(Parts parts)
    {
        if (Loaded >= parts || Failed) return;
        try { Wardrobes.Read(this, parts); }
        catch (Exception ex)
        {
            CustomPlacement = false;
            ExpressionsEnabled = true;
            if (Loaded >= Parts.World) ReleaseLarge();
            else Dispose();
            Failed = true;
            Plugin.Log.LogWarning($"Could not load {customContentName} outfit {Id}. Using base art. {ex.Message}");
        }
    }

    private void Free(Sprite? sprite)
    {
        if (sprite == null || !owned.Remove(sprite)) return;
        sources?.Remove(sprite);
        Object.Destroy(sprite.texture);
        Object.Destroy(sprite);
    }

    internal void ReleaseLarge()
    {
        // A transient read failure should not block future dialogue claims.
        Failed = false;
        runtimeFaces = null;
        Set(Slot.Portrait, null);
        Set(Slot.Alternate, null);
        foreach (var face in Expressions) Free(face);
        Expressions.Clear();
        if (Loaded > Parts.World) Loaded = Parts.World;
    }

    public void Dispose()
    {
        foreach (var sprite in owned.ToArray()) Free(sprite);
        sources = null;
        runtimeFaces = null;
        Array.Clear(Images, 0, Images.Length);
        Expressions.Clear();
        Loaded = Parts.Header;
    }
}
