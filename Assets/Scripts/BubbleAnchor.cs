using UnityEngine;
using UnityEngine.UI;

// Put this on the Canvas inside the Dialogue System.
// It turns that canvas into a world-space speech bubble.
//  - While the speaker is somewhere in front of you, the bubble hovers above their head,
//    drawn on top of everything so trees, the boulder, the vine and other animals never hide it.
//  - If the speaker is behind you or far off to one side, the bubble moves in front of you instead, so you can still read it.
//  - Narration, Cleo's lines and the choice menu always appear in front of the player.
// The Story Director moves it; you only need to add this component and assign it there.
public class BubbleAnchor : MonoBehaviour
{
    [Header("Size")]
    public Vector2 canvasSize = new Vector2(1100f, 520f);  // in canvas pixels
    public float worldScale = 0.0015f;                     // metres per pixel at the reference distance
    public float referenceDistance = 3f;                   // bubbles are drawn at this size from 3 m away
    public float minScale = 0.7f;
    public float maxScale = 3f;

    [Header("When the speaker is in view")]
    public float speakerViewAngle = 75f;        // how far from straight ahead a speaker can be and still get a bubble above them
    public float speakerViewHysteresis = 10f;   // stops the bubble flickering between the two modes

    [Header("In front of the player (narration, Cleo, choices)")]
    public float inFrontDistance = 2.2f;
    public float inFrontDrop = 0.7f;
    public float recenterAngle = 50f;   // once you turn this far from the bubble, it drifts back in front of you
    public float recenterSpeed = 3f;

    Canvas canvas;
    Transform follow;
    float followHeight;
    bool speakerInView = true;
    bool frontActive = true;
    Vector3 placed;        // where the in-front bubble currently is
    bool recentering;

    void Awake()
    {
        canvas = GetComponent<Canvas>();
        if (canvas != null)
        {
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
        }
        var scaler = GetComponent<CanvasScaler>();
        if (scaler != null) scaler.enabled = false;

        var rt = (RectTransform)transform;
        rt.pivot = new Vector2(0.5f, 0f);          // the bottom middle sits on the anchor point
        rt.sizeDelta = canvasSize;
        transform.localScale = Vector3.one * worldScale;

        if (GetComponent<AlwaysOnTop>() == null) gameObject.AddComponent<AlwaysOnTop>();
        ShowInFront();
    }

    public void ShowAbove(Transform speaker, float height)
    {
        follow = speaker;
        followHeight = height;
        speakerInView = true;
    }

    public void ShowInFront()
    {
        follow = null;
        var cam = Camera.main;
        if (cam != null) placed = DesiredInFront(cam);
        recentering = false;
        frontActive = true;
    }

    // Call this after the player has been moved, so the bubble is not left behind.
    public void SnapToPlayer()
    {
        var cam = Camera.main;
        if (cam != null) placed = DesiredInFront(cam);
        recentering = false;
    }

    Vector3 DesiredInFront(Camera cam)
    {
        Vector3 fwd = cam.transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();
        return cam.transform.position + fwd * inFrontDistance + Vector3.down * inFrontDrop;
    }

    void LateUpdate()
    {
        var cam = Camera.main;
        if (cam == null) return;
        if (canvas != null && canvas.worldCamera == null) canvas.worldCamera = cam;

        Vector3 camPos = cam.transform.position;
        Vector3 pos = Vector3.zero;
        bool useFront = follow == null;

        if (follow != null)
        {
            Vector3 head = follow.position + Vector3.up * followHeight;
            float angle = Vector3.Angle(cam.transform.forward, head - camPos);
            if (speakerInView && angle > speakerViewAngle + speakerViewHysteresis) speakerInView = false;
            else if (!speakerInView && angle < speakerViewAngle - speakerViewHysteresis) speakerInView = true;
            useFront = !speakerInView;
            pos = head;
        }

        if (useFront)
        {
            if (!frontActive) { placed = DesiredInFront(cam); recentering = false; }

            // lazy follow: the bubble stays put while you read, and only drifts back
            // in front of you once it has been left behind or you have turned well away from it
            Vector3 desired = DesiredInFront(cam);
            Vector3 toBubble = placed - camPos;
            toBubble.y = 0f;
            Vector3 camFwd = cam.transform.forward;
            camFwd.y = 0f;
            float dist = toBubble.magnitude;
            bool lost = dist < inFrontDistance * 0.5f || dist > inFrontDistance * 1.6f ||
                        (camFwd.sqrMagnitude > 0.01f && dist > 0.01f && Vector3.Angle(camFwd, toBubble) > recenterAngle);
            if (lost) recentering = true;
            if (recentering)
            {
                placed = Vector3.Lerp(placed, desired, 1f - Mathf.Exp(-recenterSpeed * Time.deltaTime));
                if (Vector3.Distance(placed, desired) < 0.05f) recentering = false;
            }
            pos = placed;
        }
        frontActive = useFront;

        transform.position = pos;
        Vector3 dir = pos - camPos;
        if (dir.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

        float s = Mathf.Clamp(Vector3.Distance(pos, camPos) / referenceDistance, minScale, maxScale);
        transform.localScale = Vector3.one * worldScale * s;
    }
}
