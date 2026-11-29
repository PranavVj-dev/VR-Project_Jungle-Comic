using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Scatters prefabs in a ring around the well so you get a forest without placing every tree by hand.
// Add this to an empty object called Forest, fill in the layers, then use the three-dots menu
// on the component and choose Scatter. Choose Scatter again for a new layout (change Seed for variety).
public class ForestScatter : MonoBehaviour
{
    [System.Serializable]
    public class Layer
    {
        public string name = "Trees";
        public GameObject[] prefabs;
        public int count = 30;
        public float innerRadius = 9f;   // keep this clear of the animals and the player
        public float outerRadius = 22f;
        public float minScale = 0.9f;
        public float maxScale = 1.4f;
    }

    public Transform center;   // the well
    public Transform[] keepClear;        // the perch, the branch tree and the vine points: nothing is planted near these
    public float keepClearRadius = 3f;
    public float groundY = 0f;
    public int seed = 7;
    public Layer[] layers;

    [ContextMenu("Scatter")]
    public void Scatter()
    {
        Clear();
        var rng = new System.Random(seed);
        Vector3 c = center != null ? center.position : transform.position;

        foreach (var layer in layers)
        {
            if (layer.prefabs == null || layer.prefabs.Length == 0) continue;
            for (int i = 0; i < layer.count; i++)
            {
                var prefab = layer.prefabs[rng.Next(layer.prefabs.Length)];
                if (prefab == null) continue;

                // sqrt keeps the trees evenly spread instead of bunching in the middle
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float r = Mathf.Lerp(layer.innerRadius, layer.outerRadius, Mathf.Sqrt((float)rng.NextDouble()));
                Vector3 pos = new Vector3(c.x + Mathf.Cos(angle) * r, groundY, c.z + Mathf.Sin(angle) * r);

                if (IsKeptClear(pos)) continue;

#if UNITY_EDITOR
                GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, transform);
#else
                GameObject go = Instantiate(prefab, transform);
#endif
                go.transform.position = pos;
                go.transform.rotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);
                float s = Mathf.Lerp(layer.minScale, layer.maxScale, (float)rng.NextDouble());
                go.transform.localScale = Vector3.one * s;
            }
        }
    }

    bool IsKeptClear(Vector3 pos)
    {
        if (keepClear == null) return false;
        foreach (var t in keepClear)
        {
            if (t == null) continue;
            float dx = pos.x - t.position.x, dz = pos.z - t.position.z;
            if (dx * dx + dz * dz < keepClearRadius * keepClearRadius) return true;
        }
        return false;
    }

    [ContextMenu("Clear")]
    public void Clear()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var child = transform.GetChild(i).gameObject;
            if (Application.isPlaying) Destroy(child); else DestroyImmediate(child);
        }
    }
}
