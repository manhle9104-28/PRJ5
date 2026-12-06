using System;
using System.Collections.Generic;
using UnityEngine;

namespace Steelbond.Core
{
    [Serializable]
    public class ArmorPlateEntry
    {
        public BodyPartId Part;
        public string PlateName;
        public int DetachTier = 1;
        public Transform PlateTransform;

        [HideInInspector] public Transform InitialParent;
        [HideInInspector] public Vector3 InitialLocalPosition;
        [HideInInspector] public Quaternion InitialLocalRotation = Quaternion.identity;
        [HideInInspector] public Vector3 InitialLocalScale = Vector3.one;
        [HideInInspector] public bool InitialPoseCaptured;
        [HideInInspector] public bool IsDetached;
        [HideInInspector] public bool HadPreexistingRigidbody;
        [HideInInspector] public bool HadPreexistingCollider;

        public void CaptureInitialPose()
        {
            if (PlateTransform == null) return;
            InitialParent = PlateTransform.parent;
            InitialLocalPosition = PlateTransform.localPosition;
            InitialLocalRotation = PlateTransform.localRotation;
            InitialLocalScale = PlateTransform.localScale;
            HadPreexistingRigidbody = PlateTransform.GetComponent<Rigidbody>() != null;
            HadPreexistingCollider = PlateTransform.GetComponent<Collider>() != null;
            InitialPoseCaptured = true;
            IsDetached = false;
        }

        public void RestoreToInitialPose()
        {
            if (PlateTransform == null) return;

            if (!HadPreexistingRigidbody)
            {
                var rb = PlateTransform.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    if (Application.isPlaying)
                        UnityEngine.Object.Destroy(rb);
                    else
                        UnityEngine.Object.DestroyImmediate(rb);
                }
            }
            else
            {
                var rb = PlateTransform.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    rb.isKinematic = true;
                    rb.useGravity = false;
                }
            }

            if (!HadPreexistingCollider)
            {
                var col = PlateTransform.GetComponent<Collider>();
                if (col != null)
                {
                    if (Application.isPlaying)
                        UnityEngine.Object.Destroy(col);
                    else
                        UnityEngine.Object.DestroyImmediate(col);
                }
            }

            if (InitialPoseCaptured)
            {
                PlateTransform.SetParent(InitialParent, false);
                PlateTransform.localPosition = InitialLocalPosition;
                PlateTransform.localRotation = InitialLocalRotation;
                PlateTransform.localScale = InitialLocalScale;
            }

            PlateTransform.gameObject.SetActive(true);
            IsDetached = false;
        }
    }

    [Serializable]
    public class PartVisualGroup
    {
        public BodyPartId Part;
        public List<Renderer> ArmorRenderers = new List<Renderer>();
        public List<Renderer> EndoskeletonRenderers = new List<Renderer>();
        public List<Renderer> FunctionalRenderers = new List<Renderer>();
        public List<Transform> VfxAnchors = new List<Transform>();
        public Light PartEmissiveLight;
    }

    public class RobotRigRefs : MonoBehaviour
    {
        private static readonly int BaseColorPropId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorPropId = Shader.PropertyToID("_EmissionColor");
        private static readonly int DamagePropId = Shader.PropertyToID("_Damage");
        private static readonly int HeatPropId = Shader.PropertyToID("_Heat");
        private static readonly int SmoothnessPropId = Shader.PropertyToID("_Smoothness");

        [Header("Identity")]
        public RobotModelId ModelId = RobotModelId.IroncladMkIV;
        public int FighterIndex;
        public string DisplayName = "IRONCLAD MK-IV";

        [Header("Core & Torso Joints")]
        public Transform Root;
        public Transform Pelvis;
        public Transform Spine;
        public Transform ChestCore;
        public Transform ReactorTurbine;
        public Transform Neck;
        public Transform Head;
        public Transform CockpitCameraAnchor;

        [Header("Left Arm Joints")]
        public Transform LeftShoulder;
        public Transform LeftUpperArm;
        public Transform LeftElbow;
        public Transform LeftForearm;
        public Transform LeftFist;

        [Header("Right Arm Joints")]
        public Transform RightShoulder;
        public Transform RightUpperArm;
        public Transform RightElbow;
        public Transform RightForearm;
        public Transform RightFist;

        [Header("Left Leg Joints")]
        public Transform LeftHip;
        public Transform LeftThigh;
        public Transform LeftKnee;
        public Transform LeftShin;
        public Transform LeftFoot;

        [Header("Right Leg Joints")]
        public Transform RightHip;
        public Transform RightThigh;
        public Transform RightKnee;
        public Transform RightShin;
        public Transform RightFoot;

        [Header("Detachable Armor & Visual Groups")]
        public List<ArmorPlateEntry> ArmorPlates = new List<ArmorPlateEntry>();
        public List<PartVisualGroup> PartGroups = new List<PartVisualGroup>();

        [Header("Visual State")]
        public ArmorInspectMode CurrentInspectMode = ArmorInspectMode.FullArmor;
        public Color BaseHeatGlowColor = new Color(1.0f, 0.35f, 0.08f, 1f);
        public Color BaseScorchTint = new Color(0.28f, 0.25f, 0.24f, 1f);

        private MaterialPropertyBlock _mpb;
        private readonly Dictionary<Renderer, Color> _cachedBaseColors = new Dictionary<Renderer, Color>();
        private readonly Dictionary<Renderer, Color> _cachedEmissionColors = new Dictionary<Renderer, Color>();
        private readonly Dictionary<Renderer, float> _cachedSmoothness = new Dictionary<Renderer, float>();
        private readonly List<Transform> _detachedWorldPlates = new List<Transform>();

        private void Awake()
        {
            if (Root == null) Root = transform;
            CaptureAllInitialArmorPoses();
            CacheOriginalMaterialProperties();
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _detachedWorldPlates.Count; i++)
            {
                var plate = _detachedWorldPlates[i];
                if (plate != null && plate.parent == null)
                {
                    Destroy(plate.gameObject);
                }
            }
            _detachedWorldPlates.Clear();
        }

        public Transform GetJointForPart(BodyPartId part)
        {
            switch (part)
            {
                case BodyPartId.Head:
                    return Head != null ? Head : Neck != null ? Neck : Root;
                case BodyPartId.TorsoCore:
                    return ChestCore != null ? ChestCore : Spine != null ? Spine : Root;
                case BodyPartId.LeftArm:
                    return LeftForearm != null ? LeftForearm : LeftUpperArm != null ? LeftUpperArm : LeftShoulder;
                case BodyPartId.RightArm:
                    return RightForearm != null ? RightForearm : RightUpperArm != null ? RightUpperArm : RightShoulder;
                case BodyPartId.Legs:
                    return Pelvis != null ? Pelvis : LeftThigh != null ? LeftThigh : Root;
                default:
                    return Root != null ? Root : transform;
            }
        }

        public PartVisualGroup GetPartGroup(BodyPartId part)
        {
            for (int i = 0; i < PartGroups.Count; i++)
            {
                if (PartGroups[i] != null && PartGroups[i].Part == part)
                    return PartGroups[i];
            }
            return null;
        }

        public PartVisualGroup GetOrCreatePartGroup(BodyPartId part)
        {
            var group = GetPartGroup(part);
            if (group == null)
            {
                group = new PartVisualGroup { Part = part };
                PartGroups.Add(group);
            }
            return group;
        }

        public List<ArmorPlateEntry> GetArmorPlates(BodyPartId part)
        {
            var results = new List<ArmorPlateEntry>();
            for (int i = 0; i < ArmorPlates.Count; i++)
            {
                var entry = ArmorPlates[i];
                if (entry != null && entry.Part == part)
                    results.Add(entry);
            }
            return results;
        }

        public Transform GetPrimaryVfxAnchor(BodyPartId part)
        {
            var group = GetPartGroup(part);
            if (group != null && group.VfxAnchors != null)
            {
                for (int i = 0; i < group.VfxAnchors.Count; i++)
                {
                    if (group.VfxAnchors[i] != null)
                        return group.VfxAnchors[i];
                }
            }
            return GetJointForPart(part);
        }

        public ArmorPlateEntry RegisterArmorPlate(BodyPartId part, Transform plate, int detachTier = 1, string plateName = null)
        {
            if (plate == null) return null;

            var entry = new ArmorPlateEntry
            {
                Part = part,
                PlateTransform = plate,
                DetachTier = Mathf.Clamp(detachTier, 1, 2),
                PlateName = string.IsNullOrEmpty(plateName) ? plate.name : plateName
            };
            entry.CaptureInitialPose();
            ArmorPlates.Add(entry);

            var group = GetOrCreatePartGroup(part);
            var renderers = plate.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && !group.ArmorRenderers.Contains(renderers[i]))
                    group.ArmorRenderers.Add(renderers[i]);
            }

            return entry;
        }

        public void CaptureAllInitialArmorPoses()
        {
            for (int i = 0; i < ArmorPlates.Count; i++)
            {
                var entry = ArmorPlates[i];
                if (entry != null && !entry.InitialPoseCaptured)
                    entry.CaptureInitialPose();
            }
        }

        public void CacheOriginalMaterialProperties()
        {
            for (int i = 0; i < PartGroups.Count; i++)
            {
                var group = PartGroups[i];
                if (group == null) continue;
                CacheRendererList(group.ArmorRenderers);
                CacheRendererList(group.EndoskeletonRenderers);
                CacheRendererList(group.FunctionalRenderers);
            }
        }

        public void ApplyPartVisualDamage(BodyPartId part, float damage01, float heat01, bool triggerArmorDetach, Vector3 impactForce)
        {
            damage01 = Mathf.Clamp01(damage01);
            heat01 = Mathf.Clamp01(heat01);

            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            var group = GetPartGroup(part);
            if (group != null)
            {
                ApplyPropertyBlockToRenderers(group.ArmorRenderers, damage01, heat01, isArmor: true);
                ApplyPropertyBlockToRenderers(group.FunctionalRenderers, damage01 * 0.5f, heat01, isArmor: false);
                ApplyPropertyBlockToRenderers(group.EndoskeletonRenderers, damage01 * 0.35f, heat01 * 0.85f, isArmor: false);

                if (group.PartEmissiveLight != null && heat01 > 0.05f)
                {
                    group.PartEmissiveLight.color = Color.Lerp(group.PartEmissiveLight.color, BaseHeatGlowColor, heat01 * 0.35f);
                }
            }

            if (triggerArmorDetach)
            {
                TryDetachNextPlate(part, impactForce);
            }
        }

        public void SetArmorInspectMode(ArmorInspectMode mode)
        {
            CurrentInspectMode = mode;

            for (int i = 0; i < ArmorPlates.Count; i++)
            {
                var entry = ArmorPlates[i];
                if (entry == null || entry.PlateTransform == null) continue;

                if (entry.IsDetached)
                {
                    entry.RestoreToInitialPose();
                }

                switch (mode)
                {
                    case ArmorInspectMode.FullArmor:
                        entry.PlateTransform.gameObject.SetActive(true);
                        break;
                    case ArmorInspectMode.DamagedExposed:
                        entry.PlateTransform.gameObject.SetActive(entry.DetachTier > 1);
                        break;
                    case ArmorInspectMode.EndoskeletonOnly:
                        entry.PlateTransform.gameObject.SetActive(false);
                        break;
                }
            }

            for (int i = 0; i < PartGroups.Count; i++)
            {
                var group = PartGroups[i];
                if (group == null) continue;

                SetRenderersEnabled(group.EndoskeletonRenderers, true);
                SetRenderersEnabled(group.FunctionalRenderers, true);

                if (mode == ArmorInspectMode.EndoskeletonOnly)
                {
                    SetRenderersEnabled(group.ArmorRenderers, false);
                }
                else
                {
                    SetRenderersEnabled(group.ArmorRenderers, true);
                }

                if (mode == ArmorInspectMode.DamagedExposed)
                {
                    ApplyPartVisualDamage(group.Part, 0.55f, group.Part == BodyPartId.TorsoCore ? 0.4f : 0.15f, false, Vector3.zero);
                }
                else
                {
                    ClearPropertyBlockFromRenderers(group.ArmorRenderers);
                    ClearPropertyBlockFromRenderers(group.FunctionalRenderers);
                    ClearPropertyBlockFromRenderers(group.EndoskeletonRenderers);
                }
            }
        }

        public void ResetAllArmorAndVisuals()
        {
            CurrentInspectMode = ArmorInspectMode.FullArmor;

            for (int i = 0; i < ArmorPlates.Count; i++)
            {
                var entry = ArmorPlates[i];
                if (entry != null)
                {
                    entry.RestoreToInitialPose();
                }
            }
            _detachedWorldPlates.Clear();

            for (int i = 0; i < PartGroups.Count; i++)
            {
                var group = PartGroups[i];
                if (group == null) continue;

                SetRenderersEnabled(group.ArmorRenderers, true);
                SetRenderersEnabled(group.FunctionalRenderers, true);
                SetRenderersEnabled(group.EndoskeletonRenderers, true);

                ClearPropertyBlockFromRenderers(group.ArmorRenderers);
                ClearPropertyBlockFromRenderers(group.FunctionalRenderers);
                ClearPropertyBlockFromRenderers(group.EndoskeletonRenderers);
            }
        }

        public bool TryDetachNextPlate(BodyPartId part, Vector3 impactForce)
        {
            ArmorPlateEntry candidate = null;
            for (int tier = 1; tier <= 2 && candidate == null; tier++)
            {
                for (int i = 0; i < ArmorPlates.Count; i++)
                {
                    var entry = ArmorPlates[i];
                    if (entry != null && entry.Part == part && !entry.IsDetached && entry.DetachTier == tier && entry.PlateTransform != null)
                    {
                        candidate = entry;
                        break;
                    }
                }
            }

            if (candidate == null)
            {
                for (int i = 0; i < ArmorPlates.Count; i++)
                {
                    var entry = ArmorPlates[i];
                    if (entry != null && entry.Part == part && !entry.IsDetached && entry.PlateTransform != null)
                    {
                        candidate = entry;
                        break;
                    }
                }
            }

            if (candidate == null) return false;

            if (!candidate.InitialPoseCaptured)
                candidate.CaptureInitialPose();

            Transform plate = candidate.PlateTransform;
            plate.gameObject.SetActive(true);
            plate.SetParent(null, true);
            candidate.IsDetached = true;

            if (!_detachedWorldPlates.Contains(plate))
                _detachedWorldPlates.Add(plate);

            if (plate.GetComponent<Collider>() == null)
            {
                plate.gameObject.AddComponent<BoxCollider>();
            }

            var rb = plate.GetComponent<Rigidbody>();
            if (rb == null)
            {
                rb = plate.gameObject.AddComponent<Rigidbody>();
                rb.mass = 2.5f;
                rb.linearDamping = 0.25f;
                rb.angularDamping = 0.35f;
            }
            rb.isKinematic = false;
            rb.useGravity = true;

            Vector3 impulse = impactForce.sqrMagnitude > 0.01f
                ? impactForce
                : (plate.position - (Root != null ? Root.position : transform.position)).normalized * 4.5f + Vector3.up * 2.5f;

            rb.AddForce(impulse, ForceMode.Impulse);
            rb.AddTorque(UnityEngine.Random.onUnitSphere * 6.5f, ForceMode.Impulse);

            CombatEvents.RaiseArmorDetached(FighterIndex, part, plate, impulse);
            return true;
        }

        private void CacheRendererList(List<Renderer> renderers)
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Count; i++)
            {
                var r = renderers[i];
                if (r == null || r.sharedMaterial == null) continue;
                var mat = r.sharedMaterial;
                if (!_cachedBaseColors.ContainsKey(r) && mat.HasProperty(BaseColorPropId))
                    _cachedBaseColors[r] = mat.GetColor(BaseColorPropId);
                if (!_cachedEmissionColors.ContainsKey(r) && mat.HasProperty(EmissionColorPropId))
                    _cachedEmissionColors[r] = mat.GetColor(EmissionColorPropId);
                if (!_cachedSmoothness.ContainsKey(r) && mat.HasProperty(SmoothnessPropId))
                    _cachedSmoothness[r] = mat.GetFloat(SmoothnessPropId);
            }
        }

        private void ApplyPropertyBlockToRenderers(List<Renderer> renderers, float damage01, float heat01, bool isArmor)
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Count; i++)
            {
                var r = renderers[i];
                if (r == null || r.sharedMaterial == null) continue;

                r.GetPropertyBlock(_mpb);
                var mat = r.sharedMaterial;

                if (mat.HasProperty(DamagePropId))
                    _mpb.SetFloat(DamagePropId, damage01);

                if (mat.HasProperty(HeatPropId))
                    _mpb.SetFloat(HeatPropId, heat01);

                if (isArmor && mat.HasProperty(BaseColorPropId))
                {
                    Color orig = _cachedBaseColors.TryGetValue(r, out var cached) ? cached : mat.GetColor(BaseColorPropId);
                    _mpb.SetColor(BaseColorPropId, Color.Lerp(orig, BaseScorchTint, damage01 * 0.55f));
                }

                if (isArmor && mat.HasProperty(SmoothnessPropId))
                {
                    float origSmooth = _cachedSmoothness.TryGetValue(r, out var s) ? s : mat.GetFloat(SmoothnessPropId);
                    _mpb.SetFloat(SmoothnessPropId, Mathf.Lerp(origSmooth, origSmooth * 0.45f, damage01));
                }

                if (mat.HasProperty(EmissionColorPropId) && heat01 > 0.01f)
                {
                    Color origEm = _cachedEmissionColors.TryGetValue(r, out var cachedEm) ? cachedEm : mat.GetColor(EmissionColorPropId);
                    Color targetEm = origEm + BaseHeatGlowColor * (heat01 * 2.2f);
                    _mpb.SetColor(EmissionColorPropId, targetEm);
                }

                r.SetPropertyBlock(_mpb);
            }
        }

        private static void ClearPropertyBlockFromRenderers(List<Renderer> renderers)
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Count; i++)
            {
                if (renderers[i] != null)
                    renderers[i].SetPropertyBlock(null);
            }
        }

        private static void SetRenderersEnabled(List<Renderer> renderers, bool isEnabled)
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Count; i++)
            {
                if (renderers[i] != null)
                    renderers[i].enabled = isEnabled;
            }
        }
    }
}
