using System.Collections.Generic;
using System.IO;

using UnityEditor;
using UnityEditor.SceneManagement;

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ScoopBattle.EditorTools
{
    /// <summary>
    /// Applies the Aseprite UI sprites (Assets/Art/UI) to the open Shop scene.
    /// Visual only: Image sprites/types/colors, Button transition (Sprite Swap) and the
    /// Outline effects that the new sprites already draw. No gameplay component,
    /// reference, text or layout is changed. Everything is undoable (Ctrl+Z).
    /// </summary>
    public static class ShopUiSkin
    {
        const string MenuRoot = "Scoop Battle/UI/";

        [MenuItem(MenuRoot + "Applica skin UI allo Shop")]
        static void Apply()
        {
            ReimportUiSprites();

            Scene scene = SceneManager.GetActiveScene();
            Transform canvas = FindRoot(scene, "ShopWorldCanvas");
            if (canvas == null)
            {
                EditorUtility.DisplayDialog("Skin UI Shop", "Apri la scena Shop (manca ShopWorldCanvas).", "OK");
                return;
            }

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Applica skin UI Shop");
            int group = Undo.GetCurrentGroup();
            var report = new List<string>();

            // Right panel (its sprite already draws the brass edge)
            Transform strip = canvas.Find("RightStrip");
            SetImage(strip, "UI_RightPanel", Image.Type.Simple, keepAlpha: false, report);
            DisableImage(strip?.Find("Edge"), report);

            // Run info box (coins / day / wins / free cell)
            Transform hud = strip?.Find("RunHud");
            SetImage(hud, "UI_RunHud", Image.Type.Simple, keepAlpha: false, report);
            SetImage(hud?.Find("Coins/Icon"), "UI_Icons_coin", Image.Type.Simple, keepAlpha: false, report);
            SetImage(hud?.Find("Day/Icon"), "UI_Icons_day", Image.Type.Simple, keepAlpha: false, report);
            SetImage(hud?.Find("Wins/Icon"), "UI_Icons_tier", Image.Type.Simple, keepAlpha: false, report);

            // Detail card (also shows the empty state, see ScoopDetailView)
            Transform card = strip?.Find("ScoopDetail/Panel");
            SetImage(card, "UI_DetailCard", Image.Type.Simple, keepAlpha: true, report);
            DisableOutlines(card);

            // Buttons: Sprite Swap with the 4 states, labels untouched
            SkinButton(strip?.Find("RerollButton"), "UI_ButtonReroll", report);
            SkinButton(strip?.Find("ServeButton"), "UI_ButtonServe", report);

            // Frozen overlays on shop cases, bench and cone (the "FROZEN" label stays on top)
            foreach (Transform t in canvas.GetComponentsInChildren<Transform>(true))
                if (t.name == "FrozenOverlay")
                    SetImage(t, "UI_Frost", Image.Type.Sliced, keepAlpha: false, report);

            // Bench slots and sell cup: their color is still driven at runtime by SlotView/SellZoneView
            foreach (Transform t in canvas.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Slot_Bench_") || t.name == "SellCup")
                    SetImage(t, "UI_SlotHighlight", Image.Type.Sliced, keepAlpha: null, report);

            // Coin next to the price of the shop cases
            foreach (Transform t in canvas.GetComponentsInChildren<Transform>(true))
                if (t.name == "CoinIcon")
                    SetImage(t, "UI_Icons_coin", Image.Type.Simple, keepAlpha: false, report);

            // Selection ring sprites (hover / select / target), shared by every card and slot
            var controller = Object.FindFirstObjectByType<ScoopBattle.UI.ShopController>(FindObjectsInactive.Include);
            if (controller != null)
            {
                var so = new SerializedObject(controller);
                so.FindProperty("selection.hover").objectReferenceValue = Load("UI_ScoopSelect_hover");
                var select = so.FindProperty("selection.select");
                select.arraySize = 2;
                select.GetArrayElementAtIndex(0).objectReferenceValue = Load("UI_ScoopSelect_select_1");
                select.GetArrayElementAtIndex(1).objectReferenceValue = Load("UI_ScoopSelect_select_2");
                so.FindProperty("selection.targetOk").objectReferenceValue = Load("UI_ScoopSelect_target_ok");
                so.FindProperty("selection.targetNo").objectReferenceValue = Load("UI_ScoopSelect_target_no");
                so.ApplyModifiedProperties(); // undoable
                report.Add("ShopController.selection -> UI_ScoopSelect_*");
            }

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);

            Debug.Log("[Skin UI Shop] Applicata (Ctrl+Z per annullare, poi salva la scena):\n" + string.Join("\n", report));
        }

        [MenuItem(MenuRoot + "Applica skin UI allo Shop", true)]
        static bool CanApply() => !Application.isPlaying;

        [MenuItem(MenuRoot + "Reimporta sprite UI")]
        static void ReimportUiSprites()
        {
            string folder = ShopUiImport.Folder.TrimEnd('/');
            if (!AssetDatabase.IsValidFolder(folder)) return;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is TextureImporter importer)
                {
                    ShopUiImport.Configure(importer, Path.GetFileNameWithoutExtension(path));
                    importer.SaveAndReimport();
                }
            }
        }

        // ---------- helpers ----------

        static Transform FindRoot(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == name) return root.transform;
            return null;
        }

        static Sprite Load(string name)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ShopUiImport.Folder + name + ".png");
            if (sprite == null) Debug.LogWarning($"[Skin UI Shop] Sprite mancante: {ShopUiImport.Folder}{name}.png");
            return sprite;
        }

        /// <param name="keepAlpha">true = white keeping the alpha, false = opaque white, null = keep color.</param>
        static void SetImage(Transform t, string spriteName, Image.Type type, bool? keepAlpha, List<string> report)
        {
            Image image = t != null ? t.GetComponent<Image>() : null;
            Sprite sprite = Load(spriteName);
            if (image == null || sprite == null) return;

            Undo.RecordObject(image, "Skin UI");
            image.sprite = sprite;
            image.type = type;
            image.pixelsPerUnitMultiplier = 1f;
            if (keepAlpha.HasValue)
                image.color = new Color(1f, 1f, 1f, keepAlpha.Value ? image.color.a : 1f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(image);
            report.Add($"{PathOf(t)} -> {spriteName}");
        }

        static void SkinButton(Transform t, string prefix, List<string> report)
        {
            Button button = t != null ? t.GetComponent<Button>() : null;
            if (button == null) return;

            SetImage(t, prefix + "_normal", Image.Type.Sliced, keepAlpha: false, report);
            DisableOutlines(t);

            Undo.RecordObject(button, "Skin UI");
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState
            {
                highlightedSprite = Load(prefix + "_hover"),
                pressedSprite = Load(prefix + "_pressed"),
                selectedSprite = Load(prefix + "_normal"),
                disabledSprite = Load(prefix + "_disabled"),
            };
            PrefabUtility.RecordPrefabInstancePropertyModifications(button);
        }

        // The new sprites have their own outline: the UI Outline effect would double it.
        static void DisableOutlines(Transform t)
        {
            if (t == null) return;
            foreach (Outline outline in t.GetComponents<Outline>())
            {
                Undo.RecordObject(outline, "Skin UI");
                outline.enabled = false;
            }
        }

        static void DisableImage(Transform t, List<string> report)
        {
            Image image = t != null ? t.GetComponent<Image>() : null;
            if (image == null) return;
            Undo.RecordObject(image, "Skin UI");
            image.enabled = false;
            report.Add($"{PathOf(t)} -> Image disattivata");
        }

        static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;
    }
}
