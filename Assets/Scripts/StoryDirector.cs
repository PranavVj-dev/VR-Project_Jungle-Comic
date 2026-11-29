using System.Collections;
using UnityEngine;
using Yarn.Unity;

// One of these in the scene. It teaches Yarn Spinner the animation commands
// (circle, lean, dig, walk, boulder, water...) and then starts the dialogue.
// Turn OFF "Start Automatically" on the Dialogue Runner, because this script starts it.
public class StoryDirector : MonoBehaviour
{
    public DialogueRunner runner;
    public string startNode = "Start";

    [Header("Scene objects")]
    public Transform playerRig;          // the XR Origin
    public Transform well;
    public Transform boulder;
    public Transform boulderRollTarget;  // an empty object where the boulder ends up
    public Transform log;
    public Renderer logRenderer;         // the log's mesh renderer, used for the glow hint
    public GameObject water;             // a flat blue disc over the well opening
    public ParticleSystem dirtParticles; // optional, Buster's dirt spray

    [Header("Voice (text to speech clips in Assets/Resources/Voices)")]
    public AudioSource voiceSource;      // optional, one is created automatically if empty
    public float voiceVolume = 1f;

    [Header("Speech bubbles")]
    public BubbleAnchor bubble;          // the Canvas inside the Dialogue System, with BubbleAnchor on it

    [Header("Walking")]
    public float wellClearRadius = 1.5f; // animals steer around the well and boulder by this much

    [Header("Cleo's movement (the player)")]
    public bool smoothGlide = true;      // untick for a hard cut, which is more comfortable in a headset
    public float glideArc = 0.4f;        // height of the little hop, in metres (used when there is no vine)
    public VineBuilder perchVine;        // optional: the glide follows this vine, and animals keep out of its way
    public RimWalker walker;             // optional: lets the player walk on the stone ring
    public bool walkAfterGlide = true;   // walking switches on when the glide ends
    public float vineKeepClear = 0.8f;   // how far animals stay from the vine
    public float playerKeepClear = 1.4f; // how far animals stay from the player

    [Header("Title screen")]
    public bool waitForTitle = true;     // the TitleScreen calls BeginStory when Start is pressed. Untick if you have no title screen

    Actor[] actors;
    Vector3 boulderStartPos;
    Quaternion boulderStartRot;
    Vector3 waterScale = Vector3.one;
    Coroutine boulderRoutine, waterRoutine, glideRoutine;
    bool started;

    void Start()
    {
        actors = FindObjectsByType<Actor>(FindObjectsSortMode.None);
        if (well != null) Actor.SetObstacle(well.position, wellClearRadius);
        if (runner == null) runner = FindFirstObjectByType<DialogueRunner>();
        if (boulder != null) { boulderStartPos = boulder.position; boulderStartRot = boulder.rotation; }
        if (water != null) { waterScale = water.transform.localScale; water.SetActive(false); }

        Register();
        RegisterBlockers();
        if (!waitForTitle) BeginStory();
    }

    // The title screen calls this when Start is pressed.
    public void BeginStory()
    {
        if (started) return;
        started = true;
        runner.StartDialogue(startNode);
    }

    void Update()
    {
        // animals use this to stay clear of the player and out of the lane between the player and the well
        Actor.SetPlayer(Camera.main != null ? Camera.main.transform : playerRig, playerKeepClear);
    }

    // the vine becomes a chain of circles that animals will not walk or pace through
    void RegisterBlockers()
    {
        Actor.ClearBlockers();
        if (perchVine == null) return;
        foreach (var p in perchVine.SamplePoints(10))
        {
            if (well != null)
            {
                Vector3 d = p - well.position; d.y = 0f;
                if (d.magnitude < 2.8f) continue;   // keep the area around the well open
            }
            Actor.AddBlocker(p, vineKeepClear);
        }
    }

    void Register()
    {
        // <<circle Dash on>>  <<lean Sage on>>  <<dig Buster on>>
        runner.AddCommandHandler<string, string>("circle", (a, s) =>
        {
            var x = Get(a); if (x == null) return;
            if (IsOn(s)) x.Circle(well != null ? well.position : Vector3.zero, 0f); else x.Halt();
        });
        runner.AddCommandHandler<string, string>("lean", (a, s) => { var x = Get(a); if (x != null) x.Lean(IsOn(s), 12f); });
        runner.AddCommandHandler<string, string>("dig", (a, s) => { var x = Get(a); if (x != null) x.Dig(IsOn(s)); });

        // <<shake Dash 0.5>>  <<bounce Buster 3>>  <<fling Buster>>  <<nod Sage>>  <<halt Dash>>
        runner.AddCommandHandler<string, float>("shake", (a, sec) => { var x = Get(a); if (x != null) x.Shake(sec, 0.04f); });
        runner.AddCommandHandler<string, float>("bounce", (a, n) => { var x = Get(a); if (x != null) x.Bounce(Mathf.RoundToInt(n), 0.25f, 3f); });
        runner.AddCommandHandler<string>("fling", a => { var x = Get(a); if (x != null) x.Bounce(1, 1.3f, 1.5f); });
        runner.AddCommandHandler<string>("nod", a => { var x = Get(a); if (x != null) x.Nod(); });
        runner.AddCommandHandler<string>("halt", a => { var x = Get(a); if (x != null) x.Halt(); });

        // <<face Sage Player>>  <<walk Dash Boulder 1.5>>  <<run Buster Vine 0.3>>
        runner.AddCommandHandler<string, string>("face", (a, t) =>
        {
            var x = Get(a);
            if (x != null && TryPoint(t, out var p)) x.Face(p, 0.6f);
        });
        runner.AddCommandHandler<string, string, float>("walk", (a, t, stop) => MoveTo(a, t, stop, false));
        runner.AddCommandHandler<string, string, float>("run", (a, t, stop) => MoveTo(a, t, stop, true));

        // <<player Rim>>  <<boulder tip>>  <<water on>>  <<logglow on>>  <<dirt on>>
        runner.AddCommandHandler<string>("player", MovePlayer);
        runner.AddCommandHandler<string>("boulder", BoulderCmd);
        runner.AddCommandHandler<string>("water", WaterCmd);
        runner.AddCommandHandler<string>("logglow", LogGlow);
        runner.AddCommandHandler<string>("dirt", s =>
        {
            if (dirtParticles == null) return;
            if (IsOn(s)) dirtParticles.Play(); else dirtParticles.Stop();
        });

        // <<speak L012 Sage>>  plays Resources/Voices/L012 from Sage's position
        // <<speak L013 Narrator>>  plays it as plain stereo
        runner.AddCommandHandler<string, string>("speak", Speak);

        // <<bubble Sage>> puts the dialogue bubble over Sage. <<bubble Player>> puts it in front of you.
        runner.AddCommandHandler<string>("bubble", BubbleFor);

        // <<glide Rim 3>> moves Cleo (the player) smoothly to Marker_PlayerRim over 3 seconds
        runner.AddCommandHandler<string, float>("glide", GlideCmd);

        // <<move on>> lets the player walk on the stone ring. <<move off>> stops it.
        runner.AddCommandHandler<string>("move", s => { if (walker != null) walker.SetMovement(IsOn(s)); });
    }

    // ---------- speech bubble ----------

    void BubbleFor(string who)
    {
        if (bubble == null) return;
        var a = FindActor(who);
        if (a != null) bubble.ShowAbove(a.transform, a.bubbleHeight);
        else bubble.ShowInFront();   // Narrator, Cleo, Player
    }

    // ---------- Cleo's movement ----------

    void GlideCmd(string markerName, float seconds)
    {
        var m = GameObject.Find("Marker_Player" + markerName);
        if (m == null || playerRig == null)
        {
            Debug.LogWarning("StoryDirector: need Marker_Player" + markerName + " and a Player Rig assigned.");
            return;
        }
        if (walker != null) walker.SetMovement(false);
        if (!smoothGlide || seconds <= 0.05f)
        {
            MovePlayer(markerName);
            if (walker != null && walkAfterGlide) walker.SetMovement(true);
            return;
        }
        if (glideRoutine != null) StopCoroutine(glideRoutine);
        glideRoutine = StartCoroutine(Glide(m.transform.position, m.transform.eulerAngles.y, seconds));
    }

    IEnumerator Glide(Vector3 target, float yaw, float seconds)
    {
        Vector3 p0 = playerRig.position;
        float y0 = playerRig.eulerAngles.y;
        bool onVine = perchVine != null && perchVine.HasCurve;   // follow the vine if there is one
        float t = 0f;
        while (t < seconds)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / seconds);
            Vector3 p;
            if (onVine)
            {
                p = perchVine.Evaluate(k);
            }
            else
            {
                p = Vector3.Lerp(p0, target, k);
                p.y += Mathf.Sin(k * Mathf.PI) * glideArc;   // a small hop on the way
            }
            playerRig.position = p;
            playerRig.rotation = Quaternion.Euler(0f, Mathf.LerpAngle(y0, yaw, k), 0f);
            yield return null;
        }
        playerRig.position = target;
        playerRig.rotation = Quaternion.Euler(0f, yaw, 0f);
        if (bubble != null) bubble.SnapToPlayer();   // bring the dialogue bubble along
        if (walker != null && walkAfterGlide) walker.SetMovement(true);
    }

    // ---------- voice ----------

    void Speak(string clipId, string who)
    {
        BubbleFor(who);   // the bubble follows the speaker even if there is no audio clip
        var clip = Resources.Load<AudioClip>("Voices/" + clipId);
        if (clip == null)
        {
            Debug.LogWarning("StoryDirector: no voice clip at Resources/Voices/" + clipId);
            return;
        }
        if (voiceSource == null)
        {
            voiceSource = gameObject.AddComponent<AudioSource>();
            voiceSource.playOnAwake = false;
        }
        voiceSource.Stop();

        Actor speaker = FindActor(who);
        if (speaker != null)
        {
            // 3D sound that comes from the animal that is talking
            voiceSource.transform.position = speaker.transform.position;
            voiceSource.spatialBlend = 1f;
            voiceSource.minDistance = 3f;
            voiceSource.maxDistance = 40f;
        }
        else
        {
            // narration and Cleo: plain stereo, as if inside your head
            voiceSource.spatialBlend = 0f;
        }
        voiceSource.clip = clip;
        voiceSource.volume = voiceVolume;
        voiceSource.Play();
    }

    // ---------- helpers ----------

    static bool IsOn(string s) => s != null && (s.ToLowerInvariant() == "on" || s.ToLowerInvariant() == "true");

    Actor FindActor(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        foreach (var a in actors)
            if (a.actorName.ToLowerInvariant() == name.ToLowerInvariant()) return a;
        return null;
    }

    Actor Get(string name)
    {
        var a = FindActor(name);
        if (a == null)
            Debug.LogWarning("StoryDirector: no Actor named '" + name + "'. Is the Actor script on that animal, and is it named correctly?");
        return a;
    }

    bool TryPoint(string name, out Vector3 p)
    {
        p = Vector3.zero;
        if (string.IsNullOrEmpty(name)) return false;
        string n = name.ToLowerInvariant();

        if (n == "player")
        {
            Transform t = Camera.main != null ? Camera.main.transform : playerRig;
            if (t == null) return false;
            p = t.position; return true;
        }
        if (n == "well" && well != null) { p = well.position; return true; }
        if (n == "boulder" && boulder != null) { p = boulder.position; return true; }
        if (n == "log" && log != null) { p = log.position; return true; }
        if (n == "water" && water != null) { p = water.transform.position; return true; }
        foreach (var a in actors)
            if (a.actorName.ToLowerInvariant() == n) { p = a.transform.position; return true; }

        var m = GameObject.Find("Marker_" + name);
        if (m != null) { p = m.transform.position; return true; }

        Debug.LogWarning("StoryDirector: unknown target '" + name + "'. Make an empty object called Marker_" + name + ".");
        return false;
    }

    void MoveTo(string actorName, string target, float stopDistance, bool run)
    {
        var x = Get(actorName);
        if (x == null || !TryPoint(target, out var p)) return;
        Vector3 from = x.transform.position;
        Vector3 d = p - from; d.y = 0f;
        if (stopDistance > 0f && d.magnitude > stopDistance)
            p = from + d.normalized * (d.magnitude - stopDistance);
        x.Walk(p, run);
    }

    void MovePlayer(string markerName)
    {
        var m = GameObject.Find("Marker_Player" + markerName);
        if (m == null || playerRig == null)
        {
            Debug.LogWarning("StoryDirector: need Marker_Player" + markerName + " and a Player Rig assigned.");
            return;
        }
        playerRig.position = m.transform.position;
        playerRig.rotation = Quaternion.Euler(0f, m.transform.eulerAngles.y, 0f);
        if (bubble != null) bubble.SnapToPlayer();   // bring the dialogue bubble along
    }

    // ---------- props ----------

    void LogGlow(string s)
    {
        if (logRenderer == null) return;
        var mat = logRenderer.material;
        if (!mat.HasProperty("_EmissionColor")) return;
        if (IsOn(s))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(1f, 0.75f, 0.2f) * 1.5f);
        }
        else mat.SetColor("_EmissionColor", Color.black);
    }

    void WaterCmd(string s)
    {
        if (water == null) return;
        if (waterRoutine != null) StopCoroutine(waterRoutine);
        if (IsOn(s)) waterRoutine = StartCoroutine(WaterGrow());
        else water.SetActive(false);
    }

    IEnumerator WaterGrow()
    {
        water.SetActive(true);
        water.transform.localScale = Vector3.zero;
        float t = 0f, dur = 1.5f;
        while (t < dur)
        {
            t += Time.deltaTime;
            water.transform.localScale = waterScale * Mathf.SmoothStep(0f, 1f, t / dur);
            yield return null;
        }
        water.transform.localScale = waterScale;
    }

    void BoulderCmd(string what)
    {
        if (boulder == null) return;
        if (boulderRoutine != null) StopCoroutine(boulderRoutine);
        switch (what.ToLowerInvariant())
        {
            case "settle": // sinks a little deeper into the groove
                boulderRoutine = StartCoroutine(BoulderMove(boulderStartPos + Vector3.down * 0.06f, boulderStartRot, 0.5f)); break;
            case "rock":   // wobbles and settles back
                boulderRoutine = StartCoroutine(BoulderRock()); break;
            case "tip":    // lifts at one side
                boulderRoutine = StartCoroutine(BoulderMove(boulderStartPos + Vector3.up * 0.2f, boulderStartRot * Quaternion.Euler(0f, 0f, 18f), 1.0f)); break;
            case "roll":   // rolls clear of the well
                boulderRoutine = StartCoroutine(BoulderRoll()); break;
            case "reset":
                boulderRoutine = StartCoroutine(BoulderMove(boulderStartPos, boulderStartRot, 0.6f)); break;
        }
    }

    IEnumerator BoulderMove(Vector3 pos, Quaternion rot, float seconds)
    {
        Vector3 p0 = boulder.position; Quaternion r0 = boulder.rotation;
        float t = 0f;
        while (t < seconds)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / seconds);
            boulder.position = Vector3.Lerp(p0, pos, k);
            boulder.rotation = Quaternion.Slerp(r0, rot, k);
            yield return null;
        }
        boulder.position = pos; boulder.rotation = rot;
    }

    IEnumerator BoulderRock()
    {
        Quaternion r0 = boulder.rotation;
        float t = 0f, dur = 1.4f;
        while (t < dur)
        {
            t += Time.deltaTime;
            boulder.rotation = r0 * Quaternion.Euler(0f, 0f, Mathf.Sin(t * 14f) * 3.5f * (1f - t / dur));
            yield return null;
        }
        boulder.rotation = r0;
    }

    IEnumerator BoulderRoll()
    {
        Vector3 p0 = boulder.position; Quaternion r0 = boulder.rotation;
        Vector3 p1 = boulderRollTarget != null ? boulderRollTarget.position : p0 + new Vector3(0f, -0.5f, 4f);
        float t = 0f, dur = 2.5f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / dur);
            boulder.position = Vector3.Lerp(p0, p1, k);
            boulder.rotation = r0 * Quaternion.Euler(360f * k, 0f, 0f);
            yield return null;
        }
        boulder.position = p1;
    }
}
