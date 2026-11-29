using ScoopBattle.Core;
using ScoopBattle.UI;

using TMPro;

using UnityEditor;
using UnityEditor.SceneManagement;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.EditorTools
{
    /// <summary>
    /// Builds the keyword tooltip (StatusTooltipView) under the root canvas of the open scene,
    /// with the art of Assets/Art/UI (UI_Tooltip, UI_TooltipTail_*, UI_Icons_new) and the pixel font.
    /// Does nothing if the canvas already has one. Undoable.
    /// </summary>
    public static class StatusTooltipBuilder
    {
        const string MenuRoot = "Scoop Battle/UI/";
        const string Art = "Assets/Art/UI/";
        const string FontPath = "Assets/Fonts/Pixelify_Sans,Press_Start_2P/Press_Start_2P/PressStart2P-Regular SDF.asset";
        const string CatalogPath = "Assets/Data/Config/StatusIconCatalog.asset";
        public const string ObjectName = "StatusTooltip";

        // official palette (Aseprite scripts, lib/comune.lua)
        static readonly Color Panna = new Color32(0xfc, 0xf6, 0xe5, 0xff);
        static readonly Color Gold = new Color32(0xfa, 0xd8, 0x7d, 0xff);

        [MenuItem(MenuRoot + "Aggiungi tooltip status alla scena")]
        static void BuildMenu()
        {
            var view = Build(FindRootCanvas());
            if (view != null) Selection.activeGameObject = view.gameObject;
        }

        [MenuItem("Scoop Battle/Debug/Rendi di nuovo NUOVI tutti gli status")]
        static void ResetDiscovery()
        {
            StatusDiscovery.ResetAll();
            Debug.Log("[Status] Every status is new again (NEW badges, battle intros).");
        }

        static Canvas FindRootCanvas()
        {
            if (Selection.activeGameObject != null)
            {
                var c = Selection.activeGameObject.GetComponentInParent<Canvas>();
                if (c != null) return c.rootCanvas;
            }
            Canvas best = null;
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!c.isRootCanvas) continue;
                var r = ((RectTransform)c.transform).rect;
                if (best == null || r.width * r.height > ((RectTransform)best.transform).rect.width * ((RectTransform)best.transform).rect.height)
                    best = c;
            }
            return best;
        }

        public static StatusTooltipView Build(Canvas canvas)
        {
            if (canvas == null)
            {
                Debug.LogWarning("[Status] No canvas in the open scene.");
                return null;
            }
            var existing = canvas.transform.Find(ObjectName);
            if (existing != null) return existing.GetComponent<StatusTooltipView>();

            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);

            var root = New(ObjectName, canvas.transform);
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Create status tooltip");
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            root.gameObject.layer = canvas.gameObject.layer;
            root.gameObject.AddComponent<Canvas>(); // sorting set at runtime (above every scoop and the dragged one)
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            var view = root.gameObject.AddComponent<StatusTooltipView>();

            var panel = New("Panel", root);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0f, 1f);
            panel.sizeDelta = new Vector2(96f, 40f);
            var panelImage = AddImage(panel, Art + "UI_Tooltip.png");
            panelImage.type = Image.Type.Sliced;

            var tailLeft = New("TailLeft", panel);
            AddImage(tailLeft, Art + "UI_TooltipTail_left.png");
            tailLeft.sizeDelta = new Vector2(7f, 7f);
            var tailRight = New("TailRight", panel);
            AddImage(tailRight, Art + "UI_TooltipTail_right.png");
            tailRight.sizeDelta = new Vector2(7f, 7f);

            var block = TopLeft(New("Block", panel), 5f, -5f, 86f, 30f);
            var icon = AddImage(TopLeft(New("Icon", block), 0f, 0f, 9f, 9f), null);
            var nameLabel = AddText(TopLeft(New("Name", block), 12f, -2f, 50f, 5f), font, 4f, Color.white, false);
            nameLabel.text = "NAME";
            var newBadge = AddImage(TopLeft(New("New", block), 50f, 0f, 9f, 9f), Art + "UI_Icons_new.png");
            var curve = AddImage(TopLeft(New("Curve", block), 75f, -1f, 11f, 7f), null);
            var rule = AddText(TopLeft(New("Rule", block), 0f, -11f, 86f, 6f), font, 3f, Panna, true);
            rule.text = "Rule";
            var forecast = AddText(TopLeft(New("Forecast", block), 0f, -19f, 86f, 6f), font, 3f, Gold, true);
            forecast.text = "Forecast";

            var footer = AddText(TopLeft(New("Footer", panel), 5f, -40f, 86f, 6f), font, 3f, new Color(Panna.r, Panna.g, Panna.b, 0.6f), true);
            footer.text = "Statuses go on the judge and stay there, even when the judges swap seats.";

            var so = new SerializedObject(view);
            so.FindProperty("catalog").objectReferenceValue = AssetDatabase.LoadAssetAtPath<StatusIconCatalog>(CatalogPath);
            so.FindProperty("panel").objectReferenceValue = panel;
            so.FindProperty("tailLeft").objectReferenceValue = tailLeft;
            so.FindProperty("tailRight").objectReferenceValue = tailRight;
            var t = so.FindProperty("template");
            t.FindPropertyRelative("root").objectReferenceValue = block;
            t.FindPropertyRelative("icon").objectReferenceValue = icon;
            t.FindPropertyRelative("nameLabel").objectReferenceValue = nameLabel;
            t.FindPropertyRelative("newBadge").objectReferenceValue = newBadge;
            t.FindPropertyRelative("curve").objectReferenceValue = curve;
            t.FindPropertyRelative("rule").objectReferenceValue = rule;
            t.FindPropertyRelative("forecast").objectReferenceValue = forecast;
            so.FindProperty("footer").objectReferenceValue = footer;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
            return view;
        }

        static RectTransform New(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        static RectTransform TopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        static Image AddImage(RectTransform rt, string spritePath)
        {
            var image = rt.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            if (spritePath != null) image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
            return image;
        }

        static TextMeshProUGUI AddText(RectTransform rt, TMP_FontAsset font, float size, Color color, bool wrap)
        {
            var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            text.richText = true;
            return text;
        }
    }
}
