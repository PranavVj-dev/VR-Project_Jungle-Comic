using UnityEngine;
using UnityEngine.InputSystem;

// Lets the player walk around the stone ring that circles the well.
// Left thumbstick on the controller, or W A S D at the desk. Seated players use the stick, not their feet.
// It keeps your HEAD between the inner and outer radius, so you can never walk into the boulder
// or off the ring. The Story Director switches walking on after the glide and off before the pull.
public class RimWalker : MonoBehaviour
{
    public Transform rig;              // the XR Origin (VR)
    public Transform center;           // the Well

    [Header("The ring you can walk on")]
    public float innerRadius = 1.4f;   // closest your head can get to the middle of the well
    public float outerRadius = 2.4f;   // edge of the stone ring
    public float rimHeight = 0.3f;     // height of the top of the ring

    [Header("Feel")]
    public float speed = 1.3f;         // metres per second, gentle is more comfortable

    public bool movementEnabled;

    InputAction move;

    void Awake()
    {
        move = new InputAction("Move", InputActionType.Value);
        move.AddBinding("<XRController>{LeftHand}/{Primary2DAxis}");
        move.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w")
            .With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a")
            .With("Right", "<Keyboard>/d");
    }

    void OnEnable() { move.Enable(); }
    void OnDisable() { move.Disable(); }

    public void SetMovement(bool on) { movementEnabled = on; }

    void Update()
    {
        if (!movementEnabled || rig == null || center == null) return;
        var cam = Camera.main;
        if (cam == null) return;

        Vector2 input = move.ReadValue<Vector2>();
        if (input.sqrMagnitude < 0.04f) return;
        if (input.magnitude > 1f) input.Normalize();

        // move relative to where you are looking
        Vector3 fwd = cam.transform.forward; fwd.y = 0f;
        Vector3 right = cam.transform.right; right.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) return;
        fwd.Normalize(); right.Normalize();
        Vector3 delta = (fwd * input.y + right * input.x) * speed * Time.deltaTime;

        // where the head wants to go, squeezed back into the ring
        Vector3 head = cam.transform.position;
        Vector3 c = center.position;
        Vector3 rel = head + delta - c;
        rel.y = 0f;
        float r = rel.magnitude;
        if (r < 0.001f) { rel = new Vector3(-1f, 0f, 0f); r = 1f; }
        float clamped = Mathf.Clamp(r, innerRadius, outerRadius);
        rel = rel / r * clamped;

        Vector3 wantedHead = new Vector3(c.x + rel.x, head.y, c.z + rel.z);
        Vector3 shift = wantedHead - head;
        shift.y = 0f;
        rig.position += shift;

        // stay at the height of the ring
        Vector3 p = rig.position;
        p.y = rimHeight;
        rig.position = p;
    }
}
