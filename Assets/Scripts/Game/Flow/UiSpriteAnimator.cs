using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.Flow
{
    /// <summary>Loops a UI Image through sprite frames in real time (keeps running while the game is paused or slowed).
    /// Example: an Image with frames BT_VsRays_spin_1..4 at 11 fps.</summary>
    [RequireComponent(typeof(Image))]
    public class UiSpriteAnimator : MonoBehaviour
    {
        public Sprite[] frames;
        [Min(0.1f)] public float fps = 12f;

        Image image;
        float time;

        void Awake() => image = GetComponent<Image>();

        void Update()
        {
            if (frames == null || frames.Length == 0) return;
            time += Time.unscaledDeltaTime;
            Sprite next = frames[(int)(time * fps) % frames.Length];
            if (image.sprite != next) image.sprite = next;
        }
    }
}
