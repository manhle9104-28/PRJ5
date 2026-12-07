using System.Collections.Generic;
using UnityEngine;

namespace Steelbond.RobotArt
{
    /// <summary>
    /// Precision hard-surface CAD-style mesh builder for procedural mecha modeling.
    /// Guarantees outward-facing winding, crisp split bevel normals, smooth curved barrels,
    /// metric UV mapping, and clean tangents for URP PBR normal maps.
    /// </summary>
    public sealed class MechaMeshBuilder
    {
        private readonly List<Vector3> _verts = new List<Vector3>(1024);
        private readonly List<Vector3> _norms = new List<Vector3>(1024);
        private readonly List<Vector2> _uvs = new List<Vector2>(1024);
        private readonly List<int> _tris = new List<int>(2048);

        public float UvScale { get; set; } = 2.2f;

        public void Clear()
        {
            _verts.Clear();
            _norms.Clear();
            _uvs.Clear();
            _tris.Clear();
        }

        public Mesh ToMesh(string meshName)
        {
            var mesh = new Mesh
            {
                name = meshName
            };
            if (_verts.Count > 65000)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

            // Sanitize normals before assigning so zero/NaN normals can never occur
            for (int i = 0; i < _norms.Count; i++)
            {
                Vector3 n = _norms[i];
                if (!float.IsFinite(n.x) || !float.IsFinite(n.y) || !float.IsFinite(n.z) || n.sqrMagnitude < 1e-8f)
                    _norms[i] = Vector3.up;
                else
                    _norms[i] = n.normalized;
            }

            mesh.SetVertices(_verts);
            mesh.SetNormals(_norms);
            mesh.SetUVs(0, _uvs);
            mesh.SetTriangles(_tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();

            // Sanitize tangents (especially at sphere/ellipsoid poles where RecalculateTangents can emit zero vectors)
            Vector4[] tangents = mesh.tangents;
            if (tangents != null && tangents.Length == _norms.Count)
            {
                bool dirty = false;
                for (int i = 0; i < tangents.Length; i++)
                {
                    Vector4 t = tangents[i];
                    float sq = t.x * t.x + t.y * t.y + t.z * t.z;
                    if (!float.IsFinite(t.x) || !float.IsFinite(t.y) || !float.IsFinite(t.z) || !float.IsFinite(t.w) || sq < 1e-6f)
                    {
                        Vector3 n = _norms[i];
                        Vector3 fallback = Vector3.Cross(Mathf.Abs(n.y) < 0.99f ? Vector3.up : Vector3.right, n).normalized;
                        tangents[i] = new Vector4(fallback.x, fallback.y, fallback.z, 1f);
                        dirty = true;
                    }
                }
                if (dirty) mesh.tangents = tangents;
            }
            return mesh;
        }

        private Vector2 ProjectBoxUV(Vector3 pos, Vector3 normal)
        {
            Vector3 an = new Vector3(Mathf.Abs(normal.x), Mathf.Abs(normal.y), Mathf.Abs(normal.z));
            if (an.x >= an.y && an.x >= an.z)
                return new Vector2(pos.z, pos.y) * UvScale;
            if (an.y >= an.x && an.y >= an.z)
                return new Vector2(pos.x, pos.z) * UvScale;
            return new Vector2(pos.x, pos.y) * UvScale;
        }

        /// <summary>
        /// Adds a flat-shaded triangle, automatically ensuring clockwise front-face winding
        /// matching desiredOutwardDir.
        /// </summary>
        public void AddFlatTri(Vector3 a, Vector3 b, Vector3 c, Vector3 desiredOutwardDir)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            float mag = n.magnitude;
            if (mag < 1e-7f) return;
            n /= mag;

            if (Vector3.Dot(n, desiredOutwardDir) < 0f)
            {
                Vector3 tmp = b;
                b = c;
                c = tmp;
                n = -n;
            }

            int idx = _verts.Count;
            _verts.Add(a); _norms.Add(n); _uvs.Add(ProjectBoxUV(a, n));
            _verts.Add(b); _norms.Add(n); _uvs.Add(ProjectBoxUV(b, n));
            _verts.Add(c); _norms.Add(n); _uvs.Add(ProjectBoxUV(c, n));

            _tris.Add(idx);
            _tris.Add(idx + 1);
            _tris.Add(idx + 2);
        }

        /// <summary>
        /// Adds a flat-shaded quad (a,b,c,d in perimeter order) with automatic outward winding check.
        /// </summary>
        public void AddFlatQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 desiredOutwardDir)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(c - a, d - a);
            if (n.sqrMagnitude < 1e-12f) return;
            n.Normalize();

            if (Vector3.Dot(n, desiredOutwardDir) < 0f)
            {
                // Reverse quad winding (a, d, c, b)
                Vector3 tb = b;
                b = d;
                d = tb;
                n = -n;
            }

            int idx = _verts.Count;
            _verts.Add(a); _norms.Add(n); _uvs.Add(ProjectBoxUV(a, n));
            _verts.Add(b); _norms.Add(n); _uvs.Add(ProjectBoxUV(b, n));
            _verts.Add(c); _norms.Add(n); _uvs.Add(ProjectBoxUV(c, n));
            _verts.Add(d); _norms.Add(n); _uvs.Add(ProjectBoxUV(d, n));

            _tris.Add(idx); _tris.Add(idx + 1); _tris.Add(idx + 2);
            _tris.Add(idx); _tris.Add(idx + 2); _tris.Add(idx + 3);
        }

        /// <summary>
        /// Adds a true hard-surface chamfered box (all 12 edges beveled at 45 degrees, 26 faces total!)
        /// with optional independent top/bottom taper along X and Z.
        /// </summary>
        public void AddBeveledBox(
            Vector3 center,
            Vector3 size,
            float bevel,
            Quaternion rotation = default,
            float topScaleX = 1f,
            float topScaleZ = 1f,
            float bottomScaleX = 1f,
            float bottomScaleZ = 1f,
            float frontShearY = 0f)
        {
            if (rotation == default) rotation = Quaternion.identity;

            float hx = Mathf.Max(0.002f, size.x * 0.5f);
            float hy = Mathf.Max(0.002f, size.y * 0.5f);
            float hz = Mathf.Max(0.002f, size.z * 0.5f);
            float b = Mathf.Clamp(bevel, 0.001f, Mathf.Min(hx, Mathf.Min(hy, hz)) * 0.42f);

            // Build 4-ring loft along Y: bottom cap -> lower shoulder -> upper shoulder -> top cap
            float[] ys = { -hy, -hy + b, hy - b, hy };
            float[] rx = {
                (hx - b) * bottomScaleX,
                hx * Mathf.Lerp(bottomScaleX, topScaleX, b / (2f * hy)),
                hx * Mathf.Lerp(bottomScaleX, topScaleX, 1f - b / (2f * hy)),
                (hx - b) * topScaleX
            };
            float[] rz = {
                (hz - b) * bottomScaleZ,
                hz * Mathf.Lerp(bottomScaleZ, topScaleZ, b / (2f * hy)),
                hz * Mathf.Lerp(bottomScaleZ, topScaleZ, 1f - b / (2f * hy)),
                (hz - b) * topScaleZ
            };
            float[] cornerBevel = { b * 0.45f, b, b, b * 0.45f };

            // Each ring is an 8-point chamfered octagon
            Vector3[,] rings = new Vector3[4, 8];
            for (int r = 0; r < 4; r++)
            {
                float x = Mathf.Max(0.001f, rx[r]);
                float z = Mathf.Max(0.001f, rz[r]);
                float cb = Mathf.Min(cornerBevel[r], Mathf.Min(x, z) * 0.45f);
                float y = ys[r];

                Vector3[] pts =
                {
                    new Vector3(-x + cb, y,  z),
                    new Vector3( x - cb, y,  z),
                    new Vector3( x,      y,  z - cb),
                    new Vector3( x,      y, -z + cb),
                    new Vector3( x - cb, y, -z),
                    new Vector3(-x + cb, y, -z),
                    new Vector3(-x,      y, -z + cb),
                    new Vector3(-x,      y,  z - cb)
                };

                for (int i = 0; i < 8; i++)
                {
                    if (pts[i].z > 0f && Mathf.Abs(frontShearY) > 1e-4f)
                        pts[i].y += frontShearY * (pts[i].z / Mathf.Max(0.001f, hz));
                    rings[r, i] = center + rotation * pts[i];
                }
            }

            // Connect side rings with outward-facing hard bevel quads
            for (int r = 0; r < 3; r++)
            {
                for (int i = 0; i < 8; i++)
                {
                    int next = (i + 1) & 7;
                    Vector3 p00 = rings[r, i];
                    Vector3 p01 = rings[r, next];
                    Vector3 p11 = rings[r + 1, next];
                    Vector3 p10 = rings[r + 1, i];
                    Vector3 mid = (p00 + p01 + p11 + p10) * 0.25f;
                    AddFlatQuad(p00, p10, p11, p01, mid - center);
                }
            }

            // Bottom & Top octagonal caps
            Vector3 botCenter = center + rotation * new Vector3(0f, -hy, 0f);
            Vector3 topCenter = center + rotation * new Vector3(0f, hy, 0f);
            Vector3 downDir = rotation * Vector3.down;
            Vector3 upDir = rotation * Vector3.up;

            for (int i = 0; i < 8; i++)
            {
                int next = (i + 1) & 7;
                AddFlatTri(botCenter, rings[0, i], rings[0, next], downDir);
                AddFlatTri(topCenter, rings[3, next], rings[3, i], upDir);
            }
        }

        /// <summary>
        /// Adds a thick sculpted curved armor plate sweeping across an arc around the Y axis,
        /// with 45-degree beveled edges on top, bottom, left, and right lips.
        /// </summary>
        public void AddCurvedArmorPlate(
            Vector3 center,
            float radius,
            float thickness,
            float height,
            float arcDegrees,
            int arcSegments = 8,
            float topRadiusScale = 1f,
            float bottomRadiusScale = 1f,
            float bevel = 0.008f,
            Quaternion rotation = default)
        {
            if (rotation == default) rotation = Quaternion.identity;
            arcSegments = Mathf.Max(3, arcSegments);

            float halfArc = arcDegrees * 0.5f * Mathf.Deg2Rad;
            float hy = height * 0.5f;
            float b = Mathf.Min(bevel, Mathf.Min(thickness * 0.42f, height * 0.22f));

            // 3 vertical slices on outer skin (beveled top/bottom) and 2 on inner skin
            Vector3[] oBot = new Vector3[arcSegments + 1];
            Vector3[] oLow = new Vector3[arcSegments + 1];
            Vector3[] oHigh = new Vector3[arcSegments + 1];
            Vector3[] oTop = new Vector3[arcSegments + 1];
            Vector3[] iBot = new Vector3[arcSegments + 1];
            Vector3[] iTop = new Vector3[arcSegments + 1];

            for (int s = 0; s <= arcSegments; s++)
            {
                float t = (float)s / arcSegments;
                float ang = Mathf.Lerp(-halfArc, halfArc, t);
                float edgeShrink = (s == 0 || s == arcSegments) ? b * 0.85f : 0f;
                float sinA = Mathf.Sin(ang);
                float cosA = Mathf.Cos(ang);

                float rOutBot = (radius + thickness * 0.5f) * bottomRadiusScale;
                float rOutTop = (radius + thickness * 0.5f) * topRadiusScale;
                float rInBot = Mathf.Max(0.005f, (radius - thickness * 0.5f) * bottomRadiusScale);
                float rInTop = Mathf.Max(0.005f, (radius - thickness * 0.5f) * topRadiusScale);

                float rOutLow = Mathf.Lerp(rOutBot, rOutTop, b / height);
                float rOutHigh = Mathf.Lerp(rOutBot, rOutTop, 1f - b / height);

                oBot[s]  = center + rotation * new Vector3(sinA * (rOutBot - b), -hy + edgeShrink * 0.3f, cosA * (rOutBot - b));
                oLow[s]  = center + rotation * new Vector3(sinA * (rOutLow - edgeShrink), -hy + b, cosA * (rOutLow - edgeShrink));
                oHigh[s] = center + rotation * new Vector3(sinA * (rOutHigh - edgeShrink), hy - b, cosA * (rOutHigh - edgeShrink));
                oTop[s]  = center + rotation * new Vector3(sinA * (rOutTop - b), hy - edgeShrink * 0.3f, cosA * (rOutTop - b));

                iBot[s]  = center + rotation * new Vector3(sinA * rInBot, -hy, cosA * rInBot);
                iTop[s]  = center + rotation * new Vector3(sinA * rInTop,  hy, cosA * rInTop);
            }

            for (int s = 0; s < arcSegments; s++)
            {
                float midAng = Mathf.Lerp(-halfArc, halfArc, (s + 0.5f) / arcSegments);
                Vector3 outDir = rotation * new Vector3(Mathf.Sin(midAng), 0f, Mathf.Cos(midAng));
                Vector3 upDir = rotation * Vector3.up;
                Vector3 dnDir = rotation * Vector3.down;

                // Outer main face & top/bottom bevel strips
                AddFlatQuad(oLow[s], oHigh[s], oHigh[s + 1], oLow[s + 1], outDir);
                AddFlatQuad(oHigh[s], oTop[s], oTop[s + 1], oHigh[s + 1], (outDir + upDir).normalized);
                AddFlatQuad(oBot[s], oLow[s], oLow[s + 1], oBot[s + 1], (outDir + dnDir).normalized);

                // Inner backing shell
                AddFlatQuad(iBot[s + 1], iTop[s + 1], iTop[s], iBot[s], -outDir);

                // Top & Bottom thickness walls
                AddFlatQuad(oTop[s], iTop[s], iTop[s + 1], oTop[s + 1], upDir);
                AddFlatQuad(iBot[s], oBot[s], oBot[s + 1], iBot[s + 1], dnDir);
            }

            // Left & Right end caps
            Vector3 leftDir = rotation * new Vector3(-Mathf.Cos(-halfArc), 0f, Mathf.Sin(-halfArc));
            Vector3 rightDir = rotation * new Vector3(Mathf.Cos(halfArc), 0f, -Mathf.Sin(halfArc));
            AddFlatQuad(iBot[0], iTop[0], oTop[0], oBot[0], leftDir);
            AddFlatQuad(oBot[arcSegments], oTop[arcSegments], iTop[arcSegments], iBot[arcSegments], rightDir);
        }

        /// <summary>
        /// Adds a smooth-shaded cylinder or tapered frustum with flat beveled end caps and cylindrical UVs.
        /// </summary>
        public void AddCylinder(
            Vector3 p0,
            Vector3 p1,
            float radius0,
            float radius1,
            int radialSegments = 16,
            bool capEnds = true,
            float bevelCap = 0f)
        {
            Vector3 axis = p1 - p0;
            float len = axis.magnitude;
            if (len < 1e-5f) return;
            Vector3 dir = axis / len;

            Vector3 refUp = Mathf.Abs(Vector3.Dot(dir, Vector3.up)) < 0.95f ? Vector3.up : Vector3.right;
            Vector3 right = Vector3.Cross(refUp, dir).normalized;
            Vector3 fwd = Vector3.Cross(dir, right).normalized;

            int segs = Mathf.Max(6, radialSegments);
            int baseIdx = _verts.Count;

            for (int i = 0; i <= segs; i++)
            {
                float u = (float)i / segs;
                float ang = u * Mathf.PI * 2f;
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);
                Vector3 radial = right * ca + fwd * sa;

                Vector3 v0 = p0 + radial * radius0;
                Vector3 v1 = p1 + radial * radius1;

                // Sloped outward normal
                float slope = (radius0 - radius1) / len;
                Vector3 n = (radial + dir * slope).normalized;

                _verts.Add(v0); _norms.Add(n); _uvs.Add(new Vector2(u * 2f, 0f));
                _verts.Add(v1); _norms.Add(n); _uvs.Add(new Vector2(u * 2f, len * UvScale * 1.4f));
            }

            for (int i = 0; i < segs; i++)
            {
                int a = baseIdx + i * 2;
                int b = a + 1;
                int c = a + 3;
                int d = a + 2;

                // Ensure outward normal
                Vector3 triN = Vector3.Cross(_verts[b] - _verts[a], _verts[c] - _verts[a]);
                if (Vector3.Dot(triN, _norms[a]) >= 0f)
                {
                    _tris.Add(a); _tris.Add(b); _tris.Add(c);
                    _tris.Add(a); _tris.Add(c); _tris.Add(d);
                }
                else
                {
                    _tris.Add(a); _tris.Add(c); _tris.Add(b);
                    _tris.Add(a); _tris.Add(d); _tris.Add(c);
                }
            }

            if (capEnds)
            {
                Vector3[] ring0 = new Vector3[segs];
                Vector3[] ring1 = new Vector3[segs];
                for (int i = 0; i < segs; i++)
                {
                    float ang = (float)i / segs * Mathf.PI * 2f;
                    Vector3 radial = right * Mathf.Cos(ang) + fwd * Mathf.Sin(ang);
                    ring0[i] = p0 + radial * radius0;
                    ring1[i] = p1 + radial * radius1;
                }

                if (bevelCap > 0.0005f && bevelCap < Mathf.Min(radius0, radius1) * 0.45f)
                {
                    Vector3 p0Cap = p0 - dir * bevelCap;
                    Vector3 p1Cap = p1 + dir * bevelCap;
                    Vector3[] inner0 = new Vector3[segs];
                    Vector3[] inner1 = new Vector3[segs];
                    for (int i = 0; i < segs; i++)
                    {
                        float ang = (float)i / segs * Mathf.PI * 2f;
                        Vector3 radial = right * Mathf.Cos(ang) + fwd * Mathf.Sin(ang);
                        inner0[i] = p0Cap + radial * (radius0 - bevelCap);
                        inner1[i] = p1Cap + radial * (radius1 - bevelCap);
                    }
                    for (int i = 0; i < segs; i++)
                    {
                        int next = (i + 1) % segs;
                        AddFlatQuad(ring0[i], inner0[i], inner0[next], ring0[next], ((ring0[i] - p0).normalized - dir).normalized);
                        AddFlatQuad(ring1[i], ring1[next], inner1[next], inner1[i], ((ring1[i] - p1).normalized + dir).normalized);
                        AddFlatTri(p0Cap, inner0[i], inner0[next], -dir);
                        AddFlatTri(p1Cap, inner1[next], inner1[i], dir);
                    }
                }
                else
                {
                    for (int i = 0; i < segs; i++)
                    {
                        int next = (i + 1) % segs;
                        AddFlatTri(p0, ring0[i], ring0[next], -dir);
                        AddFlatTri(p1, ring1[next], ring1[i], dir);
                    }
                }
            }
        }

        /// <summary>
        /// Adds a thick hollow machined ring / containment collar along axis dir.
        /// </summary>
        public void AddHollowRing(Vector3 center, Vector3 axis, float innerRadius, float outerRadius, float depth, int segments = 20)
        {
            Vector3 dir = axis.normalized;
            Vector3 refUp = Mathf.Abs(Vector3.Dot(dir, Vector3.up)) < 0.95f ? Vector3.up : Vector3.right;
            Vector3 right = Vector3.Cross(refUp, dir).normalized;
            Vector3 fwd = Vector3.Cross(dir, right).normalized;

            float hd = depth * 0.5f;
            Vector3[] outF = new Vector3[segments];
            Vector3[] outB = new Vector3[segments];
            Vector3[] inF = new Vector3[segments];
            Vector3[] inB = new Vector3[segments];

            for (int i = 0; i < segments; i++)
            {
                float ang = (float)i / segments * Mathf.PI * 2f;
                Vector3 rad = right * Mathf.Cos(ang) + fwd * Mathf.Sin(ang);
                outF[i] = center + dir * hd + rad * outerRadius;
                outB[i] = center - dir * hd + rad * outerRadius;
                inF[i] = center + dir * hd + rad * innerRadius;
                inB[i] = center - dir * hd + rad * innerRadius;
            }

            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                float midAng = (i + 0.5f) / segments * Mathf.PI * 2f;
                Vector3 rad = right * Mathf.Cos(midAng) + fwd * Mathf.Sin(midAng);

                AddFlatQuad(outB[i], outF[i], outF[next], outB[next], rad);
                AddFlatQuad(inF[i], inB[i], inB[next], inF[next], -rad);
                AddFlatQuad(inF[i], outF[i], outF[next], inF[next], dir);
                AddFlatQuad(outB[i], inB[i], inB[next], outB[next], -dir);
            }
        }

        /// <summary>
        /// Adds a smooth 3D tubular braided hose along a cubic Bezier curve with crimped metal end ferrules.
        /// </summary>
        public void AddBezierTube(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float radius, int lengthSegments = 14, int radialSegments = 10)
        {
            lengthSegments = Mathf.Max(4, lengthSegments);
            radialSegments = Mathf.Max(6, radialSegments);

            Vector3[] centers = new Vector3[lengthSegments + 1];
            Vector3[] tangents = new Vector3[lengthSegments + 1];

            for (int i = 0; i <= lengthSegments; i++)
            {
                float t = (float)i / lengthSegments;
                centers[i] = EvalBezier(p0, p1, p2, p3, t);
                Vector3 tan = EvalBezierTangent(p0, p1, p2, p3, t);
                tangents[i] = tan.sqrMagnitude > 1e-6f ? tan.normalized : Vector3.up;
            }

            // Parallel transport frame so tube never twists awkwardly
            Vector3 refVec = Mathf.Abs(Vector3.Dot(tangents[0], Vector3.up)) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 normal = Vector3.Cross(tangents[0], refVec).normalized;
            Vector3 binormal = Vector3.Cross(tangents[0], normal).normalized;

            int baseIdx = _verts.Count;
            float accumLen = 0f;

            for (int i = 0; i <= lengthSegments; i++)
            {
                if (i > 0)
                {
                    accumLen += Vector3.Distance(centers[i - 1], centers[i]);
                    Vector3 prevT = tangents[i - 1];
                    Vector3 curT = tangents[i];
                    Quaternion rot = Quaternion.FromToRotation(prevT, curT);
                    normal = (rot * normal).normalized;
                    normal = (normal - curT * Vector3.Dot(normal, curT)).normalized;
                    binormal = Vector3.Cross(curT, normal).normalized;
                }

                // Slightly flared crimped ferrule at both ends
                float r = (i == 0 || i == lengthSegments) ? radius * 1.18f : radius;

                for (int j = 0; j <= radialSegments; j++)
                {
                    float u = (float)j / radialSegments;
                    float ang = u * Mathf.PI * 2f;
                    Vector3 radDir = normal * Mathf.Cos(ang) + binormal * Mathf.Sin(ang);
                    _verts.Add(centers[i] + radDir * r);
                    _norms.Add(radDir);
                    _uvs.Add(new Vector2(u * 2f, accumLen * 8f));
                }
            }

            int stride = radialSegments + 1;
            for (int i = 0; i < lengthSegments; i++)
            {
                for (int j = 0; j < radialSegments; j++)
                {
                    int a = baseIdx + i * stride + j;
                    int b = a + stride;
                    int c = b + 1;
                    int d = a + 1;

                    Vector3 triN = Vector3.Cross(_verts[b] - _verts[a], _verts[c] - _verts[a]);
                    if (Vector3.Dot(triN, _norms[a]) >= 0f)
                    {
                        _tris.Add(a); _tris.Add(b); _tris.Add(c);
                        _tris.Add(a); _tris.Add(c); _tris.Add(d);
                    }
                    else
                    {
                        _tris.Add(a); _tris.Add(c); _tris.Add(b);
                        _tris.Add(a); _tris.Add(d); _tris.Add(c);
                    }
                }
            }
        }

        /// <summary>
        /// Adds a faceted beveled pyramid / tungsten impact spike along direction +Z (or rotated).
        /// </summary>
        public void AddSpike(Vector3 baseCenter, float baseRadius, float length, int sides = 4, Quaternion rotation = default)
        {
            if (rotation == default) rotation = Quaternion.identity;
            sides = Mathf.Max(3, sides);

            Vector3 tip = baseCenter + rotation * new Vector3(0f, 0f, length);
            Vector3 backDir = rotation * Vector3.back;
            Vector3[] ring = new Vector3[sides];

            for (int i = 0; i < sides; i++)
            {
                float ang = ((float)i / sides + 0.125f) * Mathf.PI * 2f;
                ring[i] = baseCenter + rotation * new Vector3(Mathf.Cos(ang) * baseRadius, Mathf.Sin(ang) * baseRadius, 0f);
            }

            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                Vector3 mid = (ring[i] + ring[next] + tip) / 3f;
                AddFlatTri(ring[i], ring[next], tip, mid - baseCenter);
                AddFlatTri(baseCenter, ring[next], ring[i], backDir);
            }
        }

        /// <summary>
        /// Adds a clean UV-mapped sphere (for plasma reactor orbs, ball-bearing joints, optic lenses).
        /// </summary>
        public void AddSphere(Vector3 center, float radius, int lonSegments = 16, int latSegments = 12, bool flatShaded = false)
        {
            if (flatShaded)
            {
                for (int lat = 0; lat < latSegments; lat++)
                {
                    float t0 = (float)lat / latSegments * Mathf.PI;
                    float t1 = (float)(lat + 1) / latSegments * Mathf.PI;
                    for (int lon = 0; lon < lonSegments; lon++)
                    {
                        float p0 = (float)lon / lonSegments * Mathf.PI * 2f;
                        float p1 = (float)(lon + 1) / lonSegments * Mathf.PI * 2f;
                        Vector3 a = center + SpherePt(t0, p0) * radius;
                        Vector3 b = center + SpherePt(t1, p0) * radius;
                        Vector3 c = center + SpherePt(t1, p1) * radius;
                        Vector3 d = center + SpherePt(t0, p1) * radius;
                        Vector3 outDir = ((a + b + c + d) * 0.25f) - center;
                        if (lat > 0) AddFlatTri(a, b, d, outDir);
                        if (lat < latSegments - 1) AddFlatTri(b, c, d, outDir);
                    }
                }
                return;
            }

            int baseIdx = _verts.Count;
            for (int lat = 0; lat <= latSegments; lat++)
            {
                float v = (float)lat / latSegments;
                float theta = v * Mathf.PI;
                for (int lon = 0; lon <= lonSegments; lon++)
                {
                    float u = (float)lon / lonSegments;
                    float phi = u * Mathf.PI * 2f;
                    Vector3 n = SpherePt(theta, phi);
                    _verts.Add(center + n * radius);
                    _norms.Add(n);
                    _uvs.Add(new Vector2(u, v));
                }
            }

            int stride = lonSegments + 1;
            for (int lat = 0; lat < latSegments; lat++)
            {
                for (int lon = 0; lon < lonSegments; lon++)
                {
                    int a = baseIdx + lat * stride + lon;
                    int b = a + stride;
                    int c = b + 1;
                    int d = a + 1;

                    Vector3 nCheck = _norms[a] + _norms[b] + _norms[c];
                    Vector3 triN = Vector3.Cross(_verts[b] - _verts[a], _verts[c] - _verts[a]);
                    if (Vector3.Dot(triN, nCheck) >= 0f)
                    {
                        _tris.Add(a); _tris.Add(b); _tris.Add(c);
                        _tris.Add(a); _tris.Add(c); _tris.Add(d);
                    }
                    else
                    {
                        _tris.Add(a); _tris.Add(c); _tris.Add(b);
                        _tris.Add(a); _tris.Add(d); _tris.Add(c);
                    }
                }
            }
        }

        /// <summary>
        /// Adds a hexagonal steel bolt head (micro-detail baked into armor/servo silhouettes).
        /// </summary>
        public void AddHexBolt(Vector3 pos, Vector3 normal, float radius = 0.011f, float height = 0.008f)
        {
            Vector3 n = normal.normalized;
            AddCylinder(pos - n * 0.002f, pos + n * height, radius, radius * 0.90f, radialSegments: 6, capEnds: true);
        }

        /// <summary>
        /// Adds a smooth rounded hydraulic bar / articulated knuckle finger capsule between p0 and p1.
        /// </summary>
        public void AddRoundedCapsule(Vector3 p0, Vector3 p1, float radius, int radialSegments = 14)
        {
            AddCylinder(p0, p1, radius, radius, radialSegments, capEnds: false);
            AddSphere(p0, radius, radialSegments, Mathf.Max(6, radialSegments / 2), flatShaded: false);
            AddSphere(p1, radius, radialSegments, Mathf.Max(6, radialSegments / 2), flatShaded: false);
        }

        /// <summary>
        /// Adds a smooth sculpted ellipsoid dome (for rounded boxer helmet crowns, domed pauldrons, curved gauntlets).
        /// </summary>
        public void AddEllipsoid(Vector3 center, Vector3 radii, int lonSegments = 20, int latSegments = 12, Quaternion rotation = default, float minPhiFrac = 0f, float maxPhiFrac = 1f)
        {
            if (rotation == default) rotation = Quaternion.identity;
            int baseIdx = _verts.Count;
            for (int lat = 0; lat <= latSegments; lat++)
            {
                float v = (float)lat / latSegments;
                float theta = Mathf.Lerp(minPhiFrac * Mathf.PI, maxPhiFrac * Mathf.PI, v);
                float st = Mathf.Sin(theta);
                float ct = Mathf.Cos(theta);
                for (int lon = 0; lon <= lonSegments; lon++)
                {
                    float u = (float)lon / lonSegments;
                    float phi = u * Mathf.PI * 2f;
                    Vector3 unit = new Vector3(st * Mathf.Cos(phi), ct, st * Mathf.Sin(phi));
                    Vector3 localP = new Vector3(unit.x * radii.x, unit.y * radii.y, unit.z * radii.z);
                    Vector3 localN = new Vector3(unit.x / Mathf.Max(0.001f, radii.x), unit.y / Mathf.Max(0.001f, radii.y), unit.z / Mathf.Max(0.001f, radii.z)).normalized;

                    _verts.Add(center + rotation * localP);
                    _norms.Add((rotation * localN).normalized);
                    _uvs.Add(new Vector2(u * 2f, v * 2f));
                }
            }

            int stride = lonSegments + 1;
            for (int lat = 0; lat < latSegments; lat++)
            {
                for (int lon = 0; lon < lonSegments; lon++)
                {
                    int a = baseIdx + lat * stride + lon;
                    int b = a + stride;
                    int c = b + 1;
                    int d = a + 1;

                    Vector3 nCheck = _norms[a] + _norms[b] + _norms[c];
                    Vector3 triN = Vector3.Cross(_verts[b] - _verts[a], _verts[c] - _verts[a]);
                    if (Vector3.Dot(triN, nCheck) >= 0f)
                    {
                        _tris.Add(a); _tris.Add(b); _tris.Add(c);
                        _tris.Add(a); _tris.Add(c); _tris.Add(d);
                    }
                    else
                    {
                        _tris.Add(a); _tris.Add(c); _tris.Add(b);
                        _tris.Add(a); _tris.Add(d); _tris.Add(c);
                    }
                }
            }
        }

        /// <summary>
        /// Adds a bank of physical 3D radiator / exhaust cooling louver slats.
        /// </summary>
        public void AddLouverBank(Vector3 center, float width, float height, float depth, int slatCount, float tiltDeg = 24f, Quaternion rotation = default)
        {
            if (rotation == default) rotation = Quaternion.identity;
            slatCount = Mathf.Max(2, slatCount);
            float step = height / slatCount;
            for (int i = 0; i < slatCount; i++)
            {
                float y = -height * 0.5f + step * (i + 0.5f);
                Vector3 pos = center + rotation * new Vector3(0, y, 0);
                AddBeveledBox(pos, new Vector3(width, step * 0.44f, depth), Mathf.Min(0.003f, step * 0.14f), rotation * Quaternion.Euler(tiltDeg, 0, 0));
            }
        }

        /// <summary>
        /// Adds a chamfered armor badge plate whose +Z front face has exact [0..1] UVs for crisp unit decals ("04" / "IX").
        /// </summary>
        public void AddDecalBadgePlate(Vector3 center, float width, float height, float depth, float bevel = 0.006f, Quaternion rotation = default)
        {
            if (rotation == default) rotation = Quaternion.identity;
            float hw = width * 0.5f;
            float hh = height * 0.5f;
            float hd = depth * 0.5f;
            float b = Mathf.Min(bevel, Mathf.Min(hw, hh) * 0.25f);

            // Outer back rim & inner front decal face
            Vector3[] f =
            {
                center + rotation * new Vector3(-hw + b, -hh + b,  hd),
                center + rotation * new Vector3(-hw + b,  hh - b,  hd),
                center + rotation * new Vector3( hw - b,  hh - b,  hd),
                center + rotation * new Vector3( hw - b, -hh + b,  hd)
            };
            Vector3[] k =
            {
                center + rotation * new Vector3(-hw, -hh, -hd),
                center + rotation * new Vector3(-hw,  hh, -hd),
                center + rotation * new Vector3( hw,  hh, -hd),
                center + rotation * new Vector3( hw, -hh, -hd)
            };

            // Front face with exact [0..1] decal UVs
            Vector3 fwd = (rotation * Vector3.forward).normalized;
            int idx = _verts.Count;
            _verts.Add(f[0]); _norms.Add(fwd); _uvs.Add(new Vector2(0f, 0f));
            _verts.Add(f[1]); _norms.Add(fwd); _uvs.Add(new Vector2(0f, 1f));
            _verts.Add(f[2]); _norms.Add(fwd); _uvs.Add(new Vector2(1f, 1f));
            _verts.Add(f[3]); _norms.Add(fwd); _uvs.Add(new Vector2(1f, 0f));
            _tris.Add(idx); _tris.Add(idx + 1); _tris.Add(idx + 2);
            _tris.Add(idx); _tris.Add(idx + 2); _tris.Add(idx + 3);

            // Beveled side skirts & back cap
            for (int i = 0; i < 4; i++)
            {
                int next = (i + 1) & 3;
                Vector3 mid = (f[i] + f[next] + k[next] + k[i]) * 0.25f;
                AddFlatQuad(k[i], f[i], f[next], k[next], mid - center);
            }
            AddFlatQuad(k[3], k[2], k[1], k[0], -fwd);
        }

        private static Vector3 SpherePt(float theta, float phi)
        {
            float st = Mathf.Sin(theta);
            return new Vector3(st * Mathf.Cos(phi), Mathf.Cos(theta), st * Mathf.Sin(phi));
        }

        private static Vector3 EvalBezier(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float u = 1f - t;
            return u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
        }

        private static Vector3 EvalBezierTangent(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float u = 1f - t;
            return 3f * u * u * (p1 - p0) + 6f * u * t * (p2 - p1) + 3f * t * t * (p3 - p2);
        }
    }
}
