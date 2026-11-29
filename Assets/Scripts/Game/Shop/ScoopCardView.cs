using ScoopBattle.Core;

using TMPro;

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Minimal visual of a scoop inside a SlotView: just the scoop, level decorations and the frozen marker.
    /// Details are shown by ScoopDetailView on hover. Each slot owns exactly one card that is repainted
    /// from the state; dragging only moves it visually, the actual move happens in ShopService.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup), typeof(Canvas))]
    public class ScoopCardView : MonoBehaviour,
        IBeginDragHandler, IDragHandler, IEndDragHandler,
        IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler
    {
        [Tooltip("Main art (scoop, or case tray in the shop). Optional when Case Crop is used.")]
        [SerializeField] Image scoopImage;
        [Tooltip("Optional: shows a pixel crop of the flavor's case art (e.g. bench tubs filled with that gelato)")]
        [SerializeField] RawImage caseCrop;
        [Tooltip("Pixel rect inside the case art shown by Case Crop (origin bottom-left)")]
        [SerializeField] RectInt caseCropRect = new RectInt(16, 17, 15, 16);
        [Tooltip("Optional case art used (tinted with the flavor color) when the flavor has no Case Sprite. Empty = plain flavor color")]
        [SerializeField] Sprite fallbackCaseSprite;
        [Tooltip("Show the flavor's case art (tray) instead of the scoop, e.g. in the bench tubs. Shop cards always use it.")]
        [SerializeField] bool useCaseArt;
        [Tooltip("Element i is shown from level i + 2 (e.g. sprinkles at Lv2, cherry at Lv3)")]
        [SerializeField] GameObject[] levelDecorations;
        [SerializeField] GameObject frozenOverlay;
        [Tooltip("Optional (team scoops): Like and status badges shown on the scoop, hidden while pressed or dragged")]
        [SerializeField] ScoopBadgesView badges;
        [Header("Drag feedback")]
        [Tooltip("Shown while the card is pressed or dragged (e.g. a round scoop instead of the case tray)")]
        [SerializeField] GameObject dragVisual;
        [Tooltip("Optional scoop image inside the drag visual, painted with the flavor")]
        [SerializeField] Image dragScoopImage;
        [Tooltip("Hidden while the card is pressed or dragged (e.g. the case tray and labels)")]
        [SerializeField] GameObject[] hideWhileDragging;

        [Header("Selection ring")]
        [Tooltip("Image 24x24 centered on the round scoop (the card's own scoop, or the one in the drag visual). " +
                 "Shows the hover ring and the animated select arcs of the ShopController's Selection sprites.")]
        [SerializeField] Image selectionImage;
        [Tooltip("Show the hover ring when the pointer is over the card (only makes sense for round scoops, e.g. the cone)")]
        [SerializeField] bool showHoverRing = true;
        [Tooltip("Sorting order of the hover ring: above every resting scoop (so neighbors never cover it), " +
                 "below the drop target rings and the dragged scoop. A Canvas is added to the Selection image if missing.")]
        [SerializeField] int hoverRingSortingOrder = 40;

        [Header("Optional (shop cases)")]
        [Tooltip("Tray in the color of the flavor tier, drawn over the case art (same rect). Hidden for team scoops.")]
        [SerializeField] Image tierTray;
        [Tooltip("Tray sprite of each tier")]
        [SerializeField] ScoopTierCatalog tiers;
        [SerializeField] TMP_Text nameLabel;
        [SerializeField] TMP_Text costLabel;
        [Tooltip("Coin behind the price: tinted with Unaffordable Icon Tint when the offer can't be bought")]
        [SerializeField] Graphic costIcon;
        [Tooltip("Clickable freeze toggle (UI_Icons_freeze). The only way to freeze a case: holding the right button shows the status explanations.")]
        [SerializeField] Button freezeButton;
        [Tooltip("Optional (shop cases): NEW badge shown while the offer has a status the player never read about")]
        [SerializeField] GameObject newBadge;
        [Tooltip("Snowflake inside the freeze badge: dimmed while the offer is not frozen")]
        [SerializeField] Graphic freezeIcon;
        [Tooltip("Alpha of the freeze icon while the offer is not frozen")]
        [Range(0f, 1f)][SerializeField] float freezeIdleAlpha = 0.55f;
        [Tooltip("Multiplied on the case art when the player can't afford the offer")]
        [SerializeField] Color unaffordableTint = new Color(0.55f, 0.55f, 0.62f, 1f);
        [Tooltip("Multiplied on the price coin when the player can't afford the offer (lighter, so the red price stays readable)")]
        [SerializeField] Color unaffordableIconTint = new Color(0.8f, 0.8f, 0.85f, 1f);
        [SerializeField] Color unaffordableCostColor = new Color32(170, 24, 56, 255);

        [Tooltip("Sorting order on the root canvas layer while idle. Must be above the slots so the card gets the pointer events. Higher = drawn on top (e.g. upper cone scoops).")]
        [SerializeField] int restingSortingOrder = 1;

        const int DragSortingOrder = 100;

        ShopController controller;
        CanvasGroup group;
        Canvas canvas;
        Canvas selectionCanvas;
        RectTransform rect;
        Sprite defaultSprite;
        Sprite defaultDragSprite;
        ScoopData currentData;
        Color defaultCostColor;
        bool pressed;
        bool hovered;
        bool dragging;
        float selectTimer;
        bool[] hiddenStates;

        public SlotRef Slot { get; private set; }
        /// <summary>The snowflake switch of a shop case (the tutorial points at it).</summary>
        public Button FreezeButton => freezeButton;

        void Awake()
        {
            group = GetComponent<CanvasGroup>();
            canvas = GetComponent<Canvas>();
            rect = (RectTransform)transform;
            if (scoopImage != null) defaultSprite = scoopImage.sprite;
            if (costLabel != null) defaultCostColor = costLabel.color;
            ApplyRestingSorting();
            if (dragScoopImage != null) defaultDragSprite = dragScoopImage.sprite;
            if (dragVisual != null) dragVisual.SetActive(false);
            if (selectionImage != null)
            {
                selectionImage.raycastTarget = false;
                // own canvas so the ring can be sorted above the neighboring scoops instead of inheriting this card's order
                if (!selectionImage.TryGetComponent(out selectionCanvas))
                    selectionCanvas = selectionImage.gameObject.AddComponent<Canvas>();
                selectionImage.gameObject.SetActive(false);
            }
        }

        public void Init(ShopController owner, SlotRef slot)
        {
            controller = owner;
            Slot = slot;
            if (freezeButton != null) freezeButton.onClick.AddListener(() => controller.ToggleFreeze(Slot));
        }

        public void ShowScoop(ScoopInstance scoop)
        {
            gameObject.SetActive(true);
            Paint(scoop.Data);
            SetTierTray(null, Color.white);
            SetDecorations(scoop.Level);
            frozenOverlay.SetActive(false);
            if (newBadge != null) newBadge.SetActive(false);
            if (badges != null)
            {
                badges.Show(scoop);
                badges.gameObject.SetActive(!pressed);
            }
        }

        public void ShowOffer(ShopOffer offer, int cost, bool affordable)
        {
            gameObject.SetActive(true);
            Paint(offer.Data);
            if (!affordable && scoopImage != null) scoopImage.color *= unaffordableTint;
            // lighter dimming than the case art: the tier color must stay recognizable
            SetTierTray(offer.Data, affordable ? Color.white : unaffordableIconTint);
            if (nameLabel != null) nameLabel.text = offer.Data.displayName;
            if (costLabel != null)
            {
                costLabel.text = cost.ToString();
                costLabel.color = affordable ? defaultCostColor : unaffordableCostColor;
            }
            if (costIcon != null) costIcon.color = affordable ? Color.white : unaffordableIconTint;
            SetDecorations(1);
            frozenOverlay.SetActive(offer.Frozen);
            if (newBadge != null) newBadge.SetActive(StatusDiscovery.HasNew(offer.Data, StatusDiscovery.Context.Shop));
            if (freezeIcon != null) freezeIcon.color = new Color(1f, 1f, 1f, offer.Frozen ? 1f : freezeIdleAlpha);
        }

        public void Hide() => gameObject.SetActive(false);

        // the case tray in the tier color (null data = no tray, e.g. a scoop in the cone)
        void SetTierTray(ScoopData data, Color tint)
        {
            if (tierTray == null) return;
            ScoopTierCatalog.Entry look = default;
            bool show = data != null && tiers != null && tiers.TryGet(data.tier, out look) && look.tray != null;
            // stays hidden while pressed (the drag visual replaces the case): restored by ShowDragVisual
            tierTray.gameObject.SetActive(show && !pressed);
            if (!show) return;
            tierTray.sprite = look.tray;
            tierTray.color = tint;
        }

        void SetDecorations(int level)
        {
            for (int i = 0; i < levelDecorations.Length; i++)
                levelDecorations[i].SetActive(level >= i + 2);
        }

        void Paint(ScoopData data)
        {
            currentData = data;
            if (scoopImage != null)
            {
                var custom = Slot.Zone == Zone.Shop || useCaseArt ? data.caseSprite : data.sprite;
                scoopImage.sprite = custom != null ? custom : defaultSprite;
                scoopImage.color = custom != null ? Color.white : data.color;
            }
            if (caseCrop != null) PaintCaseCrop(data);
        }

        void PaintCaseCrop(ScoopData data)
        {
            var art = data.caseSprite != null ? data.caseSprite : fallbackCaseSprite;
            if (art == null)
            {
                // no case art at all: plain flavor color
                caseCrop.texture = null;
                caseCrop.uvRect = new Rect(0, 0, 1, 1);
                caseCrop.color = data.color;
                return;
            }
            var tex = art.texture;
            var r = art.rect; // pixel rect of the sprite inside its texture (textureRect can be trimmed)
            caseCrop.texture = tex;
            caseCrop.uvRect = new Rect(
                (r.x + caseCropRect.x) / tex.width, (r.y + caseCropRect.y) / tex.height,
                (float)caseCropRect.width / tex.width, (float)caseCropRect.height / tex.height);
            caseCrop.color = data.caseSprite != null ? Color.white : data.color;
        }

        // ---------- Hover ----------

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (eventData.dragging) return;
            controller.ShowDetails(this);
            hovered = true;
            RefreshSelection();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            controller.HideDetails(this);
            hovered = false;
            RefreshSelection();
        }

        // ---------- Drag & drop ----------

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            controller.HideDetails();
            dragging = true;
            controller.NotifyDragStarted(this);
            ShowDragVisual(true);
            canvas.overrideSorting = true;
            canvas.sortingLayerID = canvas.rootCanvas.sortingLayerID;
            canvas.sortingOrder = DragSortingOrder;
            group.blocksRaycasts = false;
            group.alpha = 0.85f;
            FollowPointer(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            FollowPointer(eventData);
        }

        public void OnEndDrag(PointerEventData eventData) => ResetDragVisuals();

        // A card can be hidden mid-drag (e.g. sold), in which case OnEndDrag is never called.
        void OnDisable()
        {
            hovered = false;
            ResetDragVisuals();
        }

        void ResetDragVisuals()
        {
            if (canvas == null) return;
            if (dragging)
            {
                dragging = false;
                if (controller != null) controller.NotifyDragEnded(this);
            }
            ShowDragVisual(false);
            ApplyRestingSorting();
            group.blocksRaycasts = true;
            group.alpha = 1f;
            rect.anchoredPosition = Vector2.zero;
        }

        void ApplyRestingSorting()
        {
            canvas.overrideSorting = true;
            canvas.sortingLayerID = canvas.rootCanvas.sortingLayerID;
            canvas.sortingOrder = restingSortingOrder;
        }

        void FollowPointer(PointerEventData eventData)
        {
            var parentRect = (RectTransform)rect.parent;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(
                    parentRect, eventData.position, eventData.pressEventCamera, out var world))
                rect.position = world;
        }

        // ---------- Press feedback ----------

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
            {
                ShowDragVisual(true);
                if (controller != null) controller.NotifyPressed(this);
            }
            // hold the right button to read the statuses of this scoop
            else if (eventData.button == PointerEventData.InputButton.Right) controller.SetStatusTooltip(this, true);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Right)
            {
                controller.SetStatusTooltip(this, false);
                return;
            }
            // when a drag happened, OnEndDrag cleans up instead
            if (!eventData.dragging) ShowDragVisual(false);
        }

        void ShowDragVisual(bool show)
        {
            if (show == pressed) return;
            pressed = show;

            if (show)
            {
                hiddenStates = new bool[hideWhileDragging.Length];
                for (int i = 0; i < hideWhileDragging.Length; i++)
                {
                    hiddenStates[i] = hideWhileDragging[i].activeSelf;
                    hideWhileDragging[i].SetActive(false);
                }
                if (dragScoopImage != null && currentData != null)
                {
                    dragScoopImage.sprite = currentData.sprite != null ? currentData.sprite : defaultDragSprite;
                    dragScoopImage.color = currentData.sprite != null ? Color.white : currentData.color;
                }
                selectTimer = 0f;
            }
            else if (hiddenStates != null)
            {
                for (int i = 0; i < hideWhileDragging.Length; i++) hideWhileDragging[i].SetActive(hiddenStates[i]);
            }

            if (dragVisual != null) dragVisual.SetActive(show);
            if (badges != null) badges.gameObject.SetActive(!show);
            RefreshSelection();
        }

        /// <summary>Pressed/dragged = animated select arcs, hovered = thin ring, otherwise nothing.</summary>
        void RefreshSelection()
        {
            if (selectionImage == null || controller == null) return;
            var sprites = controller.Selection;
            Sprite sprite = pressed ? sprites.SelectFrame(selectTimer)
                : hovered && showHoverRing ? sprites.hover
                : null;
            selectionImage.sprite = sprite;
            selectionImage.gameObject.SetActive(sprite != null);
            if (sprite == null || selectionCanvas == null) return;

            // a Canvas loses its sorting override while inactive: set it every time the ring is shown.
            // Pressed/dragged: just above the dragged scoop; hovered: above every resting scoop.
            selectionCanvas.overrideSorting = true;
            selectionCanvas.sortingLayerID = canvas.rootCanvas.sortingLayerID;
            selectionCanvas.sortingOrder = pressed ? DragSortingOrder + 1 : hoverRingSortingOrder;
        }

        void Update()
        {
            if (!pressed || selectionImage == null) return;
            selectTimer += Time.unscaledDeltaTime;
            RefreshSelection();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.dragging) return;
            controller.OnCardClicked(this, eventData.button);
        }
    }
}
