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
    public System.Action canvasChanged; // drawn, erased, undone, cleared or loaded: the canvas can be empty now, or not anymore
    public System.Action canvasLeft; // the cursor went off the canvas (a stroke that goes on outside has to end first)

    [HideInInspector] public Texture2D drawingTexture;
    private Stack<Color[]> undoStack = new Stack<Color[]>();

    [HideInInspector] public bool developersMode = false;

    [Header("marker texture")] // scribbles over the whole canvas, the marker uncovers them where it draws. The object itself stays turned off
    [SerializeField] bool useMarkerTexture = false; // off: solid marker
    [SerializeField] Image markerLayer;
    Texture2D markerTexture;
    const float markerInkAlpha = 0.9f; // less opaque parts of the texture are gaps

    [Header("brush cursor")] // pixelated, outlines are one canvas pixel wide
    [SerializeField] Color eraserOutlineColor = Color.black;
    [SerializeField] Color markerOutlineColor = Color.black; // the marker color can be close to the drawing, the outline shows the brush edge
    bool isHovered = false;
    Texture2D cursorTexture;

    class ToolSound
    {
        public string name;
        public float volume;
        public AudioSource source; // null until the tool is used on this drawing
    }

    // tool sounds: loop while the tool is moving, pause when it stops, every new drawing starts them from the beginning
    readonly ToolSound pencilSFX = new ToolSound { name = "PencilDrawingSFX", volume = 1f };
    readonly ToolSound markerSFX = new ToolSound { name = "MarkerDrawingSFX", volume = 0.35f };
    readonly ToolSound eraserSFX = new ToolSound { name = "EraserSFX", volume = 0.6f };
    const float soundHold = 0.1f; // seconds the tool can stay still before the sound pauses
    ToolSound playingSound; // the last used one
    float lastToolMove;

    void OnDisable()
    {
        isHovered = false;
        isDrawing = false;
        ResetCursor();

        foreach (ToolSound sound in new[] { pencilSFX, markerSFX, eraserSFX })
        {
            if (AudioManager.instance != null) AudioManager.instance.StopLoopingSFX(sound.source);
            sound.source = null;
        }
        playingSound = null;
    }

    void Update()
    {
        // mouse held down but not moving
        if (Time.unscaledTime - lastToolMove > soundHold) PauseToolSound();
    }

    /// <summary>
    /// The tool drew (or erased) something: its sound starts or continues
    /// </summary>
    void PlayToolSound(DrawTool tool)
    {
        ToolSound sound = (tool == DrawTool.Marker) ? markerSFX : (tool == DrawTool.Eraser) ? eraserSFX : pencilSFX;
        if (sound != playingSound) PauseToolSound();
        playingSound = sound;
        lastToolMove = Time.unscaledTime;

        if (sound.source == null) sound.source = AudioManager.instance.PlayLoopingSFX(sound.name, sound.volume);
        else if (!sound.source.isPlaying) sound.source.UnPause();
    }

    void PauseToolSound()
    {
        if (playingSound != null && playingSound.source != null && playingSound.source.isPlaying) playingSound.source.Pause();
    }

    bool IsOnCanvas(Vector2Int pixel) => pixel.x >= 0 && pixel.x < textureSize && pixel.y >= 0 && pixel.y < textureSize;

    void OnEnable()
    {
        // Create a blank white texture
        drawingTexture = new Texture2D(textureSize, textureSize);
        ClearCanvas();
        undoStack.Clear(); // undo doesn't bring back the last card's drawing

        // Assign the texture to the RawImage
        canvasImage.texture = drawingTexture;
        markerTexture = (useMarkerTexture && markerLayer != null && markerLayer.sprite != null) ? Readable(markerLayer.sprite.texture) : null;

        // setting default brush size
        currentBrushSize = smallBrushSize;

        // setting the colors
        SetCanvasColors(GameManager.instance.player.playerColor, GameManager.instance.managerUI.workshop.chosenSecondColor);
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
        PauseToolSound();
        strokeDone?.Invoke();
        canvasChanged?.Invoke();

        // back to the selected tool after a right click erase, or to the normal cursor if the stroke ended outside the canvas
        if (isHovered) SetBrushCursor(currentTool);
        else LeaveCanvas();
    }

    void LeaveCanvas()
    {
        ResetCursor();
        canvasLeft?.Invoke();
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
        if (!isDrawing) LeaveCanvas(); // keep the brush cursor while a stroke continues outside the canvas
    }

    // === Brush cursor ===
    /// <summary>
    /// Builds a pixelated cursor with the color and on-screen size of the tool's brush, only visual, the brush isn't affected
    /// (the eraser is only an outline, the marker has an outline around its color)
    /// </summary>
    void SetBrushCursor(DrawTool tool)
    {
        // a brush of radius r paints 2r + 1 canvas pixels across
        int radius = GetToolBrushSize(tool);
        int brushPixels = radius * 2 + 1;
        int size = Mathf.RoundToInt(brushPixels * GetScreenTexelSize());
        float center = size / 2f;
        Color fill = (tool == DrawTool.Eraser) ? Color.clear : new Color(brushColor.r, brushColor.g, brushColor.b, 1f);
        Color outline = (tool == DrawTool.Eraser) ? eraserOutlineColor : (tool == DrawTool.Marker) ? markerOutlineColor : fill;

        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // which brush pixel this screen pixel belongs to
                int i = x * brushPixels / size - radius;
                int j = y * brushPixels / size - radius;

                if (!InCursor(i, j, radius)) pixels[y * size + x] = Color.clear;
                else
                {
                    // on the edge if the next pixel outwards isn't part of the circle
                    bool edge = !InCursor(Mathf.Abs(i) + 1, j, radius) || !InCursor(i, Mathf.Abs(j) + 1, radius);
                    pixels[y * size + x] = edge ? outline : fill;
                }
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

    // pixelated circle, only for the cursor (the half pixel rounds it, without single pixels sticking out)
    static bool InCursor(int x, int y, int radius) => x * x + y * y <= (radius + 0.5f) * (radius + 0.5f);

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
            PlayToolSound(activeTool);
            canvasChanged?.Invoke();
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!isDrawing) return;

        DrawTool activeTool = GetActiveTool(eventData);

        if (TryGetPixelPosition(eventData, out Vector2Int currentPixel))
        {
            DrawLine(lastPixelPos, currentPixel, GetToolColor(activeTool), activeTool == DrawTool.Marker);
            if (currentPixel != lastPixelPos && IsOnCanvas(currentPixel)) PlayToolSound(activeTool);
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
            AudioManager.instance.PlaySFX("UndoSFX", 0.5f);

            // Pop the last saved pixel array and apply it
            Color[] previousState = undoStack.Pop();
            drawingTexture.SetPixels(previousState);
            drawingTexture.Apply();
            canvasChanged?.Invoke();
        }
    }

    /// <summary>
    /// Replaces the drawing with two layer sprites (like the ones GetTextures makes), colored with the pencil and marker colors.
    /// canUndo off: the canvas starts with this drawing
    /// </summary>
    public void LoadLayers(Sprite[] layers, bool canUndo = true)
    {
        if (canUndo) undoStack.Push(drawingTexture.GetPixels());

        Texture2D[] textures = new Texture2D[2];
        for (int i = 0; i < textures.Length; i++) if (layers != null && i < layers.Length && layers[i] != null) textures[i] = Readable(layers[i].texture);

        Color[] pixels = new Color[textureSize * textureSize];
        for (int y = 0; y < textureSize; y++)
        {
            for (int x = 0; x < textureSize; x++)
            {
                // pencil layer goes over the marker layer
                Color pixel = Color.clear;
                if (GetLayerAlpha(textures[1], x, y) >= 0.1f) pixel = secondaryColor;
                if (GetLayerAlpha(textures[0], x, y) >= 0.1f) pixel = primaryColor;
                pixels[y * textureSize + x] = pixel;
            }
        }

        drawingTexture.SetPixels(pixels);
        drawingTexture.Apply();
        canvasChanged?.Invoke();
    }

    /// <summary>
    /// Some premade card textures can't be read directly, those get copied through the graphics card
    /// </summary>
    Texture2D Readable(Texture2D texture)
    {
        if (texture.isReadable) return texture;

        RenderTexture temp = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture previous = RenderTexture.active;
        Graphics.Blit(texture, temp);
        RenderTexture.active = temp;
        Texture2D copy = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
        copy.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
        copy.Apply();
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(temp);
        return copy;
    }

    float GetLayerAlpha(Texture2D layerTexture, int x, int y)
    {
        if (layerTexture == null) return 0f;

        // layer textures can have a different size than the canvas
        return layerTexture.GetPixel(x * layerTexture.width / textureSize, y * layerTexture.height / textureSize).a;
    }

    /// <summary>
    /// Clear button: clears the canvas with a sound (silent if there's nothing on it)
    /// </summary>
    public void ClearButton()
    {
        if (!IsCanvasEmpty()) AudioManager.instance.PlaySFX("ClearSFX", 0.5f);
        ClearCanvas();
    }

    public void ClearCanvas()
    {
        Color[] emptyPixels = new Color[textureSize * textureSize];
        for (int i = 0; i < emptyPixels.Length; i++) emptyPixels[i] = Color.clear;

        drawingTexture.SetPixels(emptyPixels);
        drawingTexture.Apply();
        canvasChanged?.Invoke();
    }

    /// <summary>
    /// Paints a brush dot. The marker only paints where its texture has ink and leaves the pencil (primary color) untouched
    /// </summary>
    private void PaintPixels(int x, int y, Color colorToPaint, bool isMarker = false)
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
                        if (isMarker && (!HasMarkerInk(pX, pY) || IsPencilPixel(drawingTexture.GetPixel(pX, pY)))) continue;
                        drawingTexture.SetPixel(pX, pY, colorToPaint);
                    }
                }
            }
        }
        drawingTexture.Apply();
    }

    bool HasMarkerInk(int x, int y) => markerTexture == null || GetLayerAlpha(markerTexture, x, y) >= markerInkAlpha;

    bool IsPencilPixel(Color pixel) => pixel.a >= 0.1f && IsColorMatch(pixel, primaryColor);

    private void DrawLine(Vector2Int start, Vector2Int end, Color colorToPaint, bool isMarker = false)
    {
        float distance = Vector2Int.Distance(start, end);

        if (distance == 0)
        {
            PaintPixels(start.x, start.y, colorToPaint, isMarker);
            return;
        }

        for (float i = 0; i <= distance; i++)
        {
            float t = i / distance;
            int x = Mathf.RoundToInt(Mathf.Lerp(start.x, end.x, t));
            int y = Mathf.RoundToInt(Mathf.Lerp(start.y, end.y, t));

            PaintPixels(x, y, colorToPaint, isMarker);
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
    /// Returns a white texture for each color (pencil, marker)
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
