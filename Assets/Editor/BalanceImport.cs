using System;
using System.Collections.Generic;
using System.IO;

using ScoopBattle.Core;

using UnityEditor;
using UnityEngine;

namespace ScoopBattle.EditorTools
{
    /// <summary>
    /// Copies the balance made with the standalone lab (Tools/Lab: design.py, calibrate, targets) into the game assets:
    /// the gameplay numbers of every flavor (cost, tier, like, cooldown, statuses, effects), the Battle Config and the
    /// rival teams. Sprites, names and descriptions of the flavors are left alone.
    /// Menu: ScoopBattle / Balance / Import Lab Data.
    /// </summary>
    /// <example>
    /// <code>
    /// // after python design.py, Lab calibrate and Lab targets:
    /// string log = BalanceImport.Import("Tools/Lab/data");
    /// </code>
    /// </example>
    public static class BalanceImport
    {
        [Serializable] class Row
        {
            public string id;
            public int cost;
            public int tier;
            public int like;
            public float cooldown;
            public List<StatusApplication> onLickStatuses;
            public List<ScoopEffect> effects;
        }

        [Serializable] class Rows { public List<Row> items; }

        [MenuItem("ScoopBattle/Balance/Import Lab Data")]
        static void Run()
        {
            string log = Import("Tools/Lab/data");
            Debug.Log("[BalanceImport]\n" + log);
        }

        /// <param name="dataFolder">Folder with scoops.json, battle.json and opponents.json (relative to the project root).</param>
        public static string Import(string dataFolder)
        {
            var settings = Resources.Load<GameSettings>(GameSettings.ResourcePath);
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dir = Path.Combine(root, dataFolder);
            var log = new System.Text.StringBuilder();

            var rows = JsonUtility.FromJson<Rows>("{\"items\":" + File.ReadAllText(Path.Combine(dir, "scoops.json")) + "}");
            foreach (var row in rows.items)
            {
                var data = settings.scoopDatabase.FindById(row.id);
                if (data == null) { log.AppendLine("unknown flavor " + row.id); continue; }
                data.cost = row.cost;
                data.tier = row.tier;
                data.like = row.like;
                data.cooldown = row.cooldown;
                data.onLickStatuses = row.onLickStatuses ?? new List<StatusApplication>();
                data.effects = row.effects ?? new List<ScoopEffect>();
                EditorUtility.SetDirty(data);
            }
            log.AppendLine($"{rows.items.Count} flavors");

            JsonUtility.FromJsonOverwrite(File.ReadAllText(Path.Combine(dir, "battle.json")), settings.battleConfig);
            EditorUtility.SetDirty(settings.battleConfig);
            log.AppendLine("battle config: targets " + string.Join(", ", settings.battleConfig.dayTargets));

            string opponents = Path.Combine(dir, "opponents.json");
            if (File.Exists(opponents))
            {
                settings.opponentDatabase.teams.Clear();
                JsonUtility.FromJsonOverwrite(File.ReadAllText(opponents), settings.opponentDatabase);
                EditorUtility.SetDirty(settings.opponentDatabase);
                log.AppendLine(settings.opponentDatabase.teams.Count + " rival teams");
            }

            AssetDatabase.SaveAssets();
            return log.ToString();
        }
    }
}
