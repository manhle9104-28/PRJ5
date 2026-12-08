using System.Collections.Generic;
using Steelbond.Audio;
using Steelbond.Core;
using Steelbond.VFX;
using UnityEngine;

namespace Steelbond.Arena
{
    /// <summary>
    /// Wave 13 — Real-Steel Dynamic Braided Steel Ring-Cable Physics.
    /// Replaces static perimeter cylinders with 12 deformable 16-segment braided steel cables
    /// (4 sides x 3 tiers) driven by a high-tension spring-wave solver. When a 1.5-ton robot
    /// leans on or gets knocked back into the ring ropes, the impacted cable tier(s) bow outward
    /// up to 0.36m, ripple with metallic vibration waves, emit cable-rub grinding sparks + steel
    /// twang audio, and return an elastic rebound impulse pushing the robot back into the ring.
    /// </summary>
    [DisallowMultipleComponent]
    public class SteelRingCablePhysics : MonoBehaviour
    {
        public static SteelRingCablePhysics Instance { get; private set; }

        public const int SegmentsPerCable = 16;
        public const int NodesPerCable = SegmentsPerCable + 1;
        public const int RadialSegments = 8;
        public const float CableRadius = 0.022f;
        public const float MaxDeflection = 0.36f;

        [Header("Cable Spring-Wave Tuning")]
        public float TensionStiffness = 440f;
        public float RestoreStiffness = 52f;
        public float WaveDamping = 4.4f;
        public float ReboundPositionGain = 18.0f;
        public float ReboundVelocityGain = 1.45f;
        public float FxCooldownSeconds = 0.14f;

        private sealed class CableState
        {
            public int SideIndex;
            public int TierIndex;
            public float HeightY;
            public Vector3 StartPos;
            public Vector3 EndPos;
            public Vector3 Tangent;
            public Vector3 OutwardNormal;
            public float SpanLength;

            public float[] OutDisp;
            public float[] OutVel;
            public float[] VertDisp;
            public float[] VertVel;

            public Mesh Mesh;
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public bool IsDirty;
        }

        private sealed class SpacerLink
        {
            public Transform Transform;
            public int SideIndex;
            public int NodeIndex;
            public Vector3 BasePosition;
            public Vector3 OutwardNormal;
        }

        private readonly List<CableState> _cables = new List<CableState>(12);
        private readonly List<SpacerLink> _spacers = new List<SpacerLink>(8);
        private readonly float[] _lastSideFxTime = { -10f, -10f, -10f, -10f };
        private float _perimeterHalf = ArenaEnvironmentBuilder.RingHalfSize - 0.12f;

        public int CableCount => _cables.Count;
        public float PerimeterHalfSize => _perimeterHalf;

        private void OnEnable()
        {
            Instance = this;
        }

        private void OnDisable()
        {
            if (Instance == this) Instance = null;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            DisposeMeshes();
        }

        /// <summary>
        /// Builds all 12 deformable 16-segment braided steel cables and links mid-span spacers.
        /// Called by <see cref="ArenaEnvironmentBuilder"/> during arena construction.
        /// </summary>
        public void InitializeCables(
            Transform parentGroup,
            Vector3[] corners,
            float[] ropeHeights,
            Material braidedCableMaterial,
            Material spacerMaterial)
        {
            Instance = this;
            DisposeMeshes();
            _cables.Clear();
            _spacers.Clear();

            if (corners == null || corners.Length < 4 || ropeHeights == null || ropeHeights.Length == 0)
                return;

            _perimeterHalf = Mathf.Abs(corners[0].x);
            const float turnbuckleInset = 0.24f;

            for (int side = 0; side < 4; side++)
            {
                Vector3 cornerA = corners[side];
                Vector3 cornerB = corners[(side + 1) % 4];
                Vector3 span = cornerB - cornerA;
                float fullLen = span.magnitude;
                Vector3 tangent = span / Mathf.Max(0.001f, fullLen);

                // Outward normal points away from ring center (0, 0, 0)
                Vector3 sideMid = (cornerA + cornerB) * 0.5f;
                Vector3 outward = new Vector3(sideMid.x, 0f, sideMid.z).normalized;

                Vector3 startBase = cornerA + tangent * turnbuckleInset;
                Vector3 endBase = cornerB - tangent * turnbuckleInset;
                float cableLen = Vector3.Distance(startBase, endBase);

                for (int r = 0; r < ropeHeights.Length; r++)
                {
                    float y = ropeHeights[r];
                    var state = CreateCable(parentGroup, side, r, y, startBase, endBase, tangent, outward, cableLen, braidedCableMaterial);
                    _cables.Add(state);
                }

                // 2 industrial brushed-steel vertical cable spacers per side that ride with the middle cable
                for (int t = 1; t <= 2; t++)
                {
                    float u = t / 3f;
                    Vector3 basePos = Vector3.Lerp(startBase, endBase, u);
                    basePos.y = ropeHeights[ropeHeights.Length / 2];

                    var spacerGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    spacerGo.name = $"CableSpacer_S{side}_{t}";
                    spacerGo.transform.SetParent(parentGroup, false);
                    spacerGo.transform.position = basePos;
                    spacerGo.transform.rotation = Quaternion.LookRotation(outward, Vector3.up);
                    spacerGo.transform.localScale = new Vector3(0.048f, 1.18f, 0.048f);

                    var col = spacerGo.GetComponent<Collider>();
                    if (col != null)
                    {
                        if (Application.isPlaying) Destroy(col);
                        else DestroyImmediate(col);
                    }
                    var rend = spacerGo.GetComponent<Renderer>();
                    if (rend != null && spacerMaterial != null)
                        rend.sharedMaterial = spacerMaterial;

                    _spacers.Add(new SpacerLink
                    {
                        Transform = spacerGo.transform,
                        SideIndex = side,
                        NodeIndex = Mathf.Clamp(Mathf.RoundToInt(u * SegmentsPerCable), 1, SegmentsPerCable - 1),
                        BasePosition = basePos,
                        OutwardNormal = outward
                    });
                }
            }
        }

        private CableState CreateCable(
            Transform parentGroup,
            int side,
            int tier,
            float heightY,
            Vector3 startBase,
            Vector3 endBase,
            Vector3 tangent,
            Vector3 outward,
            float spanLength,
            Material cableMaterial)
        {
            var go = new GameObject($"SteelCable_S{side}_T{tier}");
            go.transform.SetParent(parentGroup, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;

            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            if (cableMaterial != null) mr.sharedMaterial = cableMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;

            int vertCount = NodesPerCable * (RadialSegments + 1);
            int triCount = SegmentsPerCable * RadialSegments * 6;
            var verts = new Vector3[vertCount];
            var norms = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var tris = new int[triCount];

            // Continuous braided cable UV mapping (repeats ~26x along the 7.7m span for crisp twisted wire strands)
            float uvLengthTile = Mathf.Max(8f, spanLength * 3.4f);
            for (int i = 0; i < NodesPerCable; i++)
            {
                float u = (float)i / SegmentsPerCable;
                for (int j = 0; j <= RadialSegments; j++)
                {
                    float v = (float)j / RadialSegments;
                    uvs[i * (RadialSegments + 1) + j] = new Vector2(u * uvLengthTile, v * 2.0f);
                }
            }

            int ti = 0;
            int ringStride = RadialSegments + 1;
            for (int i = 0; i < SegmentsPerCable; i++)
            {
                int rowA = i * ringStride;
                int rowB = (i + 1) * ringStride;
                for (int j = 0; j < RadialSegments; j++)
                {
                    int a = rowA + j;
                    int b = rowA + j + 1;
                    int c = rowB + j;
                    int d = rowB + j + 1;

                    tris[ti++] = a;
                    tris[ti++] = c;
                    tris[ti++] = b;

                    tris[ti++] = b;
                    tris[ti++] = c;
                    tris[ti++] = d;
                }
            }

            var mesh = new Mesh { name = $"Mesh_BraidedSteelCable_S{side}_T{tier}" };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mf.sharedMesh = mesh;

            var state = new CableState
            {
                SideIndex = side,
                TierIndex = tier,
                HeightY = heightY,
                StartPos = new Vector3(startBase.x, heightY, startBase.z),
                EndPos = new Vector3(endBase.x, heightY, endBase.z),
                Tangent = tangent,
                OutwardNormal = outward,
                SpanLength = spanLength,
                OutDisp = new float[NodesPerCable],
                OutVel = new float[NodesPerCable],
                VertDisp = new float[NodesPerCable],
                VertVel = new float[NodesPerCable],
                Mesh = mesh,
                Vertices = verts,
                Normals = norms,
                IsDirty = true
            };

            RebuildCableMesh(state);
            return state;
        }

        private void Update()
        {
            if (_cables.Count == 0) return;
            float dt = Mathf.Min(Time.deltaTime, 0.033f);
            if (dt <= 0.0001f) return;

            const int substeps = 2;
            float subDt = dt / substeps;

            for (int c = 0; c < _cables.Count; c++)
            {
                var cable = _cables[c];
                float energy = 0f;

                for (int step = 0; step < substeps; step++)
                {
                    // Explicit coupled spring-wave solver (endpoints 0 and NodesPerCable-1 stay bolted)
                    for (int i = 1; i < NodesPerCable - 1; i++)
                    {
                        float lapOut = cable.OutDisp[i - 1] + cable.OutDisp[i + 1] - 2f * cable.OutDisp[i];
                        float accOut = TensionStiffness * lapOut - RestoreStiffness * cable.OutDisp[i] - WaveDamping * cable.OutVel[i];
                        cable.OutVel[i] += accOut * subDt;

                        float lapVert = cable.VertDisp[i - 1] + cable.VertDisp[i + 1] - 2f * cable.VertDisp[i];
                        float accVert = (TensionStiffness * 0.85f) * lapVert - (RestoreStiffness * 1.1f) * cable.VertDisp[i] - (WaveDamping * 1.15f) * cable.VertVel[i];
                        cable.VertVel[i] += accVert * subDt;
                    }

                    for (int i = 1; i < NodesPerCable - 1; i++)
                    {
                        cable.OutDisp[i] = Mathf.Clamp(cable.OutDisp[i] + cable.OutVel[i] * subDt, -MaxDeflection * 0.55f, MaxDeflection);
                        cable.VertDisp[i] = Mathf.Clamp(cable.VertDisp[i] + cable.VertVel[i] * subDt, -0.10f, 0.10f);
                        energy = Mathf.Max(energy, Mathf.Abs(cable.OutDisp[i]) + Mathf.Abs(cable.OutVel[i]) * 0.05f
                                                 + Mathf.Abs(cable.VertDisp[i]) + Mathf.Abs(cable.VertVel[i]) * 0.05f);
                    }
                }

                if (energy > 0.0004f)
                {
                    cable.IsDirty = true;
                }
                else if (cable.IsDirty)
                {
                    for (int i = 1; i < NodesPerCable - 1; i++)
                    {
                        cable.OutDisp[i] = 0f;
                        cable.OutVel[i] = 0f;
                        cable.VertDisp[i] = 0f;
                        cable.VertVel[i] = 0f;
                    }
                }

                if (cable.IsDirty)
                {
                    RebuildCableMesh(cable);
                    cable.IsDirty = energy > 0.0004f;
                }
            }

            UpdateSpacers();
        }

        private void RebuildCableMesh(CableState cable)
        {
            if (cable.Mesh == null) return;

            int ringStride = RadialSegments + 1;
            Vector3 up = Vector3.up;
            Vector3 outN = cable.OutwardNormal;

            for (int i = 0; i < NodesPerCable; i++)
            {
                float u = (float)i / SegmentsPerCable;
                // Subtle natural gravity catenary sag (4mm at mid-span) + live spring-wave deflection
                float sag = -0.0045f * 4f * u * (1f - u);
                Vector3 center = Vector3.Lerp(cable.StartPos, cable.EndPos, u)
                    + outN * cable.OutDisp[i]
                    + up * (cable.VertDisp[i] + sag);

                int baseVert = i * ringStride;
                for (int j = 0; j <= RadialSegments; j++)
                {
                    float angle = (j % RadialSegments) * (Mathf.PI * 2f / RadialSegments);
                    float ca = Mathf.Cos(angle);
                    float sa = Mathf.Sin(angle);
                    Vector3 radialDir = outN * ca + up * sa;
                    cable.Normals[baseVert + j] = radialDir;
                    cable.Vertices[baseVert + j] = center + radialDir * CableRadius;
                }
            }

            cable.Mesh.SetVertices(cable.Vertices);
            cable.Mesh.SetNormals(cable.Normals);
            cable.Mesh.RecalculateBounds();
        }

        private void UpdateSpacers()
        {
            for (int i = 0; i < _spacers.Count; i++)
            {
                var sp = _spacers[i];
                if (sp.Transform == null) continue;
                int midCableIdx = sp.SideIndex * 3 + 1;
                if (midCableIdx < 0 || midCableIdx >= _cables.Count) continue;

                var midCable = _cables[midCableIdx];
                float disp = midCable.OutDisp[sp.NodeIndex];
                float vdisp = midCable.VertDisp[sp.NodeIndex];
                sp.Transform.position = sp.BasePosition + sp.OutwardNormal * disp + Vector3.up * vdisp;
            }
        }

        /// <summary>
        /// Static entry point for combat/movement systems: resolves a robot pushing or getting
        /// knocked back against the 4-sided braided steel ring cables, bowing the impacted tiers
        /// outward, spawning cable-rub sparks + high-tension steel twang audio, and returning an
        /// elastic rebound impulse vector pushing the fighter back into the ring.
        /// </summary>
        public static Vector3 ResolveFighterRingCableCollision(
            Vector3 fighterPos,
            Vector3 fighterVel,
            float fighterRadius,
            float fighterHeight,
            out float cableImpact01,
            out Vector3 contactWorldPos)
        {
            if (Instance == null)
            {
                cableImpact01 = 0f;
                contactWorldPos = fighterPos;
                return Vector3.zero;
            }
            return Instance.ResolveFighterCollision(fighterPos, fighterVel, fighterRadius, fighterHeight, out cableImpact01, out contactWorldPos);
        }

        /// <summary>
        /// Instance collision &amp; spring-deflection solver for a fighter contacting the steel ring cables.
        /// </summary>
        public Vector3 ResolveFighterCollision(
            Vector3 fighterPos,
            Vector3 fighterVel,
            float fighterRadius,
            float fighterHeight,
            out float cableImpact01,
            out Vector3 contactWorldPos)
        {
            cableImpact01 = 0f;
            contactWorldPos = fighterPos + Vector3.up * (fighterHeight * 0.5f);
            if (_cables.Count == 0) return Vector3.zero;

            Vector3 totalRebound = Vector3.zero;
            float radius = Mathf.Max(0.25f, fighterRadius);
            float minY = fighterPos.y + 0.08f;
            float maxY = fighterPos.y + Mathf.Max(0.8f, fighterHeight) + 0.12f;

            for (int side = 0; side < 4; side++)
            {
                int firstTierIdx = side * 3;
                if (firstTierIdx >= _cables.Count) break;
                var refCable = _cables[firstTierIdx];
                Vector3 outN = refCable.OutwardNormal;

                float distAlongOut = Vector3.Dot(fighterPos, outN);
                float penetration = (distAlongOut + radius) - _perimeterHalf;
                if (penetration <= 0f) continue;

                float outwardSpeed = Mathf.Max(0f, Vector3.Dot(fighterVel, outN));
                float u = Mathf.Clamp01(Vector3.Dot(fighterPos - refCable.StartPos, refCable.Tangent) / Mathf.Max(0.01f, refCable.SpanLength));
                float impact01 = Mathf.Clamp01(penetration * 2.1f + outwardSpeed * 0.16f);
                float targetDeflect = Mathf.Clamp(penetration * 0.92f + outwardSpeed * 0.036f, 0.015f, MaxDeflection);

                Vector3 sideContact = Vector3.Lerp(refCable.StartPos, refCable.EndPos, u);
                sideContact.y = Mathf.Clamp(fighterPos.y + fighterHeight * 0.55f, 0.65f, 1.75f);

                for (int r = 0; r < 3; r++)
                {
                    int idx = firstTierIdx + r;
                    if (idx >= _cables.Count) break;
                    var cable = _cables[idx];
                    if (cable.HeightY < minY || cable.HeightY > maxY) continue;

                    // Weight tiers closest to fighter torso highest for realistic bow profile
                    float heightDist = Mathf.Abs(cable.HeightY - (fighterPos.y + fighterHeight * 0.55f));
                    float tierWeight = Mathf.Lerp(1.0f, 0.55f, Mathf.Clamp01(heightDist / 1.1f));
                    DeformCableAt(cable, u, targetDeflect * tierWeight, outwardSpeed * 0.85f * tierWeight);
                }

                // Elastic rebound impulse pushing the robot back into the ring
                float reboundMag = penetration * ReboundPositionGain + outwardSpeed * ReboundVelocityGain;
                totalRebound -= outN * reboundMag;

                if (impact01 > cableImpact01)
                {
                    cableImpact01 = impact01;
                    contactWorldPos = sideContact + outN * Mathf.Min(targetDeflect, MaxDeflection);
                }

                // Cable-rub grinding sparks + high-tension steel-cable twang audio (rate-limited per side)
                if (impact01 >= 0.12f && Time.unscaledTime - _lastSideFxTime[side] >= FxCooldownSeconds)
                {
                    _lastSideFxTime[side] = Time.unscaledTime;
                    TriggerCableContactFx(sideContact, -outN, impact01);
                }
            }

            totalRebound.y = 0f;
            return totalRebound;
        }

        /// <summary>
        /// Direct pluck/impulse helper for knockdown slams, explosions, or scripted tests.
        /// </summary>
        public void ApplyCableImpulse(int sideIndex, float u01, float outwardImpulse, int tierMask = 7)
        {
            if (sideIndex < 0 || sideIndex >= 4) return;
            float u = Mathf.Clamp01(u01);
            int firstIdx = sideIndex * 3;
            for (int r = 0; r < 3; r++)
            {
                if ((tierMask & (1 << r)) == 0) continue;
                int idx = firstIdx + r;
                if (idx < 0 || idx >= _cables.Count) continue;
                var cable = _cables[idx];
                DeformCableAt(cable, u, Mathf.Clamp(outwardImpulse * 0.06f, 0f, MaxDeflection), outwardImpulse);
            }
        }

        private static void DeformCableAt(CableState cable, float u, float targetDeflect, float impulseVel)
        {
            float centerNode = u * SegmentsPerCable;
            const float sigma = 2.35f;
            const float invTwoSigmaSq = 1f / (2f * sigma * sigma);

            for (int i = 1; i < NodesPerCable - 1; i++)
            {
                float d = i - centerNode;
                float weight = Mathf.Exp(-d * d * invTwoSigmaSq);
                if (weight < 0.02f) continue;

                float desired = targetDeflect * weight;
                if (desired > cable.OutDisp[i])
                    cable.OutDisp[i] = Mathf.Min(MaxDeflection, Mathf.Lerp(cable.OutDisp[i], desired, 0.78f));

                cable.OutVel[i] = Mathf.Clamp(cable.OutVel[i] + impulseVel * weight * 0.42f, -12f, 12f);
                // Small coupled vertical vibration ripple so the taut cable visibly shudders
                float vertRipple = ((i & 1) == 0 ? 1f : -1f) * impulseVel * 0.035f * weight;
                cable.VertVel[i] = Mathf.Clamp(cable.VertVel[i] + vertRipple, -3f, 3f);
            }

            cable.IsDirty = true;
        }

        private static void TriggerCableContactFx(Vector3 contactPos, Vector3 inwardNormal, float intensity01)
        {
            if (ServiceHub.CombatVfx is CombatVfxManager vfx)
            {
                vfx.SpawnCableRubSparks(contactPos, inwardNormal, intensity01);
            }
            if (ServiceHub.CombatAudio is ProceduralCombatAudio audio)
            {
                audio.PlaySteelCableTwang(contactPos, intensity01);
            }
        }

        private void DisposeMeshes()
        {
            for (int i = 0; i < _cables.Count; i++)
            {
                if (_cables[i].Mesh == null) continue;
                if (Application.isPlaying) Destroy(_cables[i].Mesh);
                else DestroyImmediate(_cables[i].Mesh);
            }
        }
    }
}
