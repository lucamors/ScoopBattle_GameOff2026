using ScoopBattle.Core;

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    public class SlotView : MonoBehaviour, IDropHandler, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] Zone zone;
        [SerializeField] int index;
        [SerializeField] ScoopCardView card;
        [SerializeField] Image background;
        [SerializeField] Color normalColor = new Color(1f, 1f, 1f, 0.35f);
        [Tooltip("Background while a scoop that can be dropped here is dragged over the slot")]
        [SerializeField] Color hoverColor = new Color(1f, 0.85f, 0.4f, 0.8f);
        [Tooltip("Background while a scoop that can NOT be dropped here is dragged over the slot")]
        [SerializeField] Color invalidColor = new Color(1f, 0.45f, 0.45f, 0.6f);

        [Header("Drop target ring (optional)")]
        [Tooltip("Image (24x24, centered on the scoop) showing the target_ok / target_no ring of the Selection sprites. " +
                 "When set, the background is not tinted. A Canvas on it keeps the ring above the scoops.")]
        [SerializeField] Image targetImage;
        [SerializeField] int targetSortingOrder = 50;

        [Header("Sold out (optional, shop cases)")]
        [Tooltip("Shown when the case has been bought out (e.g. the SOLD OUT tag)")]
        [SerializeField] GameObject soldOutVisual;
        [Tooltip("Background color while sold out")]
        [SerializeField] Color soldOutColor = new Color(0.72f, 0.72f, 0.8f, 1f);

        ShopController controller;
        bool soldOut;

        public SlotRef Ref => new SlotRef(zone, index);
        public ScoopCardView Card => card;

        /// <summary>World position of the scoop center (the drop ring is centered on it), also when the slot is empty.</summary>
        public Vector3 ScoopCenter => (targetImage != null ? targetImage.transform : transform).position;

        public void Init(ShopController owner)
        {
            controller = owner;
            card.Init(owner, Ref);
            ClearHighlight();
        }

        public void SetSoldOut(bool value)
        {
            if (soldOutVisual == null || value == soldOut) return;
            soldOut = value;
            soldOutVisual.SetActive(value);
            ClearHighlight();
        }

        public void OnDrop(PointerEventData eventData)
        {
            ClearHighlight();
            var dragged = DraggedCard(eventData);
            if (dragged != null) controller.HandleDrop(dragged.Slot, Ref);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!eventData.dragging || zone == Zone.Shop) return;
            var dragged = DraggedCard(eventData);
            if (dragged == null || dragged.Slot == Ref) return;

            bool ok = controller.CanDrop(dragged.Slot, Ref);
            if (zone == Zone.Cone) controller.PreviewEffectsAt(dragged, Ref);
            if (targetImage != null)
            {
                var sprites = controller.Selection;
                targetImage.sprite = ok ? sprites.targetOk : sprites.targetNo;
                targetImage.gameObject.SetActive(targetImage.sprite != null);
                // a Canvas loses its sorting override while inactive: set it every time the ring appears
                if (targetImage.TryGetComponent(out Canvas ringCanvas))
                {
                    ringCanvas.overrideSorting = true;
                    ringCanvas.sortingLayerID = ringCanvas.rootCanvas.sortingLayerID;
                    ringCanvas.sortingOrder = targetSortingOrder;
                }
            }
            else
            {
                background.color = ok ? hoverColor : invalidColor;
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            ClearHighlight();
            if (eventData.dragging && zone == Zone.Cone && controller != null) controller.EndPreviewAt(Ref);
        }

        void ClearHighlight()
        {
            background.color = soldOut ? soldOutColor : normalColor;
            if (targetImage != null) targetImage.gameObject.SetActive(false);
        }

        static ScoopCardView DraggedCard(PointerEventData eventData) =>
            eventData.pointerDrag != null ? eventData.pointerDrag.GetComponent<ScoopCardView>() : null;
    }
}
