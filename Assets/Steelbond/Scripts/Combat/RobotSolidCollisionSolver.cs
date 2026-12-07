using System;
using System.Collections.Generic;
using UnityEngine;
using Steelbond.Core;
using Steelbond.Arena;

namespace Steelbond.Combat
{
    public enum SolidHullRegion
    {
        Head = 0,
        Chest = 1,
        WaistPelvis = 2,
        LeftShoulder = 3,
        RightShoulder = 4,
        LeftUpperArm = 5,
        RightUpperArm = 6,
        LeftForearmGlove = 7,
        RightForearmGlove = 8,
        LeftThigh = 9,
        RightThigh = 10,
        LeftShinBoot = 11,
        RightShinBoot = 12
    }

    /// <summary>
    /// Zero-GC 13-capsule solid outer-armor hull measured directly from every active rendered armor mesh
    /// (clearcoat shells, pauldrons, chest carapace, rotary hip drums, piston forearms, gloves, thighs, shins, boots).
    /// Rebuilt automatically on initialization and whenever a Tier-1 / Tier-2 armor plate detaches.
    /// </summary>
    public sealed class RobotSolidBodyHull
    {
        public const int RegionCount = 13;
        public const float ArmorSkinPadding = 0.008f;

        public struct SolidCapsuleDef
        {
            public SolidHullRegion Region;
            public BodyPartId Part;
            public Transform Anchor;
            public Vector3 LocalA;
            public Vector3 LocalB;
            public float LocalRadius;
            public bool IsArmLimb;
            public bool IsLeftArm;
            public bool IsRightArm;
            public bool IsUpperArm;
            public bool IsLegLimb;
            public bool Valid;
        }

        public struct WorldCapsule
        {
            public SolidHullRegion Region;
            public BodyPartId Part;
            public Vector3 A;
            public Vector3 B;
            public float Radius;
            public bool IsArmLimb;
            public bool IsLeftArm;
            public bool IsRightArm;
            public bool IsUpperArm;
            public bool IsLegLimb;
            public bool Valid;
        }

        private readonly SolidCapsuleDef[] _defs = new SolidCapsuleDef[RegionCount];
        private readonly WorldCapsule[] _world = new WorldCapsule[RegionCount];
        private readonly Vector3[] _cornerBuf = new Vector3[8];
        private RobotRigRefs _rig;
        private bool _isDirty = true;

        public WorldCapsule[] WorldCapsules => _world;
        public SolidCapsuleDef[] Definitions => _defs;
        public bool IsBuilt => !_isDirty && _rig != null;

        public void MarkDirty()
        {
            _isDirty = true;
        }

        public void EnsureBuiltAndUpdated(RobotRigRefs rig)
        {
            if (rig == null) return;
            if (_isDirty || _rig != rig)
            {
                RebuildFromOuterArmor(rig);
            }
            UpdateWorldCapsules();
        }

        /// <summary>
        /// Scans all active child MeshRenderers (including ALL outer clearcoat armor plates) and fits
        /// 13 tight outer-armor capsules around the actual rendered silhouettes (+8mm armor skin padding).
        /// </summary>
        public void RebuildFromOuterArmor(RobotRigRefs rig)
        {
            _rig = rig;
            _isDirty = false;
            for (int i = 0; i < RegionCount; i++)
            {
                _defs[i] = default;
                _world[i] = default;
            }
            if (rig == null) return;

            // 1. Collect active, attached MeshRenderers grouped into the 13 regions
            var buckets = new List<MeshRenderer>[RegionCount];
            for (int i = 0; i < RegionCount; i++) buckets[i] = new List<MeshRenderer>(16);

            MeshRenderer[] allRenderers = rig.GetComponentsInChildren<MeshRenderer>(false);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                MeshRenderer mr = allRenderers[i];
                if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                // Ignore VFX / particles / detached rigidbody debris
                if (mr.GetComponent<Rigidbody>() != null) continue;
                string n = mr.name;
                if (n.IndexOf("Vfx", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Spark", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Aura", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                SolidHullRegion region = ClassifyTransformRegion(mr.transform, rig);
                buckets[(int)region].Add(mr);
            }

            // 2. Fit each of the 13 capsules strictly to its outermost rendered armor geometry!
            // Head: vertical capsule along Head local Y (clamped slightly so wide Ranger hat brim doesn't over-inflate face sphere)
            FitRegionCapsule(SolidHullRegion.Head, BodyPartId.Head, rig.Head, Vector3.up, buckets[(int)SolidHullRegion.Head],
                minRadius: 0.135f, maxRadius: 0.215f, fallbackHalfLen: 0.08f, fallbackRadius: 0.165f);

            // Chest: HORIZONTAL pectoral-to-pectoral capsule along ChestCore local X!
            // Matches wide V-taper boxer chest without bulging front-to-back air gap!
            FitRegionCapsule(SolidHullRegion.Chest, BodyPartId.TorsoCore, rig.ChestCore != null ? rig.ChestCore : rig.Spine,
                Vector3.right, buckets[(int)SolidHullRegion.Chest],
                minRadius: 0.19f, maxRadius: 0.30f, fallbackHalfLen: 0.18f, fallbackRadius: 0.23f);

            // WaistPelvis: HORIZONTAL hip-drum-to-hip-drum capsule along Pelvis local X!
            FitRegionCapsule(SolidHullRegion.WaistPelvis, BodyPartId.TorsoCore, rig.Pelvis,
                Vector3.right, buckets[(int)SolidHullRegion.WaistPelvis],
                minRadius: 0.155f, maxRadius: 0.25f, fallbackHalfLen: 0.13f, fallbackRadius: 0.19f);

            // Left / Right Shoulders (pauldrons / deltoid armor shells)
            FitRegionCapsule(SolidHullRegion.LeftShoulder, BodyPartId.LeftArm, rig.LeftShoulder, Vector3.down,
                buckets[(int)SolidHullRegion.LeftShoulder],
                minRadius: 0.135f, maxRadius: 0.235f, fallbackHalfLen: 0.06f, fallbackRadius: 0.175f,
                isArm: false, isLeft: true, isRight: false, isUpperArm: false);
            FitRegionCapsule(SolidHullRegion.RightShoulder, BodyPartId.RightArm, rig.RightShoulder, Vector3.down,
                buckets[(int)SolidHullRegion.RightShoulder],
                minRadius: 0.135f, maxRadius: 0.235f, fallbackHalfLen: 0.06f, fallbackRadius: 0.175f,
                isArm: false, isLeft: false, isRight: true, isUpperArm: false);

            // Left / Right Upper Arms (Shoulder -> Elbow along local -Y)
            FitBoneSpanCapsule(SolidHullRegion.LeftUpperArm, BodyPartId.LeftArm, rig.LeftShoulder, rig.LeftElbow,
                buckets[(int)SolidHullRegion.LeftUpperArm],
                minRadius: 0.095f, maxRadius: 0.165f, fallbackRadius: 0.12f,
                isArm: true, isLeft: true, isRight: false, isUpperArm: true);
            FitBoneSpanCapsule(SolidHullRegion.RightUpperArm, BodyPartId.RightArm, rig.RightShoulder, rig.RightElbow,
                buckets[(int)SolidHullRegion.RightUpperArm],
                minRadius: 0.095f, maxRadius: 0.165f, fallbackRadius: 0.12f,
                isArm: true, isLeft: false, isRight: true, isUpperArm: true);

            // Left / Right Forearms + Boxing Gloves (Elbow -> exact outer front tip of boxing glove!)
            FitForearmGloveCapsule(SolidHullRegion.LeftForearmGlove, BodyPartId.LeftArm, rig.LeftElbow, rig.LeftFist,
                buckets[(int)SolidHullRegion.LeftForearmGlove], isLeft: true);
            FitForearmGloveCapsule(SolidHullRegion.RightForearmGlove, BodyPartId.RightArm, rig.RightElbow, rig.RightFist,
                buckets[(int)SolidHullRegion.RightForearmGlove], isLeft: false);

            // Left / Right Thighs (Hip -> Knee)
            FitBoneSpanCapsule(SolidHullRegion.LeftThigh, BodyPartId.Legs, rig.LeftHip, rig.LeftKnee,
                buckets[(int)SolidHullRegion.LeftThigh],
                minRadius: 0.115f, maxRadius: 0.20f, fallbackRadius: 0.15f, isLeg: true);
            FitBoneSpanCapsule(SolidHullRegion.RightThigh, BodyPartId.Legs, rig.RightHip, rig.RightKnee,
                buckets[(int)SolidHullRegion.RightThigh],
                minRadius: 0.115f, maxRadius: 0.20f, fallbackRadius: 0.15f, isLeg: true);

            // Left / Right Shins + Boots (Knee -> Foot/Boot outer extent)
            FitBoneSpanCapsule(SolidHullRegion.LeftShinBoot, BodyPartId.Legs, rig.LeftKnee, rig.LeftFoot,
                buckets[(int)SolidHullRegion.LeftShinBoot],
                minRadius: 0.105f, maxRadius: 0.185f, fallbackRadius: 0.14f, isLeg: true, extendDistalBy: 0.045f);
            FitBoneSpanCapsule(SolidHullRegion.RightShinBoot, BodyPartId.Legs, rig.RightKnee, rig.RightFoot,
                buckets[(int)SolidHullRegion.RightShinBoot],
                minRadius: 0.105f, maxRadius: 0.185f, fallbackRadius: 0.14f, isLeg: true, extendDistalBy: 0.045f);

            UpdateWorldCapsules();
        }

        public void UpdateWorldCapsules()
        {
            for (int i = 0; i < RegionCount; i++)
            {
                SolidCapsuleDef def = _defs[i];
                if (!def.Valid || def.Anchor == null)
                {
                    _world[i].Valid = false;
                    continue;
                }

                Vector3 ls = def.Anchor.lossyScale;
                float scale = (Mathf.Abs(ls.x) + Mathf.Abs(ls.y) + Mathf.Abs(ls.z)) / 3f;
                if (scale < 0.01f) scale = 1f;

                _world[i] = new WorldCapsule
                {
                    Region = def.Region,
                    Part = def.Part,
                    A = def.Anchor.TransformPoint(def.LocalA),
                    B = def.Anchor.TransformPoint(def.LocalB),
                    Radius = def.LocalRadius * scale,
                    IsArmLimb = def.IsArmLimb,
                    IsLeftArm = def.IsLeftArm,
                    IsRightArm = def.IsRightArm,
                    IsUpperArm = def.IsUpperArm,
                    IsLegLimb = def.IsLegLimb,
                    Valid = true
                };
            }
        }

        public bool TryGetWorldCapsule(SolidHullRegion region, out WorldCapsule cap)
        {
            cap = _world[(int)region];
            return cap.Valid;
        }

        private void FitRegionCapsule(
            SolidHullRegion region,
            BodyPartId part,
            Transform anchor,
            Vector3 localAxisDir,
            List<MeshRenderer> renderers,
            float minRadius,
            float maxRadius,
            float fallbackHalfLen,
            float fallbackRadius,
            bool isArm = false,
            bool isLeft = false,
            bool isRight = false,
            bool isUpperArm = false)
        {
            if (anchor == null) return;
            Vector3 axis = localAxisDir.sqrMagnitude > 1e-5f ? localAxisDir.normalized : Vector3.up;

            bool hasPoints = MeasureRenderersAlongAxis(anchor, Vector3.zero, axis, renderers,
                out float minProj, out float maxProj, out float maxPerpDist, out Vector3 centroidOffsetPerp);

            if (!hasPoints)
            {
                _defs[(int)region] = new SolidCapsuleDef
                {
                    Region = region,
                    Part = part,
                    Anchor = anchor,
                    LocalA = -axis * fallbackHalfLen,
                    LocalB = axis * fallbackHalfLen,
                    LocalRadius = fallbackRadius + ArmorSkinPadding,
                    IsArmLimb = isArm,
                    IsLeftArm = isLeft,
                    IsRightArm = isRight,
                    IsUpperArm = isUpperArm,
                    Valid = true
                };
                return;
            }

            float radius = Mathf.Clamp(maxPerpDist, minRadius, maxRadius) + ArmorSkinPadding;
            // Pull segment endpoints inward by ~0.72*radius so hemispherical caps sit flush with outermost armor faces
            float inset = radius * 0.72f;
            float aProj = minProj + inset;
            float bProj = maxProj - inset;
            if (bProj < aProj)
            {
                float mid = (minProj + maxProj) * 0.5f;
                aProj = mid;
                bProj = mid;
            }

            _defs[(int)region] = new SolidCapsuleDef
            {
                Region = region,
                Part = part,
                Anchor = anchor,
                LocalA = centroidOffsetPerp + axis * aProj,
                LocalB = centroidOffsetPerp + axis * bProj,
                LocalRadius = radius,
                IsArmLimb = isArm,
                IsLeftArm = isLeft,
                IsRightArm = isRight,
                IsUpperArm = isUpperArm,
                Valid = true
            };
        }

        private void FitBoneSpanCapsule(
            SolidHullRegion region,
            BodyPartId part,
            Transform anchor,
            Transform distalJoint,
            List<MeshRenderer> renderers,
            float minRadius,
            float maxRadius,
            float fallbackRadius,
            bool isArm = false,
            bool isLeft = false,
            bool isRight = false,
            bool isUpperArm = false,
            bool isLeg = false,
            float extendDistalBy = 0f)
        {
            if (anchor == null || distalJoint == null) return;

            Vector3 distalLocal = anchor.InverseTransformPoint(distalJoint.position);
            float boneLen = distalLocal.magnitude;
            if (boneLen < 0.05f) return;
            Vector3 axis = distalLocal / boneLen;

            bool hasPoints = MeasureRenderersAlongAxis(anchor, Vector3.zero, axis, renderers,
                out float minProj, out float maxProj, out float maxPerpDist, out Vector3 centroidPerp);

            float radius = hasPoints
                ? Mathf.Clamp(maxPerpDist, minRadius, maxRadius) + ArmorSkinPadding
                : fallbackRadius + ArmorSkinPadding;

            float startProj = Mathf.Min(boneLen * 0.16f, radius * 0.55f);
            float endProj = Mathf.Max(startProj, boneLen + extendDistalBy - radius * 0.45f);
            if (hasPoints)
            {
                endProj = Mathf.Max(endProj, maxProj - radius * 0.78f);
            }

            Vector3 clampedPerp = Vector3.ClampMagnitude(centroidPerp, 0.045f);
            _defs[(int)region] = new SolidCapsuleDef
            {
                Region = region,
                Part = part,
                Anchor = anchor,
                LocalA = clampedPerp + axis * startProj,
                LocalB = clampedPerp + axis * endProj,
                LocalRadius = radius,
                IsArmLimb = isArm,
                IsLeftArm = isLeft,
                IsRightArm = isRight,
                IsUpperArm = isUpperArm,
                IsLegLimb = isLeg,
                Valid = true
            };
        }

        private void FitForearmGloveCapsule(
            SolidHullRegion region,
            BodyPartId part,
            Transform elbow,
            Transform fist,
            List<MeshRenderer> renderers,
            bool isLeft)
        {
            if (elbow == null || fist == null) return;

            Vector3 fistLocal = elbow.InverseTransformPoint(fist.position);
            float forearmLen = fistLocal.magnitude;
            if (forearmLen < 0.05f) return;
            Vector3 axis = fistLocal / forearmLen;

            bool hasPoints = MeasureRenderersAlongAxis(elbow, Vector3.zero, axis, renderers,
                out float minProj, out float maxProj, out float maxPerpDist, out Vector3 centroidPerp);

            // Guarantee glove radius tightly wraps outermost metallic boxing glove surface (+8mm padding)
            float radius = hasPoints
                ? Mathf.Clamp(maxPerpDist, 0.112f, 0.158f) + ArmorSkinPadding
                : 0.128f + ArmorSkinPadding;

            // Extend distal endcap cleanly to the exact outer knuckle tip of the boxing glove!
            float tipExtent = hasPoints ? Mathf.Max(forearmLen + 0.135f, maxProj) : (forearmLen + 0.18f);
            float startProj = Mathf.Max(0.03f, radius * 0.40f);
            float endProj = Mathf.Max(startProj + 0.05f, tipExtent - radius * 0.85f);

            Vector3 clampedPerp = Vector3.ClampMagnitude(centroidPerp, 0.035f);
            _defs[(int)region] = new SolidCapsuleDef
            {
                Region = region,
                Part = part,
                Anchor = elbow,
                LocalA = clampedPerp + axis * startProj,
                LocalB = clampedPerp + axis * endProj,
                LocalRadius = radius,
                IsArmLimb = true,
                IsLeftArm = isLeft,
                IsRightArm = !isLeft,
                IsUpperArm = false,
                IsLegLimb = false,
                Valid = true
            };
        }

        private bool MeasureRenderersAlongAxis(
            Transform anchor,
            Vector3 originLocal,
            Vector3 axisLocal,
            List<MeshRenderer> renderers,
            out float minProj,
            out float maxProj,
            out float maxPerpDist,
            out Vector3 centroidPerp)
        {
            minProj = float.MaxValue;
            maxProj = float.MinValue;
            maxPerpDist = 0f;
            centroidPerp = Vector3.zero;
            if (renderers == null || renderers.Count == 0) return false;

            Matrix4x4 worldToAnchor = anchor.worldToLocalMatrix;
            Vector3 perpMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 perpMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            int sampleCount = 0;

            for (int r = 0; r < renderers.Count; r++)
            {
                MeshRenderer mr = renderers[r];
                if (mr == null) continue;
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                Mesh mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null) continue;

                Matrix4x4 meshToAnchor = worldToAnchor * mr.transform.localToWorldMatrix;

                if (mesh.isReadable && mesh.vertexCount > 0)
                {
                    // Sample up to ~64 strided vertices per mesh for exact sculpted outer-armor fit (startup/detach only!)
                    Vector3[] verts = mesh.vertices;
                    int stride = Mathf.Max(1, verts.Length / 64);
                    for (int v = 0; v < verts.Length; v += stride)
                    {
                        Vector3 p = meshToAnchor.MultiplyPoint3x4(verts[v]) - originLocal;
                        float proj = Vector3.Dot(p, axisLocal);
                        if (proj < minProj) minProj = proj;
                        if (proj > maxProj) maxProj = proj;

                        Vector3 perp = p - axisLocal * proj;
                        perpMin = Vector3.Min(perpMin, perp);
                        perpMax = Vector3.Max(perpMax, perp);
                        sampleCount++;
                    }
                }
                else
                {
                    Bounds b = mesh.bounds;
                    Vector3 c = b.center;
                    Vector3 e = b.extents;
                    _cornerBuf[0] = c + new Vector3(-e.x, -e.y, -e.z);
                    _cornerBuf[1] = c + new Vector3(e.x, -e.y, -e.z);
                    _cornerBuf[2] = c + new Vector3(-e.x, e.y, -e.z);
                    _cornerBuf[3] = c + new Vector3(e.x, e.y, -e.z);
                    _cornerBuf[4] = c + new Vector3(-e.x, -e.y, e.z);
                    _cornerBuf[5] = c + new Vector3(e.x, -e.y, e.z);
                    _cornerBuf[6] = c + new Vector3(-e.x, e.y, e.z);
                    _cornerBuf[7] = c + new Vector3(e.x, e.y, e.z);

                    for (int k = 0; k < 8; k++)
                    {
                        Vector3 p = meshToAnchor.MultiplyPoint3x4(_cornerBuf[k]) - originLocal;
                        float proj = Vector3.Dot(p, axisLocal);
                        if (proj < minProj) minProj = proj;
                        if (proj > maxProj) maxProj = proj;

                        Vector3 perp = p - axisLocal * proj;
                        perpMin = Vector3.Min(perpMin, perp);
                        perpMax = Vector3.Max(perpMax, perp);
                        sampleCount++;
                    }
                }
            }

            if (sampleCount == 0) return false;

            centroidPerp = (perpMin + perpMax) * 0.5f;
            centroidPerp -= axisLocal * Vector3.Dot(centroidPerp, axisLocal);

            // Second pass: compute true radial envelope around centroidPerp!
            for (int r = 0; r < renderers.Count; r++)
            {
                MeshRenderer mr = renderers[r];
                if (mr == null) continue;
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                Mesh mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null) continue;

                Matrix4x4 meshToAnchor = worldToAnchor * mr.transform.localToWorldMatrix;
                if (mesh.isReadable && mesh.vertexCount > 0)
                {
                    Vector3[] verts = mesh.vertices;
                    int stride = Mathf.Max(1, verts.Length / 64);
                    for (int v = 0; v < verts.Length; v += stride)
                    {
                        Vector3 p = meshToAnchor.MultiplyPoint3x4(verts[v]) - originLocal;
                        float proj = Vector3.Dot(p, axisLocal);
                        Vector3 perp = (p - axisLocal * proj) - centroidPerp;
                        float d = perp.magnitude;
                        if (d > maxPerpDist) maxPerpDist = d;
                    }
                }
                else
                {
                    Bounds b = mesh.bounds;
                    Vector3 c = b.center;
                    Vector3 e = b.extents;
                    _cornerBuf[0] = c + new Vector3(-e.x, -e.y, -e.z);
                    _cornerBuf[1] = c + new Vector3(e.x, -e.y, -e.z);
                    _cornerBuf[2] = c + new Vector3(-e.x, e.y, -e.z);
                    _cornerBuf[3] = c + new Vector3(e.x, e.y, -e.z);
                    _cornerBuf[4] = c + new Vector3(-e.x, -e.y, e.z);
                    _cornerBuf[5] = c + new Vector3(e.x, -e.y, e.z);
                    _cornerBuf[6] = c + new Vector3(-e.x, e.y, e.z);
                    _cornerBuf[7] = c + new Vector3(e.x, e.y, e.z);

                    for (int k = 0; k < 8; k++)
                    {
                        Vector3 p = meshToAnchor.MultiplyPoint3x4(_cornerBuf[k]) - originLocal;
                        float proj = Vector3.Dot(p, axisLocal);
                        Vector3 perp = (p - axisLocal * proj) - centroidPerp;
                        float d = perp.magnitude;
                        if (d > maxPerpDist) maxPerpDist = d;
                    }
                }
            }

            return true;
        }

        private static SolidHullRegion ClassifyTransformRegion(Transform t, RobotRigRefs rig)
        {
            Transform cur = t;
            while (cur != null && cur != rig.transform)
            {
                if (cur == rig.Head || cur == rig.Neck) return SolidHullRegion.Head;
                if (cur == rig.LeftFist || cur == rig.LeftForearm || cur == rig.LeftElbow) return SolidHullRegion.LeftForearmGlove;
                if (cur == rig.RightFist || cur == rig.RightForearm || cur == rig.RightElbow) return SolidHullRegion.RightForearmGlove;
                if (cur == rig.LeftUpperArm) return SolidHullRegion.LeftUpperArm;
                if (cur == rig.RightUpperArm) return SolidHullRegion.RightUpperArm;
                if (cur == rig.LeftShoulder) return SolidHullRegion.LeftShoulder;
                if (cur == rig.RightShoulder) return SolidHullRegion.RightShoulder;
                if (cur == rig.LeftFoot || cur == rig.LeftShin || cur == rig.LeftKnee) return SolidHullRegion.LeftShinBoot;
                if (cur == rig.RightFoot || cur == rig.RightShin || cur == rig.RightKnee) return SolidHullRegion.RightShinBoot;
                if (cur == rig.LeftThigh || cur == rig.LeftHip) return SolidHullRegion.LeftThigh;
                if (cur == rig.RightThigh || cur == rig.RightHip) return SolidHullRegion.RightThigh;
                if (cur == rig.ChestCore || cur == rig.Spine) return SolidHullRegion.Chest;
                if (cur == rig.Pelvis) return SolidHullRegion.WaistPelvis;
                cur = cur.parent;
            }
            return SolidHullRegion.Chest;
        }
    }

    /// <summary>
    /// Wave 16 — Zero-Penetration Full-Body Robot-vs-Robot Physics &amp; Impulse Solver (0-GC, 60 FPS).
    /// Runs AFTER both fighters' ProceduralBoxingAnimator.LateUpdate ([DefaultExecutionOrder(250)]),
    /// performing 4 Gauss-Seidel depenetration passes across ALL 13x13 = 169 outer-armor capsule pairs,
    /// swept continuous strike hard-stopping, root/limb separation, and hard Y>=0 floor clamping.
    /// </summary>
    [DefaultExecutionOrder(250)]
    [DisallowMultipleComponent]
    public sealed class RobotSolidCollisionSolver : MonoBehaviour
    {
        public const int SolverIterations = 6;
        public const float BodyClearanceMargin = 0.006f;
        public const float ArmClearanceMargin = 0.008f;

        private static RobotSolidCollisionSolver _instance;
        public static RobotSolidCollisionSolver Instance => _instance;

        public static float LastResolvedMaxPenetrationMeters { get; private set; }
        public static string LastWorstPairLabel { get; private set; } = string.Empty;
        public static int TotalSolidContactsResolved { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearStaticState()
        {
            _instance = null;
            LastResolvedMaxPenetrationMeters = 0f;
            LastWorstPairLabel = string.Empty;
            TotalSolidContactsResolved = 0;
        }

        public static void EnsureExists()
        {
            if (_instance != null) return;
            var go = new GameObject("Steelbond_RobotSolidCollisionSolver");
            if (Application.isPlaying) DontDestroyOnLoad(go);
            _instance = go.AddComponent<RobotSolidCollisionSolver>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
        }

        private void OnEnable()
        {
            CombatEvents.OnArmorDetached += HandleArmorDetached;
        }

        private void OnDisable()
        {
            CombatEvents.OnArmorDetached -= HandleArmorDetached;
        }

        private void HandleArmorDetached(int fighterIndex, BodyPartId part, Transform plateTransform, Vector3 impulse)
        {
            FighterController f = FighterController.GetFighterByIndex(fighterIndex);
            if (f != null && f.SolidHull != null)
            {
                f.SolidHull.MarkDirty();
            }
        }

        private void LateUpdate()
        {
            var fighters = FighterController.AllFighters;
            int count = fighters.Count;
            if (count < 2) return;

            for (int i = 0; i < count; i++)
            {
                FighterController a = fighters[i];
                if (a == null || !a.gameObject.activeInHierarchy) continue;

                for (int j = i + 1; j < count; j++)
                {
                    FighterController b = fighters[j];
                    if (b == null || !b.gameObject.activeInHierarchy) continue;
                    ResolvePair(a, b);
                }
            }
        }

        /// <summary>
        /// Continuous 4-substep swept capsule intersection test used BEFORE finalizing an active strike's
        /// IK wrist/foot target so a punching fist or kicking shin hard-stops flush on the opponent's outermost armor!
        /// </summary>
        public static bool SweepCapsuleAgainstHull(
            Vector3 prevA, Vector3 prevB,
            Vector3 currA, Vector3 currB,
            float radiusA,
            RobotSolidBodyHull oppHull,
            Vector3 fallbackOutwardNormal,
            out Vector3 hardStopShiftWorld,
            out Vector3 contactPointWorld,
            out Vector3 contactNormalWorld,
            out BodyPartId hitPart,
            out SolidHullRegion hitRegion)
        {
            hardStopShiftWorld = Vector3.zero;
            contactPointWorld = currB;
            contactNormalWorld = fallbackOutwardNormal.sqrMagnitude > 1e-5f ? fallbackOutwardNormal.normalized : Vector3.back;
            hitPart = BodyPartId.TorsoCore;
            hitRegion = SolidHullRegion.Chest;

            if (oppHull == null || !oppHull.IsBuilt) return false;
            var oppCaps = oppHull.WorldCapsules;
            const float contactTriggerPad = 0.004f;
            const float stopClearance = 0.005f;

            // Sweep across 4 continuous sub-steps along motion path from previous frame to desired IK target!
            for (int step = 1; step <= 4; step++)
            {
                float t = step * 0.25f;
                Vector3 segA = Vector3.Lerp(prevA, currA, t);
                Vector3 segB = Vector3.Lerp(prevB, currB, t);

                bool hitAtStep = false;
                float deepestPen = 0f;
                Vector3 bestPt = segB;
                Vector3 bestNormal = contactNormalWorld;
                BodyPartId bestPart = BodyPartId.TorsoCore;
                SolidHullRegion bestRegion = SolidHullRegion.Chest;

                for (int k = 0; k < RobotSolidBodyHull.RegionCount; k++)
                {
                    var capB = oppCaps[k];
                    if (!capB.Valid) continue;

                    ClosestPointsBetweenSegments(segA, segB, capB.A, capB.B, out Vector3 pA, out Vector3 pB);
                    Vector3 diff = pA - pB;
                    float dist = diff.magnitude;
                    float combined = radiusA + capB.Radius + contactTriggerPad;

                    if (dist < combined)
                    {
                        float pen = combined - dist;
                        if (pen > deepestPen)
                        {
                            deepestPen = pen;
                            Vector3 n = dist > 1e-5f ? (diff / dist) : contactNormalWorld;
                            bestNormal = n;
                            bestPt = pB + n * capB.Radius;
                            bestPart = capB.Part;
                            bestRegion = capB.Region;
                            hitAtStep = true;
                        }
                    }
                }

                if (hitAtStep)
                {
                    // Lock the capsule strictly at the exact first-contact time `t` pushed cleanly outside surface!
                    Vector3 deltaFromCurr = (segB - currB) + bestNormal * (deepestPen + stopClearance - contactTriggerPad);
                    hardStopShiftWorld = deltaFromCurr;
                    contactPointWorld = bestPt;
                    contactNormalWorld = bestNormal;
                    hitPart = bestPart;
                    hitRegion = bestRegion;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Deterministic 4-pass Gauss-Seidel full-body 13x13 outer-armor depenetration solver between two fighters.
        /// Skips during Replay playback or non-Fighting phases (Hangar/PitStop).
        /// </summary>
        public static void ResolvePair(FighterController a, FighterController b)
        {
            if (a == null || b == null) return;
            if (Steelbond.Cameras.KnockdownReplayRecorder.IsPlaying || a.IsReplayPaused || b.IsReplayPaused) return;
            if (a.CurrentPhase != GameMatchPhase.Fighting || b.CurrentPhase != GameMatchPhase.Fighting) return;
            if (a.Rig == null || b.Rig == null) return;

            RobotSolidBodyHull hullA = a.SolidHull;
            RobotSolidBodyHull hullB = b.SolidHull;
            if (hullA == null || hullB == null) return;

            hullA.EnsureBuiltAndUpdated(a.Rig);
            hullB.EnsureBuiltAndUpdated(b.Rig);

            // Fast broad-phase sphere check: if fighters are > 2.8m apart horizontally, zero overlap possible!
            Vector3 rootDelta = a.transform.position - b.transform.position;
            rootDelta.y = 0f;
            if (rootDelta.sqrMagnitude > 2.85f * 2.85f)
            {
                LastResolvedMaxPenetrationMeters = 0f;
                LastWorstPairLabel = string.Empty;
                return;
            }

            Vector3 fallbackNormalBtoA = rootDelta.sqrMagnitude > 1e-5f ? rootDelta.normalized : Vector3.forward;

            // Mass / state weighting: knocked-down robot stays planted on canvas while standing robot steps cleanly around
            float rootWeightA = 0.5f;
            float rootWeightB = 0.5f;
            if (a.IsKnockedDown && !b.IsKnockedDown) { rootWeightA = 0.15f; rootWeightB = 0.85f; }
            else if (!a.IsKnockedDown && b.IsKnockedDown) { rootWeightA = 0.85f; rootWeightB = 0.15f; }

            var capsA = hullA.WorldCapsules;
            var capsB = hullB.WorldCapsules;
            bool anyMoved = false;

            for (int iter = 0; iter < SolverIterations; iter++)
            {
                Vector3 rootShiftA = Vector3.zero;
                Vector3 rootShiftB = Vector3.zero;

                Vector3 armPushAL = Vector3.zero, elbowPushAL = Vector3.zero;
                Vector3 armPushAR = Vector3.zero, elbowPushAR = Vector3.zero;
                Vector3 armPushBL = Vector3.zero, elbowPushBL = Vector3.zero;
                Vector3 armPushBR = Vector3.zero, elbowPushBR = Vector3.zero;
                bool touchedAL = false, touchedAR = false, touchedBL = false, touchedBR = false;
                bool anyOverlapThisIter = false;

                for (int ia = 0; ia < RobotSolidBodyHull.RegionCount; ia++)
                {
                    var capA = capsA[ia];
                    if (!capA.Valid) continue;

                    for (int ib = 0; ib < RobotSolidBodyHull.RegionCount; ib++)
                    {
                        var capB = capsB[ib];
                        if (!capB.Valid) continue;

                        ClosestPointsBetweenSegments(capA.A, capA.B, capB.A, capB.B, out Vector3 pA, out Vector3 pB);
                        Vector3 diff = pA - pB;
                        float dist = diff.magnitude;
                        float minDist = capA.Radius + capB.Radius;

                        if (dist >= minDist) continue;

                        anyOverlapThisIter = true;
                        TotalSolidContactsResolved++;
                        float depth = minDist - dist;
                        Vector3 normalBtoA = dist > 1e-5f ? (diff / dist) : fallbackNormalBtoA;

                        // Case 1: Arm vs Arm (clinch / guard-clash / double-hook exchange -> split 50/50 pushout!)
                        if (capA.IsArmLimb && capB.IsArmLimb)
                        {
                            float halfPush = (depth + ArmClearanceMargin) * 0.55f;
                            Vector3 pushA = normalBtoA * halfPush;
                            Vector3 pushB = -normalBtoA * halfPush;

                            AccumulateArmPush(capA, pushA, ref armPushAL, ref elbowPushAL, ref touchedAL, ref armPushAR, ref elbowPushAR, ref touchedAR);
                            AccumulateArmPush(capB, pushB, ref armPushBL, ref elbowPushBL, ref touchedBL, ref armPushBR, ref elbowPushBR, ref touchedBR);

                            // Late-iteration root-separation escape valve if both arms are pinned between bodies
                            if (iter >= 2 && depth > 0.005f)
                            {
                                Vector3 horizN = HorizontalNormalOrFallback(normalBtoA, fallbackNormalBtoA);
                                if (Vector3.Dot(horizN, fallbackNormalBtoA) < 0.25f) horizN = fallbackNormalBtoA;
                                float sep = (depth + BodyClearanceMargin) * 0.90f;
                                rootShiftA = AccumulateVector(rootShiftA, horizN * (sep * rootWeightA));
                                rootShiftB = AccumulateVector(rootShiftB, -horizN * (sep * rootWeightB));
                            }
                        }
                        // Case 2: Fighter A's Arm vs Fighter B's Body/Head/Shoulder/Leg -> push A's arm strictly outside B!
                        else if (capA.IsArmLimb && !capB.IsArmLimb)
                        {
                            Vector3 pushA = normalBtoA * (depth + ArmClearanceMargin);
                            AccumulateArmPush(capA, pushA, ref armPushAL, ref elbowPushAL, ref touchedAL, ref armPushAR, ref elbowPushAR, ref touchedAR);

                            // Late-iteration escape valve for ANY pinned arm limb (UpperArm OR ForearmGlove wedged between chests!)
                            if (iter >= 2 && depth > 0.004f)
                            {
                                Vector3 horizN = HorizontalNormalOrFallback(normalBtoA, fallbackNormalBtoA);
                                if (Vector3.Dot(horizN, fallbackNormalBtoA) < 0.25f) horizN = fallbackNormalBtoA;
                                float sep = (depth + BodyClearanceMargin) * 1.05f;
                                rootShiftA = AccumulateVector(rootShiftA, horizN * (sep * rootWeightA));
                                rootShiftB = AccumulateVector(rootShiftB, -horizN * (sep * rootWeightB));
                            }
                        }
                        // Case 3: Fighter B's Arm vs Fighter A's Body/Head/Shoulder/Leg -> push B's arm strictly outside A!
                        else if (!capA.IsArmLimb && capB.IsArmLimb)
                        {
                            Vector3 pushB = -normalBtoA * (depth + ArmClearanceMargin);
                            AccumulateArmPush(capB, pushB, ref armPushBL, ref elbowPushBL, ref touchedBL, ref armPushBR, ref elbowPushBR, ref touchedBR);

                            // Late-iteration escape valve for ANY pinned arm limb (UpperArm OR ForearmGlove wedged between chests!)
                            if (iter >= 2 && depth > 0.004f)
                            {
                                Vector3 horizN = HorizontalNormalOrFallback(normalBtoA, fallbackNormalBtoA);
                                if (Vector3.Dot(horizN, fallbackNormalBtoA) < 0.25f) horizN = fallbackNormalBtoA;
                                float sep = (depth + BodyClearanceMargin) * 1.05f;
                                rootShiftA = AccumulateVector(rootShiftA, horizN * (sep * rootWeightA));
                                rootShiftB = AccumulateVector(rootShiftB, -horizN * (sep * rootWeightB));
                            }
                        }
                        // Case 4: Body / Torso / Pelvis / Pauldron / Thigh / Shin vs Body / Torso / Pelvis / Pauldron / Thigh / Shin
                        else
                        {
                            Vector3 horizN = HorizontalNormalOrFallback(normalBtoA, fallbackNormalBtoA);
                            // Ensure separation never pushes Fighter A toward Fighter B
                            if (Vector3.Dot(horizN, fallbackNormalBtoA) < 0.1f)
                            {
                                horizN = fallbackNormalBtoA;
                            }
                            float sep = depth + BodyClearanceMargin;
                            rootShiftA = AccumulateVector(rootShiftA, horizN * (sep * rootWeightA));
                            rootShiftB = AccumulateVector(rootShiftB, -horizN * (sep * rootWeightB));
                        }
                    }
                }

                if (!anyOverlapThisIter) break;
                anyMoved = true;

                // Apply horizontal root separation clamped smoothly inside the steel ring cable envelope
                if (rootShiftA.sqrMagnitude > 1e-8f)
                {
                    ApplyRingClampedRootShift(a, rootShiftA);
                }
                if (rootShiftB.sqrMagnitude > 1e-8f)
                {
                    ApplyRingClampedRootShift(b, rootShiftB);
                }

                // Re-project encroaching arms strictly outside opponent outer-armor capsules via Two-Bone Arm IK!
                if (touchedAL) a.BoxingAnimator?.ReSolveArmAfterSolidPushout(true, armPushAL, elbowPushAL);
                if (touchedAR) a.BoxingAnimator?.ReSolveArmAfterSolidPushout(false, armPushAR, elbowPushAR);
                if (touchedBL) b.BoxingAnimator?.ReSolveArmAfterSolidPushout(true, armPushBL, elbowPushBL);
                if (touchedBR) b.BoxingAnimator?.ReSolveArmAfterSolidPushout(false, armPushBR, elbowPushBR);

                // Refresh all 26 world capsules immediately before the next Gauss-Seidel iteration!
                hullA.UpdateWorldCapsules();
                hullB.UpdateWorldCapsules();
            }

            if (anyMoved)
            {
                // ALWAYS enforce hard Y >= 0.000m boot-sole floor clamp LAST on both fighters!
                a.BoxingAnimator?.ReapplyHardZeroFloorClamp();
                b.BoxingAnimator?.ReapplyHardZeroFloorClamp();
                hullA.UpdateWorldCapsules();
                hullB.UpdateWorldCapsules();
            }

            LastResolvedMaxPenetrationMeters = MeasureMaxInterRobotPenetration(a, b, out string worst);
            LastWorstPairLabel = worst;
        }

        /// <summary>
        /// QA / Verification Telemetry API: checks all 13x13 = 169 outer-armor hull pairs between two fighters
        /// and returns the maximum penetration depth in meters (target: &lt;= 0.005m across every frame!).
        /// </summary>
        public static float MeasureMaxInterRobotPenetration(FighterController a, FighterController b, out string worstPair)
        {
            worstPair = "None";
            if (a == null || b == null || a.Rig == null || b.Rig == null) return 0f;

            RobotSolidBodyHull hullA = a.SolidHull;
            RobotSolidBodyHull hullB = b.SolidHull;
            if (hullA == null || hullB == null) return 0f;

            hullA.EnsureBuiltAndUpdated(a.Rig);
            hullB.EnsureBuiltAndUpdated(b.Rig);

            var capsA = hullA.WorldCapsules;
            var capsB = hullB.WorldCapsules;
            float maxPen = 0f;

            for (int ia = 0; ia < RobotSolidBodyHull.RegionCount; ia++)
            {
                var capA = capsA[ia];
                if (!capA.Valid) continue;

                for (int ib = 0; ib < RobotSolidBodyHull.RegionCount; ib++)
                {
                    var capB = capsB[ib];
                    if (!capB.Valid) continue;

                    ClosestPointsBetweenSegments(capA.A, capA.B, capB.A, capB.B, out Vector3 pA, out Vector3 pB);
                    float dist = Vector3.Distance(pA, pB);
                    float pen = (capA.Radius + capB.Radius) - dist;
                    if (pen > maxPen)
                    {
                        maxPen = pen;
                        worstPair = $"{capA.Region}_vs_{capB.Region}";
                    }
                }
            }

            return maxPen;
        }

        private static void AccumulateArmPush(
            in RobotSolidBodyHull.WorldCapsule cap,
            Vector3 push,
            ref Vector3 handL, ref Vector3 elbowL, ref bool hitL,
            ref Vector3 handR, ref Vector3 elbowR, ref bool hitR)
        {
            Vector3 handContrib = cap.IsUpperArm ? push * 0.65f : push;
            Vector3 elbowContrib = cap.IsUpperArm ? push * 1.15f : push * 0.75f;

            if (cap.IsLeftArm)
            {
                handL = AccumulateVector(handL, handContrib);
                elbowL = AccumulateVector(elbowL, elbowContrib);
                hitL = true;
            }
            else if (cap.IsRightArm)
            {
                handR = AccumulateVector(handR, handContrib);
                elbowR = AccumulateVector(elbowR, elbowContrib);
                hitR = true;
            }
        }

        private static void ApplyRingClampedRootShift(FighterController fighter, Vector3 shiftXZ)
        {
            Vector3 p = fighter.transform.position;
            p.x += shiftXZ.x;
            p.z += shiftXZ.z;
            p.y = 0f;

            float maxExt = fighter.RingOuterExtent;
            p.x = Mathf.Clamp(p.x, -maxExt, maxExt);
            p.z = Mathf.Clamp(p.z, -maxExt, maxExt);
            fighter.transform.position = p;

            // Keep steel ring cables responsive if depenetration presses a robot into the perimeter ropes!
            if (Mathf.Abs(p.x) > maxExt - 0.36f || Mathf.Abs(p.z) > maxExt - 0.36f)
            {
                SteelRingCablePhysics.ResolveFighterRingCableCollision(p, shiftXZ * 15f, 0.56f, 2.40f, out _, out _);
            }
        }

        private static Vector3 HorizontalNormalOrFallback(Vector3 n, Vector3 fallback)
        {
            Vector3 h = new Vector3(n.x, 0f, n.z);
            return h.sqrMagnitude > 1e-4f ? h.normalized : fallback;
        }

        private static Vector3 AccumulateVector(Vector3 current, Vector3 addition)
        {
            if (addition.sqrMagnitude < 1e-9f) return current;
            if (current.sqrMagnitude < 1e-9f) return addition;
            Vector3 dir = addition.normalized;
            float addMag = addition.magnitude;
            float along = Vector3.Dot(current, dir);
            if (along < addMag)
            {
                return current + dir * (addMag - along);
            }
            return current;
        }

        /// <summary>
        /// Exact analytic closest points between two 3D line segments [p1,q1] and [p2,q2] (0-GC, Ericson).
        /// </summary>
        public static void ClosestPointsBetweenSegments(
            Vector3 p1, Vector3 q1,
            Vector3 p2, Vector3 q2,
            out Vector3 c1, out Vector3 c2)
        {
            const float eps = 1e-6f;
            Vector3 d1 = q1 - p1;
            Vector3 d2 = q2 - p2;
            Vector3 r = p1 - p2;
            float a = Vector3.Dot(d1, d1);
            float e = Vector3.Dot(d2, d2);
            float f = Vector3.Dot(d2, r);

            float s, t;
            if (a <= eps && e <= eps)
            {
                c1 = p1;
                c2 = p2;
                return;
            }
            if (a <= eps)
            {
                s = 0f;
                t = Mathf.Clamp01(f / e);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= eps)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom > eps ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;

                    float tnom = b * s + f;
                    if (tnom < 0f)
                    {
                        t = 0f;
                        s = Mathf.Clamp01(-c / a);
                    }
                    else if (tnom > e)
                    {
                        t = 1f;
                        s = Mathf.Clamp01((b - c) / a);
                    }
                    else
                    {
                        t = tnom / e;
                    }
                }
            }

            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
        }
    }
}
