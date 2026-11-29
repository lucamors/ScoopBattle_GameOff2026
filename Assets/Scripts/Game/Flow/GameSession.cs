using ScoopBattle.Core;
using ScoopBattle.Online;

using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScoopBattle.Flow
{
    public enum RunStep
    {
        NextDay,
        GameOver,
        RunWon
    }

    public class GameSession : MonoBehaviour
    {
        static GameSession instance;

        public static GameSession Instance
        {
            get
            {
                if (instance == null)
                {
                    var go = new GameObject("GameSession");
                    instance = go.AddComponent<GameSession>();
                }
                return instance;
            }
        }

        public GameSettings Settings { get; private set; }
        public ShopService Shop { get; private set; }
        public RunProgress Run { get; private set; }
        public System.Random Rng { get; private set; }
        public IOpponentSource Opponents { get; set; }
        public SupabaseClient Online { get; private set; }
        /// <summary>Unique per run: snapshots are keyed by (player, run, day).</summary>
        public string RunId { get; private set; }

        OnlineOpponentSource onlineOpponents;
        int uploadedDay;
        OpponentTeam pendingOpponent;

        public bool HasRun => Shop != null;
        public int Day => Shop != null ? Shop.State.Day : 0;

        void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            DontDestroyOnLoad(gameObject);
            Online = gameObject.AddComponent<SupabaseClient>();
            if (OnlineConfig.IsOffline)
                Debug.LogWarning("[Online] OFFLINE MODE: nothing is sent to the server, opponents are the local bots. " +
                                 "Editor: ScoopBattle / Online / Offline Mode. Build: -offline argument.");

            Settings = Resources.Load<GameSettings>(GameSettings.ResourcePath);
            if (Settings == null)
                Debug.LogError($"[GameSession] Missing Resources/{GameSettings.ResourcePath} asset.");
            else
            {
                onlineOpponents = new OnlineOpponentSource(Online, Settings.opponentDatabase);
                Opponents = onlineOpponents;
            }
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        // ---------- Run ----------

        public void NewRun(int seed = 0)
        {
            if (seed == 0) seed = System.Environment.TickCount;
            Rng = new System.Random(seed);
            Shop = new ShopService(Settings.shopConfig, Settings.scoopDatabase, Rng.Next());
            Run = new RunProgress(Settings.battleConfig);
            RunId = System.Guid.NewGuid().ToString();
            uploadedDay = 0;
            Shop.StartDay();
            OnDayStarted();
        }

        public void EnsureRun()
        {
            if (!HasRun) NewRun();
        }

        public void EndRun()
        {
            Shop = null;
            Run = null;
        }

        /// <summary>Records the result; <paramref name="playerTeam"/> (optional) brings its Coin and Grow rewards to the run.</summary>
        public RunStep FinishBattle(BattleOutcome outcome, BattleTeam playerTeam = null)
        {
            Run.Record(outcome);
            if (playerTeam != null) Shop.ApplyBattleRewards(playerTeam);
            if (outcome == BattleOutcome.PlayerWin) Shop.RecordWin();
            if (Run.IsGameOver) return RunStep.GameOver;
            if (Run.IsRunWon) return RunStep.RunWon;
            return RunStep.NextDay;
        }

        public void Continue(RunStep step)
        {
            if (SceneFader.IsBusy) return;   // e.g. a double click on the result button
            if (step == RunStep.NextDay)
            {
                Shop.StartDay();
                OnDayStarted();
                GoToShop();
            }
            else
            {
                EndRun();
                GoToStart();
            }
        }

        // ---------- Online ----------

        /// <summary>Asks the server for today's opponent while the player is in the shop.</summary>
        void OnDayStarted() => onlineOpponents?.Prefetch(Day, Shop.State.Wins);

        /// <summary>Publishes the cone the player is taking into today's battle, so other players can face it.</summary>
        void UploadSnapshot()
        {
            if (!HasRun || Run == null || uploadedDay == Day) return;
            OpponentTeam team = TeamBuilder.ToSnapshot(Shop.State, PlayerProfile.DisplayName);
            if (team.scoops.Count == 0) return;

            uploadedDay = Day;
            Online.UploadSnapshot(new SnapshotRow
            {
                run_id = RunId,
                build_version = OnlineConfig.DataVersion,
                day = Day,
                wins = Shop.State.Wins,
                lives = Run.Lives,
                display_name = team.name,
                scoops = team.scoops
            });
        }

        // ---------- Scenes ----------

        public void GoToStart() => SceneFader.Load(Settings.startScene);
        public void GoToShop() => SceneFader.Load(Settings.shopScene);
        public void GoToBattle()
        {
            if (SceneFader.IsBusy) return;
            UploadSnapshot();
            if (HasRun)
            {
                // NOTE: the opponent is picked now, so the VS intro can show it before the battle scene exists
                pendingOpponent = Opponents?.GetOpponent(Day, Rng);
                BattleTeam player = TeamBuilder.FromRun(Shop.State, PlayerProfile.DisplayName);
                BattleTeam rival = TeamBuilder.FromOpponent(pendingOpponent, Settings.scoopDatabase, Settings.shopConfig);
                if (VersusIntro.Play(Settings.versusIntroPrefab, player, rival, Day, Settings.battleScene)) return;
            }
            SceneFader.Load(Settings.battleScene);
        }

        /// <summary>The opponent chosen when the player pressed Serve (null if the battle scene was opened directly).</summary>
        public OpponentTeam TakePendingOpponent()
        {
            OpponentTeam team = pendingOpponent;
            pendingOpponent = null;
            return team;
        }
    }
}
