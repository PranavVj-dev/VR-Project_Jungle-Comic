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

    [Header("Personal space")]
    public float bodyRadius = 0.6f;   // Sage 0.6, Dash 0.8, Buster 0.4. Animals are pushed apart if they get closer than the two radii added

    // ---------- shared knowledge, set by the Story Director ----------

    struct Blocker { public Vector3 center; public float radius; }

    static readonly List<Actor> all = new List<Actor>();
    static readonly List<Blocker> blockers = new List<Blocker>();   // the vine, as a chain of circles
    static Vector3 obstacleCenter;   // the well and boulder
    static float obstacleRadius;
    static bool hasObstacle;
    static Transform playerTransform;
    static float playerClear = 1.4f;
    static float corridorWidth = 1.4f;   // the lane between the player and the well that pacing animals stay out of

    public static void SetObstacle(Vector3 center, float radius)
    {
        obstacleCenter = center;
        obstacleRadius = radius;
        hasObstacle = radius > 0f;
    }

    public static void ClearBlockers() { blockers.Clear(); }

    public static void AddBlocker(Vector3 center, float radius)
    {
        blockers.Add(new Blocker { center = center, radius = radius });
    }

    public static void SetPlayer(Transform player, float keepClear)
    {
        playerTransform = player;
        playerClear = keepClear;
    }

    // ---------- own state ----------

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

    void OnEnable() { all.Add(this); }
    void OnDisable() { all.Remove(this); }

    // ---------- geometry helpers ----------

    static float Flat(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    static float DistToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        float abx = b.x - a.x, abz = b.z - a.z;
        float len2 = abx * abx + abz * abz;
        float t = 0f;
        if (len2 > 0.0001f) t = Mathf.Clamp01(((p.x - a.x) * abx + (p.z - a.z) * abz) / len2);
        float cx = a.x + abx * t, cz = a.z + abz * t;
        float dx = p.x - cx, dz = p.z - cz;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // used when pacing: is this spot somewhere an animal should not go?
    static bool IsBlocked(Vector3 p, float margin)
    {
        if (hasObstacle && Flat(p, obstacleCenter) < obstacleRadius + margin) return true;
        foreach (var b in blockers)
            if (Flat(p, b.center) < b.radius + margin) return true;
        if (playerTransform != null)
        {
            Vector3 cam = playerTransform.position;
            if (Flat(p, cam) < playerClear) return true;
            // the lane between you and the well stays clear, so nothing walks across your view of the story
            if (hasObstacle && DistToSegment(p, cam, obstacleCenter) < corridorWidth * 0.5f) return true;
        }
        return false;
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

    // Plans a route that goes around the well, the vine and the player instead of through them.
    List<Vector3> PlanPath(Vector3 from, Vector3 to)
    {
        var path = new List<Vector3>();
        Vector3 cur = from;
        for (int guard = 0; guard < 4; guard++)
        {
            if (!FirstHit(cur, to, out Vector3 c, out float r)) break;
            Vector3 stop = Detour(cur, to, c, r);
            path.Add(stop);
            cur = stop;
        }
        path.Add(to);
        return path;
    }

    // finds the first obstacle that the straight line from -> to would cut through
    static bool FirstHit(Vector3 from, Vector3 to, out Vector3 hitCenter, out float hitRadius)
    {
        Vector3 bestCenter = Vector3.zero;
        float bestRadius = 0f;
        float bestT = float.MaxValue;
        bool found = false;

        Vector3 ab = to - from; ab.y = 0f;
        float len = ab.magnitude;
        if (len > 0.01f)
        {
            Vector3 dir = ab / len;

            void Check(Vector3 c, float r)
            {
                Vector3 cc = new Vector3(c.x, from.y, c.z);
                // if the start or the end is already inside the circle, ignore it (for example walking up to the water)
                if (Flat(from, cc) <= r * 0.95f || Flat(to, cc) <= r * 0.95f) return;
                float t = Mathf.Clamp(Vector3.Dot(cc - from, dir), 0f, len);
                Vector3 closest = from + dir * t;
                if (Flat(closest, cc) < r && t < bestT)
                {
                    bestT = t; bestCenter = cc; bestRadius = r; found = true;
                }
            }

            if (hasObstacle) Check(obstacleCenter, obstacleRadius);
            foreach (var b in blockers) Check(b.center, b.radius);
            if (playerTransform != null) Check(playerTransform.position, playerClear);
        }

        hitCenter = bestCenter;
        hitRadius = bestRadius;
        return found;
    }

    // one stop on the side the path was already leaning towards
    static Vector3 Detour(Vector3 from, Vector3 to, Vector3 c, float r)
    {
        Vector3 ab = to - from; ab.y = 0f;
        Vector3 dir = ab.normalized;
        float t = Mathf.Clamp(Vector3.Dot(c - from, dir), 0f, ab.magnitude);
        Vector3 closest = from + dir * t;
        Vector3 perp = new Vector3(-dir.z, 0f, dir.x);
        float side = Vector3.Dot(closest - c, perp) >= 0f ? 1f : -1f;
        Vector3 stop = c + perp * side * (r + 0.6f);
        stop.y = from.y;
        return stop;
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

    // Paces around the centre. If the next step would hit the vine, the well, the player
    // or the lane between the player and the well, the animal turns around and paces the other way.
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
        float dir = 1f;
        int blockedInARow = 0;
        SetLocomotion(true, false);
        while (true)
        {
            float next = angle + dir * (walkSpeed / radius) * Time.deltaTime;
            Vector3 p = center + new Vector3(Mathf.Cos(next), 0f, Mathf.Sin(next)) * radius;
            p.y = basePos.y;

            if (IsBlocked(p, bodyRadius * 0.5f))
            {
                dir = -dir;
                blockedInARow++;
                if (blockedInARow > 1)
                {
                    // boxed in both ways: stand still for a moment, then try again
                    SetLocomotion(false, false);
                    yield return new WaitForSeconds(0.4f);
                    SetLocomotion(true, false);
                    blockedInARow = 0;
                }
                else yield return null;
                continue;
            }

            blockedInARow = 0;
            angle = next;
            basePos = p;
            baseYaw = Mathf.Atan2(-dir * Mathf.Sin(angle), dir * Mathf.Cos(angle)) * Mathf.Rad2Deg;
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

    // ---------- keeping apart ----------

    void Update()
    {
        float k = Mathf.Min(1f, 10f * Time.deltaTime);

        // animals never stand inside each other
        foreach (var o in all)
        {
            if (o == this) continue;
            Vector3 d = basePos - o.basePos; d.y = 0f;
            float dist = d.magnitude;
            float min = bodyRadius + o.bodyRadius;
            if (dist < 0.001f) { basePos += new Vector3(0.02f, 0f, 0.02f); continue; }
            if (dist < min) basePos += d / dist * (min - dist) * 0.5f * k;
        }

        // nor inside the well and boulder
        if (hasObstacle)
        {
            Vector3 d = basePos - obstacleCenter; d.y = 0f;
            float hard = obstacleRadius * 0.7f;
            float dist = d.magnitude;
            if (dist < hard && dist > 0.001f) basePos += d / dist * (hard - dist) * k;
        }

        // and they give the player some room
        if (playerTransform != null)
        {
            Vector3 d = basePos - playerTransform.position; d.y = 0f;
            float hard = playerClear * 0.7f;
            float dist = d.magnitude;
            if (dist < hard && dist > 0.001f) basePos += d / dist * (hard - dist) * k;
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
