using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlternativeOutfits;

// The scroll content has the height of the complete list, but only the
// viewport and a partial row at each edge need buttons and text meshes.
internal sealed class ChoiceRows
{
    private readonly ScrollRect scroll;
    private readonly RectTransform content;
    private readonly List<string> labels;
    private readonly List<ChoiceRow> pool = new();
    private readonly Action<int> select;
    private readonly float width;
    private readonly bool leftAlign;
    private readonly int stride, pad, limit;
    private int first = -1;
    private string? selected;

    internal ChoiceRows(ScrollRect scroll, List<string> labels, Action<int> select, int stride, int pad, float width, bool leftAlign = false)
    {
        this.scroll = scroll;
        this.labels = labels;
        this.select = select;
        this.width = width;
        this.leftAlign = leftAlign;
        this.stride = stride;
        this.pad = pad;
        content = scroll.content;
        limit = Mathf.CeilToInt(scroll.viewport.rect.height / stride) + 1;
        scroll.onValueChanged.AddListener(_ => Bind());
        Reset();
    }

    internal void Reset()
    {
        // A newly opened folder can have more entries than the previous one.
        while (pool.Count < Mathf.Min(limit, labels.Count))
        {
            ChoiceRow row = null!;
            var button = UI.Button(content, "", pad, 0, width, stride - (pad == 0 ? 2 : 4),
                () => { if (row.Index >= 0) select(row.Index); }, 20);
            row = button.gameObject.AddComponent<ChoiceRow>();
            row.Initialize(button);
            if (leftAlign)
            {
                var text = UI.Caption(button);
                text.alignment = TextAlignmentOptions.MidlineLeft;
                text.margin = new Vector4(12, 0, 12, 0);
            }
            pool.Add(row);
        }
        scroll.StopMovement();
        content.sizeDelta = new Vector2(content.sizeDelta.x, labels.Count * stride + pad * 2);
        content.anchoredPosition = Vector2.zero;
        first = -1;
        Bind();
    }

    internal void Reveal(int index)
    {
        if (index < 0 || index >= labels.Count) return;
        scroll.StopMovement();
        float range = Mathf.Max(0, content.rect.height - scroll.viewport.rect.height);
        content.anchoredPosition = new Vector2(0, Mathf.Clamp(index * stride, 0, range));
        Bind();
    }

    internal void Highlight(string name)
    {
        selected = name;
        foreach (var row in pool) row.Highlight(selected);
    }

    private void Bind()
    {
        int start = Mathf.Clamp(Mathf.FloorToInt(content.anchoredPosition.y / stride), 0, Mathf.Max(0, labels.Count - limit));
        if (start == first) return;
        first = start;
        for (int i = 0; i < pool.Count; i++)
        {
            int index = first + i;
            pool[i].Set(index, index < labels.Count ? labels[index] : null,
                new Vector2(pad, -pad - stride * index), selected);
        }
    }
}

internal sealed class ChoiceRow : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    private Button button = null!;
    private TextMeshProUGUI label = null!;
    private PointerEventData? pressed;
    private Color normal;
    internal int Index { get; private set; } = -1;

    internal void Initialize(Button control)
    {
        button = control;
        label = UI.Caption(button);
        normal = label.color;
    }

    public void OnPointerDown(PointerEventData data) => pressed = data;
    public void OnPointerUp(PointerEventData data) => pressed = null;

    internal void Set(int index, string? value, Vector2 position, string? selected)
    {
        // Scrolling or filtering between pointer-down and pointer-up must
        // never redirect the click to a different character or outfit.
        if (pressed != null && pressed.pointerPress == gameObject) pressed.eligibleForClick = false;
        pressed = null;
        Index = value == null ? -1 : index;
        gameObject.SetActive(value != null);
        if (value == null) return;
        ((RectTransform)transform).anchoredPosition = position;
        name = label.text = value;
        Highlight(selected);
    }

    internal void Highlight(string? selected)
    {
        bool current = selected != null && label.text == selected;
        button.interactable = !current;
        label.color = current ? UI.Gold : normal;
    }
}
