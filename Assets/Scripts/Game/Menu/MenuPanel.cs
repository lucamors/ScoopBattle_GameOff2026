using System;

using DG.Tweening;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// A full-screen menu panel (settings, recipe book): a dark layer that blocks the scene underneath
    /// and a window that pops in. Runs on unscaled time, so it works while the game is paused or slowed.
    /// </summary>
    public abstract class MenuPanel : MonoBehaviour
    {
        [Tooltip("Full-screen dark layer: blocks clicks to the scene and closes the panel when clicked")]
        [SerializeField] Image dim;
        [Range(0f, 1f)][SerializeField] float dimAlpha = 0.65f;
        [Tooltip("The window that pops in")]
        [SerializeField] RectTransform window;
        [SerializeField] Button closeButton;
        [SerializeField] float openDuration = 0.28f;
        [SerializeField] float closeDuration = 0.14f;
        [Tooltip("Clicking the dark layer outside the window closes the panel")]
        [SerializeField] bool closeOnDimClick = true;

        public bool IsOpen { get; private set; }

        /// <summary>The panel finished closing.</summary>
        public event Action Closed;

        protected virtual void Awake()
        {
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (dim != null && closeOnDimClick)
            {
                var button = dim.GetComponent<Button>();
                if (button == null)
                {
                    button = dim.gameObject.AddComponent<Button>();
                    button.transition = Selectable.Transition.None;
                }
                button.onClick.AddListener(Close);
            }
            // NOTE: a panel saved inactive wakes up inside Open(): it must stay active then
            if (!IsOpen) gameObject.SetActive(false);
        }

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            gameObject.SetActive(true);
            OnOpening();
            if (dim != null)
            {
                dim.DOKill();
                SetDimAlpha(0f);
                DOTween.To(() => dim.color.a, SetDimAlpha, dimAlpha, openDuration).SetTarget(dim).SetUpdate(true).SetLink(gameObject);
            }
            if (window != null)
            {
                window.DOKill();
                window.localScale = Vector3.one * 0.6f;
                window.DOScale(1f, openDuration).SetEase(Ease.OutBack, 2.2f).SetUpdate(true).SetLink(gameObject);
            }
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            OnClosing();
            if (dim != null)
            {
                dim.DOKill();
                DOTween.To(() => dim.color.a, SetDimAlpha, 0f, closeDuration).SetTarget(dim).SetUpdate(true).SetLink(gameObject);
            }
            if (window != null)
            {
                window.DOKill();
                window.DOScale(0.6f, closeDuration).SetEase(Ease.InBack).SetUpdate(true).SetLink(gameObject)
                      .OnComplete(Finish);
            }
            else Finish();
        }

        void Finish()
        {
            if (IsOpen) return;   // reopened while closing
            gameObject.SetActive(false);
            Closed?.Invoke();
        }

        void SetDimAlpha(float a)
        {
            var c = dim.color;
            c.a = a;
            dim.color = c;
        }

        /// <summary>Fill the panel with fresh values (it is active, before the pop-in).</summary>
        protected virtual void OnOpening() { }

        /// <summary>Save what must be saved (the panel is about to close).</summary>
        protected virtual void OnClosing() { }
    }
}
