using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;
using Gameplay.Card;

namespace UI
{
    public class HandView : MonoBehaviour
    {
        [SerializeField] private SplineContainer splineContainer;
        [SerializeField] private float cardSpacing     = 0.1f;
        [SerializeField] private float cardMoveDuration = 0.2f;  // 改名：duration 不是 speed

        private readonly List<CardViewController> cards = new();

        public int CardCount => cards.Count;

        // ── 公开接口 ─────────────────────────────────────────

        public void AddCard(CardViewController cardViewController)
        {
            cards.Add(cardViewController);
            UpdateCardPositions();
        }

        public void RemoveCard(CardViewController cardViewController)
        {
            cards.Remove(cardViewController);
            
            UpdateCardPositions();
        }

        // ── 内部重排 ─────────────────────────────────────────

        private void UpdateCardPositions()
        {
            if (cards.Count == 0) return;

            float firstCardPos = 0.5f - ((cards.Count - 1) * cardSpacing) / 2f;
            Spline spline = splineContainer.Spline;

            for (int i = 0; i < cards.Count; i++)
            {
                float t = firstCardPos + i * cardSpacing;

                Vector3 splinePos = splineContainer.transform.TransformPoint(
                    spline.EvaluatePosition(t)
                );

                Vector3    forward  = spline.EvaluateTangent(t);
                Vector3    up       = spline.EvaluateUpVector(t);
                Quaternion rotation = Quaternion.LookRotation(
                    -up, Vector3.Cross(-up, forward).normalized
                );
                
                cards[i].SetOrderInLayer(i);
                cards[i].MoveToHandPosition(splinePos, rotation, cardMoveDuration);
            }
        }
    }
}