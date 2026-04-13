using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Util.Tools
{
    public class BezierArrows : MonoBehaviour
    {
        [SerializeField] private GameObject arrowHeadPrefab;
        [SerializeField] private GameObject arrowNodePrefab;
        [SerializeField] private int arrowNodeNum;
        [SerializeField] private float scaleFactor = 1f;

        private RectTransform origin;
        private List<RectTransform> arrowNodes = new List<RectTransform>();
        private List<Vector2> controlPoints = new List<Vector2>();
        private readonly List<Vector2> controlPointFactors = new List<Vector2> {new Vector2(-0.3f, 0.8f), new Vector2(0.1f, 1.4f)};

        private void Awake()
        {
            origin = GetComponent<RectTransform>();
            
            for (int i = 0; i < arrowNodeNum; i++)
            {
                arrowNodes.Add(Instantiate(arrowNodePrefab, transform).GetComponent<RectTransform>());
            }
            
            arrowNodes.Add(Instantiate(arrowHeadPrefab, transform).GetComponent<RectTransform>());
            
            // Hide the arrow nodes
            arrowNodes.ForEach(node => node.GetComponent<RectTransform>().position = new Vector2(-1000, -1000));
            
            for (int i = 0; i < 4; i++)
            {
                controlPoints.Add(Vector2.zero);
            }
        }

        private void Update()
        {
            controlPoints[0] = origin.position;
            controlPoints[3] = Mouse.current.position.ReadValue();

            controlPoints[1] = controlPoints[0] * (controlPoints[3] - controlPoints[0]) * controlPointFactors[0];
            controlPoints[2] = controlPoints[0] * (controlPoints[3] - controlPoints[0]) * controlPointFactors[1];;

            for (int i = 0; i < arrowNodes.Count; i++)
            {
                var t = Mathf.Log(1f * i / (arrowNodes.Count - 1) + 1f, 2f);
                
                arrowNodes[i].position = 
                    Mathf.Pow(1 - t, 3) * controlPoints[0] + 
                    3 * Mathf.Pow(1 - t, 2) * t * controlPoints[1] + 
                    3 * (1 - t) * Mathf.Pow(t, 2) * controlPoints[2] + 
                    Mathf.Pow(t, 3) * controlPoints[3];
                if (i > 0)
                {
                    var euler = new Vector3(0, 0, Vector2.SignedAngle(Vector2.right, arrowNodes[i].position - arrowNodes[i - 1].position));
                    arrowNodes[i - 1].rotation = Quaternion.Euler(euler);
                }

                var scale = scaleFactor * (1f - 0.03f * (arrowNodes.Count - 1 - i));
                arrowNodes[i].localScale = new Vector3(scale, scale, 1f);
            }
            arrowNodes[0].transform.rotation = arrowNodes[1].transform.rotation;
        }
    }
}