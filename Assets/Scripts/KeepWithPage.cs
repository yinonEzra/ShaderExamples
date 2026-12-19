using LiveControls;
using UnityEngine;

/// <summary>
/// Keeps an object that sits far behind the canvas lined up with its page while the pages slide.
/// Without it, perspective makes a distant object move less on screen than its page does,
/// so it drifts into the edge of the neighbouring pages. When its page is centred it stays exactly
/// where it was placed.
/// </summary>
public class KeepWithPage : MonoBehaviour
{
    RectTransform _page;
    Transform _root;
    Vector3 _startLocal;

    void Start()
    {
        _page = LiveUI.FindPage(transform);
        if (_page != null) _root = _page.parent;
        _startLocal = transform.localPosition;
    }

    void LateUpdate()
    {
        var cam = Camera.main;
        if (_page == null || _root == null || cam == null || transform.parent == null) return;

        // The page slides along the canvas X axis; it is centred at local x = 0.
        var slide = _root.TransformVector(new Vector3(_page.localPosition.x, 0f, 0f));
        var natural = transform.parent.TransformPoint(_startLocal);
        // An orthographic camera has no parallax: moving with the page is already right.
        if (cam.orthographic) { transform.position = natural; return; }
        var fwd = cam.transform.forward;
        float pageDepth = Vector3.Dot(_page.position - cam.transform.position, fwd);
        float depth = Vector3.Dot(natural - cam.transform.position, fwd);
        if (pageDepth <= 0.0001f) return;

        // Something twice as far away has to move twice as far to look like it moves with the page.
        transform.position = natural + slide * (depth / pageDepth - 1f);
    }
}
