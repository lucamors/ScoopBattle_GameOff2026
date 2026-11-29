using TMPro;

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// The sell cup. Lights up (pulsing) as soon as a cone/bench scoop is dragged, so the player sees
    /// where it can be thrown, and shows how many coins the sale gives. Brighter while hovered.
    /// </summary>
    public class SellZoneView : MonoBehaviour, IDropHandler, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] ShopController controller;
        [SerializeField] Image background;
        [SerializeField] Color normalColor = new Color(0.85f, 0.35f, 0.35f, 0.8f);
        [SerializeField] Color hoverColor = new Color(1f, 0.25f, 0.25f, 1f);

        [Header("While a sellable scoop is dragged")]
        [SerializeField] Color armedColor = new Color(1f, 0.85f, 0.4f, 0.8f);
        [Tooltip("Pulses per second of the armed highlight")]
        [SerializeField] float pulseSpeed = 1.5f;
        [Tooltip("Lowest alpha multiplier of the pulse")]
        [Range(0f, 1f)][SerializeField] float pulseMin = 0.35f;
        [Tooltip("Optional: badge shown above the cup with the sale value (e.g. coin icon)")]
        [SerializeField] GameObject valueBadge;
        [SerializeField] TMP_Text valueLabel;

        bool armed;
        bool hovered;

        void Awake()
        {
            background.color = normalColor;
            if (valueBadge != null) valueBadge.SetActive(false);
        }

        void OnEnable()
        {
            controller.DragStarted += OnDragStarted;
            controller.DragEnded += OnDragEnded;
        }

        void OnDisable()
        {
            controller.DragStarted -= OnDragStarted;
            controller.DragEnded -= OnDragEnded;
        }

        void OnDragStarted(ScoopCardView card)
        {
            if (!card.Slot.IsTeamSlot) return;
            var scoop = controller.Service.State.Get(card.Slot);
            if (scoop == null) return;

            armed = true;
            if (valueBadge != null) valueBadge.SetActive(true);
            if (valueLabel != null) valueLabel.text = "+" + controller.Service.SellValue(scoop);
            Paint();
        }

        void OnDragEnded(ScoopCardView card)
        {
            armed = false;
            hovered = false;
            if (valueBadge != null) valueBadge.SetActive(false);
            Paint();
        }

        void Update()
        {
            if (armed && !hovered) Paint();
        }

        void Paint()
        {
            if (!armed)
            {
                background.color = normalColor;
                return;
            }
            if (hovered)
            {
                background.color = hoverColor;
                return;
            }
            float t = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseSpeed * 2f * Mathf.PI);
            Color c = armedColor;
            c.a *= Mathf.Lerp(pulseMin, 1f, t);
            background.color = c;
        }

        public void OnDrop(PointerEventData eventData)
        {
            var dragged = eventData.pointerDrag != null ? eventData.pointerDrag.GetComponent<ScoopCardView>() : null;
            if (dragged != null) controller.HandleSell(dragged.Slot);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!eventData.dragging || !armed) return;
            hovered = true;
            Paint();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            Paint();
        }
    }
}
