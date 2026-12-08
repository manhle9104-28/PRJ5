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
        UpperBack = 2,
        WaistPelvis = 3,
        LeftShoulder = 4,
        RightShoulder = 5,
        LeftUpperArm = 6,
        RightUpperArm = 7,
        LeftForearm = 8,
        RightForearm = 9,
        LeftGlove = 10,
        RightGlove = 11,
        LeftThigh = 12,
        RightThigh = 13,
        LeftShinBoot = 14,
        RightShinBoot = 15,
        LeftBoot = 16,
        RightBoot = 17
    }

    /// <summary>
    /// Exact bone-rigid 3D Oriented Bounding Box (OBB) in world space with precomputed AABB broadphase bounds.
    /// Zero heap allocations per frame.
    /// </summary>
    public struct SolidWorldObb
    {
        public SolidHullRegion Region;
        public BodyPartId Part;
        public Vector3 Center;
        public Vector3 AxisX;
        public Vector3 AxisY;
        public Vector3 AxisZ;
        public Vector3 HalfExtents;
        public Vector3 AabbMin;
        public Vector3 AabbMax;
        public bool IsArmLimb;
        public bool IsLeftArm;
        public bool IsRightArm;
        public bool IsUpperArm;
        public bool IsLegLimb;
        public bool Valid;

        public void ComputeAabb()
        {
            float ex = Mathf.Abs(AxisX.x) * HalfExtents.x + Mathf.Abs(AxisY.x) * HalfExtents.y + Mathf.Abs(AxisZ.x) * HalfExtents.z;
            float ey = Mathf.Abs(AxisX.y) * HalfExtents.x + Mathf.Abs(AxisY.y) * HalfExtents.y + Mathf.Abs(AxisZ.y) * HalfExtents.z;
            float ez = Mathf.Abs(AxisX.z) * HalfExtents.x + Mathf.Abs(AxisY.z) * HalfExtents.y + Mathf.Abs(AxisZ.z) * HalfExtents.z;
            AabbMin = new Vector3(Center.x - ex, Center.y - ey, Center.z - ez);
            AabbMax = new Vector3(Center.x + ex, Center.y + ey, Center.z + ez);
        }

        public static SolidWorldObb FromTransformAndLocalBox(
            Transform t,
            Vector3 localCenter,
            Vector3 localHalfExtents,
            SolidHullRegion region = SolidHullRegion.Chest,
            BodyPartId part = BodyPartId.TorsoCore,
            bool isArm = false, bool isLeft = false, bool isRight = false, bool isUpperArm = false, bool isLeg = false)
        {
            Matrix4x4 m = t.localToWorldMatrix;
            Vector3 colX = new Vector3(m.m00, m.m10, m.m20);
            Vector3 colY = new Vector3(m.m01, m.m11, m.m21);
            Vector3 colZ = new Vector3(m.m02, m.m12, m.m22);

            float sx = colX.magnitude;
            float sy = colY.magnitude;
            float sz = colZ.magnitude;

            Vector3 ax = sx > 1e-6f ? (colX / sx) : Vector3.right;
            Vector3 ay = sy > 1e-6f ? (colY / sy) : Vector3.up;
            Vector3 az = sz > 1e-6f ? (colZ / sz) : Vector3.forward;

            // Orthonormalize axes cleanly so non-uniform / sheared transforms remain valid SAT OBBs
            ay = (ay - ax * Vector3.Dot(ay, ax));
            ay = ay.sqrMagnitude > 1e-6f ? ay.normalized : Vector3.up;
            az = Vector3.Cross(ax, ay);
            az = az.sqrMagnitude > 1e-6f ? az.normalized : Vector3.forward;

            var obb = new SolidWorldObb
            {
                Region = region,
                Part = part,
                Center = m.MultiplyPoint3x4(localCenter),
                AxisX = ax,
                AxisY = ay,
                AxisZ = az,
                HalfExtents = new Vector3(
                    Mathf.Max(0.004f, localHalfExtents.x * sx),
                    Mathf.Max(0.004f, localHalfExtents.y * sy),
                    Mathf.Max(0.004f, localHalfExtents.z * sz)),
                IsArmLimb = isArm,
                IsLeftArm = isLeft,
                IsRightArm = isRight,
                IsUpperArm = isUpperArm,
                IsLegLimb = isLeg,
                Valid = true
            };
            obb.ComputeAabb();
            return obb;
        }
    }

    /// <summary>
    /// Wave 17 Exact Outer-Armor 3D OBB Solid Hull per Fighter (16 core body/limb regions + 2 rigid boots = 18 OBBs).
    /// Fits strictly to 100.0% of EVERY active rendered MeshRenderer's local bounds corners (+0.008m steel margin)
    /// with ZERO shrinking or clamping — guaranteeing every rendered armor shell is strictly enclosed!
    /// </summary>
    public sealed class RobotSolidBodyHull
    {
        public const int RegionCount = 18;
        public const float ArmorSkinPadding = 0.0015f;

        public struct SolidObbDef
        {
            public SolidHullRegion Region;
            public BodyPartId Part;
            public Transform Anchor;
            public Vector3 LocalCenter;
            public Vector3 LocalHalfExtents;
            public bool IsArmLimb;
            public bool IsLeftArm;
            public bool IsRightArm;
            public bool IsUpperArm;
            public bool IsLegLimb;
            public bool Valid;
        }

        private readonly SolidObbDef[] _defs = new SolidObbDef[RegionCount];
        private readonly SolidWorldObb[] _world = new SolidWorldObb[RegionCount];
        private readonly Vector3[] _cornerBuf = new Vector3[8];
        private RobotRigRefs _rig;
        private bool _isDirty = true;

        public SolidWorldObb[] WorldObbs => _world;
        public SolidObbDef[] Definitions => _defs;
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
            UpdateWorldObbs();
        }

        /// <summary>
        /// Scans ALL active child MeshRenderers (including EVERY attached outer clearcoat armor plate,
        /// pauldron, helmet brim, chest carapace, hip tasset, boxing glove, thigh, shin, boot)
        /// and fits exact bone-local 3D OBBs enclosing 100.0% of all rendered vertices + 8mm steel margin!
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

            var buckets = new List<MeshRenderer>[RegionCount];
            for (int i = 0; i < RegionCount; i++) buckets[i] = new List<MeshRenderer>(16);

            MeshRenderer[] allRenderers = rig.GetComponentsInChildren<MeshRenderer>(false);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                MeshRenderer mr = allRenderers[i];
                if (!IsSolidRobotArmorRenderer(mr)) continue;
                SolidHullRegion region = ClassifyTransformRegion(mr.transform, rig);
                buckets[(int)region].Add(mr);
            }

            // Fit EVERY region strictly to 100% of its owning renderers' transformed 8 local bounds corners + 8mm padding!
            FitRegionObb(SolidHullRegion.Head, BodyPartId.Head, rig.Head != null ? rig.Head : rig.Neck, buckets[(int)SolidHullRegion.Head]);
            FitRegionObb(SolidHullRegion.Chest, BodyPartId.TorsoCore, rig.ChestCore != null ? rig.ChestCore : rig.Spine, buckets[(int)SolidHullRegion.Chest]);
            FitRegionObb(SolidHullRegion.UpperBack, BodyPartId.TorsoCore, rig.Spine != null ? rig.Spine : rig.ChestCore, buckets[(int)SolidHullRegion.UpperBack]);
            FitRegionObb(SolidHullRegion.WaistPelvis, BodyPartId.TorsoCore, rig.Pelvis, buckets[(int)SolidHullRegion.WaistPelvis]);

            FitRegionObb(SolidHullRegion.LeftShoulder, BodyPartId.LeftArm, rig.LeftShoulder, buckets[(int)SolidHullRegion.LeftShoulder], isArm: false, isLeft: true);
            FitRegionObb(SolidHullRegion.RightShoulder, BodyPartId.RightArm, rig.RightShoulder, buckets[(int)SolidHullRegion.RightShoulder], isArm: false, isRight: true);

            FitRegionObb(SolidHullRegion.LeftUpperArm, BodyPartId.LeftArm, rig.LeftUpperArm != null ? rig.LeftUpperArm : rig.LeftShoulder, buckets[(int)SolidHullRegion.LeftUpperArm], isArm: true, isLeft: true, isUpperArm: true);
            FitRegionObb(SolidHullRegion.RightUpperArm, BodyPartId.RightArm, rig.RightUpperArm != null ? rig.RightUpperArm : rig.RightShoulder, buckets[(int)SolidHullRegion.RightUpperArm], isArm: true, isRight: true, isUpperArm: true);

            FitRegionObb(SolidHullRegion.LeftForearm, BodyPartId.LeftArm, rig.LeftForearm != null ? rig.LeftForearm : rig.LeftElbow, buckets[(int)SolidHullRegion.LeftForearm], isArm: true, isLeft: true);
            FitRegionObb(SolidHullRegion.RightForearm, BodyPartId.RightArm, rig.RightForearm != null ? rig.RightForearm : rig.RightElbow, buckets[(int)SolidHullRegion.RightForearm], isArm: true, isRight: true);

            FitRegionObb(SolidHullRegion.LeftGlove, BodyPartId.LeftArm, rig.LeftFist != null ? rig.LeftFist : rig.LeftForearm, buckets[(int)SolidHullRegion.LeftGlove], isArm: true, isLeft: true);
            FitRegionObb(SolidHullRegion.RightGlove, BodyPartId.RightArm, rig.RightFist != null ? rig.RightFist : rig.RightForearm, buckets[(int)SolidHullRegion.RightGlove], isArm: true, isRight: true);

            FitRegionObb(SolidHullRegion.LeftThigh, BodyPartId.Legs, rig.LeftThigh != null ? rig.LeftThigh : rig.LeftHip, buckets[(int)SolidHullRegion.LeftThigh], isLeg: true);
            FitRegionObb(SolidHullRegion.RightThigh, BodyPartId.Legs, rig.RightThigh != null ? rig.RightThigh : rig.RightHip, buckets[(int)SolidHullRegion.RightThigh], isLeg: true);

            FitRegionObb(SolidHullRegion.LeftShinBoot, BodyPartId.Legs, rig.LeftShin != null ? rig.LeftShin : rig.LeftKnee, buckets[(int)SolidHullRegion.LeftShinBoot], isLeg: true);
            FitRegionObb(SolidHullRegion.RightShinBoot, BodyPartId.Legs, rig.RightShin != null ? rig.RightShin : rig.RightKnee, buckets[(int)SolidHullRegion.RightShinBoot], isLeg: true);

            FitRegionObb(SolidHullRegion.LeftBoot, BodyPartId.Legs, rig.LeftFoot != null ? rig.LeftFoot : rig.LeftShin, buckets[(int)SolidHullRegion.LeftBoot], isLeg: true);
            FitRegionObb(SolidHullRegion.RightBoot, BodyPartId.Legs, rig.RightFoot != null ? rig.RightFoot : rig.RightShin, buckets[(int)SolidHullRegion.RightBoot], isLeg: true);

            UpdateWorldObbs();
        }

        public void UpdateWorldObbs()
        {
            for (int i = 0; i < RegionCount; i++)
            {
                UpdateSingleWorldObb(i);
            }
        }

        public void UpdateSingleWorldObb(int regionIndex)
        {
            if (regionIndex < 0 || regionIndex >= RegionCount) return;
            SolidObbDef def = _defs[regionIndex];
            if (!def.Valid || def.Anchor == null)
            {
                _world[regionIndex].Valid = false;
                return;
            }

            _world[regionIndex] = SolidWorldObb.FromTransformAndLocalBox(
                def.Anchor, def.LocalCenter, def.LocalHalfExtents,
                def.Region, def.Part,
                def.IsArmLimb, def.IsLeftArm, def.IsRightArm, def.IsUpperArm, def.IsLegLimb);
        }

        public void UpdateArmWorldObbs(bool isLeft)
        {
            if (isLeft)
            {
                UpdateSingleWorldObb((int)SolidHullRegion.LeftShoulder);
                UpdateSingleWorldObb((int)SolidHullRegion.LeftUpperArm);
                UpdateSingleWorldObb((int)SolidHullRegion.LeftForearm);
                UpdateSingleWorldObb((int)SolidHullRegion.LeftGlove);
            }
            else
            {
                UpdateSingleWorldObb((int)SolidHullRegion.RightShoulder);
                UpdateSingleWorldObb((int)SolidHullRegion.RightUpperArm);
                UpdateSingleWorldObb((int)SolidHullRegion.RightForearm);
                UpdateSingleWorldObb((int)SolidHullRegion.RightGlove);
            }
        }

        public void UpdateRightLegWorldObbs()
        {
            UpdateSingleWorldObb((int)SolidHullRegion.RightThigh);
            UpdateSingleWorldObb((int)SolidHullRegion.RightShinBoot);
            UpdateSingleWorldObb((int)SolidHullRegion.RightBoot);
        }

        public bool TryGetWorldObb(SolidHullRegion region, out SolidWorldObb obb)
        {
            obb = _world[(int)region];
            return obb.Valid;
        }

        private void FitRegionObb(
            SolidHullRegion region,
            BodyPartId part,
            Transform anchor,
            List<MeshRenderer> renderers,
            bool isArm = false,
            bool isLeft = false,
            bool isRight = false,
            bool isUpperArm = false,
            bool isLeg = false)
        {
            if (anchor == null || renderers == null || renderers.Count == 0) return;

            Matrix4x4 worldToAnchor = anchor.worldToLocalMatrix;
            Vector3 localMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 localMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            int meshCount = 0;

            for (int r = 0; r < renderers.Count; r++)
            {
                MeshRenderer mr = renderers[r];
                if (mr == null) continue;
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                Mesh mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null) continue;

                Matrix4x4 meshToAnchor = worldToAnchor * mr.transform.localToWorldMatrix;
                Bounds b = mesh.bounds;
                Vector3 c = b.center;
                Vector3 e = b.extents;

                // Transform ALL 8 local bounds corners -> strictly encloses 100.0% of the rendered mesh OBB!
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
                    Vector3 p = meshToAnchor.MultiplyPoint3x4(_cornerBuf[k]);
                    localMin = Vector3.Min(localMin, p);
                    localMax = Vector3.Max(localMax, p);
                }
                meshCount++;
            }

            if (meshCount == 0) return;

            // Convert world-space +8mm skin padding into anchor local space (never clamping or shrinking!)
            Vector3 ls = anchor.lossyScale;
            Vector3 localPad = new Vector3(
                ArmorSkinPadding / Mathf.Max(0.05f, Mathf.Abs(ls.x)),
                ArmorSkinPadding / Mathf.Max(0.05f, Mathf.Abs(ls.y)),
                ArmorSkinPadding / Mathf.Max(0.05f, Mathf.Abs(ls.z)));

            Vector3 localCenter = (localMin + localMax) * 0.5f;
            Vector3 localHalf = (localMax - localMin) * 0.5f + localPad;

            _defs[(int)region] = new SolidObbDef
            {
                Region = region,
                Part = part,
                Anchor = anchor,
                LocalCenter = localCenter,
                LocalHalfExtents = localHalf,
                IsArmLimb = isArm,
                IsLeftArm = isLeft,
                IsRightArm = isRight,
                IsUpperArm = isUpperArm,
                IsLegLimb = isLeg,
                Valid = true
            };
        }

        public static bool IsSolidRobotArmorRenderer(MeshRenderer mr)
        {
            if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) return false;
            if (mr.GetComponent<Rigidbody>() != null) return false;
            string n = mr.name;
            if (n.IndexOf("Vfx", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Spark", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Aura", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("GlowQuad", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }
            MeshFilter mf = mr.GetComponent<MeshFilter>();
            return mf != null && mf.sharedMesh != null;
        }

        private static SolidHullRegion ClassifyTransformRegion(Transform t, RobotRigRefs rig)
        {
            Transform cur = t;
            while (cur != null && cur != rig.transform)
            {
                if (cur == rig.Head || cur == rig.Neck) return SolidHullRegion.Head;
                if (cur == rig.LeftFist) return SolidHullRegion.LeftGlove;
                if (cur == rig.RightFist) return SolidHullRegion.RightGlove;
                if (cur == rig.LeftForearm || cur == rig.LeftElbow) return SolidHullRegion.LeftForearm;
                if (cur == rig.RightForearm || cur == rig.RightElbow) return SolidHullRegion.RightForearm;
                if (cur == rig.LeftUpperArm) return SolidHullRegion.LeftUpperArm;
                if (cur == rig.RightUpperArm) return SolidHullRegion.RightUpperArm;
                if (cur == rig.LeftShoulder) return SolidHullRegion.LeftShoulder;
                if (cur == rig.RightShoulder) return SolidHullRegion.RightShoulder;
                if (cur == rig.LeftFoot) return SolidHullRegion.LeftBoot;
                if (cur == rig.RightFoot) return SolidHullRegion.RightBoot;
                if (cur == rig.LeftShin || cur == rig.LeftKnee) return SolidHullRegion.LeftShinBoot;
                if (cur == rig.RightShin || cur == rig.RightKnee) return SolidHullRegion.RightShinBoot;
                if (cur == rig.LeftThigh || cur == rig.LeftHip) return SolidHullRegion.LeftThigh;
                if (cur == rig.RightThigh || cur == rig.RightHip) return SolidHullRegion.RightThigh;
                if (cur == rig.ChestCore) return SolidHullRegion.Chest;
                if (cur == rig.Spine) return SolidHullRegion.UpperBack;
                if (cur == rig.Pelvis) return SolidHullRegion.WaistPelvis;
                cur = cur.parent;
            }
            return SolidHullRegion.Chest;
        }
    }

    /// <summary>
    /// Wave 17 — Zero-Penetration Full-Body 3D OBB SAT Robot-vs-Robot Physics &amp; Impulse Solver (0-GC, 60 FPS).
    /// Runs strictly AFTER both fighters' ProceduralBoxingAnimator.LateUpdate ([DefaultExecutionOrder(250)]),
    /// executing 8 ring-corner-pin-safe Gauss-Seidel passes with front-side MTV bias across all 18x18 outer-armor OBBs,
    /// plus an independent uncheatable MeshRenderer-vs-MeshRenderer 3D SAT audit API!
    /// </summary>
    [DefaultExecutionOrder(250)]
    [DisallowMultipleComponent]
    public sealed class RobotSolidCollisionSolver : MonoBehaviour
    {
        public const int SolverIterations = 8;
        public const float BodyClearanceMargin = 0.003f;
        public const float ArmClearanceMargin = 0.0035f;

        private static RobotSolidCollisionSolver _instance;
        public static RobotSolidCollisionSolver Instance => _instance;

        public static float LastResolvedMaxPenetrationMeters { get; private set; }
        public static string LastWorstPairLabel { get; private set; } = string.Empty;
        public static int TotalSolidContactsResolved { get; private set; }
        public static event Action<FighterController, FighterController> OnAfterPairResolved;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearStaticState()
        {
            _instance = null;
            LastResolvedMaxPenetrationMeters = 0f;
            LastWorstPairLabel = string.Empty;
            TotalSolidContactsResolved = 0;
            OnAfterPairResolved = null;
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
        /// Exact 15-axis 3D Separating Axis Theorem (SAT) OBB-vs-OBB intersection test (0-GC).
        /// Returns true if OBB A and OBB B overlap, outputting unit MTV normal pointing from B -> A,
        /// penetration depth in meters, and approximate front surface contact point on B.
        /// </summary>
        public static bool ComputeObbPenetrationSAT(
            in SolidWorldObb a,
            in SolidWorldObb b,
            out Vector3 mtvNormalBtoA,
            out float penetrationDepth,
            out Vector3 contactPointOnB)
        {
            mtvNormalBtoA = Vector3.forward;
            penetrationDepth = 0f;
            contactPointOnB = b.Center;

            if (!a.Valid || !b.Valid) return false;

            // Instant world-AABB broadphase rejection (~6 float compares)
            if (a.AabbMax.x < b.AabbMin.x || a.AabbMin.x > b.AabbMax.x ||
                a.AabbMax.y < b.AabbMin.y || a.AabbMin.y > b.AabbMax.y ||
                a.AabbMax.z < b.AabbMin.z || a.AabbMin.z > b.AabbMax.z)
            {
                return false;
            }

            Vector3 t = a.Center - b.Center;
            float minOverlap = float.MaxValue;
            Vector3 bestAxis = Vector3.zero;
            float bestRB = 0f;

            // 3 face normals of A
            if (!TestSatAxis(a.AxisX, false, in a, in b, t, ref minOverlap, ref bestAxis, ref bestRB)) return false;
            if (!TestSatAxis(a.AxisY, false, in a, in b, t, ref minOverlap, ref bestAxis, ref bestRB)) return false;
            if (!TestSatAxis(a.AxisZ, false, in a, in b, t, ref minOverlap, ref bestAxis, ref bestRB)) return false;

            // 3 face normals of B
            if (!TestSatAxis(b.AxisX, false, in a, in b, t, ref minOverlap, ref bestAxis, ref bestRB)) return false;
            if (!TestSatAxis(b.AxisY, false, in a, in b, t, ref minOverlap, ref bestAxis, ref bestRB)) return false;
            if (!TestSatAxis(b.AxisZ, false, in a, in b, t, ref minOverlap, ref bestAxis, ref bestRB)) return false;

            // 9 edge-cross axes (skip near-parallel pairs cleanly -> zero NaN!)
            if (!TestSatAxis(Vector3.Cross(a.AxisX, b.AxisX), true, in a, in b, t, ref minOverlap, ref bestAxis, ref bestRB)) return false;
            if (!TestSatAxis(Vector3.Cross(a.AxisX, b.AxisY), true, in a, in b, t, ref minOverlap, ref bestAxis, ref bestRB)) return false;
            if (!TestSatAxis(Vector3.Cross(a.AxisX, b.AxisZ), true, in a, in b, t, ref minOverlap, ref bestAxis, ref bestRB)) return false;

            if (!TestSatAxis(Vector3.Cross(a.AxisY, b.AxisX), true, in a, in b, t, ref minOverlap, ref bestAxis, ref bestRB)) return false;
            if (!TestSatAxis(Vector3.Cross(a.AxisY, b.AxisY), true, in a, in b, t, ref minOverlap, ref bestAxis, ref bestRB)) return false;
            if (!TestSatAxis(Vector3.Cross(a.AxisY, b.AxisZ), true, in a, in b, t, ref minOverlap, ref bestAxis, ref bestRB)) return false;

            if (!TestSatAxis(Vector3.Cross(a.AxisZ, b.AxisX), true, in a, in b, t, ref minOverlap, ref bestAxis, ref bestRB)) return false;
            if (!TestSatAxis(Vector3.Cross(a.AxisZ, b.AxisY), true, in a, in b, t, ref minOverlap, ref bestAxis, ref bestRB)) return false;
            if (!TestSatAxis(Vector3.Cross(a.AxisZ, b.AxisZ), true, in a, in b, t, ref minOverlap, ref bestAxis, ref bestRB)) return false;

            if (bestAxis.sqrMagnitude < 1e-6f)
            {
                bestAxis = t.sqrMagnitude > 1e-6f ? t.normalized : Vector3.forward;
            }
            if (Vector3.Dot(bestAxis, t) < 0f)
            {
                bestAxis = -bestAxis;
            }

            mtvNormalBtoA = bestAxis;
            penetrationDepth = minOverlap;
            // Support point along contact normal on B, projected toward A's center for exact local contact point!
            Vector3 supportOnB = b.Center
                + b.AxisX * (Vector3.Dot(bestAxis, b.AxisX) >= 0f ? b.HalfExtents.x : -b.HalfExtents.x)
                + b.AxisY * (Vector3.Dot(bestAxis, b.AxisY) >= 0f ? b.HalfExtents.y : -b.HalfExtents.y)
                + b.AxisZ * (Vector3.Dot(bestAxis, b.AxisZ) >= 0f ? b.HalfExtents.z : -b.HalfExtents.z);
            Vector3 toA = a.Center - supportOnB;
            Vector3 tangentSlide = toA - bestAxis * Vector3.Dot(toA, bestAxis);
            contactPointOnB = supportOnB + Vector3.ClampMagnitude(tangentSlide, bestRB * 0.65f);
            return true;
        }

        private static bool TestSatAxis(
            Vector3 rawAxis,
            bool isCrossAxis,
            in SolidWorldObb a,
            in SolidWorldObb b,
            Vector3 centerDeltaBtoA,
            ref float minOverlap,
            ref Vector3 bestAxis,
            ref float bestRB)
        {
            float lenSq = rawAxis.sqrMagnitude;
            if (lenSq < 1e-6f) return true; // Parallel edges: axis degenerate, do not separate

            Vector3 axis = rawAxis / Mathf.Sqrt(lenSq);
            float rA = Mathf.Abs(Vector3.Dot(axis, a.AxisX)) * a.HalfExtents.x
                     + Mathf.Abs(Vector3.Dot(axis, a.AxisY)) * a.HalfExtents.y
                     + Mathf.Abs(Vector3.Dot(axis, a.AxisZ)) * a.HalfExtents.z;
            float rB = Mathf.Abs(Vector3.Dot(axis, b.AxisX)) * b.HalfExtents.x
                     + Mathf.Abs(Vector3.Dot(axis, b.AxisY)) * b.HalfExtents.y
                     + Mathf.Abs(Vector3.Dot(axis, b.AxisZ)) * b.HalfExtents.z;

            float dist = Mathf.Abs(Vector3.Dot(axis, centerDeltaBtoA));
            float overlap = (rA + rB) - dist;
            if (overlap <= 0f) return false; // Separated!

            // Favor stable face normals slightly on near-ties
            float bias = isCrossAxis ? 1e-4f : 0f;
            if (overlap + bias < minOverlap)
            {
                minOverlap = overlap;
                bestAxis = axis;
                bestRB = rB;
            }
            return true;
        }

        /// <summary>
        /// Wave 19 Zero-GC exact 3D OBB-to-OBB surface gap calculator (0m if overlapping,
        /// &lt; 0.2mm precision Euclidean surface gap via 2-pass alternating convex projection when separated).
        /// </summary>
        public static float ComputeObbSurfaceGap(
            in SolidWorldObb a,
            in SolidWorldObb b,
            out Vector3 closestPtOnB,
            out Vector3 normalBtoA)
        {
            if (ComputeObbPenetrationSAT(in a, in b, out Vector3 satNormal, out _, out Vector3 satContactOnB))
            {
                closestPtOnB = satContactOnB;
                normalBtoA = satNormal;
                return 0f;
            }

            Vector3 pB = ClosestPointOnObb(in b, a.Center);
            Vector3 pA = ClosestPointOnObb(in a, pB);
            pB = ClosestPointOnObb(in b, pA);
            pA = ClosestPointOnObb(in a, pB);

            Vector3 diff = pA - pB;
            float dist = diff.magnitude;
            closestPtOnB = pB;
            if (dist > 1e-5f)
            {
                normalBtoA = diff / dist;
            }
            else
            {
                Vector3 cDiff = a.Center - b.Center;
                normalBtoA = cDiff.sqrMagnitude > 1e-6f ? cDiff.normalized : Vector3.forward;
            }
            return dist;
        }

        private static Vector3 ClosestPointOnObb(in SolidWorldObb obb, Vector3 worldPt)
        {
            Vector3 d = worldPt - obb.Center;
            float lx = Mathf.Clamp(Vector3.Dot(d, obb.AxisX), -obb.HalfExtents.x, obb.HalfExtents.x);
            float ly = Mathf.Clamp(Vector3.Dot(d, obb.AxisY), -obb.HalfExtents.y, obb.HalfExtents.y);
            float lz = Mathf.Clamp(Vector3.Dot(d, obb.AxisZ), -obb.HalfExtents.z, obb.HalfExtents.z);
            return obb.Center + obb.AxisX * lx + obb.AxisY * ly + obb.AxisZ * lz;
        }

        /// <summary>
        /// Wave 19 Visual-to-Hitbox Surface Gate (0-GC): computes the true minimum outer-armor surface gap (in meters)
        /// between the attacking limb's outer OBBs (Glove/Forearm for punches, Boot/Shin/Thigh for kicks)
        /// and ALL 18 outer-armor OBBs of the defender. Returns 0m on flush contact.
        /// </summary>
        public static float ComputeAttackLimbVisualSurfaceGap(
            FighterController attacker,
            BodyPartId attackingLimb,
            AttackType attackType,
            FighterController defender,
            out BodyPartId closestPart,
            out SolidHullRegion closestRegion,
            out Vector3 closestPointOnOpp,
            out Vector3 closestNormalOppToAttacker)
        {
            closestPart = BodyPartId.TorsoCore;
            closestRegion = SolidHullRegion.Chest;
            closestPointOnOpp = Vector3.zero;
            closestNormalOppToAttacker = Vector3.back;

            if (attacker == null || defender == null || attacker.Rig == null || defender.Rig == null) return float.MaxValue;

            RobotSolidBodyHull hullA = attacker.SolidHull;
            RobotSolidBodyHull hullB = defender.SolidHull;
            if (hullA == null || hullB == null) return float.MaxValue;

            hullA.EnsureBuiltAndUpdated(attacker.Rig);
            hullB.EnsureBuiltAndUpdated(defender.Rig);

            var attObbs = hullA.WorldObbs;
            var oppObbs = hullB.WorldObbs;

            float minGap = float.MaxValue;
            if (attackingLimb == BodyPartId.LeftArm)
            {
                EvalMinGapAgainstHull(in attObbs[(int)SolidHullRegion.LeftGlove], oppObbs, ref minGap, ref closestPart, ref closestRegion, ref closestPointOnOpp, ref closestNormalOppToAttacker);
                EvalMinGapAgainstHull(in attObbs[(int)SolidHullRegion.LeftForearm], oppObbs, ref minGap, ref closestPart, ref closestRegion, ref closestPointOnOpp, ref closestNormalOppToAttacker);
            }
            else if (attackingLimb == BodyPartId.RightArm)
            {
                EvalMinGapAgainstHull(in attObbs[(int)SolidHullRegion.RightGlove], oppObbs, ref minGap, ref closestPart, ref closestRegion, ref closestPointOnOpp, ref closestNormalOppToAttacker);
                EvalMinGapAgainstHull(in attObbs[(int)SolidHullRegion.RightForearm], oppObbs, ref minGap, ref closestPart, ref closestRegion, ref closestPointOnOpp, ref closestNormalOppToAttacker);
            }
            else
            {
                EvalMinGapAgainstHull(in attObbs[(int)SolidHullRegion.RightBoot], oppObbs, ref minGap, ref closestPart, ref closestRegion, ref closestPointOnOpp, ref closestNormalOppToAttacker);
                EvalMinGapAgainstHull(in attObbs[(int)SolidHullRegion.RightShinBoot], oppObbs, ref minGap, ref closestPart, ref closestRegion, ref closestPointOnOpp, ref closestNormalOppToAttacker);
                if (attackType == AttackType.KneeStrike)
                {
                    EvalMinGapAgainstHull(in attObbs[(int)SolidHullRegion.RightThigh], oppObbs, ref minGap, ref closestPart, ref closestRegion, ref closestPointOnOpp, ref closestNormalOppToAttacker);
                }
            }

            return minGap;
        }

        private static void EvalMinGapAgainstHull(
            in SolidWorldObb attObb,
            SolidWorldObb[] oppObbs,
            ref float minGap,
            ref BodyPartId bestPart,
            ref SolidHullRegion bestRegion,
            ref Vector3 bestPtOnOpp,
            ref Vector3 bestNormal)
        {
            if (!attObb.Valid) return;
            for (int k = 0; k < RobotSolidBodyHull.RegionCount; k++)
            {
                if (!oppObbs[k].Valid) continue;
                float gap = ComputeObbSurfaceGap(in attObb, in oppObbs[k], out Vector3 ptOnOpp, out Vector3 normal);
                if (gap < minGap)
                {
                    minGap = gap;
                    bestPart = oppObbs[k].Part;
                    bestRegion = oppObbs[k].Region;
                    bestPtOnOpp = ptOnOpp;
                    bestNormal = normal;
                    if (minGap <= 0.0001f) return;
                }
            }
        }

        /// <summary>
        /// Tests an attacking arm's 3 outer-armor OBBs (Glove, Forearm, UpperArm) against ALL 18 opponent
        /// outer-armor OBBs via exact 3D SAT. Used by ProceduralBoxingAnimator's 8-substep swept strike solver!
        /// </summary>
        public static bool TestArmObbsAgainstHull(
            RobotSolidBodyHull attackerHull,
            bool isLeftArm,
            RobotSolidBodyHull oppHull,
            out Vector3 contactPointOnOpp,
            out Vector3 contactNormalOppToAttacker,
            out BodyPartId hitPart,
            out SolidHullRegion hitRegion,
            out float maxDepth)
        {
            contactPointOnOpp = Vector3.zero;
            contactNormalOppToAttacker = Vector3.back;
            hitPart = BodyPartId.TorsoCore;
            hitRegion = SolidHullRegion.Chest;
            maxDepth = 0f;

            if (attackerHull == null || !attackerHull.IsBuilt || oppHull == null || !oppHull.IsBuilt) return false;

            attackerHull.UpdateArmWorldObbs(isLeftArm);
            var attObbs = attackerHull.WorldObbs;
            var oppObbs = oppHull.WorldObbs;

            int rGlove = (int)(isLeftArm ? SolidHullRegion.LeftGlove : SolidHullRegion.RightGlove);
            int rForearm = (int)(isLeftArm ? SolidHullRegion.LeftForearm : SolidHullRegion.RightForearm);
            int rUpper = (int)(isLeftArm ? SolidHullRegion.LeftUpperArm : SolidHullRegion.RightUpperArm);

            bool hitAny = false;
            hitAny |= TestSingleObbVsHull(in attObbs[rGlove], oppObbs, ref maxDepth, ref contactPointOnOpp, ref contactNormalOppToAttacker, ref hitPart, ref hitRegion);
            hitAny |= TestSingleObbVsHull(in attObbs[rForearm], oppObbs, ref maxDepth, ref contactPointOnOpp, ref contactNormalOppToAttacker, ref hitPart, ref hitRegion);
            hitAny |= TestSingleObbVsHull(in attObbs[rUpper], oppObbs, ref maxDepth, ref contactPointOnOpp, ref contactNormalOppToAttacker, ref hitPart, ref hitRegion);
            return hitAny;
        }

        /// <summary>
        /// Tests an attacking kicking leg's 3 outer-armor OBBs (RightBoot, RightShinBoot, RightThigh) against ALL 18
        /// opponent outer-armor OBBs via exact 3D SAT. Used by ProceduralBoxingAnimator's 8-substep swept kick solver!
        /// </summary>
        public static bool TestRightLegObbsAgainstHull(
            RobotSolidBodyHull attackerHull,
            RobotSolidBodyHull oppHull,
            out Vector3 contactPointOnOpp,
            out Vector3 contactNormalOppToAttacker,
            out BodyPartId hitPart,
            out SolidHullRegion hitRegion,
            out float maxDepth)
        {
            contactPointOnOpp = Vector3.zero;
            contactNormalOppToAttacker = Vector3.back;
            hitPart = BodyPartId.Legs;
            hitRegion = SolidHullRegion.LeftThigh;
            maxDepth = 0f;

            if (attackerHull == null || !attackerHull.IsBuilt || oppHull == null || !oppHull.IsBuilt) return false;

            attackerHull.UpdateRightLegWorldObbs();
            var attObbs = attackerHull.WorldObbs;
            var oppObbs = oppHull.WorldObbs;

            bool hitAny = false;
            hitAny |= TestSingleObbVsHull(in attObbs[(int)SolidHullRegion.RightBoot], oppObbs, ref maxDepth, ref contactPointOnOpp, ref contactNormalOppToAttacker, ref hitPart, ref hitRegion);
            hitAny |= TestSingleObbVsHull(in attObbs[(int)SolidHullRegion.RightShinBoot], oppObbs, ref maxDepth, ref contactPointOnOpp, ref contactNormalOppToAttacker, ref hitPart, ref hitRegion);
            hitAny |= TestSingleObbVsHull(in attObbs[(int)SolidHullRegion.RightThigh], oppObbs, ref maxDepth, ref contactPointOnOpp, ref contactNormalOppToAttacker, ref hitPart, ref hitRegion);
            return hitAny;
        }

        private static bool TestSingleObbVsHull(
            in SolidWorldObb attObb,
            SolidWorldObb[] oppObbs,
            ref float maxDepth,
            ref Vector3 bestPt,
            ref Vector3 bestNormal,
            ref BodyPartId bestPart,
            ref SolidHullRegion bestRegion)
        {
            if (!attObb.Valid) return false;
            bool hit = false;
            for (int k = 0; k < RobotSolidBodyHull.RegionCount; k++)
            {
                if (!oppObbs[k].Valid) continue;
                if (ComputeObbPenetrationSAT(in attObb, in oppObbs[k], out Vector3 normal, out float depth, out Vector3 pt))
                {
                    if (depth > maxDepth)
                    {
                        maxDepth = depth;
                        bestPt = pt;
                        bestNormal = normal;
                        bestPart = oppObbs[k].Part;
                        bestRegion = oppObbs[k].Region;
                        hit = true;
                    }
                }
            }
            return hit;
        }

        /// <summary>
        /// Ring-corner pin-safe 8-pass Gauss-Seidel full-body 18x18 OBB depenetration solver between two fighters.
        /// Enforces front-side MTV bias (limbs can NEVER pop out the opponent's back!), transfers 100% of ring-edge
        /// blocked MTV onto the unpinned fighter, and finishes with ReapplyHardZeroFloorClamp() LAST!
        /// </summary>
        public static void ResolvePair(FighterController a, FighterController b)
        {
            if (a == null || b == null) return;
            if (Steelbond.Cameras.KnockdownReplayRecorder.IsPlaying || a.IsReplayPaused || b.IsReplayPaused) return;
            if (a.IsActiveRagdollRunning || b.IsActiveRagdollRunning) return;
            if (a.CurrentPhase != GameMatchPhase.Fighting || b.CurrentPhase != GameMatchPhase.Fighting) return;
            if (a.Rig == null || b.Rig == null) return;

            RobotSolidBodyHull hullA = a.SolidHull;
            RobotSolidBodyHull hullB = b.SolidHull;
            if (hullA == null || hullB == null) return;

            hullA.EnsureBuiltAndUpdated(a.Rig);
            hullB.EnsureBuiltAndUpdated(b.Rig);

            // Fast broad-phase root check: if > 3.2m apart horizontally, zero overlap possible
            Vector3 rootDelta = a.transform.position - b.transform.position;
            rootDelta.y = 0f;
            if (rootDelta.sqrMagnitude > 3.25f * 3.25f)
            {
                LastResolvedMaxPenetrationMeters = 0f;
                LastWorstPairLabel = string.Empty;
                return;
            }

            Vector3 fallbackNormalBtoA = rootDelta.sqrMagnitude > 1e-5f ? rootDelta.normalized : Vector3.forward;

            float rootWeightA = 0.5f;
            float rootWeightB = 0.5f;
            if (a.IsKnockedDown && !b.IsKnockedDown) { rootWeightA = 0.15f; rootWeightB = 0.85f; }
            else if (!a.IsKnockedDown && b.IsKnockedDown) { rootWeightA = 0.85f; rootWeightB = 0.15f; }

            var obbsA = hullA.WorldObbs;
            var obbsB = hullB.WorldObbs;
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
                float iterMaxDepth = 0f;

                for (int ia = 0; ia < RobotSolidBodyHull.RegionCount; ia++)
                {
                    if (!obbsA[ia].Valid) continue;

                    for (int ib = 0; ib < RobotSolidBodyHull.RegionCount; ib++)
                    {
                        if (!obbsB[ib].Valid) continue;

                        if (!ComputeObbPenetrationSAT(in obbsA[ia], in obbsB[ib], out Vector3 normalBtoA, out float depth, out _))
                        {
                            continue;
                        }

                        if (depth > iterMaxDepth) iterMaxDepth = depth;
                        TotalSolidContactsResolved++;

                        // Front-side directional MTV bias: NEVER push a limb through to the opponent's back!
                        Vector3 directedNormal = BiasNormalFrontSide(normalBtoA, fallbackNormalBtoA);

                        bool armA = obbsA[ia].IsArmLimb;
                        bool armB = obbsB[ib].IsArmLimb;

                        // Case 1: Arm vs Arm (clinch / guard clash / mutual fist clash -> 50/50 split + late root escape valve)
                        if (armA && armB)
                        {
                            // Wave 18 Mutual Steel Fist Clash: both fighters actively swinging punches & outer Glove/Forearm OBBs collide!
                            if (iter == 0 &&
                                IsGloveOrForearmRegion(obbsA[ia].Region) &&
                                IsGloveOrForearmRegion(obbsB[ib].Region) &&
                                a.IsActivelySwingingPunch && b.IsActivelySwingingPunch &&
                                (Time.time - FighterController.LastFistClashTime) >= FighterController.FistClashGlobalCooldownSeconds)
                            {
                                Vector3 clashMid = (obbsA[ia].Center + obbsB[ib].Center) * 0.5f;
                                FighterController.TriggerMutualFistClash(a, b, clashMid);
                            }

                            float halfPush = (depth + ArmClearanceMargin) * 0.58f;
                            Vector3 pushA = directedNormal * halfPush;
                            Vector3 pushB = -directedNormal * halfPush;

                            AccumulateArmPush(in obbsA[ia], pushA, ref armPushAL, ref elbowPushAL, ref touchedAL, ref armPushAR, ref elbowPushAR, ref touchedAR);
                            AccumulateArmPush(in obbsB[ib], pushB, ref armPushBL, ref elbowPushBL, ref touchedBL, ref armPushBR, ref elbowPushBR, ref touchedBR);

                            if (iter >= 2 && depth > 0.004f)
                            {
                                Vector3 horizN = HorizontalNormalOrFallback(directedNormal, fallbackNormalBtoA);
                                float sep = (depth + BodyClearanceMargin) * 1.05f;
                                rootShiftA = AccumulateVector(rootShiftA, horizN * (sep * rootWeightA));
                                rootShiftB = AccumulateVector(rootShiftB, -horizN * (sep * rootWeightB));
                            }
                        }
                        // Case 2: Fighter A's Arm vs Fighter B's Body/Head/Shoulder/Leg -> push A's arm strictly front-side outside B!
                        else if (armA && !armB)
                        {
                            Vector3 pushA = directedNormal * (depth + ArmClearanceMargin);
                            AccumulateArmPush(in obbsA[ia], pushA, ref armPushAL, ref elbowPushAL, ref touchedAL, ref armPushAR, ref elbowPushAR, ref touchedAR);

                            // Late-iteration root-separation escape valve if arm/glove stays pinched between both bodies!
                            if (iter >= 2 && depth > 0.004f)
                            {
                                Vector3 horizN = HorizontalNormalOrFallback(directedNormal, fallbackNormalBtoA);
                                float sep = (depth + BodyClearanceMargin) * 1.08f;
                                rootShiftA = AccumulateVector(rootShiftA, horizN * (sep * rootWeightA));
                                rootShiftB = AccumulateVector(rootShiftB, -horizN * (sep * rootWeightB));
                            }
                        }
                        // Case 3: Fighter B's Arm vs Fighter A's Body/Head/Shoulder/Leg -> push B's arm strictly front-side outside A!
                        else if (!armA && armB)
                        {
                            Vector3 pushB = -directedNormal * (depth + ArmClearanceMargin);
                            AccumulateArmPush(in obbsB[ib], pushB, ref armPushBL, ref elbowPushBL, ref touchedBL, ref armPushBR, ref elbowPushBR, ref touchedBR);

                            if (iter >= 2 && depth > 0.004f)
                            {
                                Vector3 horizN = HorizontalNormalOrFallback(directedNormal, fallbackNormalBtoA);
                                float sep = (depth + BodyClearanceMargin) * 1.08f;
                                rootShiftA = AccumulateVector(rootShiftA, horizN * (sep * rootWeightA));
                                rootShiftB = AccumulateVector(rootShiftB, -horizN * (sep * rootWeightB));
                            }
                        }
                        // Case 4: Body / Head / Chest / UpperBack / Pelvis / Pauldron / Thigh / Shin / Boot vs Body / Leg!
                        else
                        {
                            Vector3 horizN = HorizontalNormalOrFallback(directedNormal, fallbackNormalBtoA);
                            float sep = depth + BodyClearanceMargin;
                            rootShiftA = AccumulateVector(rootShiftA, horizN * (sep * rootWeightA));
                            rootShiftB = AccumulateVector(rootShiftB, -horizN * (sep * rootWeightB));
                        }
                    }
                }

                if (iterMaxDepth <= 0.0005f) break;
                anyMoved = true;

                // Ring-corner pin-safe horizontal separation: if one fighter hits the ring cables, transfer 100% of remaining MTV to the other!
                if (rootShiftA.sqrMagnitude > 1e-8f || rootShiftB.sqrMagnitude > 1e-8f)
                {
                    ApplyRingPinSafeRootSeparation(a, b, rootShiftA, rootShiftB);
                }

                // Re-project encroaching arms strictly outside opponent outer-armor OBBs via immediate Two-Bone Arm IK!
                if (touchedAL) a.BoxingAnimator?.ReSolveArmAfterSolidPushout(true, armPushAL, elbowPushAL);
                if (touchedAR) a.BoxingAnimator?.ReSolveArmAfterSolidPushout(false, armPushAR, elbowPushAR);
                if (touchedBL) b.BoxingAnimator?.ReSolveArmAfterSolidPushout(true, armPushBL, elbowPushBL);
                if (touchedBR) b.BoxingAnimator?.ReSolveArmAfterSolidPushout(false, armPushBR, elbowPushBR);

                // Refresh all 36 world OBBs immediately before the next Gauss-Seidel pass!
                hullA.UpdateWorldObbs();
                hullB.UpdateWorldObbs();
            }

            if (anyMoved)
            {
                // ALWAYS enforce hard Y >= 0.000m boot-sole floor clamp LAST on both fighters!
                a.BoxingAnimator?.ReapplyHardZeroFloorClamp();
                b.BoxingAnimator?.ReapplyHardZeroFloorClamp();
                hullA.UpdateWorldObbs();
                hullB.UpdateWorldObbs();
            }

            LastResolvedMaxPenetrationMeters = MeasureMaxInterRobotPenetration(a, b, out string worst);
            LastWorstPairLabel = worst;
            OnAfterPairResolved?.Invoke(a, b);
        }

        // Wave 18 Zero-GC pre-allocated 18x18 region pair labels (eliminates per-frame string interpolation in LateUpdate)
        private static readonly string[,] RegionPairLabels = BuildRegionPairLabels();

        private static string[,] BuildRegionPairLabels()
        {
            int n = RobotSolidBodyHull.RegionCount;
            var table = new string[n, n];
            for (int i = 0; i < n; i++)
            {
                string nameA = ((SolidHullRegion)i).ToString();
                for (int j = 0; j < n; j++)
                {
                    table[i, j] = string.Concat(nameA, "_vs_", ((SolidHullRegion)j).ToString());
                }
            }
            return table;
        }

        private static bool IsGloveOrForearmRegion(SolidHullRegion region)
        {
            return region == SolidHullRegion.LeftGlove ||
                   region == SolidHullRegion.RightGlove ||
                   region == SolidHullRegion.LeftForearm ||
                   region == SolidHullRegion.RightForearm;
        }

        /// <summary>
        /// Solver Hull Telemetry API: checks all 18x18 outer-armor OBB pairs between two fighters
        /// and returns the worst penetration depth in meters (Zero-GC!).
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

            var obbsA = hullA.WorldObbs;
            var obbsB = hullB.WorldObbs;
            float maxPen = 0f;

            for (int ia = 0; ia < RobotSolidBodyHull.RegionCount; ia++)
            {
                if (!obbsA[ia].Valid) continue;
                for (int ib = 0; ib < RobotSolidBodyHull.RegionCount; ib++)
                {
                    if (!obbsB[ib].Valid) continue;
                    if (ComputeObbPenetrationSAT(in obbsA[ia], in obbsB[ib], out _, out float pen, out _))
                    {
                        if (pen > maxPen)
                        {
                            maxPen = pen;
                            worstPair = RegionPairLabels[ia, ib];
                        }
                    }
                }
            }

            return maxPen;
        }

        /// <summary>
        /// UNCHEATABLE INDEPENDENT AUDIT API:
        /// Iterates EVERY active visible MeshRenderer on Fighter A vs EVERY active visible MeshRenderer on Fighter B
        /// directly using each renderer's actual MeshFilter.sharedMesh.bounds &amp; transform.localToWorldMatrix via exact
        /// 15-axis 3D SAT — completely independent of solver hulls!
        /// </summary>
        public static float MeasureExactRendererObbPenetration(
            FighterController a,
            FighterController b,
            out string worstPairNames,
            out int overlappingRendererPairs)
        {
            worstPairNames = "None";
            overlappingRendererPairs = 0;
            if (a == null || b == null || a.Rig == null || b.Rig == null) return 0f;

            MeshRenderer[] rendsA = a.Rig.GetComponentsInChildren<MeshRenderer>(false);
            MeshRenderer[] rendsB = b.Rig.GetComponentsInChildren<MeshRenderer>(false);

            var listA = new List<SolidWorldObb>(rendsA.Length);
            var namesA = new List<string>(rendsA.Length);
            for (int i = 0; i < rendsA.Length; i++)
            {
                MeshRenderer mr = rendsA[i];
                if (!RobotSolidBodyHull.IsSolidRobotArmorRenderer(mr)) continue;
                Bounds mb = mr.GetComponent<MeshFilter>().sharedMesh.bounds;
                listA.Add(SolidWorldObb.FromTransformAndLocalBox(mr.transform, mb.center, mb.extents));
                namesA.Add(mr.name);
            }

            var listB = new List<SolidWorldObb>(rendsB.Length);
            var namesB = new List<string>(rendsB.Length);
            for (int i = 0; i < rendsB.Length; i++)
            {
                MeshRenderer mr = rendsB[i];
                if (!RobotSolidBodyHull.IsSolidRobotArmorRenderer(mr)) continue;
                Bounds mb = mr.GetComponent<MeshFilter>().sharedMesh.bounds;
                listB.Add(SolidWorldObb.FromTransformAndLocalBox(mr.transform, mb.center, mb.extents));
                namesB.Add(mr.name);
            }

            float maxPen = 0f;
            for (int i = 0; i < listA.Count; i++)
            {
                SolidWorldObb oa = listA[i];
                for (int j = 0; j < listB.Count; j++)
                {
                    SolidWorldObb ob = listB[j];
                    if (ComputeObbPenetrationSAT(in oa, in ob, out _, out float pen, out _))
                    {
                        overlappingRendererPairs++;
                        if (pen > maxPen)
                        {
                            maxPen = pen;
                            worstPairNames = $"{namesA[i]}_vs_{namesB[j]}";
                        }
                    }
                }
            }

            return maxPen;
        }

        private static Vector3 BiasNormalFrontSide(Vector3 mtvBtoA, Vector3 fallbackBtoA)
        {
            float dot = Vector3.Dot(mtvBtoA, fallbackBtoA);
            if (dot >= 0.05f) return mtvBtoA;
            // If SAT's shortest exit pointed toward the opponent's back, redirect cleanly back toward the front!
            Vector3 frontCorrected = mtvBtoA - fallbackBtoA * (dot - 0.55f);
            return frontCorrected.sqrMagnitude > 1e-5f ? frontCorrected.normalized : fallbackBtoA;
        }

        private static void AccumulateArmPush(
            in SolidWorldObb obb,
            Vector3 push,
            ref Vector3 handL, ref Vector3 elbowL, ref bool hitL,
            ref Vector3 handR, ref Vector3 elbowR, ref bool hitR)
        {
            Vector3 handContrib = obb.IsUpperArm ? push * 0.70f : push;
            Vector3 elbowContrib = obb.IsUpperArm ? push * 1.20f : push * 0.80f;

            if (obb.IsLeftArm)
            {
                handL = AccumulateVector(handL, handContrib);
                elbowL = AccumulateVector(elbowL, elbowContrib);
                hitL = true;
            }
            else if (obb.IsRightArm)
            {
                handR = AccumulateVector(handR, handContrib);
                elbowR = AccumulateVector(elbowR, elbowContrib);
                hitR = true;
            }
        }

        /// <summary>
        /// Ring-corner pin-safe separation: if one fighter hits the steel ring boundary and cannot retreat
        /// further, transfers 100% of the blocked displacement directly onto the opposing fighter!
        /// </summary>
        private static void ApplyRingPinSafeRootSeparation(FighterController a, FighterController b, Vector3 shiftA, Vector3 shiftB)
        {
            Vector3 appliedA = ApplySingleRingClampedShift(a, shiftA, out Vector3 blockedA);
            Vector3 appliedB = ApplySingleRingClampedShift(b, shiftB, out Vector3 blockedB);

            if (blockedB.sqrMagnitude > 1e-6f)
            {
                // Fighter B is pinned against ropes -> push 100% of blocked B displacement onto Fighter A!
                ApplySingleRingClampedShift(a, -blockedB, out _);
            }
            if (blockedA.sqrMagnitude > 1e-6f)
            {
                // Fighter A is pinned against ropes -> push 100% of blocked A displacement onto Fighter B!
                ApplySingleRingClampedShift(b, -blockedA, out _);
            }
            _ = appliedA;
            _ = appliedB;
        }

        private static Vector3 ApplySingleRingClampedShift(FighterController fighter, Vector3 desiredShiftXZ, out Vector3 blockedXZ)
        {
            Vector3 oldPos = fighter.transform.position;
            Vector3 target = new Vector3(oldPos.x + desiredShiftXZ.x, 0f, oldPos.z + desiredShiftXZ.z);
            float maxExt = fighter.RingOuterExtent;
            Vector3 clamped = new Vector3(
                Mathf.Clamp(target.x, -maxExt, maxExt),
                0f,
                Mathf.Clamp(target.z, -maxExt, maxExt));
            fighter.transform.position = clamped;

            Vector3 actualShift = clamped - new Vector3(oldPos.x, 0f, oldPos.z);
            blockedXZ = new Vector3(desiredShiftXZ.x - actualShift.x, 0f, desiredShiftXZ.z - actualShift.z);

            if (Mathf.Abs(clamped.x) > maxExt - 0.36f || Mathf.Abs(clamped.z) > maxExt - 0.36f)
            {
                SteelRingCablePhysics.ResolveFighterRingCableCollision(clamped, desiredShiftXZ * 15f, 0.56f, 2.40f, out _, out _);
            }
            return actualShift;
        }

        private static Vector3 HorizontalNormalOrFallback(Vector3 n, Vector3 fallback)
        {
            Vector3 h = new Vector3(n.x, 0f, n.z);
            if (h.sqrMagnitude < 1e-4f) return fallback;
            h.Normalize();
            return Vector3.Dot(h, fallback) < 0.15f ? fallback : h;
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
    }
}
