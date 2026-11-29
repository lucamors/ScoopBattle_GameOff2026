using System.IO;

using UnityEditor;

using UnityEngine;

namespace ScoopBattle.EditorTools
{
    /// <summary>
    /// Import settings for the pixel-art UI exported from Aseprite into Assets/Art/UI
    /// (scripts in %APPDATA%/Aseprite/scripts/ui_shop). Same settings as the rest of the art:
    /// Sprite, 1 pixel per unit, Point filter, no compression, no mipmaps.
    /// 9-slice borders are set here so re-exporting a PNG never loses them.
    /// </summary>
    public class ShopUiImport : AssetPostprocessor
    {
        public const string Folder = "Assets/Art/UI/";
        // Battle scene art (scripts in %APPDATA%/Aseprite/scripts/ui_combattimento), same settings
        public const string BattleFolder = "Assets/Art/Battle/";
        // Shop scene art (ui_shop/9_Scena_Negozio.lua). Assets/Art/Cases keeps its own import settings.
        public const string ShopSceneFolder = "Assets/Art/Shop/";
        // Title screen, settings and recipe book (ui_combattimento/8_Menu.lua)
        public const string MenuFolder = "Assets/Art/Menu/";

        // Unity border order: x = left, y = bottom, z = right, w = top
        static readonly (string prefix, Vector4 border)[] Borders =
        {
            ("UI_ButtonReroll_", new Vector4(2, 4, 2, 2)),
            ("UI_ButtonServe_", new Vector4(2, 4, 2, 2)),
            ("UI_Frost", new Vector4(4, 4, 4, 4)),
            ("UI_SlotHighlight", new Vector4(3, 3, 3, 3)),
            ("BT_StatusPill", new Vector4(4, 4, 4, 4)),
            ("BT_ShiftBanner", new Vector4(10, 5, 10, 4)),
            ("BT_VsPlate", new Vector4(6, 5, 6, 5)),
            ("SH_FlavorTag", new Vector4(4, 4, 4, 3)),
            // the tails are plain sprites: listed before UI_Tooltip, which would match them too
            ("UI_TooltipTail", Vector4.zero),
            ("UI_Tooltip", new Vector4(4, 4, 4, 4)),
            ("UI_Panel", new Vector4(6, 6, 6, 6)),
            ("UI_Ribbon", new Vector4(7, 4, 7, 3)),
            ("UI_SliderTrack", new Vector4(3, 3, 3, 3)),
            ("UI_SliderFill", new Vector4(2, 2, 2, 2)),
            ("UI_InputField_", new Vector4(4, 4, 4, 4)),
        };

        public static bool IsUiTexture(string path)
        {
            path = path.Replace('\\', '/');
            return path.StartsWith(Folder) || path.StartsWith(BattleFolder) || path.StartsWith(ShopSceneFolder)
                || path.StartsWith(MenuFolder);
        }

        public static Vector4 BorderFor(string fileName)
        {
            foreach (var (prefix, border) in Borders)
                if (fileName.StartsWith(prefix)) return border;
            return Vector4.zero;
        }

        void OnPreprocessTexture()
        {
            if (!IsUiTexture(assetPath)) return;
            Configure((TextureImporter)assetImporter, Path.GetFileNameWithoutExtension(assetPath));
        }

        public static void Configure(TextureImporter importer, string fileName)
        {
            importer.textureType = TextureImporterType.Sprite;
            // The icon atlas is sliced (Sprite Editor > Grid By Cell Size 9x9) to build a TMP Sprite Asset
            importer.spriteImportMode = fileName.StartsWith("UI_IconsAtlas")
                ? SpriteImportMode.Multiple
                : SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 1;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect; // required by Sliced images
            settings.spriteAlignment = (int)SpriteAlignment.Center;
            settings.spriteBorder = BorderFor(fileName);
            importer.SetTextureSettings(settings);
        }
    }
}
