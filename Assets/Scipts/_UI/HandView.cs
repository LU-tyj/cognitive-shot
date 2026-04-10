using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;
using DG.Tweening;

public class HandView : MonoBehaviour
{
    [SerializeField] private SplineContainer splineContainer;
    [SerializeField] private float cardSpacing = 0.1f;
    [SerializeField] private float cardMovementSpeed = 0.1f;
    [SerializeField] private float cardRotationSpeed = 0.1f;
    [SerializeField] private float cardUpdateDelay = 0.1f;

    private readonly List<CardView> cards = new();

    public IEnumerator AddCard(CardView cardView)
    {
        Spline spline = splineContainer.Spline;
        cardView.transform.position = splineContainer.transform.TransformPoint(
            spline.EvaluatePosition(0.5f)
        );

        cards.Add(cardView);
        yield return UpdateCardPositions(cardUpdateDelay);
    }

    private IEnumerator UpdateCardPositions(float duration)
    {
        if (cards.Count == 0) yield break;

        float firstCardPos = 0.5f -((cards.Count - 1) * cardSpacing) / 2f;
        Spline spline = splineContainer.Spline;

        for (int i = 0; i < cards.Count; i++)
        {
            float pos = firstCardPos + i * cardSpacing;
            Vector3 splinePos = splineContainer.transform.TransformPoint(
                spline.EvaluatePosition(pos)
            );
            Vector3 forward = spline.EvaluateTangent(pos);
            Vector3 up = spline.EvaluateUpVector(pos);
            Quaternion rotation = Quaternion.LookRotation(
                -up, Vector3.Cross(-up, forward).normalized
            );

            cards[i].transform.DOMove(splinePos, cardMovementSpeed);
            cards[i].transform.DORotateQuaternion(rotation, cardRotationSpeed);
        }

        yield return new WaitForSeconds(duration);
    }
}