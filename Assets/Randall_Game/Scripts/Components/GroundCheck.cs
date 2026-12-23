using System;
using UnityEditor;
using UnityEngine;

public class GroundCheck : MonoBehaviour
{
    public Vector2 pointA;
    public Vector2 pointB;
    public bool mirror;
    public bool showGizmo;

    GameManager gameManager;

    void Awake()
    {
        gameManager = GameObject.FindWithTag("GameController")?.GetComponent<GameManager>();
    }

    void OnValidate() {
        if (mirror)
            pointB.x = -pointA.x;
    }

    public Vector2 TopLeft {
        get => (Vector2)transform.position + pointA;
        set => pointA = value - (Vector2)transform.position;
    }
    public Vector2 BottomRight {
        get => (Vector2)transform.position + pointB;
        set => pointB = value - (Vector2)transform.position;
    }

    public bool CheckGround(LayerMask layers) {
        return (bool)Physics2D.OverlapArea(TopLeft, BottomRight, layers);
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected() {
        if (showGizmo) {
            Handles.DrawSolidRectangleWithOutline(new Vector3[]{
                TopLeft,
                new Vector2(BottomRight.x, TopLeft.y),
                BottomRight,
                new Vector2(TopLeft.x, BottomRight.y)
            },

            CheckGround(gameManager.groundLayers) ? Color.green.WithAlpha(0.3f) : Color.clear,
            Color.white);
        }
    }
#endif

}
