using System.Collections.Generic;
using System.IO;

using TMPro;

using UnityEditor;

using UnityEngine;
using UnityEngine.TextCore;

namespace ScoopBattle.EditorTools
{
    /// <summary>
    /// Builds the TMP Sprite Asset of the icons used inside texts and makes it the TMP default sprite asset,
    /// so any text can show an icon by name: <c>"+2 &lt;sprite name=voracity&gt;"</c>.
    /// The icons are the same 9x9 PNGs the cards use (Like = UI_Icons_lives, the cone), packed into
    /// <see cref="TexturePath"/> with 1 transparent pixel around each one: without that gutter the point
    /// filter picks the outline of the neighbor icon on the edges.
    /// Sized for Press Start 2P: at font size 4 an icon texel is as big as a font pixel (0.5 units).
    /// Run it again after re-exporting the icons.
    /// </summary>
    /// <example>
    /// <code>
    /// // ScoopBattle > Build Icon Sprite Asset, then in code:
    /// label.text = "Boost +2&lt;sprite name=like&gt;";
    /// </code>
    /// </example>
    public static class IconSpriteAssetBuilder
    {
        public const string AssetPath = "Assets/TextMesh Pro/Resources/Sprite Assets/UI_Icons.asset";
        const string TexturePath = ShopUiImport.Folder + "UI_IconsText.png";
        const int Icon = 9;
        const int Cell = Icon + 2;   // 1 transparent pixel on each side

        // name in the <sprite name=...> tag -> icon file in Assets/Art/UI (the sprite the cards show)
        static readonly (string name, string file)[] Icons =
        {
            ("coin", "UI_Icons_coin"),
            ("like", "UI_Icons_lives"),   // the card shows Like with the cone, not with UI_Icons_like
            ("cooldown", "UI_Icons_cooldown"),
            ("voracity", "UI_Icons_voracity"),
            ("tastiness", "UI_Icons_tastiness"),
            ("freeze", "UI_Icons_freeze"),
            ("astringency", "UI_Icons_astringency"),
        };

        // Font size / PointSize = size of one texel. Press Start 2P draws 8 pixels per em: same density at 8.
        const float PointSize = 8f;
        // The top of the icon on the cap line (8 texels above the baseline), 1 texel below the baseline
        const float BearingY = 8f;
        // 1 texel of air on each side
        const float BearingX = 1f;
        const float Advance = Icon + 2f;

        [MenuItem("ScoopBattle/Build Icon Sprite Asset")]
        public static void Build()
        {
            var atlas = BuildTexture();
            if (atlas == null) return;

            var asset = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>(AssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
                AssetDatabase.CreateAsset(asset, AssetPath);
            }

            asset.spriteSheet = atlas;
            asset.hashCode = TMP_TextUtilities.GetSimpleHashCode(asset.name);
            asset.faceInfo = new FaceInfo
            {
                pointSize = PointSize,
                scale = 1f,
                lineHeight = Icon,
                ascentLine = BearingY,
                baseline = 0f,
                descentLine = BearingY - Icon
            };

            asset.spriteGlyphTable.Clear();
            asset.spriteCharacterTable.Clear();
            for (int i = 0; i < Icons.Length; i++)
            {
                var glyph = new TMP_SpriteGlyph(
                    (uint)i,
                    new GlyphMetrics(Icon, Icon, BearingX, BearingY, Advance),
                    new GlyphRect(i * Cell + 1, 1, Icon, Icon),
                    1f, 0);
                asset.spriteGlyphTable.Add(glyph);
                asset.spriteCharacterTable.Add(new TMP_SpriteCharacter(0xFFFE, asset, glyph) { name = Icons[i].name, scale = 1f });
            }

            SetMaterial(asset, atlas);

            // version is internal: without "1.1.0" TMP would "upgrade" the asset and rebuild the tables
            var so = new SerializedObject(asset);
            so.FindProperty("m_Version").stringValue = "1.1.0";
            so.ApplyModifiedPropertiesWithoutUndo();

            asset.UpdateLookupTables();
            EditorUtility.SetDirty(asset);

            // default sprite asset of every text; the previous one (EmojiOne) stays reachable as a fallback
            var previous = TMP_Settings.defaultSpriteAsset;
            if (previous != null && previous != asset)
            {
                if (asset.fallbackSpriteAssets == null) asset.fallbackSpriteAssets = new List<TMP_SpriteAsset>();
                if (!asset.fallbackSpriteAssets.Contains(previous)) asset.fallbackSpriteAssets.Add(previous);
            }
            TMP_Settings.defaultSpriteAsset = asset;
            EditorUtility.SetDirty(TMP_Settings.instance);

            AssetDatabase.SaveAssets();
            Debug.Log("Icon sprite asset: " + Icons.Length + " icons in " + AssetPath + " (TMP default sprite asset).", asset);
        }

        // One row of Cell x Cell cells, the icon centered in each; imported by ShopUiImport (point, uncompressed)
        static Texture2D BuildTexture()
        {
            var sheet = new Texture2D(Icons.Length * Cell, Cell, TextureFormat.RGBA32, false);
            var clear = new Color32[sheet.width * sheet.height];
            sheet.SetPixels32(clear);
            for (int i = 0; i < Icons.Length; i++)
            {
                string path = ShopUiImport.Folder + Icons[i].file + ".png";
                if (!File.Exists(path))
                {
                    Debug.LogError("Icon sprite asset: " + path + " not found.");
                    return null;
                }
                var icon = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                icon.LoadImage(File.ReadAllBytes(path));
                if (icon.width != Icon || icon.height != Icon)
                    Debug.LogWarning("Icon sprite asset: " + path + " is " + icon.width + "x" + icon.height + ", expected 9x9.");
                int w = Mathf.Min(icon.width, Icon), h = Mathf.Min(icon.height, Icon);
                sheet.SetPixels(i * Cell + 1, 1, w, h, icon.GetPixels(0, 0, w, h));
                Object.DestroyImmediate(icon);
            }
            sheet.Apply();
            File.WriteAllBytes(TexturePath, sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
        }

        static void SetMaterial(TMP_SpriteAsset asset, Texture2D atlas)
        {
            Material material = asset.material;
            if (material == null)
            {
                material = new Material(Shader.Find("TextMeshPro/Sprite")) { name = asset.name + " Material" };
                AssetDatabase.AddObjectToAsset(material, asset);
                asset.material = material;
            }
            material.SetTexture("_MainTex", atlas);
        }
    }
}
