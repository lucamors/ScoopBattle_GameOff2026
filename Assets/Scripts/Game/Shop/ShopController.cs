using System.Collections;

using ScoopBattle.Audio;
using ScoopBattle.Core;
using ScoopBattle.Flow;

using TMPro;

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    public class ShopController : MonoBehaviour, IEffectArrowCone
    {
        [Header("Slots")]
        [SerializeField] SlotView[] shopSlots;
        [SerializeField] SlotView[] coneSlots;
        [SerializeField] SlotView[] benchSlots;

        [Header("HUD")]
        [SerializeField] TMP_Text coinsLabel;
        [SerializeField] TMP_Text dayLabel;
        [SerializeField] TMP_Text messageLabel;
        [Tooltip("Optional: coins / day / wins box in the right panel")]
        [SerializeField] RunHudView runHud;
        [SerializeField] Button rerollButton;
        [Tooltip("Optional: reroll price shown on the button (coin badge)")]
        [SerializeField] TMP_Text rerollCostLabel;
        [Tooltip("Optional: coin behind the reroll price, darkened when the reroll can't be paid")]
        [SerializeField] Graphic rerollCostIcon;
        [SerializeField] Color unaffordableCostColor = new Color32(170, 24, 56, 255);
        [SerializeField] Color unaffordableIconTint = new Color(0.8f, 0.8f, 0.85f, 1f);
        [SerializeField] Button serveButton;
        [SerializeField] float messageDuration = 2f;

        [Header("Details")]
        [SerializeField] ScoopDetailView detailView;
        [Tooltip("Optional: today's tier odds, shown in place of the info card while no scoop is hovered")]
        [SerializeField] ShopOddsView oddsView;

        [Header("Selection")]
        [SerializeField] ScoopSelectionSprites selection;

        [Header("Fusion")]
        [Tooltip("Optional: the fusion show (copies fly together, impact, LV label). Without it the scoop just pops.")]
        [SerializeField] FusionFx fusionFx;

        [Header("SFX")]
        [SerializeField] AudioSource sfxSource;
        [Tooltip("Left button pressed on a scoop (shop case, cone or bench)")]
        [SerializeField] AudioClip pickSound;
        [Tooltip("A scoop placed on the cone or the bench (dragged there, or bought with a click)")]
        [SerializeField] AudioClip dropSound;
        [Range(0f, 1f)][SerializeField] float pickVolume = 0.7f;
        [Range(0f, 1f)][SerializeField] float dropVolume = 0.8f;
        [Tooltip("Random pitch change of each play (+-), so repeated sounds do not feel mechanical")]
        [Range(0f, 0.2f)][SerializeField] float pitchJitter = 0.04f;

        [Header("Effect preview")]
        [Tooltip("Arrows from the hovered / dragged scoop to the cone slots its effects would reach " +
                 "(sorting: above the badges 30 and the hover ring 40, below the drop ring 50)")]
        [SerializeField] EffectArrows effectArrows = new EffectArrows();

        ShopConfig config;
        Coroutine messageRoutine;
        ScoopCardView hoveredCard;
        Color rerollCostColor;

        public ShopService Service { get; private set; }
        public ScoopSelectionSprites Selection => selection;

        /// <summary>A scoop started being dragged (e.g. the sell cup lights up for cone/bench scoops).</summary>
        public event System.Action<ScoopCardView> DragStarted;
        public event System.Action<ScoopCardView> DragEnded;

        // ---- Tutorial hooks (read-only access to the views, and what the player did) ----
        /// <summary>The right button was held on a case or a scoop (status / keyword explanations).</summary>
        public event System.Action StatusTooltipShown;
        public System.Collections.Generic.IReadOnlyList<SlotView> ShopSlots => shopSlots;
        public System.Collections.Generic.IReadOnlyList<SlotView> ConeSlots => coneSlots;
        public System.Collections.Generic.IReadOnlyList<SlotView> BenchSlots => benchSlots;
        public Button ServeButton => serveButton;
        public RunHudView RunHud => runHud;

        void Awake()
        {
            var session = GameSession.Instance;
            session.EnsureRun();
            Service = session.Shop;
            config = session.Settings.shopConfig;
            foreach (var slot in AllSlots()) slot.Init(this);
            if (fusionFx != null) fusionFx.Init(this);

            Service.Changed += Refresh;
            Service.Fused += OnFused;
            StatusDiscovery.Changed += OnDiscoveryChanged;
            rerollButton.onClick.AddListener(() => Report(Service.Reroll()));
            serveButton.onClick.AddListener(Serve);
            messageLabel.text = string.Empty;
            if (rerollCostLabel != null) rerollCostColor = rerollCostLabel.color;
        }

        void Start()
        {
            Refresh();
            int bonus = Service.State.BonusCoinsToday;
            if (bonus > 0) ShowMessage($"+{bonus} bonus coin{(bonus == 1 ? "" : "s")} from your scoops!");
        }

        // a keyword was read: the NEW badges of the cases update at the end of the frame
        // (never re-entering the tooltip that just reported it)
        bool discoveryDirty;
        void OnDiscoveryChanged() => discoveryDirty = true;

        void LateUpdate()
        {
            effectArrows.Nudge();
            if (!discoveryDirty) return;
            discoveryDirty = false;
            for (int i = 0; i < shopSlots.Length; i++)
            {
                var offer = Service.State.Shop[i];
                if (offer != null) shopSlots[i].Card.ShowOffer(offer, offer.Data.cost, Service.CanAfford(offer.Data));
            }
        }

        void OnDestroy()
        {
            StatusDiscovery.Changed -= OnDiscoveryChanged;
            if (Service == null) return;
            Service.Changed -= Refresh;
            Service.Fused -= OnFused;
        }

        // ---------- Input from views ----------

        public void HandleDrop(SlotRef from, SlotRef to)
        {
            if (from == to || to.Zone == Zone.Shop) return;
            // the dragged case is still under the pointer: a fused copy flies from the drop point
            if (from.Zone == Zone.Shop) SetBuyOrigin(from, to);
            var result = from.Zone == Zone.Shop ? Service.Buy(from.Index, to) : Service.Move(from, to);
            if (Report(result) && to.IsTeamSlot) PlaySfx(dropSound, dropVolume);
        }

        /// <summary>Whether dropping the scoop of <paramref name="from"/> on <paramref name="to"/> would succeed.</summary>
        public bool CanDrop(SlotRef from, SlotRef to)
        {
            if (from == to || to.Zone == Zone.Shop) return false;
            var result = from.Zone == Zone.Shop ? Service.CanBuy(from.Index, to) : Service.CanMove(from, to);
            return result == ShopResult.Ok;
        }

        public void HandleSell(SlotRef from)
        {
            if (!from.IsTeamSlot) return;
            var scoop = Service.State.Get(from);
            int value = scoop != null ? Service.SellValue(scoop) : 0;
            if (Report(Service.Sell(from))) ShowMessage($"Sold for {value} coin{(value == 1 ? "" : "s")}");
        }

        public void ToggleFreeze(SlotRef slot)
        {
            if (slot.Zone == Zone.Shop) Report(Service.ToggleFreeze(slot.Index));
        }

        /// <summary>Left button pressed on a card: the pick sound, if the card holds a scoop.</summary>
        public void NotifyPressed(ScoopCardView card)
        {
            SlotRef slot = card.Slot;
            bool full = slot.Zone == Zone.Shop ? Service.State.Shop[slot.Index] != null : Service.State.Get(slot) != null;
            if (full) PlaySfx(pickSound, pickVolume);
        }

        void PlaySfx(AudioClip clip, float volume)
        {
            if (sfxSource == null || clip == null) return;
            sfxSource.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            sfxSource.PlayOneShot(clip, volume * AudioVolumes.SfxGain);
        }

        public void NotifyDragStarted(ScoopCardView card)
        {
            ClearEffectPreview();
            DragStarted?.Invoke(card);
        }

        public void NotifyDragEnded(ScoopCardView card)
        {
            ClearEffectPreview();
            DragEnded?.Invoke(card);
        }

        public void OnCardClicked(ScoopCardView card, PointerEventData.InputButton button)
        {
            // the right button shows the statuses while held (SetStatusTooltip); freezing uses the snowflake button
            if (card.Slot.Zone != Zone.Shop) return;
            int index = card.Slot.Index;
            if (button != PointerEventData.InputButton.Left) return;

            var offer = Service.State.Shop[index];
            if (offer == null) return;
            if (!Service.TryFindAutoTarget(offer.Data, out var target))
            {
                ShowMessage("No free slot!");
                return;
            }
            SetBuyOrigin(card.Slot, target);
            if (Report(Service.Buy(index, target))) PlaySfx(dropSound, dropVolume);
        }

        void Serve()
        {
            var iceCream = Service.State.GetIceCream();
            if (iceCream.Count == 0)
            {
                ShowMessage("Your cone is empty!");
                return;
            }
            GameSession.Instance.GoToBattle();
        }

        // ---------- Hover details ----------

        /// <summary>
        /// Status explanations beside the card: shown while the right button is held on a case or a scoop,
        /// hidden on release (or when the pointer leaves the scoop).
        /// </summary>
        public void SetStatusTooltip(ScoopCardView card, bool show)
        {
            if (show && card != hoveredCard) ShowDetails(card);
            if (show) StatusTooltipShown?.Invoke();
            if (show || card == hoveredCard) detailView.StatusTooltipOpen = show;
        }

        public void ShowDetails(ScoopCardView card)
        {
            // another scoop: its explanations stay closed until it is right-clicked
            if (card != hoveredCard) detailView.StatusTooltipOpen = false;
            hoveredCard = card;
            UpdateDetails();
        }

        /// <summary>Hides the details. When a card is given, only hides if that card is the hovered one.</summary>
        public void HideDetails(ScoopCardView card = null)
        {
            if (card != null && card != hoveredCard) return;
            hoveredCard = null;
            detailView.Hide();
            if (!previewFromDrag) ClearEffectPreview();
        }

        void UpdateDetails()
        {
            if (hoveredCard == null || !hoveredCard.isActiveAndEnabled)
            {
                HideDetails();
                return;
            }

            var slot = hoveredCard.Slot;
            var anchor = (RectTransform)hoveredCard.transform;
            if (slot.Zone == Zone.Shop)
            {
                var offer = Service.State.Shop[slot.Index];
                if (offer == null) HideDetails();
                else detailView.ShowOffer(offer, offer.Data.cost, Service.CountOwned(offer.Data, 1), config, anchor);
            }
            else
            {
                var scoop = Service.State.Get(slot);
                if (scoop == null) HideDetails();
                else
                {
                    detailView.ShowScoop(scoop, config, Service.CountOwned(scoop.Data, scoop.Level), Service.SellValue(scoop), anchor);
                    // hovered on the cone: mark the scoops its effects reach
                    if (!previewFromDrag)
                    {
                        if (slot.Zone == Zone.Cone) ShowEffectPreview(scoop.Data, slot.Index);
                        else ClearEffectPreview();
                    }
                }
            }
        }

        // ---------- Effect preview (which cone slots the effects of a scoop reach) ----------

        bool previewFromDrag;
        int previewSource = -1;

        /// <summary>The dragged scoop is over a cone slot: mark the slots its effects would reach from there.</summary>
        public void PreviewEffectsAt(ScoopCardView dragged, SlotRef coneSlot)
        {
            ScoopData data = DataOf(dragged.Slot);
            if (data == null || !CanDrop(dragged.Slot, coneSlot)) ClearEffectPreview();
            else ShowEffectPreview(data, coneSlot.Index);
            previewFromDrag = true;
        }

        /// <summary>The dragged scoop left a cone slot.</summary>
        public void EndPreviewAt(SlotRef coneSlot)
        {
            if (previewSource == coneSlot.Index) ClearEffectPreview();
            previewFromDrag = true;   // still dragging: hovering scoops must not show their own marks
        }

        ScoopData DataOf(SlotRef slot)
        {
            if (slot.Zone == Zone.Shop) return Service.State.Shop[slot.Index]?.Data;
            return Service.State.Get(slot)?.Data;
        }

        void ShowEffectPreview(ScoopData data, int sourceSlot)
        {
            ClearEffectPreview();
            if (!effectArrows.IsReady || !ScoopEffects.HasPositional(data)) return;
            previewSource = sourceSlot;
            effectArrows.Show(data, sourceSlot, this);
        }

        void ClearEffectPreview()
        {
            previewFromDrag = false;
            previewSource = -1;
            effectArrows.Clear();
        }

        int IEffectArrowCone.SlotCount => coneSlots.Length;
        Vector3 IEffectArrowCone.ScoopCenter(int slot) => coneSlots[slot].ScoopCenter;
        bool IEffectArrowCone.IsOccupied(int slot) => Service.State.Cone[slot] != null;
        Transform IEffectArrowCone.ArrowParent => coneSlots[0].transform.parent;

        // ---------- View sync ----------

        void Refresh()
        {
            var state = Service.State;
            coinsLabel.text = $"Coins: {state.Coins}";
            dayLabel.text = $"Day {state.Day}";
            if (runHud != null)
            {
                var session = GameSession.Instance;
                runHud.Show(state, Service.CoinsTomorrow, session.Run.Lives, session.Settings.battleConfig.startingLives, session.Run.WinsToWin);
            }
            bool canReroll = state.Coins >= config.rerollCost;
            rerollButton.interactable = canReroll;
            if (rerollCostLabel != null)
            {
                rerollCostLabel.text = config.rerollCost.ToString();
                rerollCostLabel.color = canReroll ? rerollCostColor : unaffordableCostColor;
            }
            if (rerollCostIcon != null) rerollCostIcon.color = canReroll ? Color.white : unaffordableIconTint;
            if (oddsView != null) oddsView.Show(Service, state.Day, config);

            for (int i = 0; i < shopSlots.Length; i++)
            {
                var offer = state.Shop[i];
                shopSlots[i].SetSoldOut(offer == null);
                if (offer == null) shopSlots[i].Card.Hide();
                else shopSlots[i].Card.ShowOffer(offer, offer.Data.cost, Service.CanAfford(offer.Data));
            }
            RefreshTeam(coneSlots, state.Cone);
            RefreshTeam(benchSlots, state.Bench);
            UpdateDetails();
        }

        void RefreshTeam(SlotView[] views, ScoopInstance[] scoops)
        {
            for (int i = 0; i < views.Length; i++)
            {
                var scoop = scoops[i];
                if (scoop == null) views[i].Card.Hide();
                else views[i].Card.ShowScoop(scoop);
            }
        }

        // ---------- Fusion feedback ----------

        readonly System.Collections.Generic.Dictionary<Transform, Vector3> popBaseScales =
            new System.Collections.Generic.Dictionary<Transform, Vector3>();

        void OnFused(FusionEvent e)
        {
            ShowMessage($"Fusion! {e.Result.Data.displayName} is now Lv{e.Result.Level}");
            if (fusionFx != null && fusionFx.isActiveAndEnabled)
            {
                fusionFx.Enqueue(e);
                return;
            }
            var card = CardAt(e.Target);
            if (card != null) StartCoroutine(FusePop(card.transform));
        }

        void SetBuyOrigin(SlotRef shopSlot, SlotRef target)
        {
            var card = CardAt(shopSlot);
            if (fusionFx != null && card != null) fusionFx.SetBuyOrigin(card.transform.position, target);
        }

        /// <summary>The card shown in a slot (shop case, cone or bench), or null.</summary>
        public ScoopCardView CardAt(SlotRef slot)
        {
            foreach (var view in AllSlots())
                if (view.Ref == slot) return view.Card;
            return null;
        }

        IEnumerator FusePop(Transform target)
        {
            if (!popBaseScales.TryGetValue(target, out var baseScale))
            {
                baseScale = target.localScale;
                popBaseScales[target] = baseScale;
            }
            const float duration = 0.3f;
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                float scale = 1f + 0.4f * Mathf.Sin(t / duration * Mathf.PI);
                target.localScale = baseScale * scale;
                yield return null;
            }
            target.localScale = baseScale;
        }

        bool Report(ShopResult result)
        {
            switch (result)
            {
                case ShopResult.Ok: return true;
                case ShopResult.NotEnoughCoins: ShowMessage("Not enough coins!"); break;
                case ShopResult.Occupied: ShowMessage("That slot is taken."); break;
                case ShopResult.MaxLevel: ShowMessage("Already at max level!"); break;
                case ShopResult.Empty: ShowMessage("Nothing there."); break;
                default: ShowMessage("Can't do that."); break;
            }
            return false;
        }

        void ShowMessage(string text)
        {
            if (messageRoutine != null) StopCoroutine(messageRoutine);
            messageRoutine = StartCoroutine(MessageRoutine(text));
        }

        IEnumerator MessageRoutine(string text)
        {
            messageLabel.text = text;
            yield return new WaitForSeconds(messageDuration);
            messageLabel.text = string.Empty;
            messageRoutine = null;
        }

        System.Collections.Generic.IEnumerable<SlotView> AllSlots()
        {
            foreach (var s in shopSlots) yield return s;
            foreach (var s in coneSlots) yield return s;
            foreach (var s in benchSlots) yield return s;
        }
    }
}
