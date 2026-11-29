using System;
using System.Collections;

using TMPro;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    public class ShiftBannerView : MonoBehaviour
    {
        [SerializeField] GameObject root;
        [SerializeField] TMP_Text label;
        [SerializeField] float duration = 1.2f;
        [SerializeField] float punchScale = 1.3f;
        [SerializeField] float punchDuration = 0.2f;

        Coroutine routine;

        void Awake()
        {
            if (root != null) root.SetActive(false);
        }

        public void Show(string text)
        {
            if (label != null) label.text = text;
            if (routine != null) StopCoroutine(routine);
            routine = StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            root.SetActive(true);
            Transform t = root.transform;
            for (float e = 0f; e < punchDuration; e += Time.deltaTime)
            {
                float k = e / punchDuration;
                t.localScale = Vector3.one * Mathf.Lerp(punchScale, 1f, k);
                yield return null;
            }
            t.localScale = Vector3.one;
            yield return new WaitForSeconds(Mathf.Max(0f, duration - punchDuration));
            root.SetActive(false);
            routine = null;
        }
    }
}
