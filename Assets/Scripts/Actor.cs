using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Add this to Sage, Buster and Dash (not Cleo).
// The Story Director calls these methods when the Yarn script runs a command.
// The animal's GameObject must be named exactly Sage, Buster or Dash.
public class Actor : MonoBehaviour
{
    public string actorName;

    [Header("Animator parameters (the ITHappy controllers use Vert and State)")]
    public string vertParam = "Vert";
    public string stateParam = "State";
    public float idleVert = 0f;
    public float walkVert = 1f;
    public float walkState = 0f;
    public float runState = 1f;

    [Header("Speeds in metres per second")]
    public float walkSpeed = 1.6f;
    public float runSpeed = 3.5f;

    [Header("Speech bubble")]
    public float bubbleHeight = 2f;   // how far above the feet the bubble floats (Sage 2.1, Dash 2.4, Buster 1.3)

    // The well and boulder are one round obstacle that every walker steers around.
    // The Story Director sets this when the scene starts.
    static Vector3 obstacleCenter;
    static float obstacleRadius;
    static bool hasObstacle;

    public static void SetObstacle(Vector3 center, float radius)
    {
        obstacleCenter = center;
        obstacleRadius = radius;
        hasObstacle = radius > 0f;
    }

    Animator anim;
    readonly Dictionary<string, AnimatorControllerParameterType> paramTypes =
        new Dictionary<string, AnimatorControllerParameterType>();

    // The "base" pose is where the animal really is. Effects like shake and lean
    // are added on top of it every frame, so they never fight the movement code.
    Vector3 basePos;
    float baseYaw;
    float pitch, pitchTarget;

    Coroutine moveRoutine;
    float shakeLeft, shakeAmp;
    float bounceClock, bounceTotal, bounceHeight, bounceRate = 3f;
    float nodClock = 1f;
    bool digging, pushing;

    void Awake()
    {
        if (string.IsNullOrEmpty(actorName)) actorName = gameObject.name;
        anim = GetComponentInChildren<Animator>();
        if (anim != null)
        {
            foreach (var p in anim.parameters) paramTypes[p.name] = p.type;
        }
        basePos = transform.position;
        baseYaw = transform.eulerAngles.y;
        bounceClock = 0f;
        bounceTotal = 0f;
    }

    // ---------- animator helpers ----------

    void SetParam(string name, float value)
    {
        if (anim == null || string.IsNullOrEmpty(name)) return;
        if (!paramTypes.TryGetValue(name, out var type)) return;
        switch (type)
        {
            case AnimatorControllerParameterType.Float: anim.SetFloat(name, value); break;
            case AnimatorControllerParameterType.Int: anim.SetInteger(name, Mathf.RoundToInt(value)); break;
            case AnimatorControllerParameterType.Bool: anim.SetBool(name, value > 0.5f); break;
        }
    }

    void SetLocomotion(bool moving, bool run)
    {
        SetParam(vertParam, moving ? walkVert : idleVert);
        SetParam(stateParam, run ? runState : walkState);
    }

    void StopMove()
    {
        if (moveRoutine != null) StopCoroutine(moveRoutine);
        moveRoutine = null;
    }

    // ---------- commands ----------

    public void Halt()
    {
        StopMove();
        digging = false;
        SetLocomotion(false, false);
    }

    public void Walk(Vector3 target, bool run)
    {
        StopMove();
        digging = false;
        target.y = basePos.y;
        moveRoutine = StartCoroutine(WalkRoutine(PlanPath(basePos, target), run ? runSpeed : walkSpeed, run));
    }

    // If the straight line to the target would cut through the well, add one stop on the side
    // the path was already leaning towards, so the animal walks around it.
    List<Vector3> PlanPath(Vector3 from, Vector3 to)
    {
        var path = new List<Vector3>();
        if (hasObstacle)
        {
            Vector3 c = obstacleCenter; c.y = from.y;
            Vector3 ab = to - from; ab.y = 0f;
            float len = ab.magnitude;
            if (len > 0.01f)
            {
                Vector3 dir = ab / len;
                float t = Mathf.Clamp(Vector3.Dot(c - from, dir), 0f, len);
                Vector3 closest = from + dir * t;
                bool startOutside = Vector3.Distance(from, c) > obstacleRadius * 0.95f;
                bool endOutside = Vector3.Distance(to, c) > obstacleRadius * 0.95f;
                if (Vector3.Distance(closest, c) < obstacleRadius && startOutside && endOutside)
                {
                    Vector3 perp = new Vector3(-dir.z, 0f, dir.x);
                    float side = Vector3.Dot(closest - c, perp) >= 0f ? 1f : -1f;
                    path.Add(c + perp * side * (obstacleRadius + 0.6f));
                }
            }
        }
        path.Add(to);
        return path;
    }

    IEnumerator WalkRoutine(List<Vector3> path, float speed, bool run)
    {
        SetLocomotion(true, run);
        foreach (var stop in path)
        {
            while (true)
            {
                Vector3 to = stop - basePos;
                to.y = 0f;
                if (to.magnitude < 0.08f) break;
                basePos += to.normalized * Mathf.Min(speed * Time.deltaTime, to.magnitude);
                float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                baseYaw = Mathf.LerpAngle(baseYaw, yaw, 8f * Time.deltaTime);
                yield return null;
            }
        }
        SetLocomotion(false, false);
        moveRoutine = null;
    }

    // radius 0 means "use the distance I am at right now"
    public void Circle(Vector3 center, float radius)
    {
        StopMove();
        digging = false;
        moveRoutine = StartCoroutine(CircleRoutine(center, radius));
    }

    IEnumerator CircleRoutine(Vector3 center, float radius)
    {
        Vector3 flat = basePos - center;
        flat.y = 0f;
        if (radius <= 0.1f) radius = Mathf.Max(flat.magnitude, 1.5f);
        float angle = Mathf.Atan2(flat.z, flat.x);
        SetLocomotion(true, false);
        while (true)
        {
            angle += (walkSpeed / radius) * Time.deltaTime;
            Vector3 p = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            p.y = basePos.y;
            basePos = p;
            baseYaw = Mathf.Atan2(-Mathf.Sin(angle), Mathf.Cos(angle)) * Mathf.Rad2Deg;
            yield return null;
        }
    }

    public void Face(Vector3 point, float seconds)
    {
        StopMove();
        if (!digging) SetLocomotion(false, false);
        Vector3 d = point - basePos;
        d.y = 0f;
        if (d.sqrMagnitude < 0.0001f) return;
        moveRoutine = StartCoroutine(FaceRoutine(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, seconds));
    }

    IEnumerator FaceRoutine(float yaw, float seconds)
    {
        float start = baseYaw;
        float t = 0f;
        while (t < seconds)
        {
            t += Time.deltaTime;
            baseYaw = Mathf.LerpAngle(start, yaw, Mathf.SmoothStep(0f, 1f, t / seconds));
            yield return null;
        }
        baseYaw = yaw;
        moveRoutine = null;
    }

    public void Shake(float seconds, float amp) { shakeLeft = seconds; shakeAmp = amp; }

    public void Bounce(int times, float height, float rate)
    {
        bounceTotal = Mathf.Max(1, times);
        bounceHeight = height;
        bounceRate = rate;
        bounceClock = 0f;
    }

    public void Nod() { nodClock = 0f; }

    // pushing into something: tilt forward and shudder
    public void Lean(bool on, float degrees)
    {
        pushing = on;
        pitchTarget = on ? degrees : 0f;
    }

    // digging: run animation in place, scrabbling back and forth
    public void Dig(bool on)
    {
        digging = on;
        if (on)
        {
            StopMove();
            SetLocomotion(true, true);
        }
        else if (moveRoutine == null)
        {
            SetLocomotion(false, false);
        }
    }

    // ---------- effects layered on top of the base pose ----------

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        Vector3 fwd = Quaternion.Euler(0f, baseYaw, 0f) * Vector3.forward;
        Vector3 off = Vector3.zero;
        float pitchExtra = 0f;

        if (shakeLeft > 0f)
        {
            shakeLeft -= dt;
            off += new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)) * shakeAmp;
        }
        if (pushing) off += fwd * (Mathf.Sin(Time.time * 9f) * 0.01f);
        if (digging)
        {
            off += fwd * (Mathf.Sin(Time.time * 16f) * 0.06f);
            pitchExtra += 8f + Mathf.Sin(Time.time * 16f) * 4f;
        }
        if (bounceClock < bounceTotal)
        {
            bounceClock += dt * bounceRate;
            off.y += Mathf.Abs(Mathf.Sin(bounceClock * Mathf.PI)) * bounceHeight;
        }
        if (nodClock < 1f)
        {
            nodClock += dt * 2.5f;
            pitchExtra += Mathf.Sin(nodClock * Mathf.PI * 2f) * 10f;
        }

        pitch = Mathf.MoveTowards(pitch, pitchTarget, 40f * dt);
        transform.position = basePos + off;
        transform.rotation = Quaternion.Euler(pitch + pitchExtra, baseYaw, 0f);
    }
}