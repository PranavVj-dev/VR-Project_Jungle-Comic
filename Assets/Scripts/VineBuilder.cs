using System.Collections.Generic;
using UnityEngine;

// Draws a vine (a smooth tube) through a list of empty marker objects.
// Put this on an empty object called Vine. It adds a Line Renderer for you.
// Drag your VinePoint objects into Points, from the top (the perch) to the bottom (the well).
// The Story Director uses the same curve for Cleo's glide and to keep animals from walking through it.
// To see changes while editing, use the three-dots menu on this component and choose Rebuild.
[RequireComponent(typeof(LineRenderer))]
public class VineBuilder : MonoBehaviour
{
    public Transform[] points;
    public int samplesPerSegment = 12;
    public float width = 0.12f;
    public Color color = new Color(0.25f, 0.38f, 0.15f);
    public Material material;   // optional, a plain green-brown one is made if you leave it empty

    LineRenderer lr;
    Vector3[] curve = new Vector3[0];
    float[] cumulative = new float[0];
    Material made;

    public bool HasCurve { get { return curve != null && curve.Length > 1; } }

    void Awake() { Build(); }

    [ContextMenu("Rebuild")]
    public void Build()
    {
        if (points == null || points.Length < 2) return;
        foreach (var p in points) if (p == null) return;

        lr = GetComponent<LineRenderer>();
        var list = new List<Vector3>();
        for (int i = 0; i < points.Length - 1; i++)
        {
            Vector3 p0 = points[Mathf.Max(i - 1, 0)].position;
            Vector3 p1 = points[i].position;
            Vector3 p2 = points[i + 1].position;
            Vector3 p3 = points[Mathf.Min(i + 2, points.Length - 1)].position;
            for (int s = 0; s < samplesPerSegment; s++)
                list.Add(CatmullRom(p0, p1, p2, p3, s / (float)samplesPerSegment));
        }
        list.Add(points[points.Length - 1].position);

        curve = list.ToArray();
        cumulative = new float[curve.Length];
        for (int i = 1; i < curve.Length; i++)
            cumulative[i] = cumulative[i - 1] + Vector3.Distance(curve[i - 1], curve[i]);

        lr.useWorldSpace = true;
        lr.positionCount = curve.Length;
        lr.SetPositions(curve);
        lr.startWidth = width;
        lr.endWidth = width;
        lr.numCapVertices = 4;
        lr.numCornerVertices = 4;

        if (material != null)
        {
            lr.sharedMaterial = material;
        }
        else
        {
            if (made == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                made = new Material(sh);
            }
            made.color = color;
            lr.sharedMaterial = made;
        }
    }

    // t from 0 (the top of the vine) to 1 (the bottom), spaced by distance along the vine
    public Vector3 Evaluate(float t)
    {
        if (!HasCurve) return transform.position;
        float target = Mathf.Clamp01(t) * cumulative[cumulative.Length - 1];
        int i = System.Array.BinarySearch(cumulative, target);
        if (i < 0) i = ~i;
        if (i <= 0) return curve[0];
        if (i >= curve.Length) return curve[curve.Length - 1];
        float seg = cumulative[i] - cumulative[i - 1];
        float f = seg > 0.0001f ? (target - cumulative[i - 1]) / seg : 0f;
        return Vector3.Lerp(curve[i - 1], curve[i], f);
    }

    public List<Vector3> SamplePoints(int count)
    {
        var result = new List<Vector3>();
        if (!HasCurve || count < 2) return result;
        for (int i = 0; i < count; i++) result.Add(Evaluate(i / (float)(count - 1)));
        return result;
    }

    static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }
}
