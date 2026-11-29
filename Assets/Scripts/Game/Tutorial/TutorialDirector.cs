using System;
using System.Collections;
using System.Collections.Generic;

using ScoopBattle.Core;
using ScoopBattle.Flow;

using TMPro;

using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScoopBattle.UI
{
    /// <summary>
    /// The guided first game. It lives across scenes (created at startup, no scene setup needed) and, when the tutorial
    /// is on (<see cref="TutorialSettings.Enabled"/>), narrates a whole run opening:
    /// <list type="bullet">
    /// <item>Day 1, shop: the run HUD, buying, cone and bench, the right button on a scoop, Serve.</item>
    /// <item>Day 1, battle: bars and target, licks and judge, the first Shift.</item>
    /// <item>Day 2, shop: fusion, freeze, sell. The tutorial then turns itself off.</item>
    /// </list>
    /// The shops of day 1 and 2 are rigged (cheap flavors, then two copies of an owned one) so every lesson works.
    /// Texts stay short on purpose: one idea per dialog.
    /// Turn it on again in Settings to replay it from the next game.
    /// </summary>
    public class TutorialDirector : MonoBehaviour
    {
        const string Key = "<color=#B52D49>";
        const string End = "</color>";

        static TutorialDirector instance;
        /// <summary>The run the tutorial is guiding (a new game with the tutorial on, from its day 1).</summary>
        static string tutorialRunId;

        TutorialOverlay overlay;
        Coroutine running;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("TutorialDirector");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<TutorialDirector>();
            SceneManager.sceneLoaded -= OnSceneLoadedStatic;
            SceneManager.sceneLoaded += OnSceneLoadedStatic;
            instance.OnSceneLoaded(SceneManager.GetActiveScene());
        }

        static void OnSceneLoadedStatic(Scene scene, LoadSceneMode mode)
        {
            if (instance != null) instance.OnSceneLoaded(scene);
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
            if (overlay != null) overlay.SkipRequested -= OnSkip;
        }

        void OnSceneLoaded(Scene scene)
        {
            Stop();
            if (!TutorialSettings.Enabled) return;
            if (scene.name == "Shop") running = StartCoroutine(ShopRoutine());
            else if (scene.name == "Battle") running = StartCoroutine(BattleRoutine());
        }

        void Stop()
        {
            if (running != null) StopCoroutine(running);
            running = null;
            if (overlay != null) overlay.Cancel();
        }

        void OnSkip()
        {
            // a skipped tutorial stays off; Settings can turn it on again
            TutorialSettings.Enabled = false;
            tutorialRunId = null;
            Stop();
        }

        bool EnsureOverlay()
        {
            if (overlay != null) return true;
            // the game's own font (the first label of the scene that has one)
            TMP_FontAsset font = null;
            foreach (var label in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (label.font != null) { font = label.font; break; }
            overlay = TutorialOverlay.Create(transform, font);
            overlay.SkipRequested += OnSkip;
            return overlay != null;
        }

        static string Bold(string s) => Key + s + End;

        static IEnumerable<RectTransform> Rects(params RectTransform[] items)
        {
            foreach (var rt in items)
                if (rt != null) yield return rt;
        }

        static IEnumerable<RectTransform> PlusJudge(IEnumerable<RectTransform> items, RectTransform judge)
        {
            foreach (var rt in items) yield return rt;
            if (judge != null) yield return judge;
        }

        static IEnumerable<RectTransform> One(Component c)
        {
            if (c != null) yield return (RectTransform)c.transform;
        }

        static IEnumerable<RectTransform> SlotRects(IReadOnlyList<SlotView> views, Func<int, bool> filter)
        {
            for (int i = 0; i < views.Count; i++)
                if (views[i] != null && (filter == null || filter(i))) yield return (RectTransform)views[i].transform;
        }

        // ============================================================ Shop

        IEnumerator ShopRoutine()
        {
            yield return null;   // the scene finishes waking up
            var shop = FindFirstObjectByType<ShopController>();
            var session = GameSession.Instance;
            if (shop == null || shop.Service == null || !session.HasRun || !EnsureOverlay()) yield break;

            int day = session.Day;
            if (day == 1) tutorialRunId = session.RunId;   // a game starting with the tutorial on
            if (session.RunId != tutorialRunId || day > 2) yield break;

            overlay.ResetSkip();
            while (SceneFader.IsBusy) yield return null;
            yield return new WaitForSecondsRealtime(0.5f);

            if (day == 1) yield return ShopDayOne(shop, session);
            else yield return ShopDayTwo(shop, session);
        }

        static int OwnedCount(ShopService service)
        {
            int n = 0;
            foreach (var s in service.State.Cone) if (s != null) n++;
            foreach (var s in service.State.Bench) if (s != null) n++;
            return n;
        }

        static ScoopData[] DayOneOffers(ScoopDatabase db) => new[]
        {
            db.FindById("fior_di_latte"), db.FindById("vanilla"), db.FindById("strawberry"), db.FindById("coffee")
        };

        // never leave the guided player without a way to finish the lesson (rerolled away, or no money left)
        static void Rescue(ShopService service, ScoopDatabase db, int wanted)
        {
            if (OwnedCount(service) >= wanted) return;
            foreach (var offer in service.State.Shop)
                if (offer != null && service.CanAfford(offer.Data)) return;
            service.SetOffers(DayOneOffers(db));
            service.GrantCoins(Mathf.Max(0, 6 - service.State.Coins));
        }

        // the snowflake switches of the shop cases (the whole cases when the cards have none)
        static IEnumerable<RectTransform> FreezeRects(ShopController shop)
        {
            bool any = false;
            foreach (var slot in shop.ShopSlots)
            {
                var button = slot != null && slot.Card != null ? slot.Card.FreezeButton : null;
                if (button == null || !button.gameObject.activeInHierarchy) continue;
                any = true;
                yield return (RectTransform)button.transform;
            }
            if (!any)
                foreach (var rt in SlotRects(shop.ShopSlots, null)) yield return rt;
        }

        // the slots of the cone and the bench that hold a scoop
        static IEnumerable<RectTransform> OwnedRects(ShopController shop, ShopService service)
        {
            foreach (var rt in SlotRects(shop.ConeSlots, i => service.State.Cone[i] != null)) yield return rt;
            foreach (var rt in SlotRects(shop.BenchSlots, i => service.State.Bench[i] != null)) yield return rt;
        }

        IEnumerator ShopDayOne(ShopController shop, GameSession session)
        {
            var service = shop.Service;
            var db = session.Settings.scoopDatabase;
            service.SetOffers(DayOneOffers(db));

            // 1. the run HUD
            yield return overlay.Run(new TutorialStep
            {
                text = "Welcome! Here are your " + Bold("coins") + ", the " + Bold("day") + ", your " + Bold("stars") +
                       " (10 to win) and your " + Bold("milk") + " (lose all 3 and you close).",
                targets = () => One(shop.RunHud)
            });

            // 2. buy two scoops
            yield return overlay.Run(new TutorialStep
            {
                text = Bold("Click") + " a flavor to buy it. Buy 2!",
                targets = () => SlotRects(shop.ShopSlots, null),
                dim = false,
                until = () =>
                {
                    Rescue(service, db, 2);
                    return OwnedCount(service) >= 2;
                }
            });

            // 3. cone and bench
            yield return overlay.Run(new TutorialStep
            {
                text = "Your " + Bold("cone") + ": only these scoops fight.",
                targets = () => SlotRects(shop.ConeSlots, null)
            });
            yield return overlay.Run(new TutorialStep
            {
                text = "The " + Bold("bench") + ": spare scoops. They don't fight.",
                targets = () => SlotRects(shop.BenchSlots, null)
            });

            // 4. right button
            bool held = false;
            Action onHeld = () => held = true;
            shop.StatusTooltipShown += onHeld;
            yield return overlay.Run(new TutorialStep
            {
                text = "Hold the " + Bold("right button") + " on a scoop to see what it does.",
                targets = () => OwnedRects(shop, service),
                dim = false,
                until = () => held
            });
            shop.StatusTooltipShown -= onHeld;

            // 5. serve
            yield return overlay.Run(new TutorialStep
            {
                text = "Ready? Press " + Bold("SERVE") + "!",
                targets = () => One(shop.ServeButton),
                dim = false,
                until = () => SceneFader.IsBusy
            });
        }

        IEnumerator ShopDayTwo(ShopController shop, GameSession session)
        {
            var service = shop.Service;
            var db = session.Settings.scoopDatabase;

            // 1. fusion, with a rigged shop: two copies of a flavor the player already owns
            // (a Lv1 one: two more Lv1 copies complete its fusion)
            ScoopData pick = null;
            foreach (var s in service.State.Cone) if (s != null && s.Level == 1 && (pick == null || s.Data.cost < pick.cost)) pick = s.Data;
            foreach (var s in service.State.Bench) if (s != null && s.Level == 1 && (pick == null || s.Data.cost < pick.cost)) pick = s.Data;
            if (pick != null)
            {
                var others = new List<ScoopData>();
                foreach (string id in new[] { "lemon", "watermelon", "coffee", "stracciatella" })
                {
                    var d = db.FindById(id);
                    if (d != null && d != pick && others.Count < 2) others.Add(d);
                }
                var offers = new List<ScoopData> { pick, pick };
                offers.AddRange(others);
                service.SetOffers(offers);

                bool fused = false;
                Action<FusionEvent> onFused = e => fused = true;
                service.Fused += onFused;
                yield return overlay.Run(new TutorialStep
                {
                    text = Bold("3 equal scoops") + " fuse into a stronger one. Buy both " + pick.displayName + "!",
                    targets = () => SlotRects(shop.ShopSlots, i => i < 2),
                    dim = false,
                    until = () => fused
                });
                service.Fused -= onFused;
                if (fused) yield return new WaitForSecondsRealtime(2f);   // the fusion show
            }

            // 2. freeze
            yield return overlay.Run(new TutorialStep
            {
                text = "The " + Bold("snowflake") + " freezes a flavor: it stays in the shop.",
                targets = () => FreezeRects(shop)
            });

            // 3. sell
            var sell = FindFirstObjectByType<SellZoneView>();
            if (sell != null)
                yield return overlay.Run(new TutorialStep
                {
                    text = "Drag a scoop here to " + Bold("sell") + " it.",
                    targets = () => One(sell)
                });

            Finish();
        }

        void Finish()
        {
            TutorialSettings.Enabled = false;
            tutorialRunId = null;
        }

        // ============================================================ Battle

        IEnumerator BattleRoutine()
        {
            yield return null;
            var battle = FindFirstObjectByType<BattleController>();
            var session = GameSession.Instance;
            if (battle == null || !session.HasRun || session.RunId != tutorialRunId || session.Day != 1 || !EnsureOverlay())
                yield break;

            overlay.ResetSkip();
            bool shifted = false;
            battle.TutorialShifted += () => shifted = true;

            while (SceneFader.IsBusy) yield return null;

            // 1. the goal
            yield return overlay.Run(new TutorialStep
            {
                text = "The first " + Bold("Like bar") + " to reach the " + Bold("target") + " wins.",
                targets = () => Rects(battle.PlayerBarRect, battle.OpponentBarRect, battle.TargetLabelRect),
                pause = true
            });

            // 2. licking
            if (!battle.IsBattleFinished)
                yield return overlay.Run(new TutorialStep
                {
                    text = "Your scoops " + Bold("lick") + " the " + Bold("judge") + " on their own. Every lick gives Like.",
                    targets = () => PlusJudge(battle.PlayerScoopRects(), battle.JudgeRectAt(BattleSide.Player)),
                    pause = true
                });

            // 3. the first Shift, if it happens
            while (!shifted && !battle.IsBattleFinished) yield return null;
            if (shifted && !battle.IsBattleFinished)
                yield return overlay.Run(new TutorialStep
                {
                    text = Bold("SHIFT!") + " The judges swapped seats, statuses included.",
                    targets = () => Rects(battle.JudgeRectAt(BattleSide.Player), battle.JudgeRectAt(BattleSide.Opponent)),
                    pause = true
                });
        }
    }
}
