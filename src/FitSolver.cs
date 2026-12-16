using System;

namespace KKAutoFit
{
    // Points and distances are in a common, posed metric space. No Unity objects
    // are retained. A body snapshot can be queried by several garments.
    internal static class FitSolver
    {
        internal struct V
        {
            public float x, y, z;
            public V(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
            public static V operator +(V a, V b) { return new V(a.x + b.x, a.y + b.y, a.z + b.z); }
            public static V operator -(V a, V b) { return new V(a.x - b.x, a.y - b.y, a.z - b.z); }
            public static V operator *(V a, float t) { return new V(a.x * t, a.y * t, a.z * t); }
        }

        private static float Dot(V a, V b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
        private static V Cross(V a, V b)
        {
            return new V(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        }
        private static V Unit(V a)
        {
            float q = Dot(a, a);
            return q > 1e-20f && q < float.PositiveInfinity ? a * (1f / (float)Math.Sqrt(q)) : new V();
        }

        // Bounds also reject NaNs and leave headroom for the barycentric products.
        private static bool Valid(V a)
        {
            return Math.Abs(a.x) <= 10000f && Math.Abs(a.y) <= 10000f && Math.Abs(a.z) <= 10000f;
        }

        private static bool Triangle(V[] p, int a, int b, int c, out V normal)
        {
            normal = new V();
            if ((uint)a >= (uint)p.Length || (uint)b >= (uint)p.Length || (uint)c >= (uint)p.Length ||
                !Valid(p[a]) || !Valid(p[b]) || !Valid(p[c])) return false;
            V u = p[b] - p[a], v = p[c] - p[a];
            normal = Cross(u, v);
            float area2 = Dot(normal, normal);
            return area2 > 1e-20f && area2 > 1e-10f * Dot(u, u) * Dot(v, v);
        }

        private static V[] Normals(V[] points, V[] supplied, int[] indices)
        {
            V[] n = new V[points.Length];
            if (supplied != null && supplied.Length != 0)
            {
                if (supplied.Length != points.Length) return null;
                for (int i = 0; i < n.Length; i++) n[i] = Unit(supplied[i]);
            }
            else
            {
                // Missing normals require consistently outward triangle winding.
                for (int i = 0; i + 2 < indices.Length; i += 3)
                {
                    int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                    V face;
                    if (!Triangle(points, a, b, c, out face)) continue;
                    n[a] += face;
                    n[b] += face;
                    n[c] += face;
                }
                for (int i = 0; i < n.Length; i++) n[i] = Unit(n[i]);
            }
            return n;
        }

        internal sealed class Surface
        {
            private struct Face
            {
                public int a, b, c;
                public V center;
            }
            private struct Node
            {
                public V lo, hi;
                public int start, count, left, right;
            }
            private struct Hit
            {
                public float distance2, u, v;
                public int index, budget;
                public V offset;
            }
            private struct Push
            {
                public V direction;
                public float amount, sum, weight;
            }
            private readonly V[] positions, normals;
            private readonly Face[] faces;
            private readonly Node[] nodes;
            private readonly float depth;
            private int usedNodes;

            public Surface(V[] bodyVertices, V[] bodyNormals, int[] bodyTriangles, float maxDepth)
            {
                if (bodyVertices == null || bodyTriangles == null || bodyTriangles.Length < 3 ||
                    !(maxDepth > 0f && maxDepth < float.PositiveInfinity)) return;
                depth = maxDepth;
                positions = (V[])bodyVertices.Clone();
                normals = Normals(positions, bodyNormals, bodyTriangles);
                if (normals == null) return;
                faces = new Face[bodyTriangles.Length / 3];
                int count = 0;
                for (int i = 0; i + 2 < bodyTriangles.Length; i += 3)
                {
                    int a = bodyTriangles[i], b = bodyTriangles[i + 1], c = bodyTriangles[i + 2];
                    V normal;
                    if (!Triangle(positions, a, b, c, out normal)) continue;
                    faces[count++] = new Face { a = a, b = b, c = c,
                        center = (positions[a] + positions[b] + positions[c]) * (1f / 3f) };
                }
                if (count == 0) return;
                nodes = new Node[2 * count];
                Build(0, count);
            }

            private static void Include(ref V low, ref V high, V p)
            {
                if (p.x < low.x) low.x = p.x;
                if (p.y < low.y) low.y = p.y;
                if (p.z < low.z) low.z = p.z;
                if (p.x > high.x) high.x = p.x;
                if (p.y > high.y) high.y = p.y;
                if (p.z > high.z) high.z = p.z;
            }

            private static float Axis(V p, int axis) { return axis == 0 ? p.x : axis == 1 ? p.y : p.z; }

            // Flat bounding-volume hierarchy, partitioned once per posed body.
            private int Build(int first, int count)
            {
                int id = usedNodes++;
                Node node = new Node();
                node.lo = node.hi = positions[faces[first].a];
                V lo = faces[first].center, hi = lo;
                int end = first + count;
                for (int i = first; i < end; i++)
                {
                    Face f = faces[i];
                    Include(ref node.lo, ref node.hi, positions[f.a]);
                    Include(ref node.lo, ref node.hi, positions[f.b]);
                    Include(ref node.lo, ref node.hi, positions[f.c]);
                    Include(ref lo, ref hi, f.center);
                }
                if (count <= 8)
                {
                    node.start = first;
                    node.count = count;
                }
                else
                {
                    V extent = hi - lo;
                    int axis = extent.x > extent.y ? 0 : 1;
                    if (extent.z > Axis(extent, axis)) axis = 2;
                    float middle = (Axis(lo, axis) + Axis(hi, axis)) * 0.5f;
                    int pivot = first;
                    for (int i = first; i < end; i++)
                    {
                        if (Axis(faces[i].center, axis) >= middle) continue;
                        Face temp = faces[pivot];
                        faces[pivot++] = faces[i];
                        faces[i] = temp;
                    }
                    // Bound recursion even on duplicate triangles or extreme outliers.
                    if (pivot - first < count / 8 || end - pivot < count / 8) pivot = first + count / 2;
                    node.left = Build(first, pivot - first);
                    node.right = Build(pivot, end - pivot);
                }
                nodes[id] = node;
                return id;
            }

            private static float Distance2(ref Node n, V p)
            {
                float x = p.x < n.lo.x ? n.lo.x - p.x : p.x > n.hi.x ? p.x - n.hi.x : 0;
                float y = p.y < n.lo.y ? n.lo.y - p.y : p.y > n.hi.y ? p.y - n.hi.y : 0;
                float z = p.z < n.lo.z ? n.lo.z - p.z : p.z > n.hi.z ? p.z - n.hi.z : 0;
                return x * x + y * y + z * z;
            }

            // Closest point on the full triangle, including its edges and vertices.
            // u and v are the weights of b and c respectively.
            private static V Closest(V p, V a, V b, V c, out float u, out float v)
            {
                V ab = b - a, ac = c - a, ap = p - a;
                float d1 = Dot(ab, ap), d2 = Dot(ac, ap);
                u = v = 0f;
                if (d1 <= 0 && d2 <= 0) return a;
                V bp = p - b;
                float d3 = Dot(ab, bp), d4 = Dot(ac, bp);
                if (d3 >= 0 && d4 <= d3) { u = 1f; return b; }
                float vc = d1 * d4 - d3 * d2;
                if (vc <= 0 && d1 >= 0 && d3 <= 0)
                {
                    u = d1 / (d1 - d3);
                    return a + ab * u;
                }
                V cp = p - c;
                float d5 = Dot(ab, cp), d6 = Dot(ac, cp);
                if (d6 >= 0 && d5 <= d6) { v = 1f; return c; }
                float vb = d5 * d2 - d1 * d6;
                if (vb <= 0 && d2 >= 0 && d6 <= 0)
                {
                    v = d2 / (d2 - d6);
                    return a + ac * v;
                }
                float va = d3 * d6 - d5 * d4;
                if (va <= 0 && d4 >= d3 && d5 >= d6)
                {
                    v = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                    u = 1f - v;
                    return b + (c - b) * v;
                }
                float inverse = 1f / (va + vb + vc);
                u = vb * inverse;
                v = vc * inverse;
                return a + ab * u + ac * v;
            }

            private void Nearest(int id, V p, ref Hit hit)
            {
                Node node = nodes[id];
                if (node.count != 0)
                {
                    hit.budget -= node.count;
                    if (hit.budget < 0) return;
                    for (int i = node.start, end = i + node.count; i < end; i++)
                    {
                        Face face = faces[i];
                        float u, v;
                        V offset = p - Closest(p, positions[face.a], positions[face.b], positions[face.c], out u, out v);
                        float d2 = Dot(offset, offset);
                        if (!(d2 <= hit.distance2)) continue;
                        hit.index = i;
                        hit.distance2 = d2;
                        hit.u = u;
                        hit.v = v;
                        hit.offset = offset;
                    }
                    return;
                }
                int a = node.left, b = node.right;
                float da = Distance2(ref nodes[a], p), db = Distance2(ref nodes[b], p);
                if (da > db)
                {
                    int tmp = a; a = b; b = tmp;
                    float t = da; da = db; db = t;
                }
                if (da <= hit.distance2) Nearest(a, p, ref hit);
                if (db <= hit.distance2 && hit.budget >= 0) Nearest(b, p, ref hit);
            }

            private static void Connect(int a, int b, V[] vertices, Push[] moves)
            {
                if (moves[a].amount <= 0 || moves[b].amount <= 0 ||
                    Dot(moves[a].direction, moves[b].direction) < 0.6f) return;
                V edge = vertices[b] - vertices[a];
                float weight = 1f / (0.0004f + Dot(edge, edge));
                moves[a].sum += moves[b].amount * weight;
                moves[a].weight += weight;
                moves[b].sum += moves[a].amount * weight;
                moves[b].weight += weight;
            }

            // Returns the number of vertices with a non-zero delta. Output must be
            // a separate buffer. No displacements are propagated across free space.
            public int Solve(V[] clothVertices, V[] clothNormals, int[] clothTriangles,
                             float clearance, float maxPush, V[] outputDeltas)
            {
                if (outputDeltas == null || outputDeltas == clothVertices || outputDeltas == clothNormals) return 0;
                Array.Clear(outputDeltas, 0, outputDeltas.Length);
                if (nodes == null || clothVertices == null || outputDeltas.Length < clothVertices.Length ||
                    clothTriangles == null || clothTriangles.Length < 3 ||
                    !(clearance >= 0 && clearance < float.PositiveInfinity && maxPush > 0 && maxPush < float.PositiveInfinity)) return 0;
                V[] n = Normals(clothVertices, clothNormals, clothTriangles);
                if (n == null) return 0;
                Push[] moves = new Push[clothVertices.Length];
                float radius = Math.Max(depth, clearance);
                for (int i = 0; i < clothVertices.Length; i++)
                {
                    V p = clothVertices[i];
                    if (!Valid(p) || Dot(n[i], n[i]) < 0.5f || Distance2(ref nodes[0], p) > radius * radius) continue;
                    Hit h = new Hit { index = -1, distance2 = radius * radius, budget = 1024 };
                    Nearest(0, p, ref h);
                    // When many coincident layers exhaust the budget, skip rather
                    // than treating a partially searched surface as the nearest.
                    if (h.index < 0 || h.budget < 0) continue;
                    Face f = faces[h.index];
                    V normal = normals[f.a] * (1f - h.u - h.v) + normals[f.b] * h.u + normals[f.c] * h.v;
                    if (Dot(normal, normal) < 0.25f) continue;
                    normal = Unit(normal);
                    if (Dot(normal, n[i]) < 0.4f) continue;
                    float distance = Dot(h.offset, normal);
                    // Near a mesh border, tangential separation is not penetration.
                    if (distance < -depth || distance >= clearance ||
                        (h.distance2 > 1e-10f && distance * distance < 0.5f * h.distance2)) continue;
                    moves[i].amount = Math.Min(maxPush, clearance - distance);
                    moves[i].direction = normal;
                }

                // Require support from another affected vertex on a real cloth
                // triangle. This rejects isolated spikes and unused vertices.
                for (int i = 0; i + 2 < clothTriangles.Length; i += 3)
                {
                    int a = clothTriangles[i], b = clothTriangles[i + 1], c = clothTriangles[i + 2];
                    V face;
                    if (!Triangle(clothVertices, a, b, c, out face)) continue;
                    Connect(a, b, clothVertices, moves);
                    Connect(b, c, clothVertices, moves);
                    Connect(c, a, clothVertices, moves);
                }
                int count = 0;
                for (int i = 0; i < moves.Length; i++)
                {
                    Push m = moves[i];
                    if (m.weight <= 0) continue;
                    // One-sided smoothing raises valleys without smoothing peaks
                    // back into the skin. Limit both the change and the final push.
                    float rise = Math.Max(0, m.sum / m.weight - m.amount) * 0.35f;
                    float amount = Math.Min(maxPush, m.amount + Math.Min(rise, m.amount));
                    if (!(amount > 1e-6f && amount < float.PositiveInfinity)) continue;
                    outputDeltas[i] = m.direction * amount;
                    count++;
                }
                return count;
            }
        }
    }
}
