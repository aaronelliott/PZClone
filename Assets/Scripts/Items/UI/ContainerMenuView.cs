using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Items.UI
{
    public enum MenuSide
    {
        Left,
        Right,
    }

    /// <summary>One line in a panel: a group of identical items.</summary>
    public struct MenuRow
    {
        public string label;
        public string encumbrance;
        public Sprite icon;
    }

    /// <summary>
    /// The container menu's screen: two panels at the sides (the centre stays clear), a tab bar over the right
    /// panel, a message line and a hint line. Built entirely from code with uGUI, so there is nothing to set
    /// up in a scene. Rows are Buttons with explicit navigation: up / down within a panel, left / right to the
    /// other panel. ContainerMenu drives it; this class only draws and reports which row was submitted.
    /// </summary>
    public class ContainerMenuView : MonoBehaviour
    {
        private const float PanelWidth = 540f;
        private const float RowHeight = 42f;
        private const int FontSize = 22;

        private static readonly Color TextColor = new Color(0.92f, 0.92f, 0.9f);
        private static readonly Color DimTextColor = new Color(0.62f, 0.62f, 0.6f);

        private class Panel
        {
            public RectTransform root;
            public Image background;
            public Text title;
            public Text encumbrance;
            public Text tabs;
            public RectTransform viewport;
            public RectTransform content;
            public readonly List<Button> rows = new List<Button>();
            public int rowCount; // rows in use; at least 1 (the "empty" placeholder)
            public bool isEmpty; // showing only the placeholder
        }

        private Panel left;
        private Panel right;
        private Text message;
        private Text hints;
        private Font font;
        private Color warningColor;
        private float messageHideTime;

        // Row object -> where it is, for reading the EventSystem's selection back.
        private readonly Dictionary<GameObject, (MenuSide side, int index)> rowLookup =
            new Dictionary<GameObject, (MenuSide, int)>();

        /// <summary>Raised when a row is pressed (A / Enter, or a click). Index -1 means the empty placeholder.</summary>
        public event Action<MenuSide, int> RowSubmitted;

        public static ContainerMenuView Create(float panelOpacity, Color warningColor)
        {
            var root = new GameObject("Container Menu", typeof(RectTransform));
            var view = root.AddComponent<ContainerMenuView>();
            view.Build(panelOpacity, warningColor);
            root.SetActive(false);
            return view;
        }

        public bool Visible
        {
            get => gameObject.activeSelf;
            set => gameObject.SetActive(value);
        }

        public float PanelOpacity
        {
            set
            {
                SetOpacity(left, value);
                SetOpacity(right, value);
            }
        }

        private static void SetOpacity(Panel panel, float opacity)
        {
            Color c = panel.background.color;
            c.a = Mathf.Clamp01(opacity);
            panel.background.color = c;
        }

        // ---------------------------------------------------------------- drawing

        public void ShowPanel(MenuSide side, string title, string encumbrance, bool warning, IReadOnlyList<MenuRow> rows)
        {
            Panel panel = side == MenuSide.Left ? left : right;
            panel.title.text = title;
            panel.encumbrance.text = encumbrance;
            panel.encumbrance.color = warning ? warningColor : TextColor;

            int count = Mathf.Max(1, rows.Count);
            while (panel.rows.Count < count)
            {
                panel.rows.Add(CreateRow(panel, side, panel.rows.Count));
            }

            for (int i = 0; i < panel.rows.Count; i++)
            {
                Button row = panel.rows[i];
                bool used = i < count;
                row.gameObject.SetActive(used);
                if (!used)
                {
                    continue;
                }

                Text label = row.transform.Find("Label").GetComponent<Text>();
                Text weight = row.transform.Find("Encumbrance").GetComponent<Text>();
                Image icon = row.transform.Find("Icon").GetComponent<Image>();

                if (rows.Count == 0)
                {
                    label.text = "(empty)";
                    label.color = DimTextColor;
                    weight.text = "";
                    icon.enabled = false;
                }
                else
                {
                    MenuRow data = rows[i];
                    label.text = data.label;
                    label.color = TextColor;
                    weight.text = data.encumbrance;
                    icon.sprite = data.icon;
                    icon.enabled = data.icon != null;
                }
            }

            panel.rowCount = count;
            panel.isEmpty = rows.Count == 0;
            panel.content.sizeDelta = new Vector2(0f, count * RowHeight);
            RelinkNavigation();
        }

        /// <summary>The right panel's tab bar. Shows nothing when there is only one source.</summary>
        public void ShowTabs(IReadOnlyList<string> names, int current)
        {
            if (names.Count <= 1)
            {
                right.tabs.text = "";
                return;
            }

            var parts = new List<string>(names.Count);
            for (int i = 0; i < names.Count; i++)
            {
                parts.Add(i == current ? $"<b><color=#FFD866>{names[i]}</color></b>" : names[i]);
            }
            right.tabs.text = "LB <   " + string.Join("   |   ", parts) + "   > RB";
        }

        public void ShowMessage(string text, float seconds)
        {
            message.text = text;
            messageHideTime = Time.unscaledTime + seconds;
        }

        public void ClearMessage()
        {
            message.text = "";
        }

        // ---------------------------------------------------------------- selection

        public void Select(MenuSide side, int index)
        {
            Panel panel = side == MenuSide.Left ? left : right;
            index = Mathf.Clamp(index, 0, panel.rowCount - 1);
            GameObject row = panel.rows[index].gameObject;
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(row);
            }
        }

        /// <summary>The row the EventSystem has selected, if it is one of this menu's rows.</summary>
        public bool TryGetSelection(out MenuSide side, out int index)
        {
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected != null && selected.activeInHierarchy && rowLookup.TryGetValue(selected, out var where))
            {
                side = where.side;
                index = where.index;
                return true;
            }
            side = MenuSide.Left;
            index = 0;
            return false;
        }

        private void LateUpdate()
        {
            if (message.text.Length > 0 && Time.unscaledTime >= messageHideTime)
            {
                message.text = "";
            }

            if (TryGetSelection(out MenuSide side, out int index))
            {
                KeepRowVisible(side == MenuSide.Left ? left : right, index);
            }
        }

        private static void KeepRowVisible(Panel panel, int index)
        {
            float viewHeight = panel.viewport.rect.height;
            float scroll = panel.content.anchoredPosition.y;
            float rowTop = index * RowHeight;
            if (rowTop < scroll)
            {
                scroll = rowTop;
            }
            else if (rowTop + RowHeight > scroll + viewHeight)
            {
                scroll = rowTop + RowHeight - viewHeight;
            }
            float maxScroll = Mathf.Max(0f, panel.rowCount * RowHeight - viewHeight);
            panel.content.anchoredPosition = new Vector2(0f, Mathf.Clamp(scroll, 0f, maxScroll));
        }

        // Up / down within a panel; left / right to the other panel's row at the same height.
        private void RelinkNavigation()
        {
            Link(left, right);
            Link(right, left);
        }

        private static void Link(Panel panel, Panel other)
        {
            for (int i = 0; i < panel.rowCount; i++)
            {
                Button opposite = other.rowCount > 0 ? other.rows[Mathf.Min(i, other.rowCount - 1)] : null;
                var navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = i > 0 ? panel.rows[i - 1] : null,
                    selectOnDown = i < panel.rowCount - 1 ? panel.rows[i + 1] : null,
                    selectOnLeft = panel.root.anchorMin.x > 0.5f ? opposite : null,
                    selectOnRight = panel.root.anchorMin.x < 0.5f ? opposite : null,
                };
                panel.rows[i].navigation = navigation;
            }
        }

        // ---------------------------------------------------------------- building

        private void Build(float panelOpacity, Color warning)
        {
            warningColor = warning;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            left = CreatePanel("Left Panel", MenuSide.Left, panelOpacity);
            right = CreatePanel("Right Panel", MenuSide.Right, panelOpacity);

            message = CreateText("Message", transform, FontSize, TextAnchor.MiddleCenter, warningColor);
            Place(message.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 120f), new Vector2(1000f, 36f));

            hints = CreateText("Hints", transform, FontSize - 4, TextAnchor.MiddleCenter, DimTextColor);
            Place(hints.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 72f), new Vector2(1400f, 30f));
            hints.text = "A  Move one      X  Move all      D-pad left / right  Quick slot      LB / RB  Tabs      B  Close";
        }

        private Panel CreatePanel(string panelName, MenuSide side, float opacity)
        {
            var panel = new Panel();
            GameObject go = NewUI(panelName, transform);
            panel.root = (RectTransform)go.transform;
            bool isLeft = side == MenuSide.Left;
            panel.root.anchorMin = new Vector2(isLeft ? 0f : 1f, 0f);
            panel.root.anchorMax = new Vector2(isLeft ? 0f : 1f, 1f);
            panel.root.pivot = new Vector2(isLeft ? 0f : 1f, 0.5f);
            panel.root.offsetMin = new Vector2(isLeft ? 40f : -40f - PanelWidth, 170f);
            panel.root.offsetMax = new Vector2(isLeft ? 40f + PanelWidth : -40f, -90f);

            panel.background = go.AddComponent<Image>();
            panel.background.color = new Color(0.06f, 0.065f, 0.075f, Mathf.Clamp01(opacity));

            panel.title = CreateText("Title", panel.root, FontSize + 4, TextAnchor.MiddleLeft, TextColor);
            panel.title.fontStyle = FontStyle.Bold;
            StretchTop(panel.title.rectTransform, 8f, 50f);
            panel.encumbrance = CreateText("Encumbrance", panel.root, FontSize + 2, TextAnchor.MiddleRight, TextColor);
            StretchTop(panel.encumbrance.rectTransform, 8f, 50f);

            panel.tabs = CreateText("Tabs", panel.root, FontSize - 3, TextAnchor.MiddleCenter, DimTextColor);
            panel.tabs.supportRichText = true;
            panel.tabs.horizontalOverflow = HorizontalWrapMode.Overflow;
            StretchTop(panel.tabs.rectTransform, 58f, 32f);

            GameObject viewport = NewUI("Viewport", panel.root);
            panel.viewport = (RectTransform)viewport.transform;
            panel.viewport.anchorMin = Vector2.zero;
            panel.viewport.anchorMax = Vector2.one;
            panel.viewport.offsetMin = new Vector2(8f, 8f);
            panel.viewport.offsetMax = new Vector2(-8f, -96f);
            viewport.AddComponent<RectMask2D>();

            GameObject content = NewUI("Content", panel.viewport);
            panel.content = (RectTransform)content.transform;
            panel.content.anchorMin = new Vector2(0f, 1f);
            panel.content.anchorMax = new Vector2(1f, 1f);
            panel.content.pivot = new Vector2(0.5f, 1f);
            panel.content.anchoredPosition = Vector2.zero;
            panel.content.sizeDelta = Vector2.zero;

            return panel;
        }

        private Button CreateRow(Panel panel, MenuSide side, int index)
        {
            GameObject go = NewUI($"Row {index}", panel.content);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -index * RowHeight);
            rect.sizeDelta = new Vector2(0f, RowHeight - 2f);

            var background = go.AddComponent<Image>();
            background.color = Color.white;
            var button = go.AddComponent<Button>();
            button.targetGraphic = background;
            ColorBlock colors = button.colors;
            colors.normalColor = new Color(1f, 1f, 1f, 0.03f);
            colors.highlightedColor = new Color(1f, 1f, 1f, 0.1f);
            colors.selectedColor = new Color(1f, 0.82f, 0.35f, 0.32f);
            colors.pressedColor = new Color(1f, 0.82f, 0.35f, 0.5f);
            colors.fadeDuration = 0.05f;
            button.colors = colors;
            button.onClick.AddListener(() => OnRowClicked(side, index));

            GameObject iconObject = NewUI("Icon", rect);
            var icon = iconObject.AddComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            Place(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(24f, 0f), new Vector2(32f, 32f));

            Text label = CreateText("Label", rect, FontSize, TextAnchor.MiddleLeft, TextColor);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(48f, 0f);
            label.rectTransform.offsetMax = new Vector2(-96f, 0f);

            Text weight = CreateText("Encumbrance", rect, FontSize, TextAnchor.MiddleRight, DimTextColor);
            weight.rectTransform.anchorMin = new Vector2(1f, 0f);
            weight.rectTransform.anchorMax = new Vector2(1f, 1f);
            weight.rectTransform.pivot = new Vector2(1f, 0.5f);
            weight.rectTransform.anchoredPosition = new Vector2(-12f, 0f);
            weight.rectTransform.sizeDelta = new Vector2(84f, 0f);

            rowLookup[go] = (side, index);
            return button;
        }

        private void OnRowClicked(MenuSide side, int index)
        {
            Panel panel = side == MenuSide.Left ? left : right;
            RowSubmitted?.Invoke(side, panel.isEmpty ? -1 : index);
        }

        private Text CreateText(string textName, Transform parent, int size, TextAnchor alignment, Color color)
        {
            GameObject go = NewUI(textName, parent);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private static GameObject NewUI(string objectName, Transform parent)
        {
            var go = new GameObject(objectName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        // Full width minus a margin, top at `top` below the panel's top edge, `height` tall.
        private static void StretchTop(RectTransform rect, float top, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(18f, -top - height);
            rect.offsetMax = new Vector2(-18f, -top);
        }
    }
}
