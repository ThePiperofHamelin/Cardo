using UnityEngine;
using UnityEngine.UI;

public class FilmOverlay : MonoBehaviour
{
    [Header("sidebars")]
    [SerializeField, Min(1f)] private float stripWidth = 46f;
    [SerializeField, Min(1f)] private float holeSpacing = 68f;
    [SerializeField, Min(1f)] private float scrollSpeed = 90f;

    [Header("dust")]
    [SerializeField, Range(0f,1f)] private float dustOpacity = 0.35f;
    [SerializeField, Min(0.05f)] private float dustInterval = 0.18f;
   
    private RawImage leftStrip;
    private RawImage rightStrip;
    private RawImage dustLayer;
    private Texture2D stripTexture;
    private Texture2D dustTexture;
    private float scrollOffset;
    private float dustTimer;

    private const int DustWidth = 512;
    private const int DustHeight = 288;
    private readonly Color32[] dustPixels = new Color32[DustWidth * DustHeight];    

    private void Awake()
    {
        stripTexture = MakeStripTexture();
        dustTexture = new Texture2D(DustWidth, DustHeight, TextureFormat.RGBA32, false);
        dustTexture.wrapMode = TextureWrapMode.Clamp;
        dustTexture.filterMode = FilterMode.Bilinear;

        dustLayer = MakeLayer("Dust and Scratches", dustTexture);
        SetRect(dustLayer.rectTransform, Vector2.zero, Vector2.one, Vector2.zero);

        leftStrip = MakeLayer("Left Film Strip", stripTexture);
        SetRect(leftStrip.rectTransform, Vector2.zero, Vector2.up, new Vector2(0f, 0.5f));

        rightStrip = MakeLayer("Right Film Strip", stripTexture);
        SetRect(rightStrip.rectTransform, Vector2.right, Vector2.one, new Vector2(1f, 0.5f));

        RefreshDust();
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float spacing = Mathf.Max(1f, holeSpacing);
        scrollOffset = Mathf.Repeat(scrollOffset + scrollSpeed * dt / spacing, 1f);

        leftStrip.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, stripWidth);
        rightStrip.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, stripWidth);

        float repeats = leftStrip.rectTransform.rect.height / spacing;
        Rect uv = new Rect(0f, -scrollOffset, 1f, repeats);
        leftStrip.uvRect = uv;
        rightStrip.uvRect = uv;

        dustLayer.color = new Color(1f, 1f, 1f, dustOpacity);
        dustTimer -= dt;
        if (dustTimer <= 0f)
            RefreshDust();
    }

    private RawImage MakeLayer(string layerName, Texture texture)
    {
        GameObject layer = new GameObject(layerName, typeof(RectTransform), typeof(RawImage));
        layer.transform.SetParent(transform, false);
        RawImage image = layer.GetComponent<RawImage>();
        image.texture = texture;
        image.raycastTarget = false;
        return image;
    }

    private static void SetRect(RectTransform rect, Vector2 min, Vector2 max, Vector2 pivot)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.pivot = pivot;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static Texture2D MakeStripTexture()
    {
        //draw 1 strip hole and repeat it along the vertical direction
        const int width = 48;
        const int height = 72;
        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Repeat;
        texture.filterMode = FilterMode.Bilinear;

        Color film = new Color32(10, 10, 10, 255);
        Color hole = new Color32(200, 200, 200, 255);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float dx = Mathf.Max(Mathf.Abs(x - 23.5f) - 9f, 0f);
                float dy = Mathf.Max(Mathf.Abs(y - 35.5f) - 12f, 0f);
                float edge = Mathf.Clamp01(5f - Mathf.Sqrt(dx * dx + dy * dy));
                texture.SetPixel(x, y, Color.Lerp(film, hole, edge));
            }
        }

        texture.Apply();
        return texture;
    }

    private void RefreshDust()
    {
        System.Array.Clear(dustPixels, 0, dustPixels.Length);

        // leave blank space
        int dots = Random.Range(0, 13);
        for (int i = 0; i < dots; i++)
        {
            int index = Random.Range(0, dustPixels.Length);
            dustPixels[index] = new Color32(255, 249, 232, 220);
        }

        // thin scratch
        if (Random.value < 0.35f)
        {
            int x = Random.Range(0, DustWidth);
            int length = Random.Range(20, 95);
            int startY = Random.Range(0, DustHeight - length);
            for (int y = startY; y < startY + length; y++)
            {
                if (Random.value > 0.15f)
                    dustPixels[y * DustWidth + x] = new Color32(255, 249, 232, 120);
            }
        }

        dustTexture.SetPixels32(dustPixels);
        dustTexture.Apply();
        dustTimer = dustInterval * Random.Range(0.7f, 1.4f);
    }

    private void OnDestroy()
    {
        if (stripTexture != null) Destroy(stripTexture);
        if (dustTexture != null) Destroy(dustTexture);
    }
}