using ScoopBattle.Core;

using UnityEngine;

namespace ScoopBattle.UI
{
    [RequireComponent(typeof(RectTransform))]
    public class JudgeView : MonoBehaviour
    {
        [SerializeField] Animator animator;

        [Header("Animator states")]
        [SerializeField] string idleState = "idle";
        [SerializeField] string eatState = "eat";
        [SerializeField] string happyState = "happy";
        [SerializeField] string sourState = "sour";
        [SerializeField] string frozenState = "frozen";
        [SerializeField] string shiftState = "shift";

        [Header("Seat swap")]
        [SerializeField] float moveDuration = 0.7f;
        [Tooltip("Height of the hop while changing seat")]
        [SerializeField] float hopHeight = 14f;
        [Tooltip("Seconds the eat animation plays after each lick")]
        [SerializeField] float eatDuration = 0.45f;

        RectTransform rect;
        Judge judge;
        Vector2 playerSeat;
        Vector2 opponentSeat;
        BattleSide shownSeat;
        Vector2 moveFrom;
        float moveTime = -1f;
        float eatTimer;
        string finalState;
        string current;
        // facing (sign of scale.x) set in the scene for the starting seat: the other seat faces the other way
        float restScaleX = 1f;
        BattleSide homeSeat;
        bool homeKnown;

        public Judge Judge => judge;

        void Awake()
        {
            rect = (RectTransform)transform;
            if (animator == null) animator = GetComponent<Animator>();
            restScaleX = rect.localScale.x;
        }

        public void Bind(Judge target, Vector2 playerSeatPosition, Vector2 opponentSeatPosition)
        {
            judge = target;
            playerSeat = playerSeatPosition;
            opponentSeat = opponentSeatPosition;
            if (!homeKnown)
            {
                homeSeat = judge.Seat;
                homeKnown = true;
            }
            shownSeat = judge.Seat;
            moveTime = -1f;
            rect.anchoredPosition = SeatPosition(shownSeat);
            Face(shownSeat);
            finalState = null;
            Play(idleState);
        }

        public void PlayEat() => eatTimer = eatDuration;

        public void Hold(bool happy) => finalState = happy ? happyState : sourState;

        Vector2 SeatPosition(BattleSide side) => side == BattleSide.Player ? playerSeat : opponentSeat;

        // always looks at the cone of the seat it eats from
        void Face(BattleSide seat)
        {
            var s = rect.localScale;
            s.x = seat == homeSeat ? restScaleX : -restScaleX;
            rect.localScale = s;
        }

        void Update()
        {
            if (judge == null) return;

            if (judge.Seat != shownSeat)
            {
                moveFrom = rect.anchoredPosition;
                shownSeat = judge.Seat;
                moveTime = 0f;
            }

            bool moving = moveTime >= 0f;
            if (moving)
            {
                moveTime += Time.deltaTime;
                float t = Mathf.Clamp01(moveTime / moveDuration);
                float eased = t * t * (3f - 2f * t);
                Vector2 pos = Vector2.Lerp(moveFrom, SeatPosition(shownSeat), eased);
                pos.y += Mathf.Sin(t * Mathf.PI) * hopHeight;
                rect.anchoredPosition = pos;
                // turns around at the top of the hop, toward the new cone
                if (t >= 0.5f) Face(shownSeat);
                if (t >= 1f) moveTime = -1f;
            }

            if (eatTimer > 0f) eatTimer -= Time.deltaTime;

            string state;
            if (finalState != null) state = finalState;
            else if (moving) state = shiftState;
            else if (judge.IsFrozen) state = frozenState;
            else if (eatTimer > 0f) state = eatState;
            else if (judge.IsRefreshed) state = happyState;
            else if (judge.Get(StatusType.Astringency) > 0) state = sourState;
            else state = idleState;
            Play(state);
        }

        void Play(string state)
        {
            if (state == current || animator == null || string.IsNullOrEmpty(state)) return;
            current = state;
            animator.Play(state, 0, 0f);
        }
    }
}
