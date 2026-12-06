using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Steelbond.UI
{
    public static class SteelbondUiTheme
    {
        public static readonly Color BgGlass = new Color(0.043f, 0.059f, 0.086f, 0.86f);
        public static readonly Color BgGlassStrong = new Color(0.035f, 0.049f, 0.075f, 0.94f);
        public static readonly Color BgCard = new Color(0.078f, 0.106f, 0.149f, 0.92f);
        public static readonly Color BgButton = new Color(0.114f, 0.157f, 0.220f, 0.95f);
        public static readonly Color BgButtonActive = new Color(0.110f, 0.340f, 0.455f, 0.98f);
        public static readonly Color BgTrack = new Color(0.031f, 0.043f, 0.063f, 0.96f);

        public static readonly Color BorderSteel = new Color(0.243f, 0.329f, 0.439f, 0.85f);
        public static readonly Color AccentCyan = new Color(0.094f, 0.878f, 1.000f, 1.00f);
        public static readonly Color AccentCobalt = new Color(0.145f, 0.365f, 0.565f, 1.00f);
        public static readonly Color AccentAmber = new Color(0.961f, 0.651f, 0.137f, 1.00f);
        public static readonly Color AccentCrimson = new Color(1.000f, 0.231f, 0.278f, 1.00f);

        public static readonly Color StatusHealthy = new Color(0.180f, 0.898f, 0.553f, 1.00f);
        public static readonly Color StatusWarning = new Color(0.961f, 0.725f, 0.145f, 1.00f);
        public static readonly Color StatusCritical = new Color(1.000f, 0.255f, 0.302f, 1.00f);
        public static readonly Color CapDegradedFill = new Color(0.32f, 0.13f, 0.16f, 0.78f);

        public static readonly Color TextPrimary = new Color(0.953f, 0.969f, 0.984f, 1.00f);
        public static readonly Color TextSecondary = new Color(0.655f, 0.733f, 0.820f, 1.00f);
        public static readonly Color TextMuted = new Color(0.455f, 0.533f, 0.627f, 1.00f);

        public static Color GetIntegrityColor(float integrityPercent)
        {
            if (integrityPercent >= 65f) return StatusHealthy;
            if (integrityPercent >= 32f) return StatusWarning;
            return StatusCritical;
        }
    }

    public class UiHoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public event Action<bool> OnHoldChanged;
        public event Action OnPressedOnce;

        private bool _isHeld;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!_isHeld)
            {
                _isHeld = true;
                OnHoldChanged?.Invoke(true);
            }
            OnPressedOnce?.Invoke();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            Release();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            Release();
        }

        private void OnDisable()
        {
            Release();
        }

        private void Release()
        {
            if (_isHeld)
            {
                _isHeld = false;
                OnHoldChanged?.Invoke(false);
            }
        }
    }

    public static class SteelbondUiPrimitives
    {
        private static Font _cachedUiFont;
        private static Sprite _chamferPanelSprite;
        private static Sprite _chamferFillSprite;
        private static Sprite _whiteSprite;
        private static Sprite _circleSprite;

        public static Font GetVietnameseFont()
        {
            if (_cachedUiFont != null) return _cachedUiFont;

            try
            {
                _cachedUiFont = Font.CreateDynamicFontFromOSFont(
                    new[] { "Segoe UI", "Tahoma", "Arial", "DejaVu Sans" }, 24);
            }
            catch (Exception)
            {
                _cachedUiFont = null;
            }

            if (_cachedUiFont == null)
            {
                _cachedUiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            return _cachedUiFont;
        }

        public static Sprite GetWhiteSprite()
        {
            if (_whiteSprite != null) return _whiteSprite;

            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false)
            {
                name = "SB_UI_White",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[16];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(px);
            tex.Apply(false, true);

            _whiteSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
            return _whiteSprite;
        }

        public static Sprite GetChamferPanelSprite()
        {
            if (_chamferPanelSprite != null) return _chamferPanelSprite;
            _chamferPanelSprite = BuildChamferSprite(64, 9, 2, true, "SB_UI_ChamferPanel");
            return _chamferPanelSprite;
        }

        public static Sprite GetChamferFillSprite()
        {
            if (_chamferFillSprite != null) return _chamferFillSprite;
            _chamferFillSprite = BuildChamferSprite(48, 7, 0, false, "SB_UI_ChamferFill");
            return _chamferFillSprite;
        }

        public static Sprite GetCircleSprite()
        {
            if (_circleSprite != null) return _circleSprite;

            const int size = 48;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "SB_UI_Circle",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            float half = (size - 1) * 0.5f;
            float radius = half - 1.5f;
            var pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(radius - dist + 1f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            _circleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _circleSprite;
        }

        private static Sprite BuildChamferSprite(int size, int chamfer, int borderPx, bool includeBorderTint, string texName)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = texName,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int dx = Mathf.Min(x, size - 1 - x);
                    int dy = Mathf.Min(y, size - 1 - y);
                    int cornerSum = dx + dy;

                    float alpha = 1f;
                    if (cornerSum < chamfer)
                    {
                        alpha = Mathf.Clamp01(cornerSum - (chamfer - 1.25f));
                    }

                    bool isBorder = borderPx > 0 &&
                                    (dx < borderPx || dy < borderPx || cornerSum < chamfer + borderPx);

                    if (alpha <= 0.001f)
                    {
                        pixels[y * size + x] = new Color(0f, 0f, 0f, 0f);
                    }
                    else if (includeBorderTint && isBorder)
                    {
                        // Subtle bright edge highlight baked into white sprite so tinting looks metallic
                        pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                    }
                    else
                    {
                        float shade = includeBorderTint ? 0.82f : 1.0f;
                        pixels[y * size + x] = new Color(shade, shade, shade, alpha);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);

            int slice = chamfer + borderPx + 3;
            return Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(slice, slice, slice, slice));
        }

        public static Texture2D CreateCockpitFrameTexture(int width = 512, int height = 288)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "SB_CockpitHelmetFrame",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float ny = y / (float)(height - 1);
                float dyEdge = Mathf.Min(ny, 1f - ny);

                for (int x = 0; x < width; x++)
                {
                    float nx = x / (float)(width - 1);
                    float dxEdge = Mathf.Min(nx, 1f - nx);
                    float cx = Mathf.Abs(nx - 0.5f) * 2f; // 0 center .. 1 edge
                    float cy = Mathf.Abs(ny - 0.5f) * 2f;

                    // Angled steel helmet visor aperture leaving center 82% clear
                    float browMask = ny > 0.90f - 0.045f * (1f - cx) ? 1f : 0f;
                    float chinMask = ny < 0.08f + 0.04f * cx * cx ? 1f : 0f;
                    float sideMask = (dxEdge < 0.032f + 0.025f * cy) ? 1f : 0f;
                    float cornerMask = (cx + cy) > 1.72f ? 1f : 0f;

                    float frame = Mathf.Max(Mathf.Max(browMask, chinMask), Mathf.Max(sideMask, cornerMask));
                    float rimDist = Mathf.Min(dxEdge, dyEdge);

                    if (frame > 0.5f)
                    {
                        float bevel = (rimDist > 0.024f && rimDist < 0.042f) ? 0.16f : 0.045f;
                        pixels[y * width + x] = new Color(bevel, bevel * 1.15f, bevel * 1.35f, 0.88f);
                    }
                    else
                    {
                        // Subtle dark visor glass edge vignette
                        float r = Mathf.Sqrt(cx * cx * 0.75f + cy * cy);
                        float vig = Mathf.SmoothStep(0.68f, 1.12f, r) * 0.42f;
                        // Subtle cyan optical inner bezel line near corners
                        float bezelLine = Mathf.Abs((cx + cy) - 1.69f) < 0.012f ? 0.45f : 0f;
                        Color c = new Color(0.01f, 0.02f, 0.035f, vig);
                        if (bezelLine > 0f)
                        {
                            c = Color.Lerp(c, new Color(0.094f, 0.878f, 1.0f, 0.55f), bezelLine);
                        }
                        pixels[y * width + x] = c;
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        public static Texture2D CreateCrackedGlassTexture(int tier, int width = 768, int height = 432)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = $"SB_VisorCracks_T{tier}",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color[width * height];
            var rng = new System.Random(1337 + tier * 7919);

            // Keep heavy impact clusters around outer rim/corners so central 35% combat sightline stays crisp
            Vector2[] centers;
            int raysPerCenter;
            float maxLen;
            int ringCount;

            if (tier == 1)
            {
                centers = new[]
                {
                    new Vector2(width * 0.09f, height * 0.84f),
                    new Vector2(width * 0.91f, height * 0.18f)
                };
                raysPerCenter = 6;
                maxLen = width * 0.19f;
                ringCount = 2;
            }
            else if (tier == 2)
            {
                centers = new[]
                {
                    new Vector2(width * 0.89f, height * 0.82f),
                    new Vector2(width * 0.11f, height * 0.18f)
                };
                raysPerCenter = 8;
                maxLen = width * 0.26f;
                ringCount = 3;
            }
            else
            {
                centers = new[]
                {
                    new Vector2(width * 0.16f, height * 0.78f),
                    new Vector2(width * 0.84f, height * 0.24f),
                    new Vector2(width * 0.86f, height * 0.86f)
                };
                raysPerCenter = 9;
                maxLen = width * 0.31f;
                ringCount = 3;
            }

            Color crackLight = tier >= 3
                ? new Color(0.92f, 0.97f, 1.0f, 0.88f)
                : new Color(0.82f, 0.95f, 1.0f, 0.78f);
            Color crackDark = new Color(0.02f, 0.04f, 0.07f, 0.65f);

            foreach (var center in centers)
            {
                // Bullseye chip at impact origin
                DrawCircleCrack(pixels, width, height, center, 5f + tier * 1.6f, crackLight, 1.2f);

                float[] rayAngles = new float[raysPerCenter];
                for (int r = 0; r < raysPerCenter; r++)
                {
                    float angle = (r / (float)raysPerCenter) * Mathf.PI * 2f + (float)(rng.NextDouble() * 0.38 - 0.19);
                    rayAngles[r] = angle;
                    float len = maxLen * (0.45f + (float)rng.NextDouble() * 0.55f);

                    Vector2 p = center;
                    int segments = 6 + tier * 2;
                    float segLen = len / segments;
                    float curAngle = angle;

                    for (int s = 0; s < segments; s++)
                    {
                        curAngle += (float)(rng.NextDouble() * 0.34 - 0.17);
                        Vector2 next = p + new Vector2(Mathf.Cos(curAngle), Mathf.Sin(curAngle)) * segLen;
                        float thickness = Mathf.Lerp(1.35f + tier * 0.2f, 0.65f, s / (float)segments);
                        DrawCrackSegment(pixels, width, height, p + new Vector2(1.2f, -1.2f), next + new Vector2(1.2f, -1.2f), crackDark, thickness + 0.45f);
                        DrawCrackSegment(pixels, width, height, p, next, crackLight, thickness);

                        // Secondary fracture fork
                        if (s >= 1 && rng.NextDouble() < 0.40)
                        {
                            float forkAngle = curAngle + (rng.NextDouble() < 0.5 ? 0.52f : -0.52f);
                            Vector2 forkEnd = next + new Vector2(Mathf.Cos(forkAngle), Mathf.Sin(forkAngle)) * (segLen * 1.25f);
                            DrawCrackSegment(pixels, width, height, next, forkEnd, crackLight * new Color(1f, 1f, 1f, 0.64f), 0.85f);
                        }
                        p = next;
                    }
                }

                // Concentric spiderweb cross-fractures
                for (int ring = 1; ring <= ringCount; ring++)
                {
                    float rad = 16f + ring * (22f + tier * 5f);
                    for (int r = 0; r < raysPerCenter; r++)
                    {
                        if (rng.NextDouble() < 0.28) continue;
                        float a0 = rayAngles[r];
                        float a1 = rayAngles[(r + 1) % raysPerCenter];
                        Vector2 p0 = center + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * rad;
                        Vector2 p1 = center + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * (rad * (0.92f + (float)rng.NextDouble() * 0.16f));
                        DrawCrackSegment(pixels, width, height, p0 + new Vector2(1f, -1f), p1 + new Vector2(1f, -1f), crackDark * new Color(1f, 1f, 1f, 0.52f), 1.1f);
                        DrawCrackSegment(pixels, width, height, p0, p1, crackLight * new Color(1f, 1f, 1f, 0.74f), 0.9f);
                    }
                }
            }

            // Tier 3 adds subtle peripheral sensor-glitch scanlines
            if (tier >= 3)
            {
                for (int i = 0; i < 14; i++)
                {
                    int gy = rng.Next(24, height - 24);
                    int gx0 = (i % 2 == 0) ? rng.Next(0, width / 5) : rng.Next((width * 3) / 5, width - 120);
                    int gx1 = Mathf.Min(width - 1, gx0 + rng.Next(70, 180));
                    Color glitchCol = (i % 2 == 0)
                        ? new Color(1f, 0.22f, 0.28f, 0.30f)
                        : new Color(0.10f, 0.90f, 1.0f, 0.28f);
                    for (int x = gx0; x < gx1; x++)
                    {
                        BlendPixel(pixels, width, height, x, gy, glitchCol);
                        BlendPixel(pixels, width, height, x, gy + 1, glitchCol * new Color(1f, 1f, 1f, 0.45f));
                    }
                }
            }

            // Radial sightline attenuation: keep outer 65% rim crisp while softening any cracks entering the center 35%
            float invW = 1f / Mathf.Max(1, width - 1);
            float invH = 1f / Mathf.Max(1, height - 1);
            for (int y = 0; y < height; y++)
            {
                float cy = (y * invH - 0.5f) * 2f;
                for (int x = 0; x < width; x++)
                {
                    int idx = y * width + x;
                    if (pixels[idx].a <= 0.001f) continue;
                    float cx = (x * invW - 0.5f) * 2f;
                    float ellipseDist = Mathf.Sqrt(cx * cx * 0.85f + cy * cy * 1.10f);
                    float sightlineMask = Mathf.Lerp(0.24f, 1.0f, Mathf.SmoothStep(0.30f, 0.68f, ellipseDist));
                    pixels[idx].a *= sightlineMask;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static void DrawCircleCrack(Color[] pixels, int w, int h, Vector2 center, float radius, Color col, float thickness)
        {
            const int steps = 20;
            for (int i = 0; i < steps; i++)
            {
                float a0 = (i / (float)steps) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)steps) * Mathf.PI * 2f;
                Vector2 p0 = center + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * radius;
                Vector2 p1 = center + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * radius;
                DrawCrackSegment(pixels, w, h, p0, p1, col, thickness);
            }
        }

        private static void DrawCrackSegment(Color[] pixels, int w, int h, Vector2 a, Vector2 b, Color col, float thickness)
        {
            float dist = Vector2.Distance(a, b);
            int steps = Mathf.Max(2, Mathf.CeilToInt(dist * 1.4f));
            int rad = Mathf.CeilToInt(thickness);

            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float px = Mathf.Lerp(a.x, b.x, t);
                float py = Mathf.Lerp(a.y, b.y, t);
                int ix = Mathf.RoundToInt(px);
                int iy = Mathf.RoundToInt(py);

                for (int oy = -rad; oy <= rad; oy++)
                {
                    for (int ox = -rad; ox <= rad; ox++)
                    {
                        float d = Mathf.Sqrt(ox * ox + oy * oy);
                        if (d > thickness) continue;
                        float falloff = Mathf.Clamp01(1f - (d / Mathf.Max(0.5f, thickness)));
                        Color c = new Color(col.r, col.g, col.b, col.a * falloff);
                        BlendPixel(pixels, w, h, ix + ox, iy + oy, c);
                    }
                }
            }
        }

        private static void BlendPixel(Color[] pixels, int w, int h, int x, int y, Color src)
        {
            if (x < 0 || x >= w || y < 0 || y >= h || src.a <= 0.001f) return;
            int idx = y * w + x;
            Color dst = pixels[idx];
            float outA = src.a + dst.a * (1f - src.a);
            if (outA <= 0.0001f) return;
            pixels[idx] = new Color(
                (src.r * src.a + dst.r * dst.a * (1f - src.a)) / outA,
                (src.g * src.a + dst.g * dst.a * (1f - src.a)) / outA,
                (src.b * src.a + dst.b * dst.a * (1f - src.a)) / outA,
                outA);
        }

        public static RectTransform CreateRect(
            string name,
            Transform parent,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPos,
            Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            return rt;
        }

        public static RectTransform CreateStretchRect(
            string name,
            Transform parent,
            float left = 0f,
            float bottom = 0f,
            float right = 0f,
            float top = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static UnityEngine.UI.Image CreatePanel(
            string name,
            Transform parent,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPos,
            Vector2 sizeDelta,
            Color color,
            bool useChamfer = true,
            bool raycastTarget = false)
        {
            var rt = CreateRect(name, parent, anchorMin, anchorMax, pivot, anchoredPos, sizeDelta);
            var img = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            img.sprite = useChamfer ? GetChamferPanelSprite() : GetWhiteSprite();
            img.type = useChamfer ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            img.color = color;
            img.raycastTarget = raycastTarget;
            return img;
        }

        public static UnityEngine.UI.Text CreateText(
            string name,
            Transform parent,
            string content,
            int fontSize,
            Color color,
            TextAnchor alignment = TextAnchor.MiddleLeft,
            FontStyle fontStyle = FontStyle.Normal,
            bool addShadow = true)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var txt = go.AddComponent<UnityEngine.UI.Text>();
            txt.font = GetVietnameseFont();
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = fontStyle;
            txt.color = color;
            txt.alignment = alignment;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.supportRichText = true;
            txt.raycastTarget = false;

            if (addShadow)
            {
                var shadow = go.AddComponent<UnityEngine.UI.Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.72f);
                shadow.effectDistance = new Vector2(1.2f, -1.2f);
            }

            return txt;
        }

        public static UnityEngine.UI.Button CreateButton(
            string name,
            Transform parent,
            string label,
            int fontSize,
            Color bgColor,
            Color textColor,
            Action onClick,
            out UnityEngine.UI.Image bgImage,
            out UnityEngine.UI.Text labelText)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);

            bgImage = go.AddComponent<UnityEngine.UI.Image>();
            bgImage.sprite = GetChamferFillSprite();
            bgImage.type = UnityEngine.UI.Image.Type.Sliced;
            bgImage.color = bgColor;
            bgImage.raycastTarget = true;

            var outline = go.AddComponent<UnityEngine.UI.Outline>();
            outline.effectColor = new Color(SteelbondUiTheme.BorderSteel.r, SteelbondUiTheme.BorderSteel.g, SteelbondUiTheme.BorderSteel.b, 0.55f);
            outline.effectDistance = new Vector2(1f, -1f);

            var btn = go.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = bgImage;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.18f, 1.22f, 1.28f, 1f);
            colors.pressedColor = new Color(0.82f, 0.88f, 0.94f, 1f);
            colors.selectedColor = new Color(1.10f, 1.15f, 1.22f, 1f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.65f);
            colors.fadeDuration = 0.1f;
            btn.colors = colors;

            if (onClick != null)
            {
                btn.onClick.AddListener(() => onClick());
            }

            labelText = CreateText("Label", rt, label, fontSize, textColor, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            labelText.rectTransform.offsetMin = new Vector2(8f, 4f);
            labelText.rectTransform.offsetMax = new Vector2(-8f, -4f);

            return btn;
        }

        public static void SetButtonSelectedVisual(UnityEngine.UI.Image bgImage, UnityEngine.UI.Text labelText, bool selected, Color activeBg, Color inactiveBg)
        {
            if (bgImage != null)
            {
                bgImage.color = selected ? activeBg : inactiveBg;
            }
            if (labelText != null)
            {
                labelText.color = selected ? Color.white : SteelbondUiTheme.TextSecondary;
            }
        }
    }
}
