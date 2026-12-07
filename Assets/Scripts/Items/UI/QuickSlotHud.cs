using Game.Player;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Items.UI
{
    /// <summary>
    /// The always-visible quick-slot display in the bottom-left corner: West on the left, East on the right,
    /// matching the d-pad. Each box shows its item's icon, or its name if it has none; the drawn one is
    /// highlighted. Built from code with uGUI; PlayerEquipment creates it. Stays up while the container menu is
    /// open (it sits below the menu's panels).
    /// </summary>
    public class QuickSlotHud : MonoBehaviour
    {
        private const float BoxWidth = 130f;
        private const float BoxHeight = 84f;
        private const float Gap = 10f;
        private const float Margin = 40f;

        private static readonly Color BoxColor = new Color(0.06f, 0.065f, 0.075f, 0.8f);
        private static readonly Color DrawnColor = new Color(0.55f, 0.42f, 0.12f, 0.9f);
        private static readonly Color TextColor = new Color(0.92f, 0.92f, 0.9f);
        private static readonly Color DimTextColor = new Color(0.55f, 0.55f, 0.53f);

        private class Box
        {
            public Image background;
            public Image icon;
            public Text name;
        }

        private PlayerEquipment equipment;
        private Box west;
        private Box east;
        private Font font;

        public static QuickSlotHud Create(PlayerEquipment equipment)
        {
            var root = new GameObject("Quick Slot HUD", typeof(RectTransform));
            var hud = root.AddComponent<QuickSlotHud>();
            hud.Build(equipment);
            return hud;
        }

        private void Build(PlayerEquipment owner)
        {
            equipment = owner;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 90; // under the container menu (100)
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            west = CreateBox("West", "W", 0);
            east = CreateBox("East", "E", 1);

            equipment.OnChanged += Refresh;
            Refresh();
        }

        private void OnDestroy()
        {
            if (equipment != null)
            {
                equipment.OnChanged -= Refresh;
            }
        }

        private void Refresh()
        {
            if (equipment == null)
            {
                return;
            }
            Show(west, equipment.West, equipment.Drawn == QuickSlot.West);
            Show(east, equipment.East, equipment.Drawn == QuickSlot.East);
        }

        private static void Show(Box box, ItemInstance item, bool drawn)
        {
            box.background.color = drawn ? DrawnColor : BoxColor;
            Sprite sprite = item != null ? item.Definition.Icon : null;
            box.icon.sprite = sprite;
            box.icon.enabled = sprite != null;
            box.name.enabled = sprite == null;
            box.name.text = item != null ? item.DisplayName : "Empty";
            box.name.color = item != null ? TextColor : DimTextColor;
        }

        private Box CreateBox(string objectName, string key, int index)
        {
            var box = new Box();
            GameObject go = NewUI(objectName, transform);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(Margin + index * (BoxWidth + Gap), Margin);
            rect.sizeDelta = new Vector2(BoxWidth, BoxHeight);
            box.background = go.AddComponent<Image>();

            GameObject iconObject = NewUI("Icon", rect);
            box.icon = iconObject.AddComponent<Image>();
            box.icon.preserveAspect = true;
            var iconRect = (RectTransform)iconObject.transform;
            iconRect.anchorMin = Vector2.zero;
            iconRect.anchorMax = Vector2.one;
            iconRect.offsetMin = new Vector2(10f, 8f);
            iconRect.offsetMax = new Vector2(-10f, -24f);

            box.name = CreateText("Name", rect, 18, TextAnchor.MiddleCenter);
            box.name.rectTransform.anchorMin = Vector2.zero;
            box.name.rectTransform.anchorMax = Vector2.one;
            box.name.rectTransform.offsetMin = new Vector2(6f, 6f);
            box.name.rectTransform.offsetMax = new Vector2(-6f, -24f);

            Text label = CreateText("Key", rect, 15, TextAnchor.UpperLeft);
            label.text = key;
            label.color = DimTextColor;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(8f, 4f);
            label.rectTransform.offsetMax = new Vector2(-8f, -4f);
            return box;
        }

        private Text CreateText(string textName, Transform parent, int size, TextAnchor alignment)
        {
            GameObject go = NewUI(textName, parent);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = TextColor;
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
    }
}
