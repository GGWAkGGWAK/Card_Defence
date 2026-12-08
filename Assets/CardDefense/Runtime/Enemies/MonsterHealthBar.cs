using UnityEngine;

namespace CardDefense.Enemies
{
    public sealed class MonsterHealthBar : MonoBehaviour
    {
        private static readonly System.Collections.Generic.List<MonsterHealthBar> visibleBars =
            new System.Collections.Generic.List<MonsterHealthBar>(128);
        private float visibilityCheck;
        private static int bossLayoutFrame = -1;
        private Camera viewCamera;
        public bool IsBarVisible => frameRenderer != null && frameRenderer.enabled;
        private static Sprite sharedSprite;
        private GameObject root;
        private SpriteRenderer frameRenderer;
        private SpriteRenderer backgroundRenderer;
        private SpriteRenderer fillRenderer;
        private TextMesh nameLabel;
        private TextMesh typeIcon;
        private MeshRenderer nameRenderer;
        private MeshRenderer iconRenderer;
        private Vector3 worldOffset;
        public Transform DisplayRoot => root != null ? root.transform : null;
        private MonsterArchetype archetype;
        private Color healthyColor;
        private float barWidth;
        private float barHeight;

        public string DisplayName { get; private set; }
        public float DisplayedNormalizedHealth { get; private set; }
        public Color CurrentBarColor => fillRenderer != null ? fillRenderer.color : Color.clear;
        public bool IsBossStyle => archetype == MonsterArchetype.Boss;

        private void Awake()
        {
            root = new GameObject("HealthBar");
            // A world-space sibling must not inherit spawn/hit/death squash (including zero scale).
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            frameRenderer = CreatePart("Frame", root.transform,
                new Color(0.88f, 0.78f, 0.46f, 0.98f));
            backgroundRenderer = CreatePart("Background", root.transform,
                new Color(0.025f, 0.035f, 0.045f, 0.96f));
            fillRenderer = CreatePart("Fill", root.transform, Color.green);
            nameLabel = CreateText("TypeName", root.transform, 28, 0.065f);
            typeIcon = CreateText("TypeIcon", root.transform, 31, 0.075f);
            nameRenderer = nameLabel.GetComponent<MeshRenderer>();
            iconRenderer = typeIcon.GetComponent<MeshRenderer>();
            root.SetActive(false);
        }

        private void LateUpdate()
        {
            if (root == null || !root.activeSelf) return;
            if (IsBossStyle) LayoutBossDisplays();
            else ResetDisplayTransform();
            int baseOrder = 200 - Mathf.RoundToInt(transform.position.y * 10f);
            frameRenderer.sortingOrder = baseOrder + 3;
            backgroundRenderer.sortingOrder = baseOrder + 4;
            fillRenderer.sortingOrder = baseOrder + 5;
            nameRenderer.sortingOrder = baseOrder + 6;
            iconRenderer.sortingOrder = baseOrder + 7;
            if (Time.unscaledTime >= visibilityCheck)
            {
                visibilityCheck = Time.unscaledTime + 0.15f;
                RefreshVisibility();
            }
        }

        private void ResetDisplayTransform()
        {
            root.transform.rotation = Quaternion.identity;
            root.transform.position = transform.position + worldOffset;
            root.transform.localScale = Vector3.one;
        }

        private Bounds GetDisplayBounds()
        {
            Bounds bounds = frameRenderer.bounds;
            bounds.Encapsulate(nameRenderer.bounds);
            bounds.Encapsulate(iconRenderer.bounds);
            return bounds;
        }

        private Rect GetViewportBounds()
        {
            Bounds bounds = GetDisplayBounds();
            Vector3 min = viewCamera.WorldToViewportPoint(bounds.min);
            Vector3 max = viewCamera.WorldToViewportPoint(bounds.max);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static void LayoutBossDisplays()
        {
            if (bossLayoutFrame == Time.frameCount) return;
            bossLayoutFrame = Time.frameCount;
            // Registration order is stable for each spawn; layout once per rendered frame,
            // independent of MonoBehaviour update order and the gameplay speed setting.
            for (int i = 0; i < visibleBars.Count; i++)
            {
                var bar = visibleBars[i];
                if (bar == null || !bar.IsBossStyle || bar.root == null || !bar.root.activeSelf) continue;
                bar.ResetDisplayTransform();
                bar.KeepBossDisplayInsideCombatArea();
                if (bar.viewCamera == null || !bar.viewCamera.orthographic) continue;
                Rect original = bar.GetViewportBounds();
                float step = original.height + 0.008f;
                for (int candidate = 0; candidate < 65; candidate++)
                {
                    int row = (candidate + 1) / 2;
                    float offset = row * step * (candidate % 2 == 0 ? 1f : -1f);
                    Rect target = original;
                    target.y += offset;
                    if (target.yMin < 0.2299f || target.yMax > 0.7601f) continue;
                    bool overlaps = false;
                    for (int j = 0; j < i; j++)
                    {
                        var previous = visibleBars[j];
                        if (previous == null || !previous.IsBossStyle || previous.root == null ||
                            !previous.root.activeSelf || previous.viewCamera != bar.viewCamera) continue;
                        Rect occupied = previous.GetViewportBounds();
                        occupied.yMin -= 0.004f;
                        occupied.yMax += 0.004f;
                        if (target.Overlaps(occupied)) { overlaps = true; break; }
                    }
                    if (overlaps) continue;
                    Vector3 anchor = bar.viewCamera.WorldToViewportPoint(bar.root.transform.position);
                    anchor.y += offset;
                    bar.root.transform.position = bar.viewCamera.ViewportToWorldPoint(anchor);
                    break;
                }
            }
        }

        private void RefreshVisibility()
        {
            bool dense = visibleBars.Count >= 24;
            bool show = IsBossStyle || !dense || DisplayedNormalizedHealth < 0.999f;
            if (show && dense && !IsBossStyle)
            {
                for (int i = 0; i < visibleBars.Count; i++)
                {
                    var other = visibleBars[i];
                    if (other == null || other == this ||
                        (!other.IsBossStyle && other.DisplayedNormalizedHealth >= 0.999f)) continue;
                    Vector3 delta = (other.transform.position + other.worldOffset) - (transform.position + worldOffset);
                    if (Mathf.Abs(delta.x) > 1.25f || Mathf.Abs(delta.y) > 0.32f) continue;
                    if (other.IsBossStyle || other.GetInstanceID() < GetInstanceID()) { show = false; break; }
                }
            }
            if (viewCamera == null) viewCamera = Camera.main;
            if (viewCamera != null && !IsBossStyle)
            {
                Vector3 screen = viewCamera.WorldToViewportPoint(root.transform.position);
                show &= screen.y > 0.23f && screen.y < 0.76f;
            }
            frameRenderer.enabled = backgroundRenderer.enabled = fillRenderer.enabled = show;
            nameRenderer.enabled = iconRenderer.enabled = show && (!dense || IsBossStyle);
        }

        private void KeepBossDisplayInsideCombatArea()
        {
            if (viewCamera == null) viewCamera = Camera.main;
            if (viewCamera == null || !viewCamera.orthographic) return;

            // Reserve the top HUD and bottom actions. Include the name and icon, not just the bar.
            Bounds bounds = frameRenderer.bounds;
            bounds.Encapsulate(nameRenderer.bounds);
            bounds.Encapsulate(iconRenderer.bounds);
            Vector3 lower = viewCamera.WorldToViewportPoint(bounds.min);
            Vector3 upper = viewCamera.WorldToViewportPoint(bounds.max);
            float width = Mathf.Abs(upper.x - lower.x);
            float height = Mathf.Abs(upper.y - lower.y);
            float fit = Mathf.Min(1f, 0.92f / Mathf.Max(width, 0.001f),
                0.53f / Mathf.Max(height, 0.001f));
            root.transform.localScale = Vector3.one * fit;
            bounds = frameRenderer.bounds;
            bounds.Encapsulate(nameRenderer.bounds);
            bounds.Encapsulate(iconRenderer.bounds);
            lower = viewCamera.WorldToViewportPoint(bounds.min);
            upper = viewCamera.WorldToViewportPoint(bounds.max);
            float dx = lower.x < 0.04f ? 0.04f - lower.x : upper.x > 0.96f ? 0.96f - upper.x : 0f;
            float dy = lower.y < 0.23f ? 0.23f - lower.y : upper.y > 0.76f ? 0.76f - upper.y : 0f;
            Vector3 current = viewCamera.WorldToViewportPoint(root.transform.position);
            root.transform.position = viewCamera.ViewportToWorldPoint(current + new Vector3(dx, dy, 0f));
        }

        public void Show(MonsterArchetype style)
        {
            if (root == null) return;
            archetype = style;
            if (!visibleBars.Contains(this)) visibleBars.Add(this);
            bossLayoutFrame = -1;
            visibilityCheck = 0f;
            DisplayName = GetDisplayName(style);
            healthyColor = GetHealthyColor(style);
            barWidth = style == MonsterArchetype.Boss ? 1.42f :
                style == MonsterArchetype.Tank ? 1.12f : 0.96f;
            barHeight = style == MonsterArchetype.Boss ? 0.13f : 0.09f;

            worldOffset = style == MonsterArchetype.Boss
                ? new Vector3(0f, 1.05f, -0.2f)
                : style == MonsterArchetype.Tank
                    ? new Vector3(0f, 0.75f, -0.2f)
                    : new Vector3(0f, 0.69f, -0.2f);
            root.transform.localScale = Vector3.one;
            frameRenderer.transform.localScale = new Vector3(barWidth + 0.1f, barHeight + 0.075f, 1f);
            backgroundRenderer.transform.localScale = new Vector3(barWidth + 0.04f, barHeight + 0.025f, 1f);

            typeIcon.text = GetTypeIcon(style);
            typeIcon.color = healthyColor;
            typeIcon.transform.localPosition = new Vector3(-barWidth * 0.62f, 0.02f, -0.03f);
            nameLabel.color = style == MonsterArchetype.Boss
                ? new Color(1f, 0.8f, 0.28f, 1f)
                : new Color(0.94f, 0.97f, 1f, 1f);
            nameLabel.transform.localPosition = new Vector3(0f, barHeight + 0.14f, -0.03f);
            nameLabel.gameObject.SetActive(style != MonsterArchetype.Normal);
            root.SetActive(true);
            SetHealth(1f);
            LateUpdate();
        }

        public void SetHealth(float normalized)
        {
            if (fillRenderer == null) return;
            DisplayedNormalizedHealth = Mathf.Clamp01(normalized);
            float visibleWidth = barWidth * DisplayedNormalizedHealth;
            fillRenderer.transform.localScale = new Vector3(visibleWidth, barHeight, 1f);
            fillRenderer.transform.localPosition = new Vector3((visibleWidth - barWidth) * 0.5f, 0f, -0.02f);
            Color dangerColor = DisplayedNormalizedHealth <= 0.3f
                ? new Color(1f, 0.12f, 0.08f, 1f)
                : new Color(1f, 0.68f, 0.12f, 1f);
            float healthyBlend = Mathf.InverseLerp(0.2f, 0.72f, DisplayedNormalizedHealth);
            fillRenderer.color = Color.Lerp(dangerColor, healthyColor, healthyBlend);

            if (nameLabel != null && archetype != MonsterArchetype.Normal)
            {
                string percent = Mathf.CeilToInt(DisplayedNormalizedHealth * 100f) + "%";
                nameLabel.text = archetype == MonsterArchetype.Boss
                    ? "★ " + DisplayName + "  " + percent
                    : DisplayName + "  " + percent;
            }
        }

        public void Hide()
        {
            visibleBars.Remove(this);
            bossLayoutFrame = -1;
            if (root != null) root.SetActive(false);
        }

        private void OnDisable() { Hide(); }

        private void OnDestroy()
        {
            if (root != null) Destroy(root);
        }

        private static SpriteRenderer CreatePart(string name, Transform parent, Color color)
        {
            GameObject part = new GameObject(name);
            part.transform.SetParent(parent, false);
            SpriteRenderer renderer = part.AddComponent<SpriteRenderer>();
            renderer.sprite = GetSharedSprite();
            renderer.color = color;
            return renderer;
        }

        private static TextMesh CreateText(string name, Transform parent, int fontSize, float size)
        {
            GameObject textObject = new GameObject(name);
            textObject.transform.SetParent(parent, false);
            TextMesh text = textObject.AddComponent<TextMesh>();
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontStyle = FontStyle.Bold;
            text.fontSize = fontSize;
            text.characterSize = size;
            return text;
        }

        private static string GetDisplayName(MonsterArchetype style)
        {
            switch (style)
            {
                case MonsterArchetype.Fast: return "신속";
                case MonsterArchetype.Tank: return "중장";
                case MonsterArchetype.Gold: return "황금";
                case MonsterArchetype.Boss: return "운명의 수호자";
                default: return "일반";
            }
        }

        private static string GetTypeIcon(MonsterArchetype style)
        {
            switch (style)
            {
                case MonsterArchetype.Fast: return ">>";
                case MonsterArchetype.Tank: return "■";
                case MonsterArchetype.Gold: return "G";
                case MonsterArchetype.Boss: return "★";
                default: return string.Empty;
            }
        }

        private static Color GetHealthyColor(MonsterArchetype style)
        {
            switch (style)
            {
                case MonsterArchetype.Fast: return new Color(0.1f, 0.88f, 1f, 1f);
                case MonsterArchetype.Tank: return new Color(1f, 0.46f, 0.16f, 1f);
                case MonsterArchetype.Gold: return new Color(1f, 0.82f, 0.08f, 1f);
                case MonsterArchetype.Boss: return new Color(0.96f, 0.16f, 0.7f, 1f);
                default: return new Color(0.18f, 0.92f, 0.36f, 1f);
            }
        }

        private static Sprite GetSharedSprite()
        {
            if (sharedSprite != null) return sharedSprite;
            Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.name = "HealthBarPixel";
            texture.SetPixel(0, 0, Color.white);
            texture.Apply(false, true);
            sharedSprite = Sprite.Create(texture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            sharedSprite.name = "HealthBarSprite";
            return sharedSprite;
        }
    }
}
