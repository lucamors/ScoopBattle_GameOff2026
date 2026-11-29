using System.Collections.Generic;
using System.IO;
using System.Linq;

using ScoopBattle.Core;

using UnityEditor;
using UnityEngine;

namespace ScoopBattle.EditorTools
{
    /// <summary>
    /// Window of the balance lab: choose the bots, the number of runs and the seed, play them headless
    /// with the real game code and read the report. Menu: ScoopBattle / Balance / Balance Lab.
    /// </summary>
    public class BalanceLabWindow : EditorWindow
    {
        const string ReportPath = "Captures/BalanceReport.txt";

        static readonly (BalanceLab.Strategy strategy, string help)[] Bots =
        {
            (BalanceLab.Strategy.Random, "Buys random affordable offers (a player who doesn't think)"),
            (BalanceLab.Strategy.Value, "Buys the best measured value per coin"),
            (BalanceLab.Strategy.Fusion, "Like Value, but likes collecting copies to fuse"),
            (BalanceLab.Strategy.Placed, "Buys like Fusion but places the scoops where their effects work best (a player who reads the cards)"),
            (BalanceLab.Strategy.Smart, "Tests every purchase against the rivals of the day and places the scoops by simulation (slow, the expert)"),
        };

        [SerializeField] int runs = 100;
        [SerializeField] int seed = 1234;
        [SerializeField] List<BalanceLab.Strategy> selectedBots = new List<BalanceLab.Strategy>
        {
            BalanceLab.Strategy.Random, BalanceLab.Strategy.Value, BalanceLab.Strategy.Fusion, BalanceLab.Strategy.Placed, BalanceLab.Strategy.Smart
        };
        [SerializeField] List<ScoopData> monoFlavors = new List<ScoopData>();
        [SerializeField] bool shopOdds = true;
        [SerializeField] bool flavorTable = true;
        [SerializeField] bool rivalTable = true;
        [SerializeField] bool coneShares = true;
        [SerializeField] bool saveToFile = true;
        [SerializeField] string lastReport = "";

        Vector2 optionsScroll;
        Vector2 reportScroll;
        GUIStyle reportStyle;

        [MenuItem("ScoopBattle/Balance/Balance Lab")]
        static void Open() => GetWindow<BalanceLabWindow>("Balance Lab").minSize = new Vector2(560f, 420f);

        void OnGUI()
        {
            var settings = Resources.Load<GameSettings>(GameSettings.ResourcePath);
            if (settings == null)
            {
                EditorGUILayout.HelpBox($"Missing Resources/{GameSettings.ResourcePath} asset.", MessageType.Error);
                return;
            }

            optionsScroll = EditorGUILayout.BeginScrollView(optionsScroll, GUILayout.MaxHeight(330f));

            EditorGUILayout.LabelField("Runs", EditorStyles.boldLabel);
            runs = Mathf.Max(1, EditorGUILayout.IntField(new GUIContent("Runs per bot", "Each run is a full 7-day game"), runs));
            using (new EditorGUILayout.HorizontalScope())
            {
                seed = EditorGUILayout.IntField(new GUIContent("Seed", "Same seed = same shops and rivals: use it to compare two balance changes"), seed);
                if (GUILayout.Button("Random", GUILayout.Width(70f))) seed = Random.Range(1, int.MaxValue);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Bots", EditorStyles.boldLabel);
            foreach (var bot in Bots)
            {
                bool on = selectedBots.Contains(bot.strategy);
                bool now = EditorGUILayout.ToggleLeft(new GUIContent(bot.strategy.ToString(), bot.help), on);
                if (now && !on) selectedBots.Add(bot.strategy);
                if (!now && on) selectedBots.Remove(bot.strategy);
            }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(new GUIContent("Mono bots", "One bot per flavor that always buys that flavor"), EditorStyles.boldLabel);
                if (GUILayout.Button("All", GUILayout.Width(50f)))
                    monoFlavors = settings.scoopDatabase.scoops.Where(f => f != null).ToList();
                if (GUILayout.Button("None", GUILayout.Width(50f))) monoFlavors.Clear();
            }
            foreach (var flavor in settings.scoopDatabase.scoops.Where(f => f != null))
            {
                bool on = monoFlavors.Contains(flavor);
                bool now = EditorGUILayout.ToggleLeft($"Mono {flavor.displayName}", on);
                if (now && !on) monoFlavors.Add(flavor);
                if (!now && on) monoFlavors.Remove(flavor);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Report", EditorStyles.boldLabel);
            shopOdds = EditorGUILayout.ToggleLeft("Shop odds (chance of each tier and flavor per day)", shopOdds);
            flavorTable = EditorGUILayout.ToggleLeft("Flavor values (each flavor and level, per coin)", flavorTable);
            rivalTable = EditorGUILayout.ToggleLeft("Rival teams (value and speed)", rivalTable);
            coneShares = EditorGUILayout.ToggleLeft("Final cones (which flavors the bots and the winners use)", coneShares);
            saveToFile = EditorGUILayout.ToggleLeft($"Also save to {ReportPath}", saveToFile);

            EditorGUILayout.EndScrollView();

            int botCount = selectedBots.Count(b => b != BalanceLab.Strategy.Mono) + monoFlavors.Count(f => f != null);

            using (new EditorGUI.DisabledScope(botCount == 0 && !flavorTable && !rivalTable && !shopOdds))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button($"Run  ({botCount} bots x {runs} runs = {botCount * runs} games)", GUILayout.Height(28f))) Run();
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(lastReport)))
                    if (GUILayout.Button("Copy", GUILayout.Width(60f), GUILayout.Height(28f))) EditorGUIUtility.systemCopyBuffer = lastReport;
            }

            if (reportStyle == null)
            {
                reportStyle = new GUIStyle(EditorStyles.textArea) { wordWrap = false, richText = false };
                var mono = Font.CreateDynamicFontFromOSFont(new[] { "Consolas", "Menlo", "Courier New" }, 12);
                if (mono != null) reportStyle.font = mono;
            }
            reportScroll = EditorGUILayout.BeginScrollView(reportScroll);
            EditorGUILayout.TextArea(string.IsNullOrEmpty(lastReport) ? "Press Run: the report appears here." : lastReport,
                                     reportStyle, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
        }

        void Run()
        {
            var options = new BalanceLab.ReportOptions
            {
                runs = runs,
                seed = seed,
                strategies = new List<BalanceLab.Strategy>(selectedBots),
                monoFlavors = new List<ScoopData>(monoFlavors.Where(f => f != null)),
                shopOdds = shopOdds,
                flavorTable = flavorTable,
                rivalTable = rivalTable,
                coneShares = coneShares,
            };
            try
            {
                lastReport = BalanceLab.Report(options, (label, t) =>
                    EditorUtility.DisplayCancelableProgressBar("Balance Lab", label, t));
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            if (saveToFile)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
                File.WriteAllText(ReportPath, lastReport);
            }
            reportScroll = Vector2.zero;
            Repaint();
        }
    }
}
