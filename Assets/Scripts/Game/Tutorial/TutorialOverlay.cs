using System;
using System.Collections;
using System.Collections.Generic;

using TMPro;

using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>Where the dialog goes relative to what it explains.</summary>
    public enum TutorialSide { Auto, Above, Below, Left, Right, Center, ScreenTop, ScreenBottom }

    /// <summary>One thing the tutorial says (see <see cref="TutorialOverlay.Run"/>).</summary>
    public class TutorialStep
    {
        public string text;
        /// <summary>What the dialog is about (re-read every frame): highlighted with a frame and an arrow.</summary>
        public Func<IEnumerable<RectTransform>> targets;
        /// <summary>Darkens everything except the targets (and blocks clicks outside them). Off = the player can act freely.</summary>
        public bool dim = true;
        /// <summary>The game stands still (Time.timeScale 0) while the dialog is open.</summary>
        public bool pause;
        /// <summary>Waits for the player to do something. Null = a click on the dialog continues.</summary>
        public Func<bool> until;
        /// <summary>Optional line under the text while waiting (only when the text alone doesn't say what to do).</summary>
        public string hint;
        public TutorialSide side = TutorialSide.Auto;
    }

    /// <summary>
    /// The tutorial's screen: a dark layer with a hole over what is explained, a pulsing frame and arrow on it,
    /// and a paper dialog with typewriter text. Built from code on its own overlay canvas (320x180 units like the game),
    /// so it works in every scene. Driven by <see cref="TutorialDirector"/>.
    /// </summary>
    public class TutorialOverlay : MonoBehaviour
    {
        const float RefHeight = 180f;
        const float DialogWidth = 124f;
        const float PadX = 8f;
        const float PadTop = 7f;
        const float FooterHeight = 11f;
        const float HintHeight = 8f;
        const float ArrowGap = 12f;
        const float CharsPerSecond = 70f;
        const float WaitFallbackSeconds = 12f;

        static readonly Color DimColor = new Color32(34, 24, 40, 178);
        static readonly Color TextColor = new Color32(74, 39, 48, 255);
        static readonly Color MutedColor = new Color32(140, 75, 58, 255);

        public bool Skipped { get; private set; }
        /// <summary>The player pressed "skip tutorial".</summary>
        public event Action SkipRequested;

        Canvas canvas;
        CanvasGroup content;
        RectTransform root;
        readonly Image[] dims = new Image[4];   // bottom, top, left, right
        readonly List<Image> frames = new List<Image>();
        Image pointer;
        RectTransform dialog;
        Image box;
        TMP_Text body;
        TMP_Text hintLabel;
        TMP_Text skipLabel;
        Image nextArrow;
        Sprite frameSprite, pointerSprite;

        TutorialStep step;
        float shownAt;
        float typed;
        int totalChars;
        bool advance;
        bool pausedByUs;
        float timeScaleBefore = 1f;
        readonly Vector3[] corners = new Vector3[4];

        public static TutorialOverlay Create(Transform parent, TMP_FontAsset font)
        {
            var go = new GameObject("TutorialOverlay", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var overlay = go.AddComponent<TutorialOverlay>();
            overlay.Build(font);
            return overlay;
        }

        public void ResetSkip() => Skipped = false;

        // ---------- Construction ----------

        void Build(TMP_FontAsset font)
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 4000;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(320f, RefHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            scaler.referencePixelsPerUnit = 1f;
            gameObject.AddComponent<GraphicRaycaster>();

            root = (RectTransform)transform;
            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(CanvasGroup));
            contentGo.transform.SetParent(root, false);
            var contentRect = (RectTransform)contentGo.transform;
            contentRect.anchorMin = Vector2.zero;
            contentRect.anchorMax = Vector2.one;
            contentRect.offsetMin = contentRect.offsetMax = Vector2.zero;
            content = contentGo.GetComponent<CanvasGroup>();

            frameSprite = Resources.Load<Sprite>("Tutorial/UI_TutorialFrame");
            pointerSprite = Resources.Load<Sprite>("Tutorial/UI_TutorialPointer");
            Sprite boxSprite = Resources.Load<Sprite>("Tutorial/UI_TutorialBox");
            Sprite nextSprite = Resources.Load<Sprite>("Tutorial/UI_TutorialNext");

            for (int i = 0; i < dims.Length; i++)
            {
                dims[i] = NewImage("Dim" + i, contentRect, null, DimColor);
                dims[i].raycastTarget = true;
                AddClick(dims[i].gameObject, OnAdvanceClicked);
            }

            pointer = NewImage("Pointer", contentRect, pointerSprite, Color.white);
            pointer.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            pointer.rectTransform.sizeDelta = new Vector2(11f, 9f);
            pointer.raycastTarget = false;

            var dialogGo = new GameObject("Dialog", typeof(RectTransform));
            dialog = (RectTransform)dialogGo.transform;
            dialog.SetParent(contentRect, false);
            SetBottomLeft(dialog);
            dialog.pivot = new Vector2(0.5f, 0.5f);
            box = dialogGo.AddComponent<Image>();
            box.sprite = boxSprite;
            box.type = Image.Type.Sliced;
            box.raycastTarget = true;
            AddClick(dialogGo, OnAdvanceClicked);

            body = NewText("Text", dialog, font, 5f, TextColor, TextAlignmentOptions.TopLeft);
            body.richText = true;
            body.textWrappingMode = TextWrappingModes.Normal;
            body.rectTransform.pivot = new Vector2(0f, 1f);

            // the hint has its own line under the text; the footer only holds SKIP (left) and the next arrow (right)
            hintLabel = NewText("Hint", dialog, font, 5f, MutedColor, TextAlignmentOptions.TopLeft);
            hintLabel.rectTransform.pivot = new Vector2(0f, 1f);

            skipLabel = NewText("Skip", dialog, font, 5f, MutedColor, TextAlignmentOptions.BottomLeft);
            skipLabel.text = "SKIP";
            skipLabel.raycastTarget = true;
            skipLabel.rectTransform.pivot = new Vector2(0f, 0f);
            var skipButton = skipLabel.gameObject.AddComponent<Button>();
            skipButton.targetGraphic = skipLabel;
            var colors = skipButton.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.45f, 0.3f, 0.3f, 1f);
            colors.pressedColor = new Color(0.3f, 0.2f, 0.2f, 1f);
            colors.colorMultiplier = 1f;
            skipButton.colors = colors;
            skipButton.onClick.AddListener(OnSkipClicked);

            nextArrow = NewImage("Next", dialog, nextSprite, Color.white);
            nextArrow.rectTransform.sizeDelta = new Vector2(7f, 5f);
            nextArrow.raycastTarget = false;

            content.alpha = 0f;
            content.blocksRaycasts = false;
            gameObject.SetActive(false);
        }

        static void SetBottomLeft(RectTransform rt)
        {
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
        }

        static Image NewImage(string name, RectTransform parent, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            SetBottomLeft(rt);
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static TMP_Text NewText(string name, RectTransform parent, TMP_FontAsset font, float size, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            SetBottomLeft(rt);
            var text = go.AddComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            return text;
        }

        static void AddClick(GameObject go, UnityEngine.Events.UnityAction action)
        {
            var button = go.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(action);
        }

        void OnAdvanceClicked() => advance = true;

        void OnSkipClicked()
        {
            Skipped = true;
            SkipRequested?.Invoke();
        }

        // ---------- Running a step ----------

        /// <summary>Shows the step and waits until the player has gone through it (or skipped the tutorial).</summary>
        public IEnumerator Run(TutorialStep s)
        {
            if (Skipped || s == null) yield break;
            Begin(s);
            while (!Skipped)
            {
                // a menu panel (Esc, gear, book) is on top of the game: the tutorial steps aside
                // (and during a scene change, e.g. SERVE pressed before the tutorial asked for it)
                bool menuOpen = GameMenu.AnyOpen || ScoopBattle.Flow.SceneFader.IsBusy;
                content.alpha = menuOpen ? 0f : 1f;
                content.blocksRaycasts = !menuOpen;

                Layout();
                Typewrite();
                bool waitedLong = Time.unscaledTime - shownAt > WaitFallbackSeconds;
                bool enter = Keyboard.current != null &&
                             (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame);
                if (enter) advance = true;

                if (s.until != null)
                {
                    if (s.until()) break;
                    if (advance && waitedLong) break;
                }
                else if (advance && !menuOpen)
                {
                    if (typed < totalChars) typed = totalChars;   // first click: show all the text
                    else break;
                }
                advance = false;
                yield return null;
            }
            End();
        }

        void Begin(TutorialStep s)
        {
            step = s;
            advance = false;
            shownAt = Time.unscaledTime;
            typed = 0f;
            gameObject.SetActive(true);
            content.alpha = 1f;
            content.blocksRaycasts = true;

            body.text = s.text;
            body.ForceMeshUpdate();
            totalChars = body.textInfo.characterCount;
            body.maxVisibleCharacters = 0;
            hintLabel.text = s.hint ?? string.Empty;
            if (s.pause) Pause();
        }

        void End()
        {
            step = null;
            ReleasePause();
            content.alpha = 0f;
            content.blocksRaycasts = false;
            gameObject.SetActive(false);
        }

        /// <summary>Hides the dialog at once and gives the time back (scene change, skip).</summary>
        public void Cancel()
        {
            if (step != null) End();
            else ReleasePause();
        }

        void Pause()
        {
            if (pausedByUs) return;
            timeScaleBefore = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            pausedByUs = true;
        }

        void ReleasePause()
        {
            if (!pausedByUs) return;
            pausedByUs = false;
            Time.timeScale = timeScaleBefore;
        }

        void Typewrite()
        {
            if (typed < totalChars)
            {
                // a dialog that just opened starts typing after its pop-in
                typed = Mathf.Min(totalChars, typed + Time.unscaledDeltaTime * CharsPerSecond);
            }
            body.maxVisibleCharacters = Mathf.CeilToInt(typed);
        }

        // ---------- Layout ----------

        float CanvasWidth => Screen.width / canvas.scaleFactor;

        bool TargetRect(RectTransform rt, out Rect rect)
        {
            rect = default;
            if (rt == null || !rt.gameObject.activeInHierarchy) return false;
            var parentCanvas = rt.GetComponentInParent<Canvas>();
            Camera cam = null;
            if (parentCanvas != null && parentCanvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                cam = parentCanvas.rootCanvas.worldCamera != null ? parentCanvas.rootCanvas.worldCamera : Camera.main;
            rt.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < 4; i++)
            {
                Vector2 p = RectTransformUtility.WorldToScreenPoint(cam, corners[i]) / canvas.scaleFactor;
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            if (max.x - min.x < 1f && max.y - min.y < 1f)
            {
                // an empty container: a small square around its position
                min -= new Vector2(8f, 8f);
                max += new Vector2(8f, 8f);
            }
            rect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return true;
        }

        void Layout()
        {
            float screenW = CanvasWidth;
            float screenH = RefHeight;

            // targets
            var rects = new List<Rect>(4);
            if (step.targets != null)
                foreach (var rt in step.targets())
                    if (TargetRect(rt, out Rect r)) rects.Add(Rect.MinMaxRect(
                        Mathf.Round(r.xMin) - 2f, Mathf.Round(r.yMin) - 2f, Mathf.Round(r.xMax) + 2f, Mathf.Round(r.yMax) + 2f));
            bool hasTarget = rects.Count > 0;
            Rect hole = default;
            if (hasTarget)
            {
                hole = rects[0];
                for (int i = 1; i < rects.Count; i++)
                    hole = Rect.MinMaxRect(Mathf.Min(hole.xMin, rects[i].xMin), Mathf.Min(hole.yMin, rects[i].yMin),
                                           Mathf.Max(hole.xMax, rects[i].xMax), Mathf.Max(hole.yMax, rects[i].yMax));
                hole = Rect.MinMaxRect(Mathf.Max(0f, hole.xMin), Mathf.Max(0f, hole.yMin),
                                       Mathf.Min(screenW, hole.xMax), Mathf.Min(screenH, hole.yMax));
            }

            // dark layer
            if (!step.dim)
            {
                foreach (var d in dims) d.gameObject.SetActive(false);
            }
            else if (!hasTarget)
            {
                SetRect(dims[0], 0f, 0f, screenW, screenH);
                for (int i = 1; i < 4; i++) dims[i].gameObject.SetActive(false);
            }
            else
            {
                SetRect(dims[0], 0f, 0f, screenW, hole.yMin);
                SetRect(dims[1], 0f, hole.yMax, screenW, screenH - hole.yMax);
                SetRect(dims[2], 0f, hole.yMin, hole.xMin, hole.height);
                SetRect(dims[3], hole.xMax, hole.yMin, screenW - hole.xMax, hole.height);
            }

            // frames: one around the hole when dimmed, one per target otherwise
            float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 6f);
            int frameCount = !hasTarget ? 0 : step.dim ? 1 : rects.Count;
            while (frames.Count < frameCount)
            {
                var frame = NewImage("Frame" + frames.Count, (RectTransform)content.transform, frameSprite, Color.white);
                frame.rectTransform.SetSiblingIndex(pointer.rectTransform.GetSiblingIndex());   // under the arrow and the dialog
                frames.Add(frame);
            }
            for (int i = 0; i < frames.Count; i++)
            {
                bool on = i < frameCount;
                frames[i].gameObject.SetActive(on);
                if (!on) continue;
                frames[i].type = Image.Type.Sliced;
                Rect fr = step.dim ? hole : rects[i];
                SetRect(frames[i], fr.xMin, fr.yMin, fr.width, fr.height);
                frames[i].color = new Color(1f, 1f, 1f, pulse);
            }

            // dialog
            float innerW = DialogWidth - PadX * 2f;
            body.rectTransform.sizeDelta = new Vector2(innerW, 400f);
            Vector2 pref = body.GetPreferredValues(step.text, innerW, 0f);
            float textH = Mathf.Ceil(pref.y);
            bool waiting = step.until != null && !string.IsNullOrEmpty(step.hint);
            float hintRow = waiting ? HintHeight + 2f : 0f;   // reserved from the start: the box never jumps
            float h = Mathf.Ceil(PadTop + textH + hintRow + 3f + FooterHeight);
            dialog.sizeDelta = new Vector2(DialogWidth, h);
            body.rectTransform.sizeDelta = new Vector2(innerW, textH);
            body.rectTransform.anchoredPosition = new Vector2(PadX, h - PadTop);

            skipLabel.rectTransform.sizeDelta = new Vector2(24f, 8f);
            skipLabel.rectTransform.anchoredPosition = new Vector2(PadX, 4f);
            hintLabel.rectTransform.sizeDelta = new Vector2(innerW, HintHeight);
            hintLabel.rectTransform.anchoredPosition = new Vector2(PadX, h - PadTop - textH - 2f);

            bool waitedLong = Time.unscaledTime - shownAt > WaitFallbackSeconds;
            bool done = typed >= totalChars;
            hintLabel.gameObject.SetActive(waiting && done);
            hintLabel.text = step.hint;
            float bob = Mathf.Round(Mathf.Sin(Time.unscaledTime * 8f) * 1.5f);
            bool showNext = (step.until == null && done) || (step.until != null && waitedLong);
            nextArrow.gameObject.SetActive(showNext);
            nextArrow.rectTransform.anchoredPosition = new Vector2(DialogWidth - PadX - 3f, 5f + bob);

            Vector2 center;
            TutorialSide placed = PlaceDialog(step.side, hasTarget, hole, screenW, screenH, h, out center);
            // pop-in
            float age = Time.unscaledTime - shownAt;
            float pop = Mathf.Clamp01(age / 0.14f);
            float scale = 0.85f + 0.15f * (1f - (1f - pop) * (1f - pop));
            dialog.localScale = new Vector3(scale, scale, 1f);
            dialog.anchoredPosition = new Vector2(Mathf.Round(center.x), Mathf.Round(center.y));

            // arrow between the dialog and the target
            bool arrow = hasTarget && placed != TutorialSide.Center && placed != TutorialSide.ScreenTop
                         && placed != TutorialSide.ScreenBottom && pointerSprite != null;
            pointer.gameObject.SetActive(arrow);
            if (arrow)
            {
                float b = Mathf.Round(Mathf.Sin(Time.unscaledTime * 8f) * 1.5f);
                Vector2 pos;
                float rot;
                switch (placed)
                {
                    case TutorialSide.Above: pos = new Vector2(hole.center.x, hole.yMax + 6f + b); rot = 0f; break;
                    case TutorialSide.Below: pos = new Vector2(hole.center.x, hole.yMin - 6f - b); rot = 180f; break;
                    case TutorialSide.Left: pos = new Vector2(hole.xMin - 6f - b, hole.center.y); rot = -90f; break;
                    default: pos = new Vector2(hole.xMax + 6f + b, hole.center.y); rot = 90f; break;
                }
                pointer.rectTransform.anchoredPosition = new Vector2(Mathf.Round(pos.x), Mathf.Round(pos.y));
                pointer.rectTransform.localRotation = Quaternion.Euler(0f, 0f, rot);
            }
        }

        static void SetRect(Image image, float x, float y, float w, float h)
        {
            bool on = w > 0.5f && h > 0.5f;
            image.gameObject.SetActive(on);
            if (!on) return;
            image.rectTransform.anchoredPosition = new Vector2(x, y);
            image.rectTransform.sizeDelta = new Vector2(w, h);
        }

        // Picks the side of the target with room for the dialog; returns where it went.
        static TutorialSide PlaceDialog(TutorialSide wanted, bool hasTarget, Rect hole, float screenW, float screenH, float h, out Vector2 center)
        {
            const float margin = 3f;
            float w = DialogWidth;
            float halfW = w * 0.5f, halfH = h * 0.5f;
            float midX = screenW * 0.5f;

            if (!hasTarget || wanted == TutorialSide.Center || wanted == TutorialSide.ScreenTop || wanted == TutorialSide.ScreenBottom)
            {
                float y = wanted == TutorialSide.ScreenTop ? screenH - margin - halfH
                    : wanted == TutorialSide.ScreenBottom ? margin + halfH
                    : screenH * 0.5f;
                center = new Vector2(midX, y);
                return !hasTarget && wanted == TutorialSide.Auto ? TutorialSide.Center : wanted;
            }

            float above = screenH - hole.yMax - ArrowGap - margin;
            float below = hole.yMin - ArrowGap - margin;
            float right = screenW - hole.xMax - ArrowGap - margin;
            float left = hole.xMin - ArrowGap - margin;

            TutorialSide[] order = { TutorialSide.Above, TutorialSide.Below, TutorialSide.Right, TutorialSide.Left };
            float[] room = { above, below, right, left };
            float[] need = { h, h, w, w };
            int best = -1;
            if (wanted != TutorialSide.Auto)
            {
                int w0 = System.Array.IndexOf(order, wanted);
                if (w0 >= 0 && room[w0] >= need[w0]) best = w0;
            }
            if (best < 0)
            {
                float bestRoom = float.MinValue;
                for (int i = 0; i < 4; i++)
                {
                    float slack = room[i] - need[i];
                    if (slack >= 0f && room[i] > bestRoom) { best = i; bestRoom = room[i]; }
                }
            }
            if (best < 0)
            {
                // nowhere fits: the biggest space, may overlap a bit
                best = 0;
                for (int i = 1; i < 4; i++) if (room[i] - need[i] > room[best] - need[best]) best = i;
            }

            Vector2 c;
            switch (order[best])
            {
                case TutorialSide.Above: c = new Vector2(hole.center.x, hole.yMax + ArrowGap + halfH); break;
                case TutorialSide.Below: c = new Vector2(hole.center.x, hole.yMin - ArrowGap - halfH); break;
                case TutorialSide.Right: c = new Vector2(hole.xMax + ArrowGap + halfW, hole.center.y); break;
                default: c = new Vector2(hole.xMin - ArrowGap - halfW, hole.center.y); break;
            }
            c.x = Mathf.Clamp(c.x, margin + halfW, screenW - margin - halfW);
            c.y = Mathf.Clamp(c.y, margin + halfH, screenH - margin - halfH);
            center = c;
            return order[best];
        }
    }
}
