using System;
using System.Collections.Generic;
using Silverpine.ModdingTools;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlternativeOutfits;

internal static class UI
{
    internal static Button Template = null!;
    internal static readonly Color Background = new(0.086f, 0.098f, 0.127f, 1);
    internal static readonly Color Well = new(0.16f, 0.178f, 0.224f, 1);
    internal static readonly Color Gold = new(1f, 0.82f, 0.49f);
    internal static readonly Color Ink = new(0.92f, 0.94f, 0.98f);

    // All rectangles in a panel are measured from its upper left.
    internal static RectTransform Place(Transform t, float x, float y, float w, float h)
    {
        var r = (RectTransform)t;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
        r.localScale = Vector3.one;
        r.sizeDelta = new Vector2(w, h);
        r.anchoredPosition = new Vector2(x, -y);
        return r;
    }

    internal static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
    {
        var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(parent, false);
        return Place(r, x, y, w, h);
    }

    internal static void Fill(RectTransform r, float padding = 0)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.pivot = Vector2.one * 0.5f;
        r.offsetMin = Vector2.one * padding;
        r.offsetMax = Vector2.one * -padding;
    }

    internal static RectTransform Box(Transform parent, string name, float x, float y, float width, float height, Color color)
    {
        var r = Rect(parent, name, x, y, width, height);
        r.gameObject.AddComponent<Image>().color = color;
        return r;
    }

    internal static RectTransform Center(RectTransform r)
    {
        r.anchorMin = r.anchorMax = r.pivot = Vector2.one * 0.5f;
        r.anchoredPosition = Vector2.zero;
        return r;
    }

    internal static Image Preview(Transform parent, float x, float y, float w, float h)
    {
        var image = Rect(parent, "Artwork", x, y, w, h).gameObject.AddComponent<Image>();
        image.rectTransform.pivot = Vector2.one * 0.5f;
        image.rectTransform.anchoredPosition = new Vector2(x + w / 2, -y - h / 2);
        image.preserveAspect = true;
        image.raycastTarget = false;
        image.enabled = false;
        return image;
    }

    internal static void Show(Image image, Sprite? sprite)
    {
        image.sprite = sprite;
        image.enabled = sprite != null;
    }

    private static void Style(TextMeshProUGUI text, float size)
    {
        text.richText = false;
        text.enableWordWrapping = false;
        text.raycastTarget = false;
        text.fontSize = text.fontSizeMax = size;
        text.fontSizeMin = Mathf.Min(15, size);
        text.enableAutoSizing = true;
        text.margin = Vector4.zero;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.alignment = TextAlignmentOptions.Center;
    }

    internal static TextMeshProUGUI Label(Transform parent, string label, float x, float y, float width, float height,
        float size = 22, bool gold = false, bool left = false)
    {
        var text = ModUi.CloneTitle(Template, parent, label, height);
        text.gameObject.SetActive(true);
        text.name = label;
        Place(text.transform, x, y, width, height);
        Style(text, size);
        text.color = gold ? Gold : Ink;
        if (left) text.alignment = TextAlignmentOptions.MidlineLeft;
        return text;
    }

    internal static TextMeshProUGUI Caption(Button button) => button.GetComponentInChildren<TextMeshProUGUI>(true);

    internal static Button Button(Transform parent, string label, float x, float y, float w, float h, Action click, float size = 21)
    {
        var button = ModUi.CloneButton(Template, parent, label, click, h);
        button.name = label;
        Place(button.transform, x, y, w, h);
        var caption = Caption(button);
        Fill(caption.rectTransform, 2);
        Style(caption, size);
        return button;
    }

    internal static Button Drop(Transform parent, string label, float x, float y, float w, float h,
        Func<List<string>> options, Action<int> select)
    {
        Button button = null!;
        button = Button(parent, label, x, y, w, h, () =>
            TrySelection(() => Dropdown((RectTransform)parent, button, options(), select)));
        var caption = Caption(button);
        caption.margin = new Vector4(8, 0, 25, 0);
        for (int i = 0; i < 2; i++)
        {
            var line = Box(button.transform, "Arrow", w - 25 + i * 7, h * 0.5f, 12, 2, caption.color);
            line.GetComponent<Image>().raycastTarget = false;
            line.localRotation = Quaternion.Euler(0, 0, i == 0 ? -40 : 40);
            line.anchoredPosition += new Vector2(0, i == 0 ? 4 : -4);
        }
        return button;
    }

    internal static TMP_InputField Input(Transform parent, string hint, float x, float y, float w, float h, bool multiline = false)
    {
        var box = Box(parent, hint, x, y, w, h, Well);
        box.gameObject.SetActive(false);
        var area = Rect(box, "Viewport", 10, 2, w - 20, h - 4);
        area.gameObject.AddComponent<RectMask2D>();
        TextMeshProUGUI Text(string value)
        {
            var t = Label(area, value, 0, 0, w - 20, h - 4, 21, left: true);
            Fill(t.rectTransform);
            t.enableAutoSizing = false;
            t.overflowMode = TextOverflowModes.Overflow;
            if (multiline)
            {
                t.alignment = TextAlignmentOptions.TopLeft;
                t.margin = new Vector4(2, 5, 2, 5);
                t.enableWordWrapping = true;
                t.fontSize = 19;
            }
            return t;
        }
        var text = Text("");
        var placeholder = Text(hint);
        placeholder.color = new Color(1, 1, 1, 0.55f);
        var input = box.gameObject.AddComponent<TMP_InputField>();
        input.targetGraphic = box.GetComponent<Image>();
        input.textViewport = area;
        input.textComponent = text;
        input.placeholder = placeholder;
        input.richText = false;
        input.characterLimit = multiline ? 0 : 40;
        input.lineType = multiline ? TMP_InputField.LineType.MultiLineSubmit : TMP_InputField.LineType.SingleLine;
        input.navigation = new Navigation { mode = Navigation.Mode.None };
        box.gameObject.SetActive(true);
        return input;
    }

    internal static void Dismiss(Transform? obj)
    {
        if (obj == null) return;
        obj.name = "Closing";
        obj.gameObject.SetActive(false);
        Object.Destroy(obj.gameObject);
    }

    private static void TrySelection(Action choose)
    {
        try { choose(); }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning(ex);
            if (UpperNotificationUI.Instance != null)
                UpperNotificationUI.Instance.OneOff("Could not select the outfit. " + ex.Message);
        }
    }

    internal static void Scrollbar(ScrollRect scroll, float x, float y, float height)
    {
        var track = Box(scroll.transform, "Scrollbar", x, y, 12, height, new Color(0, 0, 0, 0.3f));
        var handle = Box(track, "Handle", 0, 0, 0, 0, Gold);
        Fill(handle);
        var bar = track.gameObject.AddComponent<Scrollbar>();
        bar.handleRect = handle;
        bar.targetGraphic = handle.GetComponent<Image>();
        bar.direction = UnityEngine.UI.Scrollbar.Direction.BottomToTop;
        bar.navigation = new Navigation { mode = Navigation.Mode.None };
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
    }

    // A button-based dropdown allows the sole option ("Create New") to
    // trigger an action even without a selection change.
    internal static void Dropdown(RectTransform panel, Button source, List<string> labels, Action<int> choose,
        Action? cancel = null)
    {
        Dismiss(panel.Find("Dismiss outfit dropdown"));
        if (labels.Count == 0) return;
        var r = (RectTransform)source.transform;
        var rect = RectTransformUtility.CalculateRelativeRectTransformBounds(panel, r);
        float w = Mathf.Max(r.rect.width, 254);
        float h = Mathf.Min(labels.Count, 7) * 43 + 10;
        float x = Mathf.Clamp(rect.min.x - panel.rect.xMin, 0, panel.rect.width - w);
        float y = panel.rect.yMax - rect.min.y;
        if (y + h > panel.rect.height) y -= r.rect.height + h;
        var shield = Box(panel, "Dismiss outfit dropdown", 0, 0, 0, 0, Color.clear);
        Fill(shield, -3000);
        shield.gameObject.AddComponent<Button>().onClick.AddListener(() =>
        {
            Dismiss(shield);
            cancel?.Invoke();
        });
        var popup = Box(shield, "Outfit choices", 3000 + x, 3000 + y, w, h, Background);
        var viewport = Rect(popup, "Viewport", 4, 4, w - 8, h - 8);
        viewport.gameObject.AddComponent<RectMask2D>();
        var content = Rect(viewport, "Options", 0, 0, w - 8, labels.Count * 43);
        var scroll = popup.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.scrollSensitivity = 42;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        bool overflow = labels.Count > 7;
        if (overflow) Scrollbar(scroll, w - 16, 4, h - 8);
        _ = new ChoiceRows(scroll, labels, index =>
        {
            if (source == null || !source.isActiveAndEnabled) { Dismiss(shield); return; }
            Dismiss(shield);
            TrySelection(() => choose(index));
        }, 43, 0, w - (overflow ? 24 : 8));
    }
}
