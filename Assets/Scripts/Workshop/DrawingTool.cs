using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public enum DrawTool
{
    Pencil,     // primary color, thin, always on top
    Marker,     // secondary color, thicker, always under the pencil
    Eraser
}

public class DrawingTool : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IInitializePotentialDragHandler, IPointerEnterHandler, IPointerExitHandler
{
    [Header("refs")] // pencil buttons are optional (the note canvas only has the pencil and right click erase)
    [SerializeField] PencilButton primaryColorImage;
    [SerializeField] PencilButton secondaryColorImage; // marker
    [SerializeField] PencilButton eraserButton;
    Color primaryColor;
    Color secondaryColor;
    DrawTool currentTool = DrawTool.Pencil;

    [Header("canvas attributes")]
    [SerializeField] Image canvasBG;
    public RawImage canvasImage;
    public int textureSize = 256;
    public int smallBrushSize = 2;
    public int normalBrushSize = 4;
    public int bigBrushSize = 7;
    int currentBrushSize;
    public Color brushColor = Color.black;

    private Vector2Int lastPixelPos;
    [HideInInspector] public bool isDrawing = false;
    public System.Action strokeDone; // mouse let go after drawing

    [HideInInspector] public Texture2D drawingTexture;
    private Stack<Color[]> undoStack = new Stack<Color[]>();

    [HideInInspector] public bool developersMode = false;

    [Header("paper shape")] // optional (the note canvas has none). Random colored shape under the drawing (added with a button), the eraser and clear don't touch it
    [SerializeField] RawImage shapeImage; // same size as the canvas, behind it
    [SerializeField] Sprite[] shapeSprites; // texture has to be readable
    [SerializeField] float shapeFill = 0.55f; // longer side of the shape, part of the canvas
    [SerializeField] int shapeTextureSize = 512; // sharper than the drawing (it's stretched over the same area)
    [SerializeField] GameObject removeShapeButton; // only there while the canvas has a shape
    Texture2D shapeTexture;
    int shapeIndex = -1; // which shapeSprites one is on the canvas (the next random one is different)
    bool shapeShown;

    /// <summary>
    /// The paper shape is on the canvas (it becomes the third sprite layer)
    /// </summary>
    public bool HasShape => shapeImage != null && shapeShown && shapeTexture != null;

    [Header("brush cursor")]
    [SerializeField] Color eraserOutlineColor = Color.black;
    [SerializeField] float eraserOutlineWidth = 1.5f; // in screen pixels
    [SerializeField] Color markerOutlineColor = Color.black; // the marker color can be close to the drawing, the outline shows the brush edge
    [SerializeField] float markerOutlineWidth = 1.5f; // in screen pixels
    bool isHovered = false;
    Texture2D cursorTexture;

    void OnDisable()
    {
        isHovered = false;
        isDrawing = false;
        ResetCursor();
    }

    void OnEnable()
    {
        // Create a blank white texture
        drawingTexture = new Texture2D(textureSize, textureSize);
        ClearCanvas();

        // Assign the texture to the RawImage
        canvasImage.texture = drawingTexture;

        // setting default brush size
        currentBrushSize = smallBrushSize;

        // setting the colors
        SetCanvasColors(GameManager.instance.player.playerColor, GameManager.instance.managerUI.workshop.chosenSecondColor);
    }

    // === Paper shape ===
    /// <summary>
    /// Shape button: puts a random paper shape in a random color under the drawing, a different shape than the one there now
    /// </summary>
    public void AddRandomShape()
    {
        if (shapeImage == null) return;

        int index = Random.Range(0, shapeSprites.Length);
        if (shapeSprites.Length > 1 && HasShape && index == shapeIndex) index = (index + Random.Range(1, shapeSprites.Length)) % shapeSprites.Length;
        shapeIndex = index;

        Sprite shape = shapeSprites[index];
        AudioManager.instance.PlaySFX("PaperSFX");
        SetShapeTexture(MakeShapeTexture(shape.texture, shape.textureRect, Colors.instance.GetRandomColor(), shapeFill));
    }

    /// <summary>
    /// Remove shape button: no paper shape under the drawing
    /// </summary>
    public void RemoveShape()
    {
        if (shapeImage == null) return;

        AudioManager.instance.PlaySFX("PaperSFX");
        SetShapeTexture(null);
    }

    /// <summary>
    /// Puts the shape under the drawing (null = no shape)
    /// </summary>
    public void SetShape(Texture2D shape)
    {
        shapeIndex = -1;
        if (shapeImage != null) SetShapeTexture(shape);
    }

    /// <summary>
    /// Shape layer texture: the source area scaled to fit and centered, tinted with the color.
    /// Gallery shape layers are already canvas sized (fill 1, white tint)
    /// </summary>
    Texture2D MakeShapeTexture(Texture2D source, Rect sourceRect, Color tint, float fill)
    {
        int size = shapeTextureSize;
        float scale = fill * size / Mathf.Max(sourceRect.width, sourceRect.height);
        float offsetX = (size - sourceRect.width * scale) / 2f;
        float offsetY = (size - sourceRect.height * scale) / 2f;

        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float sourceX = (x + 0.5f - offsetX) / scale;
                float sourceY = (y + 0.5f - offsetY) / scale;
                if (sourceX < 0 || sourceY < 0 || sourceX >= sourceRect.width || sourceY >= sourceRect.height) { pixels[y * size + x] = Color.clear; continue; }

                pixels[y * size + x] = tint * source.GetPixelBilinear((sourceRect.x + sourceX) / source.width, (sourceRect.y + sourceY) / source.height);
            }
        }

        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.SetPixels(pixels);
        texture.Apply();
        return texture;
    }

    void SetShapeTexture(Texture2D texture)
    {
        // a new texture every time, the old one can already be a card's sprite
        shapeTexture = texture;
        shapeImage.texture = shapeTexture;
        ShowShape(texture != null);
    }

    void ShowShape(bool show)
    {
        shapeShown = show;
        shapeImage.enabled = show;
        if (removeShapeButton != null) removeShapeButton.SetActive(show);
    }

    public void SelectBrush(string brushSize)
    {
        switch (brushSize)
        {
            case "small": currentBrushSize = smallBrushSize; break;
            case "normal": currentBrushSize = normalBrushSize; break;
            case "big": currentBrushSize = bigBrushSize; break;
        }
    }

    public void SetCanvasColors(Color primaryCol, Color secondaryCol)
    {
        // getting drawing colors
        primaryColor = primaryCol;
        if (primaryColorImage != null) primaryColorImage.SetColor(primaryColor);

        secondaryColor = secondaryCol;
        if (secondaryColorImage != null) secondaryColorImage.SetColor(secondaryColor);

        // selecting main color
        SelectTool(DrawTool.Pencil);
    }

    // button callbacks (enums can't be passed from the inspector)
    public void SelectPencil() => SelectTool(DrawTool.Pencil);
    public void SelectMarker() => SelectTool(DrawTool.Marker);
    public void SelectEraser() => SelectTool(DrawTool.Eraser);

    void SelectTool(DrawTool tool)
    {
        currentTool = tool;
        brushColor = (tool == DrawTool.Marker) ? secondaryColor : primaryColor;

        if (primaryColorImage != null) primaryColorImage.SelectPencil(tool == DrawTool.Pencil, false);
        if (secondaryColorImage != null) secondaryColorImage.SelectPencil(tool == DrawTool.Marker, false);
        if (eraserButton != null) eraserButton.SelectPencil(tool == DrawTool.Eraser, false);

        if (isHovered) SetBrushCursor(tool);
    }

    int GetToolBrushSize(DrawTool tool)
    {
        switch (tool)
        {
            case DrawTool.Marker: return normalBrushSize;
            case DrawTool.Eraser: return bigBrushSize;
            default: return smallBrushSize;
        }
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        isDrawing = false;
        strokeDone?.Invoke();

        // back to the selected tool after a right click erase, or to the normal cursor if the stroke ended outside the canvas
        if (isHovered) SetBrushCursor(currentTool);
        else ResetCursor();
    }

    // without this small strokes are lost, OnDrag only starts after the pointer moves past the EventSystem drag threshold
    public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

    public void OnPointerEnter(PointerEventData eventData)
    {
        isHovered = true;
        if (!isDrawing) SetBrushCursor(currentTool);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovered = false;
        if (!isDrawing) ResetCursor(); // keep the brush cursor while a stroke continues outside the canvas
    }

    // === Brush cursor ===
    /// <summary>
    /// Builds a smooth circle cursor with the color and on-screen size of the tool's brush (the eraser is an outline,
    /// the marker has an outline around its color)
    /// </summary>
    void SetBrushCursor(DrawTool tool)
    {
        // a brush of radius r paints about 2r + 1 texels across
        float radius = (GetToolBrushSize(tool) + 0.5f) * GetScreenTexelSize();
        int size = Mathf.CeilToInt(radius * 2f) + 2;
        float center = size / 2f;
        bool isEraser = tool == DrawTool.Eraser;
        bool isMarker = tool == DrawTool.Marker;
        Color fill = isEraser ? eraserOutlineColor : new Color(brushColor.r, brushColor.g, brushColor.b, 1f);

        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // distance from the pixel center to the circle edge, used for soft (anti-aliased) edges
                float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(center, center));
                float alpha = Mathf.Clamp01(radius - distance + 0.5f);
                if (isEraser) alpha *= Mathf.Clamp01(distance - (radius - eraserOutlineWidth) + 0.5f); // only the ring
                Color color = fill;
                if (isMarker) color = Color.Lerp(fill, markerOutlineColor, Mathf.Clamp01(distance - (radius - markerOutlineWidth) + 0.5f));
                pixels[y * size + x] = new Color(color.r, color.g, color.b, color.a * alpha);
            }
        }

        if (cursorTexture != null) Destroy(cursorTexture);
        // linear: the project is in linear color space and the software cursor is drawn without the sRGB conversion,
        // so an sRGB texture came out darker (the light marker color looked like the pencil color)
        cursorTexture = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
        cursorTexture.SetPixels(pixels);
        cursorTexture.Apply();

        // software cursor: a hardware cursor gets scaled up to the system cursor size (small brushes looked huge)
        Cursor.SetCursor(cursorTexture, new Vector2(center, center), CursorMode.ForceSoftware);
    }

    void ResetCursor() => Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);

    /// <summary>
    /// How many screen pixels one texture pixel takes
    /// </summary>
    float GetScreenTexelSize()
    {
        RectTransform rectTransform = (RectTransform)transform;
        Canvas canvas = GetComponentInParent<Canvas>().rootCanvas;
        Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

        Vector3[] corners = new Vector3[4];
        rectTransform.GetWorldCorners(corners);
        float screenWidth = Vector2.Distance(RectTransformUtility.WorldToScreenPoint(cam, corners[0]), RectTransformUtility.WorldToScreenPoint(cam, corners[3]));
        return Mathf.Max(1f, screenWidth / textureSize);
    }

    public bool IsCanvasEmpty()
    {
        // 1. Grab all the pixels from the texture at once
        Color[] pixels = drawingTexture.GetPixels();

        // 2. Loop through every single pixel
        for (int i = 0; i < pixels.Length; i++)
        {
            // 3. If even ONE pixel is NOT our transparent background color...
            if (pixels[i] != Color.clear)
            {
                return false; // The canvas has been drawn on! It is NOT empty.
            }
        }

        // 4. If the loop finishes, it means every single pixel was Color.clear
        return true; // The canvas IS empty!
    }
    public void OnPointerDown(PointerEventData eventData)
    {
        // Ignore middle clicks or any other weird buttons
        if (eventData.button != PointerEventData.InputButton.Left && eventData.button != PointerEventData.InputButton.Right) return;

        // Save state for Undo
        undoStack.Push(drawingTexture.GetPixels());

        // right click always erases, left click uses the selected tool
        DrawTool activeTool = GetActiveTool(eventData);
        currentBrushSize = GetToolBrushSize(activeTool);
        if (activeTool != currentTool) SetBrushCursor(activeTool); // right click shows the eraser cursor

        if (TryGetPixelPosition(eventData, out Vector2Int currentPixel))
        {
            lastPixelPos = currentPixel;
            PaintPixels(currentPixel.x, currentPixel.y, GetToolColor(activeTool), activeTool == DrawTool.Marker);
            isDrawing = true;
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!isDrawing) return;

        DrawTool activeTool = GetActiveTool(eventData);

        if (TryGetPixelPosition(eventData, out Vector2Int currentPixel))
        {
            DrawLine(lastPixelPos, currentPixel, GetToolColor(activeTool), activeTool == DrawTool.Marker);
            lastPixelPos = currentPixel;
        }
    }

    DrawTool GetActiveTool(PointerEventData eventData) => (eventData.button == PointerEventData.InputButton.Right) ? DrawTool.Eraser : currentTool;

    Color GetToolColor(DrawTool tool) => (tool == DrawTool.Eraser) ? Color.clear : brushColor;

    // Helper function to turn a screen click into a Texture Pixel coordinate
    private bool TryGetPixelPosition(PointerEventData eventData, out Vector2Int pixelPos)
    {
        pixelPos = Vector2Int.zero;
        RectTransform rectTransform = GetComponent<RectTransform>();

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
        {
            float normalizedX = (localPoint.x - rectTransform.rect.x) / rectTransform.rect.width;
            float normalizedY = (localPoint.y - rectTransform.rect.y) / rectTransform.rect.height;

            pixelPos.x = Mathf.RoundToInt(normalizedX * textureSize);
            pixelPos.y = Mathf.RoundToInt(normalizedY * textureSize);
            return true;
        }
        return false;
    }

    public void UndoStroke()
    {
        if (undoStack.Count > 0)
        {
            // Pop the last saved pixel array and apply it
            Color[] previousState = undoStack.Pop();
            drawingTexture.SetPixels(previousState);
            drawingTexture.Apply();
        }
    }

    /// <summary>
    /// Replaces the drawing with two layer sprites (like the ones GetTextures makes), colored with the pencil and marker colors.
    /// The textures have to be readable
    /// </summary>
    public void LoadLayers(Sprite[] layers)
    {
        // so the loaded drawing can be undone
        undoStack.Push(drawingTexture.GetPixels());

        Color[] pixels = new Color[textureSize * textureSize];
        for (int y = 0; y < textureSize; y++)
        {
            for (int x = 0; x < textureSize; x++)
            {
                // pencil layer goes over the marker layer
                Color pixel = Color.clear;
                if (GetLayerAlpha(layers, 1, x, y) >= 0.1f) pixel = secondaryColor;
                if (GetLayerAlpha(layers, 0, x, y) >= 0.1f) pixel = primaryColor;
                pixels[y * textureSize + x] = pixel;
            }
        }

        drawingTexture.SetPixels(pixels);
        drawingTexture.Apply();

        // the drawing's own shape, or none
        if (shapeImage != null)
        {
            Sprite shape = (layers != null && layers.Length > 2) ? layers[2] : null;
            SetShapeTexture(shape != null ? MakeShapeTexture(shape.texture, shape.textureRect, Color.white, 1f) : null);
        }
    }

    float GetLayerAlpha(Sprite[] layers, int layer, int x, int y)
    {
        if (layers == null || layer >= layers.Length || layers[layer] == null) return 0f;

        // layer textures can have a different size than the canvas
        Texture2D layerTexture = layers[layer].texture;
        return layerTexture.GetPixel(x * layerTexture.width / textureSize, y * layerTexture.height / textureSize).a;
    }

    public void ClearCanvas()
    {
        Color[] emptyPixels = new Color[textureSize * textureSize];
        for (int i = 0; i < emptyPixels.Length; i++) emptyPixels[i] = Color.clear;

        drawingTexture.SetPixels(emptyPixels);
        drawingTexture.Apply();
    }

    /// <summary>
    /// Paints a brush dot. With keepPencilOnTop pixels already drawn with the pencil (primary color) are left untouched
    /// </summary>
    private void PaintPixels(int x, int y, Color colorToPaint, bool keepPencilOnTop = false)
    {
        int radiusSquared = currentBrushSize * currentBrushSize;

        for (int i = -currentBrushSize; i <= currentBrushSize; i++)
        {
            for (int j = -currentBrushSize; j <= currentBrushSize; j++)
            {
                if ((i * i) + (j * j) <= radiusSquared)
                {
                    int pX = x + i;
                    int pY = y + j;

                    if (pX >= 0 && pX < textureSize && pY >= 0 && pY < textureSize)
                    {
                        if (keepPencilOnTop && IsPencilPixel(drawingTexture.GetPixel(pX, pY))) continue;
                        drawingTexture.SetPixel(pX, pY, colorToPaint);
                    }
                }
            }
        }
        drawingTexture.Apply();
    }

    bool IsPencilPixel(Color pixel) => pixel.a >= 0.1f && IsColorMatch(pixel, primaryColor);

    private void DrawLine(Vector2Int start, Vector2Int end, Color colorToPaint, bool keepPencilOnTop = false)
    {
        float distance = Vector2Int.Distance(start, end);

        if (distance == 0)
        {
            PaintPixels(start.x, start.y, colorToPaint, keepPencilOnTop);
            return;
        }

        for (float i = 0; i <= distance; i++)
        {
            float t = i / distance;
            int x = Mathf.RoundToInt(Mathf.Lerp(start.x, end.x, t));
            int y = Mathf.RoundToInt(Mathf.Lerp(start.y, end.y, t));

            PaintPixels(x, y, colorToPaint, keepPencilOnTop);
        }
    }

    /*
    public void DevelopersMode()
    {
        ClearCanvas();
        developersMode = !developersMode;
        canvasBG.color = (canvasBG.color == Color.black) ? Color.white : Color.black;

        if (developersMode) SetCanvasColors(Color.white, Color.gray);
        else SetCanvasColors(GameManager.instance.player.playerColor, GameManager.instance.managerUI.workshop.chosenSecondColor);
    }*/

    // === Getting the sprite ===
    // ==========================
    /// <summary>
    /// Converting the whole sprite to white, the color will later be reaplied during card rendering.
    /// </summary>
    /// <returns></returns>
    public void MakeSpriteWhite()
    {
        // no need to do it if the canvas is empty
        if (IsCanvasEmpty()) return;

        // getting the pixels and "whitening" them
        Color[] pixels = drawingTexture.GetPixels();

        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Color(1f, 1f, 1f, pixels[i].a);
        }

        drawingTexture.SetPixels(pixels);
        drawingTexture.Apply();
    }

    /// <summary>
    /// Returns a white texture for each color (pencil, marker) and the colored paper shape if there is one
    /// </summary>
    public Texture2D[] GetTextures()
    {
        if (IsCanvasEmpty()) return null;

        Color[] sourcePixels = drawingTexture.GetPixels(); // [cite: 37]
        int length = sourcePixels.Length;

        Color[] primaryPixels = new Color[length];
        Color[] secondaryPixels = new Color[length];

        for (int i = 0; i < length; i++)
        {
            Color p = sourcePixels[i];

            if (p.a < 0.1f)
            {
                primaryPixels[i] = Color.clear;
                secondaryPixels[i] = Color.clear;
                continue;
            }

            if (IsColorMatch(p, primaryColor))
            {
                primaryPixels[i] = new Color(1f, 1f, 1f, p.a); // [cite: 38]
                secondaryPixels[i] = Color.clear;
            }
            else if (IsColorMatch(p, secondaryColor))
            {
                primaryPixels[i] = Color.clear;
                secondaryPixels[i] = new Color(1f, 1f, 1f, p.a); // [cite: 38]
            }
            else
            {
                primaryPixels[i] = Color.clear;
                secondaryPixels[i] = Color.clear;
            }
        }

        Texture2D primaryTex = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false);
        primaryTex.SetPixels(primaryPixels);
        primaryTex.Apply(); // [cite: 39]

        Texture2D secondaryTex = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false);
        secondaryTex.SetPixels(secondaryPixels);
        secondaryTex.Apply(); // [cite: 39]

        if (HasShape) return new Texture2D[] { primaryTex, secondaryTex, shapeTexture };
        return new Texture2D[] { primaryTex, secondaryTex };
    }

    // Helper to account for tiny floating-point variations when comparing colors
    private bool IsColorMatch(Color c1, Color c2, float threshold = 0.1f)
    {
        return Mathf.Abs(c1.r - c2.r) < threshold &&
               Mathf.Abs(c1.g - c2.g) < threshold &&
               Mathf.Abs(c1.b - c2.b) < threshold;
    }

    // ================================
}
