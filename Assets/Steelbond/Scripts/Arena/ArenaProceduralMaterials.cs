using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Steelbond.Arena
{
    /// <summary>
    /// Runtime procedural URP 17.6 texture &amp; material synthesizer for the STEELBOND arena.
    /// Produces diamond-plate deck PBR maps, battle markings, concrete pit floor, hazard trim,
    /// crisp cutout metallic chain-link mesh, backlit crowd/bokeh stadium stands, pixel-sharp
    /// glowing LED ribbon banners ("STEELBOND CIRCUIT // HEAVYWEIGHT DIVISION"), Jumbotron screen,
    /// iridescent mirror oil-slick puddles, and multi-layer Fresnel volumetric light cones.
    /// Exclusively uses URP Lit/Unlit/Particles shaders (zero Built-in Standard or pink quads).
    /// </summary>
    public sealed class ArenaProceduralMaterials
    {
        public Material RingDeckMaterial { get; private set; }
        public Material RingMarkingsMaterial { get; private set; }
        public Material ConcreteFloorMaterial { get; private set; }
        public Material DarkSteelMaterial { get; private set; }
        public Material BrushedSteelMaterial { get; private set; }
        public Material CatwalkGrateMaterial { get; private set; }
        public Material ChromeMaterial { get; private set; }
        public Material HazardStripeMaterial { get; private set; }
        public Material CableMaterial { get; private set; }
        public Material ChainLinkMaterial { get; private set; }
        public Material StadiumWallMaterial { get; private set; }
        public Material SpectatorTierMaterial { get; private set; }
        public Material CrowdSilhouetteMaterial { get; private set; }
        public Material LedBannerCircuitMaterial { get; private set; }
        public Material LedBannerDivisionMaterial { get; private set; }
        public Material JumbotronScreenMaterial { get; private set; }
        public Material EmissiveAmberMaterial { get; private set; }
        public Material EmissiveCyanMaterial { get; private set; }
        public Material EmissiveStadiumBlueMaterial { get; private set; }
        public Material EmissiveCrimsonMaterial { get; private set; }
        public Material EmissiveLampMaterial { get; private set; }
        public Material VolumetricWarmCoreMaterial { get; private set; }
        public Material VolumetricWarmHaloMaterial { get; private set; }
        public Material VolumetricCyanCoreMaterial { get; private set; }
        public Material VolumetricCyanHaloMaterial { get; private set; }
        public Material OilPuddleMaterial { get; private set; }
        public Material DustParticleMaterial { get; private set; }
        public Material RainParticleMaterial { get; private set; }
        public Material MistParticleMaterial { get; private set; }
        public Material SplashParticleMaterial { get; private set; }

        private readonly List<Object> _ownedObjects = new List<Object>(64);

        public ArenaProceduralMaterials()
        {
            BuildAll();
        }

        public void Dispose()
        {
            for (int i = 0; i < _ownedObjects.Count; i++)
            {
                var obj = _ownedObjects[i];
                if (obj == null) continue;
                if (Application.isPlaying)
                    Object.Destroy(obj);
                else
                    Object.DestroyImmediate(obj);
            }
            _ownedObjects.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            if (obj != null) _ownedObjects.Add(obj);
            return obj;
        }

        private static Shader FindUrpShader(string preferred, string fallback = "Universal Render Pipeline/Unlit")
        {
            Shader s = Shader.Find(preferred);
            if (s == null && !string.IsNullOrEmpty(fallback))
                s = Shader.Find(fallback);
            if (s == null)
                s = Shader.Find("Universal Render Pipeline/Lit");
            return s;
        }

        private Material CreateLitMaterial(string name, Color baseColor, float metallic, float smoothness)
        {
            var mat = Track(new Material(FindUrpShader("Universal Render Pipeline/Lit")));
            mat.name = name;
            mat.enableInstancing = true;
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            return mat;
        }

        private Material CreateEmissiveLitMaterial(string name, Color baseColor, Color hdrEmission, float metallic = 0.2f, float smoothness = 0.7f)
        {
            var mat = CreateLitMaterial(name, baseColor, metallic, smoothness);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", hdrEmission);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return mat;
        }

        private static void ConfigureAlphaClipCutout(Material mat, float cutoff, bool doubleSided = true)
        {
            mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", cutoff);
            mat.SetFloat("_SrcBlend", (float)BlendMode.One);
            mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
            mat.SetFloat("_ZWrite", 1f);
            mat.SetFloat("_Cull", doubleSided ? 0f : 2f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "TransparentCutout");
            mat.renderQueue = (int)RenderQueue.AlphaTest;
        }

        private static void ConfigureTransparentAlpha(Material mat, bool doubleSided = false)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", doubleSided ? 0f : 2f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
        }

        private static void ConfigureTransparentAdditive(Material mat, bool doubleSided = true)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", doubleSided ? 0f : 2f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent + 10;
        }

        private void BuildAll()
        {
            BuildRingDeckMaterial();
            BuildRingMarkingsMaterial();
            BuildConcreteMaterial();
            BuildStructuralMetals();
            BuildHazardStripeMaterial();
            BuildChainLinkMaterial();
            BuildCrowdAndBokehMaterial();
            BuildLedBannerMaterials();
            BuildJumbotronMaterial();
            BuildEmissiveMaterials();
            BuildVolumetricCones();
            BuildOilPuddleMaterial();
            BuildHazardParticleMaterials();
        }

        private void BuildRingDeckMaterial()
        {
            const int size = 512;
            var albedo = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, false));
            var normal = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, true));
            var mask = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, true));
            albedo.name = "Tex_RingDeck_DiamondPlate_Albedo";
            normal.name = "Tex_RingDeck_DiamondPlate_Normal";
            mask.name = "Tex_RingDeck_DiamondPlate_Mask";

            var heightMap = new float[size * size];
            var albedoPixels = new Color32[size * size];
            var maskPixels = new Color32[size * size];

            const int tiles = 16;
            float cellSize = (float)size / tiles;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float v = (float)y / size;

                    float seamU = Mathf.Min(Mathf.Abs(u - 0.5f), Mathf.Min(u, 1f - u));
                    float seamV = Mathf.Min(Mathf.Abs(v - 0.5f), Mathf.Min(v, 1f - v));
                    float seamDist = Mathf.Min(seamU, seamV);
                    float seamGroove = 1f - SmoothThreshold(0.004f, 0.011f, seamDist);

                    int cx = Mathf.FloorToInt(x / cellSize);
                    int cy = Mathf.FloorToInt(y / cellSize);
                    float lx = (x / cellSize) - cx - 0.5f;
                    float ly = (y / cellSize) - cy - 0.5f;
                    bool swapAxis = ((cx + cy) & 1) == 1;
                    float rx = swapAxis ? (lx + ly) * 0.7071f : (lx - ly) * 0.7071f;
                    float ry = swapAxis ? (ly - lx) * 0.7071f : (lx + ly) * 0.7071f;
                    float treadDist = Mathf.Sqrt((rx * rx) / (0.30f * 0.30f) + (ry * ry) / (0.095f * 0.095f));
                    float treadHeight = Mathf.Clamp01(1f - SmoothThreshold(0.65f, 1.05f, treadDist));
                    treadHeight *= (1f - seamGroove);

                    float macroNoise = Fbm(u * 6f, v * 6f, 3);
                    float microNoise = Fbm(u * 26f + 4.1f, v * 26f + 1.7f, 2);
                    float brushStreak = Mathf.PerlinNoise(u * 3.5f, v * 58f);
                    float wetPatch = SmoothThreshold(0.38f, 0.72f, Fbm(u * 3.2f + 5.1f, v * 3.2f + 2.7f, 3));
                    float scratch = Mathf.Pow(Mathf.Clamp01(Mathf.PerlinNoise(u * 42f, v * 4.5f) * 1.15f - 0.55f), 2f);
                    float crossScratch = Mathf.Pow(Mathf.Clamp01(Mathf.PerlinNoise(u * 5.2f + 11f, v * 46f) * 1.15f - 0.58f), 2f);
                    float scuff = Mathf.Clamp01(scratch + crossScratch);

                    float h = 0.5f + treadHeight * 0.26f - seamGroove * 0.34f + (microNoise - 0.5f) * 0.10f + (brushStreak - 0.5f) * 0.05f;
                    heightMap[y * size + x] = h;

                    float grime = Mathf.Lerp(0.72f, 1.10f, macroNoise);
                    float treadHighlight = treadHeight * 0.13f + scuff * 0.16f + brushStreak * 0.04f;
                    float seamDarken = 1f - seamGroove * 0.62f;
                    float wetDarken = Mathf.Lerp(1.0f, 0.78f, wetPatch);

                    // Scuffed wet/polished dark-charcoal steel deck (#13171D base, Smoothness 0.54-0.84) for crisp boot & armor floor reflections
                    float r = Mathf.Clamp01((0.088f * grime + treadHighlight * 0.85f) * seamDarken * wetDarken);
                    float g = Mathf.Clamp01((0.104f * grime + treadHighlight * 0.88f) * seamDarken * wetDarken);
                    float b = Mathf.Clamp01((0.128f * grime + treadHighlight * 0.95f) * seamDarken * wetDarken);

                    albedoPixels[y * size + x] = new Color(r, g, b, 1f);

                    float metallicVal = Mathf.Clamp01((0.86f + treadHeight * 0.08f + scuff * 0.06f) * (1f - seamGroove * 0.62f));
                    float smoothBase = Mathf.Lerp(0.54f, 0.84f, wetPatch * 0.72f + (1f - macroNoise) * 0.28f);
                    float smoothVal = Mathf.Clamp01((smoothBase - treadHeight * 0.06f + scuff * 0.08f) * (1f - seamGroove * 0.48f));
                    maskPixels[y * size + x] = new Color(metallicVal, 0f, 0f, smoothVal);
                }
            }

            albedo.SetPixels32(albedoPixels);
            albedo.wrapMode = TextureWrapMode.Repeat;
            albedo.anisoLevel = 8;
            albedo.Apply(true, false);

            mask.SetPixels32(maskPixels);
            mask.wrapMode = TextureWrapMode.Repeat;
            mask.anisoLevel = 8;
            mask.Apply(true, false);

            BakeNormalFromHeight(heightMap, size, 2.6f, normal);

            RingDeckMaterial = CreateLitMaterial("Mat_Arena_RingDeck", new Color(0.92f, 0.94f, 0.98f, 1f), 0.88f, 0.74f);
            RingDeckMaterial.SetTexture("_BaseMap", albedo);
            RingDeckMaterial.SetTextureScale("_BaseMap", new Vector2(4.2f, 4.2f));
            RingDeckMaterial.EnableKeyword("_NORMALMAP");
            RingDeckMaterial.SetTexture("_BumpMap", normal);
            RingDeckMaterial.SetTextureScale("_BumpMap", new Vector2(4.2f, 4.2f));
            RingDeckMaterial.SetFloat("_BumpScale", 0.90f);
            RingDeckMaterial.EnableKeyword("_METALLICSPECGLOSSMAP");
            RingDeckMaterial.SetTexture("_MetallicGlossMap", mask);
            RingDeckMaterial.SetTextureScale("_MetallicGlossMap", new Vector2(4.2f, 4.2f));
        }

        private void BuildRingMarkingsMaterial()
        {
            const int size = 1024;
            var tex = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, false));
            tex.name = "Tex_RingDeck_Markings";
            var pixels = new Color32[size * size];

            Color amber = new Color(0.84f, 0.58f, 0.12f, 1f);
            Color paleSteel = new Color(0.75f, 0.80f, 0.86f, 1f);
            Color cyanCorner = new Color(0.16f, 0.78f, 0.96f, 1f);
            Color crimsonCorner = new Color(0.92f, 0.22f, 0.16f, 1f);

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                float py = (v - 0.5f) * 2f;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float px = (u - 0.5f) * 2f;
                    float dist = Mathf.Sqrt(px * px + py * py);
                    float maxAxis = Mathf.Max(Mathf.Abs(px), Mathf.Abs(py));
                    float octDist = Mathf.Max(maxAxis, (Mathf.Abs(px) + Mathf.Abs(py)) * 0.7071f);

                    float wear = Mathf.Clamp01(0.68f + (Fbm(u * 18f, v * 18f, 3) - 0.35f) * 0.9f);
                    Color outColor = new Color(0f, 0f, 0f, 0f);

                    if (maxAxis > 0.885f && maxAxis < 0.925f)
                    {
                        outColor = amber;
                        outColor.a = 0.78f * wear;
                    }

                    if (Mathf.Abs(octDist - 0.76f) < 0.015f)
                    {
                        outColor = amber;
                        outColor.a = 0.82f * wear;
                    }

                    if (Mathf.Abs(dist - 0.26f) < 0.014f)
                    {
                        outColor = amber;
                        outColor.a = 0.86f * wear;
                    }
                    else if (Mathf.Abs(dist - 0.17f) < 0.008f)
                    {
                        float angle = Mathf.Atan2(py, px);
                        if (Mathf.Sin(angle * 12f) > -0.25f)
                        {
                            outColor = paleSteel;
                            outColor.a = 0.65f * wear;
                        }
                    }

                    float hexDist = Mathf.Max(Mathf.Abs(px), Mathf.Abs(px) * 0.5f + Mathf.Abs(py) * 0.866f);
                    if (Mathf.Abs(hexDist - 0.095f) < 0.011f)
                    {
                        outColor = amber;
                        outColor.a = 0.88f * wear;
                    }
                    if ((Mathf.Abs(px) < 0.007f || Mathf.Abs(py) < 0.007f) && dist > 0.115f && dist < 0.34f)
                    {
                        outColor = paleSteel;
                        outColor.a = 0.55f * wear;
                    }

                    if (px < -0.58f && py < -0.58f)
                    {
                        float dx = Mathf.Abs(px + 0.74f);
                        float dy = Mathf.Abs(py + 0.74f);
                        if ((dx < 0.11f && dy < 0.018f) || (dy < 0.11f && dx < 0.018f))
                        {
                            outColor = cyanCorner;
                            outColor.a = 0.82f * wear;
                        }
                    }

                    if (px > 0.58f && py > 0.58f)
                    {
                        float dx = Mathf.Abs(px - 0.74f);
                        float dy = Mathf.Abs(py - 0.74f);
                        if ((dx < 0.11f && dy < 0.018f) || (dy < 0.11f && dx < 0.018f))
                        {
                            outColor = crimsonCorner;
                            outColor.a = 0.82f * wear;
                        }
                    }

                    if ((px > 0.62f && py < -0.62f) || (px < -0.62f && py > 0.62f))
                    {
                        float stripe = Mathf.Sin((px + py) * 55f);
                        if (stripe > 0.3f && maxAxis < 0.86f)
                        {
                            outColor = amber;
                            outColor.a = 0.45f * wear;
                        }
                    }

                    pixels[y * size + x] = outColor;
                }
            }

            tex.SetPixels32(pixels);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.anisoLevel = 8;
            tex.Apply(true, false);

            RingMarkingsMaterial = CreateLitMaterial("Mat_Arena_RingMarkings", Color.white, 0.18f, 0.38f);
            RingMarkingsMaterial.SetTexture("_BaseMap", tex);
            ConfigureTransparentAlpha(RingMarkingsMaterial, false);
        }

        private void BuildConcreteMaterial()
        {
            const int size = 512;
            var albedo = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, false));
            var normal = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, true));
            albedo.name = "Tex_Arena_Concrete_Albedo";
            normal.name = "Tex_Arena_Concrete_Normal";

            var heightMap = new float[size * size];
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float n1 = Fbm(u * 5f, v * 5f, 3);
                    float n2 = Fbm(u * 22f + 7.3f, v * 22f + 2.1f, 2);

                    float jointU = Mathf.Min(Mathf.Abs(u - 0.5f), Mathf.Min(u, 1f - u));
                    float jointV = Mathf.Min(Mathf.Abs(v - 0.5f), Mathf.Min(v, 1f - v));
                    float joint = 1f - SmoothThreshold(0.003f, 0.009f, Mathf.Min(jointU, jointV));

                    float h = 0.5f + (n1 - 0.5f) * 0.25f + (n2 - 0.5f) * 0.14f - joint * 0.32f;
                    heightMap[y * size + x] = h;

                    float shade = Mathf.Lerp(0.11f, 0.19f, n1 * 0.65f + n2 * 0.35f) * (1f - joint * 0.45f);
                    pixels[y * size + x] = new Color(shade * 0.96f, shade * 1.0f, shade * 1.08f, 1f);
                }
            }

            albedo.SetPixels32(pixels);
            albedo.wrapMode = TextureWrapMode.Repeat;
            albedo.anisoLevel = 4;
            albedo.Apply(true, false);

            BakeNormalFromHeight(heightMap, size, 2.2f, normal);

            ConcreteFloorMaterial = CreateLitMaterial("Mat_Arena_ConcreteFloor", Color.white, 0.08f, 0.34f);
            ConcreteFloorMaterial.SetTexture("_BaseMap", albedo);
            ConcreteFloorMaterial.SetTextureScale("_BaseMap", new Vector2(10f, 10f));
            ConcreteFloorMaterial.EnableKeyword("_NORMALMAP");
            ConcreteFloorMaterial.SetTexture("_BumpMap", normal);
            ConcreteFloorMaterial.SetTextureScale("_BumpMap", new Vector2(10f, 10f));
            ConcreteFloorMaterial.SetFloat("_BumpScale", 0.7f);
        }

        private void BuildStructuralMetals()
        {
            const int size = 256;
            var brushed = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, false));
            var brushedNorm = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, true));
            brushed.name = "Tex_Arena_BrushedSteel";
            brushedNorm.name = "Tex_Arena_BrushedSteel_Normal";

            var heightMap = new float[size * size];
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float streak = Mathf.PerlinNoise(u * 4f, v * 36f);
                    float grime = Fbm(u * 6f, v * 6f, 2);
                    float panel = 1f - SmoothThreshold(0.006f, 0.015f, Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v)));
                    heightMap[y * size + x] = 0.5f + (streak - 0.5f) * 0.14f - panel * 0.25f;

                    float lum = Mathf.Lerp(0.72f, 1.0f, streak * 0.55f + grime * 0.45f) * (1f - panel * 0.4f);
                    pixels[y * size + x] = new Color(lum, lum, lum * 1.03f, 1f);
                }
            }
            brushed.SetPixels32(pixels);
            brushed.wrapMode = TextureWrapMode.Repeat;
            brushed.Apply(true, false);
            BakeNormalFromHeight(heightMap, size, 1.8f, brushedNorm);

            // Corrugated dark warehouse cladding with vertical steel ribs
            var corrugated = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, false));
            var corrNorm = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, true));
            var corrH = new float[size * size];
            var corrPx = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                float horizSeam = 1f - SmoothThreshold(0.01f, 0.025f, Mathf.Min(v, 1f - v));
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float rib = 0.5f + 0.5f * Mathf.Sin(u * Mathf.PI * 24f);
                    float grime = Fbm(u * 8f, v * 8f, 3);
                    corrH[y * size + x] = 0.5f + (rib - 0.5f) * 0.45f - horizSeam * 0.35f;
                    float lum = Mathf.Lerp(0.055f, 0.115f, rib * 0.65f + grime * 0.35f) * (1f - horizSeam * 0.5f);
                    corrPx[y * size + x] = new Color(lum * 0.90f, lum * 0.98f, lum * 1.15f, 1f);
                }
            }
            corrugated.SetPixels32(corrPx);
            corrugated.wrapMode = TextureWrapMode.Repeat;
            corrugated.Apply(true, false);
            BakeNormalFromHeight(corrH, size, 3.0f, corrNorm);

            DarkSteelMaterial = CreateLitMaterial("Mat_Arena_DarkSteel", new Color(0.15f, 0.17f, 0.21f, 1f), 0.84f, 0.48f);
            DarkSteelMaterial.SetTexture("_BaseMap", brushed);
            DarkSteelMaterial.EnableKeyword("_NORMALMAP");
            DarkSteelMaterial.SetTexture("_BumpMap", brushedNorm);
            DarkSteelMaterial.SetFloat("_BumpScale", 0.65f);

            BrushedSteelMaterial = CreateLitMaterial("Mat_Arena_BrushedSteel", new Color(0.32f, 0.36f, 0.42f, 1f), 0.88f, 0.58f);
            BrushedSteelMaterial.SetTexture("_BaseMap", brushed);
            BrushedSteelMaterial.EnableKeyword("_NORMALMAP");
            BrushedSteelMaterial.SetTexture("_BumpMap", brushedNorm);
            BrushedSteelMaterial.SetFloat("_BumpScale", 0.55f);

            // Perforated catwalk steel grate (cutout)
            var grateTex = Track(new Texture2D(128, 128, TextureFormat.RGBA32, true, false));
            var gratePx = new Color32[128 * 128];
            for (int y = 0; y < 128; y++)
            {
                float fy = Mathf.Repeat(y / 16f, 1f);
                for (int x = 0; x < 128; x++)
                {
                    float fx = Mathf.Repeat(x / 16f, 1f);
                    bool bar = fx < 0.22f || fy < 0.22f;
                    gratePx[y * 128 + x] = bar ? new Color(0.24f, 0.27f, 0.32f, 1f) : new Color(0f, 0f, 0f, 0f);
                }
            }
            grateTex.SetPixels32(gratePx);
            grateTex.wrapMode = TextureWrapMode.Repeat;
            grateTex.mipMapBias = -0.5f;
            grateTex.Apply(true, false);

            CatwalkGrateMaterial = CreateLitMaterial("Mat_Arena_CatwalkGrate", Color.white, 0.85f, 0.52f);
            CatwalkGrateMaterial.SetTexture("_BaseMap", grateTex);
            CatwalkGrateMaterial.SetTextureScale("_BaseMap", new Vector2(12f, 1.5f));
            ConfigureAlphaClipCutout(CatwalkGrateMaterial, 0.5f, true);

            ChromeMaterial = CreateLitMaterial("Mat_Arena_HydraulicChrome", new Color(0.76f, 0.81f, 0.86f, 1f), 0.95f, 0.82f);

            // High-res twisted diagonal braided galvanized steel-wire cable albedo + normal map
            var cableAlbedo = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, false));
            var cableNormal = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, true));
            cableAlbedo.name = "Tex_Arena_BraidedSteelCable_Albedo";
            cableNormal.name = "Tex_Arena_BraidedSteelCable_Normal";
            var cableH = new float[size * size];
            var cablePx = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    // 6-strand helical steel rope lay + fine individual wire sub-strands
                    float majorPhase = (u * 6f + v * 6f) * Mathf.PI * 2f;
                    float subPhase = (u * 24f - v * 12f) * Mathf.PI * 2f;
                    float majorRidge = 0.5f + 0.5f * Mathf.Cos(majorPhase);
                    float majorRounded = Mathf.Pow(majorRidge, 0.65f);
                    float wireMicro = 0.5f + 0.5f * Mathf.Cos(subPhase);
                    float groove = SmoothThreshold(0.05f, 0.35f, majorRidge);
                    float wear = Fbm(u * 10f + 1.7f, v * 10f + 3.1f, 2);

                    float h = majorRounded * 0.72f + wireMicro * 0.22f + (wear - 0.5f) * 0.08f;
                    cableH[y * size + x] = Mathf.Clamp01(h);

                    // Galvanized steel highlights on strand crowns, dark grease/oxide in twisted grooves
                    float lum = Mathf.Lerp(0.18f, 0.78f, groove * (0.70f + 0.30f * wireMicro)) * Mathf.Lerp(0.88f, 1.08f, wear);
                    cablePx[y * size + x] = new Color(lum * 0.94f, lum * 0.98f, lum * 1.04f, 1f);
                }
            }
            cableAlbedo.SetPixels32(cablePx);
            cableAlbedo.wrapMode = TextureWrapMode.Repeat;
            cableAlbedo.anisoLevel = 8;
            cableAlbedo.Apply(true, false);
            BakeNormalFromHeight(cableH, size, 4.2f, cableNormal);

            CableMaterial = CreateLitMaterial("Mat_Arena_SteelCable", Color.white, 0.92f, 0.65f);
            CableMaterial.SetTexture("_BaseMap", cableAlbedo);
            CableMaterial.EnableKeyword("_NORMALMAP");
            CableMaterial.SetTexture("_BumpMap", cableNormal);
            CableMaterial.SetFloat("_BumpScale", 1.35f);

            StadiumWallMaterial = CreateLitMaterial("Mat_Arena_StadiumWall", Color.white, 0.45f, 0.34f);
            StadiumWallMaterial.SetTexture("_BaseMap", corrugated);
            StadiumWallMaterial.SetTextureScale("_BaseMap", new Vector2(8f, 3f));
            StadiumWallMaterial.EnableKeyword("_NORMALMAP");
            StadiumWallMaterial.SetTexture("_BumpMap", corrNorm);
            StadiumWallMaterial.SetTextureScale("_BumpMap", new Vector2(8f, 3f));
            StadiumWallMaterial.SetFloat("_BumpScale", 1.15f);

            SpectatorTierMaterial = CreateLitMaterial("Mat_Arena_SpectatorTier", new Color(0.085f, 0.10f, 0.135f, 1f), 0.24f, 0.28f);
        }

        private void BuildHazardStripeMaterial()
        {
            const int size = 256;
            var tex = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, false));
            tex.name = "Tex_Arena_HazardStripes";
            var pixels = new Color32[size * size];

            Color yellow = new Color(0.90f, 0.66f, 0.09f, 1f);
            Color black = new Color(0.075f, 0.085f, 0.10f, 1f);

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float band = Mathf.Repeat((u + v) * 5f, 1f);
                    float grime = Mathf.Lerp(0.82f, 1.04f, Fbm(u * 12f, v * 12f, 2));
                    Color c = band < 0.5f ? yellow : black;
                    pixels[y * size + x] = new Color(c.r * grime, c.g * grime, c.b * grime, 1f);
                }
            }

            tex.SetPixels32(pixels);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.Apply(true, false);

            HazardStripeMaterial = CreateLitMaterial("Mat_Arena_HazardStripes", Color.white, 0.32f, 0.44f);
            HazardStripeMaterial.SetTexture("_BaseMap", tex);
        }

        /// <summary>
        /// High-definition alpha-cutout metallic diamond chain-link fence wire weave so the outer cage
        /// reads as razor-sharp glinting steel wire (zero foggy translucent blue-grey glass blur!).
        /// </summary>
        private void BuildChainLinkMaterial()
        {
            const int size = 512;
            var albedo = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, false));
            var normal = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, true));
            albedo.name = "Tex_Arena_ChainLink_Cutout";
            normal.name = "Tex_Arena_ChainLink_Normal";

            var pixels = new Color32[size * size];
            var heightMap = new float[size * size];
            const float cells = 6f;

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    // Woven diamond chain-link strands with subtle twist shadow at crossings
                    float p1 = Mathf.Repeat((u + v) * cells, 1f) - 0.5f;
                    float p2 = Mathf.Repeat((u - v + cells) * cells, 1f) - 0.5f;
                    float d1 = Mathf.Abs(p1);
                    float d2 = Mathf.Abs(p2);

                    const float wireHalfWidth = 0.082f;
                    float w1 = 1f - SmoothThreshold(wireHalfWidth * 0.55f, wireHalfWidth, d1);
                    float w2 = 1f - SmoothThreshold(wireHalfWidth * 0.55f, wireHalfWidth, d2);
                    float wireMask = Mathf.Max(w1, w2);

                    // Cylindrical metallic ridge profile across the wire strand
                    float ridge1 = Mathf.Clamp01(1f - (d1 / wireHalfWidth));
                    float ridge2 = Mathf.Clamp01(1f - (d2 / wireHalfWidth));
                    float ridge = Mathf.Max(ridge1, ridge2);
                    float twist = 0.85f + 0.15f * Mathf.Sin((u + v) * cells * Mathf.PI * 4f);
                    heightMap[y * size + x] = ridge * twist;

                    // Darkened low-glare matte iron chain-link (albedo * 0.42) so background fence never competes with fighter silhouettes
                    float metallicLum = Mathf.Lerp(0.11f, 0.32f, ridge * ridge) * twist;
                    pixels[y * size + x] = new Color(metallicLum * 0.92f, metallicLum * 0.96f, metallicLum * 1.04f, wireMask);
                }
            }

            albedo.SetPixels32(pixels);
            albedo.wrapMode = TextureWrapMode.Repeat;
            albedo.anisoLevel = 16;
            albedo.mipMapBias = -0.75f;
            albedo.Apply(true, false);

            BakeNormalFromHeight(heightMap, size, 2.2f, normal);

            ChainLinkMaterial = CreateLitMaterial("Mat_Arena_ChainLink", new Color(0.75f, 0.80f, 0.88f, 1f), 0.45f, 0.25f);
            ChainLinkMaterial.SetTexture("_BaseMap", albedo);
            ChainLinkMaterial.SetTextureScale("_BaseMap", new Vector2(10f, 2.4f));
            ChainLinkMaterial.EnableKeyword("_NORMALMAP");
            ChainLinkMaterial.SetTexture("_BumpMap", normal);
            ChainLinkMaterial.SetTextureScale("_BumpMap", new Vector2(10f, 2.4f));
            ChainLinkMaterial.SetFloat("_BumpScale", 1.1f);
            ConfigureAlphaClipCutout(ChainLinkMaterial, 0.42f, doubleSided: true);
        }

        /// <summary>
        /// Backlit dark stadium spectator crowd silhouettes with subtle cheering bokeh &amp; arena camera flashes
        /// so the stands behind the chain-link cage have authentic underground championship depth.
        /// </summary>
        private void BuildCrowdAndBokehMaterial()
        {
            const int w = 512;
            const int h = 256;
            var albedo = Track(new Texture2D(w, h, TextureFormat.RGBA32, true, false));
            var emissive = Track(new Texture2D(w, h, TextureFormat.RGBA32, true, false));
            albedo.name = "Tex_Arena_CrowdSilhouettes";
            emissive.name = "Tex_Arena_CrowdBokeh";

            var alPx = new Color32[w * h];
            var emPx = new Color32[w * h];

            // Pre-seed soft cheering bokeh lights & phone/camera flashes scattered in the darkened crowd
            var rng = new System.Random(7731);
            const int bokehCount = 95;
            var bx = new float[bokehCount];
            var by = new float[bokehCount];
            var br = new float[bokehCount];
            var bc = new Color[bokehCount];
            for (int i = 0; i < bokehCount; i++)
            {
                bx[i] = (float)rng.NextDouble();
                by[i] = 0.14f + (float)rng.NextDouble() * 0.78f;
                br[i] = 0.006f + (float)rng.NextDouble() * 0.015f;
                double pick = rng.NextDouble();
                if (pick < 0.46) bc[i] = new Color(1.0f, 0.62f, 0.18f, 1f);       // Warm sodium/amber glow
                else if (pick < 0.82) bc[i] = new Color(0.24f, 0.84f, 1.0f, 1f);  // Cool cyan glowstick/screen
                else bc[i] = new Color(1.0f, 0.96f, 0.88f, 1f);                   // Camera flash bokeh
            }

            for (int y = 0; y < h; y++)
            {
                float v = (float)y / h;
                // 3 packed seated/standing spectator rows per strip
                float rowCoord = v * 3.0f;
                int rowIdx = Mathf.Clamp(Mathf.FloorToInt(rowCoord), 0, 2);
                float rv = rowCoord - rowIdx;

                for (int x = 0; x < w; x++)
                {
                    float u = (float)x / w;
                    float personCoord = u * 26f + rowIdx * 0.47f;
                    int pIdx = Mathf.FloorToInt(personCoord);
                    float pu = (personCoord - pIdx) * 2f - 1f; // -1..1 per person

                    // Vary height slightly per spectator
                    float hVar = 0.82f + 0.18f * Mathf.Abs(Mathf.Sin(pIdx * 3.71f + rowIdx * 2.13f));
                    // Rounded head + broad shoulders silhouette
                    float headDist = Mathf.Sqrt((pu * 2.1f) * (pu * 2.1f) + ((rv - 0.72f * hVar) * 3.4f) * ((rv - 0.72f * hVar) * 3.4f));
                    float shoulder = (rv < 0.56f * hVar && Mathf.Abs(pu) < 0.78f) ? 1f : 0f;
                    float head = headDist < 0.46f ? 1f : 0f;
                    float silhouette = Mathf.Max(shoulder, head);

                    // Subtle rim highlight along top of head/shoulders from arena lights
                    float rim = (headDist >= 0.34f && headDist < 0.48f && rv > 0.70f * hVar) ? 0.14f : 0f;

                    Color baseCol = silhouette > 0.5f
                        ? new Color(0.035f + rim * 0.6f, 0.045f + rim * 0.8f, 0.068f + rim, 1f)
                        : new Color(0.015f, 0.020f, 0.032f, 1f);
                    alPx[y * w + x] = baseCol;

                    // Accumulate soft cheering bokeh circles
                    Color bokehSum = Color.black;
                    for (int i = 0; i < bokehCount; i++)
                    {
                        float dx = u - bx[i];
                        if (dx > 0.5f) dx -= 1f;
                        if (dx < -0.5f) dx += 1f;
                        float dy = (v - by[i]) * 0.5f;
                        float d2 = dx * dx + dy * dy;
                        float r2 = br[i] * br[i];
                        if (d2 < r2)
                        {
                            float fall = 1f - Mathf.Sqrt(d2 / r2);
                            bokehSum += bc[i] * (fall * fall * 0.75f);
                        }
                    }

                    emPx[y * w + x] = new Color(
                        Mathf.Clamp01(bokehSum.r),
                        Mathf.Clamp01(bokehSum.g),
                        Mathf.Clamp01(bokehSum.b),
                        1f);
                }
            }

            albedo.SetPixels32(alPx);
            albedo.wrapMode = TextureWrapMode.Repeat;
            albedo.anisoLevel = 8;
            albedo.Apply(true, false);

            emissive.SetPixels32(emPx);
            emissive.wrapMode = TextureWrapMode.Repeat;
            emissive.Apply(true, false);

            CrowdSilhouetteMaterial = CreateLitMaterial("Mat_Arena_CrowdStands", Color.white, 0.12f, 0.25f);
            CrowdSilhouetteMaterial.SetTexture("_BaseMap", albedo);
            CrowdSilhouetteMaterial.SetTextureScale("_BaseMap", new Vector2(4f, 1f));
            CrowdSilhouetteMaterial.EnableKeyword("_EMISSION");
            CrowdSilhouetteMaterial.SetTexture("_EmissionMap", emissive);
            CrowdSilhouetteMaterial.SetTextureScale("_EmissionMap", new Vector2(4f, 1f));
            CrowdSilhouetteMaterial.SetColor("_EmissionColor", new Color(1.55f, 1.55f, 1.55f, 1f));
        }

        private void BuildLedBannerMaterials()
        {
            LedBannerCircuitMaterial = CreateLedRibbonMaterial(
                "Mat_Arena_LedBanner_Circuit",
                "STEELBOND CIRCUIT  //  UNDERGROUND LEAGUE  //  ",
                new Color(1.0f, 0.62f, 0.16f, 1f),
                new Color(0.18f, 0.84f, 1.0f, 1f),
                new Color(0.03f, 0.04f, 0.07f, 1f));

            LedBannerDivisionMaterial = CreateLedRibbonMaterial(
                "Mat_Arena_LedBanner_Division",
                "HEAVYWEIGHT DIVISION  //  IRONCLAD VS OBSIDIAN  //  ",
                new Color(0.24f, 0.88f, 1.0f, 1f),
                new Color(1.0f, 0.56f, 0.14f, 1f),
                new Color(0.03f, 0.05f, 0.09f, 1f));
        }

        private Material CreateLedRibbonMaterial(string name, string text, Color primaryText, Color accentTrim, Color bgColor)
        {
            const int w = 1024;
            const int h = 128;
            var tex = Track(new Texture2D(w, h, TextureFormat.RGBA32, true, false));
            tex.name = "Tex_" + name;
            var px = new Color32[w * h];

            // Fill dark LED matrix background + top/bottom glowing trim lines
            for (int y = 0; y < h; y++)
            {
                bool topBotRail = (y < 10 || y >= h - 10);
                bool scanDark = (y % 4) == 0;
                for (int x = 0; x < w; x++)
                {
                    bool colDark = (x % 4) == 0;
                    Color c = topBotRail ? accentTrim * 0.85f : bgColor;
                    if (!topBotRail && (scanDark || colDark)) c *= 0.65f;
                    px[y * w + x] = c;
                }
            }

            // Stamp crisp 5x7 dot-matrix LED typography across the ribbon width
            StampBitmapText(px, w, h, text, startX: 18, startY: 32, pixelScale: 7, color: primaryText, ledDots: true);

            tex.SetPixels32(px);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.anisoLevel = 8;
            tex.Apply(true, false);

            var mat = CreateLitMaterial(name, Color.white, 0.12f, 0.78f);
            mat.SetTexture("_BaseMap", tex);
            mat.EnableKeyword("_EMISSION");
            mat.SetTexture("_EmissionMap", tex);
            mat.SetColor("_EmissionColor", new Color(1.45f, 1.45f, 1.45f, 1f));
            return mat;
        }

        private void BuildJumbotronMaterial()
        {
            const int w = 512;
            const int h = 256;
            var tex = Track(new Texture2D(w, h, TextureFormat.RGBA32, true, false));
            tex.name = "Tex_Arena_Jumbotron";
            var pixels = new Color32[w * h];

            Color bg = new Color(0.035f, 0.055f, 0.095f, 1f);
            Color cyan = new Color(0.20f, 0.86f, 1.0f, 1f);
            Color amber = new Color(1.0f, 0.58f, 0.15f, 1f);
            Color crimson = new Color(1.0f, 0.22f, 0.16f, 1f);

            for (int y = 0; y < h; y++)
            {
                float v = (float)y / h;
                bool scanline = (y % 4) == 0;
                for (int x = 0; x < w; x++)
                {
                    float u = (float)x / w;
                    Color c = bg;

                    bool border = u < 0.025f || u > 0.975f || v < 0.045f || v > 0.955f;
                    if (border)
                    {
                        c = amber;
                    }
                    else if (v > 0.76f && v < 0.93f)
                    {
                        c = Color.Lerp(new Color(0.05f, 0.18f, 0.28f, 1f), new Color(0.26f, 0.12f, 0.05f, 1f), u);
                    }
                    else if (v < 0.18f && v > 0.08f)
                    {
                        int barIdx = Mathf.FloorToInt(u * 40f);
                        float barH = 0.08f + 0.09f * Mathf.Abs(Mathf.Sin(barIdx * 1.37f));
                        c = v < barH ? (barIdx < 20 ? cyan : amber) : bg * 1.4f;
                    }
                    else
                    {
                        float centerDist = Mathf.Abs(u - 0.5f);
                        if (centerDist < 0.012f)
                        {
                            c = amber;
                        }
                        else if (u < 0.45f && u > 0.06f && v > 0.26f && v < 0.70f)
                        {
                            float bar = Mathf.Repeat(v * 9f, 1f);
                            c = (bar > 0.35f && bar < 0.72f && u < 0.38f) ? cyan * 0.65f : new Color(0.05f, 0.12f, 0.20f, 1f);
                        }
                        else if (u > 0.55f && u < 0.94f && v > 0.26f && v < 0.70f)
                        {
                            float bar = Mathf.Repeat(v * 9f, 1f);
                            c = (bar > 0.35f && bar < 0.72f && u > 0.62f) ? crimson * 0.70f : new Color(0.16f, 0.06f, 0.07f, 1f);
                        }
                    }

                    if (scanline) c *= 0.84f;
                    pixels[y * w + x] = c;
                }
            }

            // Stamp crisp "STEELBOND LIVE" header and "VS" center badge onto Jumbotron
            StampBitmapText(pixels, w, h, "STEELBOND // LIVE", startX: 78, startY: 204, pixelScale: 4, color: new Color(0.95f, 0.98f, 1.0f, 1f), ledDots: false);
            StampBitmapText(pixels, w, h, "IRONCLAD", startX: 46, startY: 112, pixelScale: 3, color: cyan, ledDots: false);
            StampBitmapText(pixels, w, h, "OBSIDIAN", startX: 312, startY: 112, pixelScale: 3, color: amber, ledDots: false);

            tex.SetPixels32(pixels);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(true, false);

            JumbotronScreenMaterial = CreateLitMaterial("Mat_Arena_JumbotronScreen", Color.white, 0.1f, 0.85f);
            JumbotronScreenMaterial.SetTexture("_BaseMap", tex);
            JumbotronScreenMaterial.EnableKeyword("_EMISSION");
            JumbotronScreenMaterial.SetTexture("_EmissionMap", tex);
            JumbotronScreenMaterial.SetColor("_EmissionColor", new Color(1.45f, 1.45f, 1.45f, 1f));
        }

        private void BuildEmissiveMaterials()
        {
            EmissiveAmberMaterial = CreateEmissiveLitMaterial(
                "Mat_Arena_EmissiveAmber",
                new Color(1f, 0.58f, 0.15f, 1f),
                new Color(1.0f, 0.55f, 0.14f) * 1.35f);

            EmissiveCyanMaterial = CreateEmissiveLitMaterial(
                "Mat_Arena_EmissiveCyan",
                new Color(0.22f, 0.85f, 1f, 1f),
                new Color(0.22f, 0.85f, 1.0f) * 1.40f);

            EmissiveStadiumBlueMaterial = CreateEmissiveLitMaterial(
                "Mat_Arena_EmissiveStadiumBlue",
                new Color(0.14f, 0.58f, 1.0f, 1f),
                new Color(0.14f, 0.62f, 1.0f) * 1.35f);

            EmissiveCrimsonMaterial = CreateEmissiveLitMaterial(
                "Mat_Arena_EmissiveCrimson",
                new Color(1f, 0.18f, 0.18f, 1f),
                new Color(1.0f, 0.15f, 0.15f) * 1.40f);

            EmissiveLampMaterial = CreateEmissiveLitMaterial(
                "Mat_Arena_SodiumLampLens",
                new Color(0.95f, 0.90f, 0.82f, 1f),
                new Color(0.95f, 0.86f, 0.72f) * 1.55f);
        }

        /// <summary>
        /// Multi-layered volumetric god-ray textures (soft core + wide atmospheric halo) with smooth radial
        /// and longitudinal fade so spotlight shafts cut atmospherically through arena haze with zero hard edges.
        /// </summary>
        private void BuildVolumetricCones()
        {
            const int w = 128;
            const int h = 256;
            var tex = Track(new Texture2D(w, h, TextureFormat.RGBA32, true, false));
            tex.name = "Tex_Arena_VolumetricGodRay";
            var pixels = new Color32[w * h];

            for (int y = 0; y < h; y++)
            {
                float v = (float)y / (h - 1); // 0 = wide bottom near ring, 1 = top lamp emitter
                float verticalFade = Mathf.Pow(v, 1.25f) * (1f - SmoothThreshold(0.90f, 1.0f, v) * 0.45f);
                // Smooth bottom feather so cone never clips sharply on floor
                verticalFade *= SmoothThreshold(0.0f, 0.22f, v);
                for (int x = 0; x < w; x++)
                {
                    float u = (float)x / w;
                    // Layered atmospheric dust-shaft streaks around the cone perimeter
                    float streak1 = 0.72f + 0.28f * Mathf.Sin(u * Mathf.PI * 10f);
                    float streak2 = 0.82f + 0.18f * Mathf.Cos(u * Mathf.PI * 22f + v * 1.4f);
                    float haze = 0.80f + 0.20f * Fbm(u * 4f, v * 3f, 2);
                    float a = Mathf.Clamp01(verticalFade * streak1 * streak2 * haze);
                    pixels[y * w + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.Apply(true, false);

            var unlit = FindUrpShader("Universal Render Pipeline/Unlit");

            VolumetricWarmCoreMaterial = Track(new Material(unlit));
            VolumetricWarmCoreMaterial.name = "Mat_Arena_VolumetricWarmCore";
            VolumetricWarmCoreMaterial.SetTexture("_BaseMap", tex);
            VolumetricWarmCoreMaterial.SetColor("_BaseColor", new Color(1.0f, 0.84f, 0.62f, 0.125f));
            ConfigureTransparentAdditive(VolumetricWarmCoreMaterial, true);

            VolumetricWarmHaloMaterial = Track(new Material(unlit));
            VolumetricWarmHaloMaterial.name = "Mat_Arena_VolumetricWarmHalo";
            VolumetricWarmHaloMaterial.SetTexture("_BaseMap", tex);
            VolumetricWarmHaloMaterial.SetColor("_BaseColor", new Color(1.0f, 0.76f, 0.46f, 0.058f));
            ConfigureTransparentAdditive(VolumetricWarmHaloMaterial, true);

            VolumetricCyanCoreMaterial = Track(new Material(unlit));
            VolumetricCyanCoreMaterial.name = "Mat_Arena_VolumetricCyanCore";
            VolumetricCyanCoreMaterial.SetTexture("_BaseMap", tex);
            VolumetricCyanCoreMaterial.SetColor("_BaseColor", new Color(0.24f, 0.86f, 1.0f, 0.105f));
            ConfigureTransparentAdditive(VolumetricCyanCoreMaterial, true);

            VolumetricCyanHaloMaterial = Track(new Material(unlit));
            VolumetricCyanHaloMaterial.name = "Mat_Arena_VolumetricCyanHalo";
            VolumetricCyanHaloMaterial.SetTexture("_BaseMap", tex);
            VolumetricCyanHaloMaterial.SetColor("_BaseColor", new Color(0.16f, 0.72f, 1.0f, 0.048f));
            ConfigureTransparentAdditive(VolumetricCyanHaloMaterial, true);
        }

        /// <summary>
        /// Deep glossy jet-black motor-oil puddle material (#07090D, zero bright emission) with subtle
        /// dark indigo/amber thin-film swirl so ring markings peek through realistic wet black oil slicks.
        /// </summary>
        private void BuildOilPuddleMaterial()
        {
            const int size = 512;
            var albedo = Track(new Texture2D(size, size, TextureFormat.RGBA32, true, false));
            albedo.name = "Tex_Arena_OilSlickPuddle";

            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                float py = (v - 0.5f) * 2f;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float px = (u - 0.5f) * 2f;
                    float angle = Mathf.Atan2(py, px);
                    float wobble = 0.14f * Mathf.Sin(angle * 3f + 0.7f)
                                 + 0.09f * Mathf.Cos(angle * 5f - 1.2f)
                                 + 0.05f * Mathf.Sin(angle * 7f + 2.1f);
                    float r = Mathf.Sqrt(px * px + py * py) + wobble;

                    // Translucent alpha (~0.82 core fading smoothly to 0) so painted deck lines subtly show beneath
                    float alpha = (1f - SmoothThreshold(0.50f, 0.88f, r)) * 0.82f;
                    float edgeFilm = SmoothThreshold(0.35f, 0.72f, r) * (1f - SmoothThreshold(0.76f, 0.90f, r));

                    // Very subtle dark indigo / warm amber motor-oil swirl (zero bright cyan/turquoise fill!)
                    float swirl = 0.5f + 0.5f * Mathf.Sin((px * 3.0f + py * 2.5f + Fbm(u * 5f, v * 5f, 3) * 3.6f) * Mathf.PI);
                    Color jetBlackOil = new Color(0.027f, 0.035f, 0.051f, alpha); // #07090D
                    Color subtleFilmTint = Color.Lerp(
                        new Color(0.055f, 0.045f, 0.095f, alpha), // muted dark indigo
                        new Color(0.095f, 0.068f, 0.035f, alpha), // muted warm oil amber
                        swirl);

                    Color finalCol = Color.Lerp(jetBlackOil, subtleFilmTint, edgeFilm * 0.45f);
                    finalCol.a = alpha;
                    pixels[y * size + x] = finalCol;
                }
            }

            albedo.SetPixels32(pixels);
            albedo.wrapMode = TextureWrapMode.Clamp;
            albedo.anisoLevel = 8;
            albedo.Apply(true, false);

            OilPuddleMaterial = CreateLitMaterial("Mat_Arena_OilSlickPuddle", Color.white, 0.25f, 0.94f);
            OilPuddleMaterial.SetTexture("_BaseMap", albedo);
            ConfigureTransparentAlpha(OilPuddleMaterial, false);
        }

        private void BuildHazardParticleMaterials()
        {
            var softCircle = Track(CreateSoftRadialTexture(64, 1.8f, "Tex_Arena_SoftParticle"));
            var rainStreak = Track(CreateStreakTexture(32, 128, "Tex_Arena_RainStreak"));
            var ringTex = Track(CreateRingTexture(64, "Tex_Arena_RainSplash"));

            var partShader = FindUrpShader("Universal Render Pipeline/Particles/Unlit", "Universal Render Pipeline/Unlit");

            DustParticleMaterial = Track(new Material(partShader));
            DustParticleMaterial.name = "Mat_Arena_DustMote";
            DustParticleMaterial.SetTexture("_BaseMap", softCircle);
            DustParticleMaterial.SetColor("_BaseColor", new Color(1.15f, 0.96f, 0.76f, 0.72f));
            ConfigureTransparentAdditive(DustParticleMaterial, true);

            RainParticleMaterial = Track(new Material(partShader));
            RainParticleMaterial.name = "Mat_Arena_RainStreak";
            RainParticleMaterial.SetTexture("_BaseMap", rainStreak);
            RainParticleMaterial.SetColor("_BaseColor", new Color(0.95f, 1.15f, 1.35f, 0.74f));
            ConfigureTransparentAdditive(RainParticleMaterial, true);

            MistParticleMaterial = Track(new Material(partShader));
            MistParticleMaterial.name = "Mat_Arena_FloorMist";
            MistParticleMaterial.SetTexture("_BaseMap", softCircle);
            MistParticleMaterial.SetColor("_BaseColor", new Color(0.58f, 0.72f, 0.86f, 0.28f));
            ConfigureTransparentAlpha(MistParticleMaterial, true);

            SplashParticleMaterial = Track(new Material(partShader));
            SplashParticleMaterial.name = "Mat_Arena_RainSplash";
            SplashParticleMaterial.SetTexture("_BaseMap", ringTex);
            SplashParticleMaterial.SetColor("_BaseColor", new Color(0.85f, 1.05f, 1.25f, 0.68f));
            ConfigureTransparentAdditive(SplashParticleMaterial, true);
        }

        /// <summary>
        /// Compact 5x7 bitmap font stamper for procedural LED stadium ribbons and Jumbotron headers.
        /// </summary>
        private static void StampBitmapText(Color32[] pixels, int texW, int texH, string text,
            int startX, int startY, int pixelScale, Color color, bool ledDots)
        {
            if (string.IsNullOrEmpty(text)) return;
            int cursorX = startX;
            int charAdvance = 6 * pixelScale;

            for (int cIdx = 0; cIdx < text.Length; cIdx++)
            {
                char ch = char.ToUpperInvariant(text[cIdx]);
                byte[] rows = GetGlyph5x7(ch);
                if (rows != null)
                {
                    for (int row = 0; row < 7; row++)
                    {
                        byte bits = rows[row];
                        for (int col = 0; col < 5; col++)
                        {
                            if ((bits & (1 << (4 - col))) == 0) continue;
                            for (int sy = 0; sy < pixelScale; sy++)
                            {
                                for (int sx = 0; sx < pixelScale; sx++)
                                {
                                    if (ledDots && (sx == pixelScale - 1 || sy == pixelScale - 1)) continue;
                                    int px = cursorX + col * pixelScale + sx;
                                    int py = startY + (6 - row) * pixelScale + sy;
                                    if (px >= 0 && px < texW && py >= 0 && py < texH)
                                    {
                                        pixels[py * texW + px] = color;
                                    }
                                }
                            }
                        }
                    }
                }
                cursorX += charAdvance;
                if (cursorX >= texW - charAdvance) break;
            }
        }

        private static byte[] GetGlyph5x7(char c)
        {
            switch (c)
            {
                case 'A': return new byte[] { 0x0E, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'B': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x11, 0x11, 0x1E };
                case 'C': return new byte[] { 0x0E, 0x11, 0x10, 0x10, 0x10, 0x11, 0x0E };
                case 'D': return new byte[] { 0x1E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x1E };
                case 'E': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F };
                case 'G': return new byte[] { 0x0E, 0x11, 0x10, 0x17, 0x11, 0x11, 0x0F };
                case 'H': return new byte[] { 0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'I': return new byte[] { 0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x1F };
                case 'L': return new byte[] { 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x1F };
                case 'N': return new byte[] { 0x11, 0x19, 0x15, 0x13, 0x11, 0x11, 0x11 };
                case 'O': return new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E };
                case 'R': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11 };
                case 'S': return new byte[] { 0x0F, 0x10, 0x10, 0x0E, 0x01, 0x01, 0x1E };
                case 'T': return new byte[] { 0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04 };
                case 'U': return new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E };
                case 'V': return new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x0A, 0x04 };
                case 'W': return new byte[] { 0x11, 0x11, 0x11, 0x15, 0x15, 0x1B, 0x11 };
                case 'Y': return new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x04, 0x04, 0x04 };
                case '/': return new byte[] { 0x01, 0x02, 0x02, 0x04, 0x08, 0x08, 0x10 };
                default:  return null;
            }
        }

        private static Texture2D CreateSoftRadialTexture(int size, float power, string name)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            tex.name = name;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float py = ((float)y / (size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float px = ((float)x / (size - 1)) * 2f - 1f;
                    float d = Mathf.Clamp01(1f - Mathf.Sqrt(px * px + py * py));
                    float a = Mathf.Pow(d, power);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateStreakTexture(int width, int height, string name)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
            tex.name = name;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = (float)y / (height - 1);
                float vy = Mathf.Sin(v * Mathf.PI);
                for (int x = 0; x < width; x++)
                {
                    float px = ((float)x / (width - 1)) * 2f - 1f;
                    float vx = Mathf.Clamp01(1f - Mathf.Abs(px));
                    float a = Mathf.Pow(vx, 2.0f) * Mathf.Pow(vy, 0.75f);
                    pixels[y * width + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateRingTexture(int size, string name)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            tex.name = name;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float py = ((float)y / (size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float px = ((float)x / (size - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(px * px + py * py);
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(r - 0.72f) / 0.16f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, ring * ring);
                }
            }
            tex.SetPixels32(pixels);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false, false);
            return tex;
        }

        private static void BakeNormalFromHeight(float[] heightMap, int size, float strength, Texture2D target)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;

                    float hl = heightMap[y * size + xm];
                    float hr = heightMap[y * size + xp];
                    float hd = heightMap[ym * size + x];
                    float hu = heightMap[yp * size + x];

                    Vector3 n = new Vector3((hl - hr) * strength, (hd - hu) * strength, 1f).normalized;
                    pixels[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }
            target.SetPixels32(pixels);
            target.wrapMode = TextureWrapMode.Repeat;
            target.anisoLevel = 8;
            target.Apply(true, false);
        }

        private static float SmoothThreshold(float low, float high, float value)
        {
            float t = Mathf.InverseLerp(low, high, value);
            return t * t * (3f - 2f * t);
        }

        private static float Fbm(float x, float y, int octaves)
        {
            float sum = 0f;
            float amp = 0.5f;
            float freq = 1f;
            float norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Mathf.PerlinNoise(x * freq, y * freq) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2.05f;
            }
            return sum / Mathf.Max(0.0001f, norm);
        }
    }
}
