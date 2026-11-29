using System;
using System.Collections;

using TMPro;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    public class ClockView : MonoBehaviour
    {
        [SerializeField] RectTransform minuteHand;
        [SerializeField] RectTransform hourHand;
        [Tooltip("Battle seconds for a full turn of the minute hand")]
        [SerializeField] float secondsPerTurn = 10f;

        public void Show(float time)
        {
            float turns = secondsPerTurn > 0f ? time / secondsPerTurn : 0f;
            if (minuteHand != null) minuteHand.localRotation = Quaternion.Euler(0f, 0f, -360f * turns);
            if (hourHand != null) hourHand.localRotation = Quaternion.Euler(0f, 0f, -30f * turns);
        }
    }
}
