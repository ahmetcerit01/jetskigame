using System.Collections.Generic;
using UnityEngine;

// Small flat-shaded meshes built in code and coloured per vertex. The pickups are made of these: one mesh and
// one shared material each, so every pickup of a kind draws in a single instanced batch.
public sealed class MeshBuilder
{
    readonly List<Vector3> vertices = new();
    readonly List<Color32> colors = new();
    readonly List<int> triangles = new();

    // Applied to everything added after it is set.
    public Matrix4x4 Transform = Matrix4x4.identity;

    // The winding is chosen so the face looks along 'outward'; callers never have to think about vertex order.
    public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color32 color)
    {
        a = Transform.MultiplyPoint3x4(a); b = Transform.MultiplyPoint3x4(b); c = Transform.MultiplyPoint3x4(c);
        var normal = Vector3.Cross(b - a, c - a);
        if (normal.sqrMagnitude < 1e-12f) return;
        if (Vector3.Dot(normal, Transform.MultiplyVector(outward)) < 0f) (b, c) = (c, b);
        int i = vertices.Count;
        vertices.Add(a); vertices.Add(b); vertices.Add(c);
        colors.Add(color); colors.Add(color); colors.Add(color);
        triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
    }

    // Corners in order around the quad.
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Color32 color)
    {
        Tri(a, b, c, outward, color);
        Tri(a, c, d, outward, color);
    }

    // Profile of (radius, height) points turned round the Y axis, listed from the top centre out and down to
    // the bottom centre. One colour per band between two profile points.
    public void Lathe(Vector2[] profile, int segments, Color32[] bandColors)
    {
        for (int i = 0; i + 1 < profile.Length; i++)
        {
            Vector2 a = profile[i], b = profile[i + 1];
            var slope = new Vector2(-(b.y - a.y), b.x - a.x);
            for (int s = 0; s < segments; s++)
            {
                float t0 = s * Mathf.PI * 2f / segments, t1 = (s + 1) * Mathf.PI * 2f / segments, tm = (t0 + t1) * .5f;
                var outward = new Vector3(slope.x * Mathf.Cos(tm), slope.y, slope.x * Mathf.Sin(tm));
                Quad(Ring(a, t0), Ring(a, t1), Ring(b, t1), Ring(b, t0), outward, bandColors[i]);
            }
        }
    }

    static Vector3 Ring(Vector2 p, float angle) => new(p.x * Mathf.Cos(angle), p.y, p.x * Mathf.Sin(angle));

    // A flat outline in the XY plane given thickness from zFront (towards -Z) to zBack. The outline may be concave.
    public void Extrude(Vector2[] outline, float zFront, float zBack, Color32 face, Color32 side)
    {
        var ears = Triangulate(outline);
        for (int i = 0; i < ears.Count; i += 3)
        {
            Vector2 a = outline[ears[i]], b = outline[ears[i + 1]], c = outline[ears[i + 2]];
            Tri(At(a, zFront), At(b, zFront), At(c, zFront), Vector3.back, face);
            Tri(At(a, zBack), At(b, zBack), At(c, zBack), Vector3.forward, face);
        }
        bool counterClockwise = Area(outline) > 0f;
        for (int i = 0; i < outline.Length; i++)
        {
            Vector2 p = outline[i], q = outline[(i + 1) % outline.Length], d = q - p;
            var outward = counterClockwise ? new Vector3(d.y, -d.x, 0) : new Vector3(-d.y, d.x, 0);
            Quad(At(p, zFront), At(q, zFront), At(q, zBack), At(p, zBack), outward, side);
        }
    }

    static Vector3 At(Vector2 p, float z) => new(p.x, p.y, z);

    // A round bar following a path in the XY plane; segmentColor gives the colour of each stretch of the path.
    public void Tube(Vector2[] path, bool closed, float radius, int sides, System.Func<int, Color32> segmentColor)
    {
        int n = path.Length, spans = closed ? n : n - 1;
        Vector2 Tangent(int i)
        {
            Vector2 before = closed || i > 0 ? (path[i] - path[(i + n - 1) % n]).normalized : Vector2.zero;
            Vector2 after = closed || i < n - 1 ? (path[(i + 1) % n] - path[i]).normalized : Vector2.zero;
            return (before + after).normalized;
        }
        Vector3 Point(int i, float angle, out Vector3 radial)
        {
            var t = Tangent(i);
            radial = new Vector3(-t.y, t.x, 0) * Mathf.Cos(angle) + Vector3.forward * Mathf.Sin(angle);
            return At(path[i], 0) + radial * radius;
        }
        for (int k = 0; k < spans; k++)
        {
            int i = k, j = (k + 1) % n;
            for (int s = 0; s < sides; s++)
            {
                float a0 = s * Mathf.PI * 2f / sides, a1 = (s + 1) * Mathf.PI * 2f / sides;
                var p0 = Point(i, a0, out _); var p1 = Point(i, a1, out _);
                var q1 = Point(j, a1, out _); var q0 = Point(j, a0, out _);
                Point(i, (a0 + a1) * .5f, out var outward);
                Quad(p0, p1, q1, q0, outward, segmentColor(k));
            }
        }
        if (closed) return;
        foreach (int end in new[] { 0, n - 1 })
        {
            var t = Tangent(end);
            var outward = new Vector3(t.x, t.y, 0) * (end == 0 ? -1f : 1f);
            for (int s = 0; s < sides; s++)
                Tri(At(path[end], 0), Point(end, s * Mathf.PI * 2f / sides, out _), Point(end, (s + 1) * Mathf.PI * 2f / sides, out _), outward, segmentColor(end == 0 ? 0 : spans - 1));
        }
    }

    public void Box(Vector3 min, Vector3 max, Color32 color)
    {
        Vector3 P(int x, int y, int z) => new(x == 0 ? min.x : max.x, y == 0 ? min.y : max.y, z == 0 ? min.z : max.z);
        Quad(P(0, 0, 0), P(1, 0, 0), P(1, 1, 0), P(0, 1, 0), Vector3.back, color);
        Quad(P(0, 0, 1), P(1, 0, 1), P(1, 1, 1), P(0, 1, 1), Vector3.forward, color);
        Quad(P(0, 0, 0), P(0, 0, 1), P(0, 1, 1), P(0, 1, 0), Vector3.left, color);
        Quad(P(1, 0, 0), P(1, 0, 1), P(1, 1, 1), P(1, 1, 0), Vector3.right, color);
        Quad(P(0, 0, 0), P(1, 0, 0), P(1, 0, 1), P(0, 0, 1), Vector3.down, color);
        Quad(P(0, 1, 0), P(1, 1, 0), P(1, 1, 1), P(0, 1, 1), Vector3.up, color);
    }

    public Mesh Build(string name)
    {
        var mesh = new Mesh { name = name };
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // ---------- outlines ----------

    public static Vector2[] Ngon(int corners, float radius, float turn = 0f)
    {
        var p = new Vector2[corners];
        for (int i = 0; i < corners; i++)
        {
            float a = turn + i * Mathf.PI * 2f / corners;
            p[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
        }
        return p;
    }

    // Points alternate between the outer and inner radius; the first point is straight up.
    public static Vector2[] Star(int points, float outer, float inner)
    {
        var p = new Vector2[points * 2];
        for (int i = 0; i < p.Length; i++)
        {
            float a = Mathf.PI * .5f + i * Mathf.PI / points;
            p[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (i % 2 == 0 ? outer : inner);
        }
        return p;
    }

    public static Vector2[] Scaled(Vector2[] outline, float scale, Vector2 offset = default)
    {
        var p = new Vector2[outline.Length];
        for (int i = 0; i < p.Length; i++) p[i] = outline[i] * scale + offset;
        return p;
    }

    static float Area(Vector2[] p)
    {
        float area = 0f;
        for (int i = 0; i < p.Length; i++) { Vector2 a = p[i], b = p[(i + 1) % p.Length]; area += a.x * b.y - b.x * a.y; }
        return area * .5f;
    }

    static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    // Ear clipping: cuts one convex corner with nothing inside it at a time.
    static List<int> Triangulate(Vector2[] p)
    {
        var left = new List<int>(p.Length);
        for (int i = 0; i < p.Length; i++) left.Add(i);
        if (Area(p) < 0f) left.Reverse();
        var result = new List<int>((p.Length - 2) * 3);
        int guard = p.Length * p.Length;
        while (left.Count > 3 && guard-- > 0)
        {
            bool clipped = false;
            for (int i = 0; i < left.Count; i++)
            {
                int a = left[(i + left.Count - 1) % left.Count], b = left[i], c = left[(i + 1) % left.Count];
                if (Cross(p[b] - p[a], p[c] - p[b]) <= 0f) continue;
                bool blocked = false;
                foreach (int k in left)
                {
                    if (k == a || k == b || k == c) continue;
                    if (Cross(p[b] - p[a], p[k] - p[a]) >= 0f && Cross(p[c] - p[b], p[k] - p[b]) >= 0f && Cross(p[a] - p[c], p[k] - p[c]) >= 0f) { blocked = true; break; }
                }
                if (blocked) continue;
                result.Add(a); result.Add(b); result.Add(c);
                left.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped) break;
        }
        if (left.Count == 3) { result.Add(left[0]); result.Add(left[1]); result.Add(left[2]); }
        return result;
    }
}
