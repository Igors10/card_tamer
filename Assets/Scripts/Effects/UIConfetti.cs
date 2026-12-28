using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Confetti made of UI Images, so it shows over the overlay canvas (particles can't).
/// A fixed pool of pieces is made once and reused, they move in one Update on their own canvas (only that canvas rebuilds).
/// Pieces shoot up from the bottom of the screen spinning and fall back down.
/// Burst: the cannons in both bottom corners fire once. Celebrate: they fire a few times
/// </summary>
[RequireComponent(typeof(Canvas))]
public class UIConfetti : MonoBehaviour
{
    public static UIConfetti instance;

    [Header("pieces")]
    [SerializeField] int poolSize = 360;
    [SerializeField] Sprite[] sprites; // empty: plain rectangles
    [SerializeField] Vector2 pieceSize = new Vector2(30f, 16f); // in canvas units
    [SerializeField] float maxLifeTime = 8f; // safety limit, pieces are put away once they fall off the screen

    // speeds and distances are in 1080p screen pixels, scaled to the screen
    [Header("motion")]
    [SerializeField] float playSpeed = 1.2f; // the whole motion plays faster, same heights and spread
    [SerializeField] float gravity = 1800f;
    [SerializeField] float drag = 2.5f; // on the way up, slows the pieces down
    [SerializeField] float maxSpin = 720f; // degrees per second

    // every piece falls differently, so they spread out
    [Header("falling")]
    [SerializeField] Vector2 fallDrag = new Vector2(2f, 6f); // random per piece: higher falls slower, like paper
    [SerializeField] float fallDrift = 150f; // random steady sideways speed per piece, up to this much either way
    [SerializeField] float fallSway = 120f; // random left-right swaying speed per piece, up to this much
    [SerializeField] Vector2 fallSwayFrequency = new Vector2(2f, 5f);

    // plays every time the confetti fires
    [Header("sound")]
    [SerializeField] string sound = "FanfaresSFX";
    [SerializeField] float soundVolume = 0.35f;
    [SerializeField] float soundPitch = 1.25f;

    // confetti cannons in both bottom corners
    [Header("cannons")]
    [SerializeField] int burstCount = 70; // per corner, local card cheers after winning a clash (one shot)
    [SerializeField] int cannonCount = 60; // per corner per shot, local player wins the game
    [SerializeField] int cannonShots = 3;
    [SerializeField] float cannonInterval = 0.5f;
    [SerializeField] float cannonSpeed = 4300f; // the fastest pieces almost reach the top of the screen
    [SerializeField] float cannonAngle = 25f; // degrees from straight up, towards the middle
    [SerializeField] float cannonSpread = 12f;

    struct Piece
    {
        public RectTransform rect;
        public Image image;
        public Vector2 velocity;
        public float spin, rotation;
        public float fallDrag, drift, sway, swayFrequency, swayPhase;
        public float age;
        public bool alive;
    }

    Piece[] pieces;
    int nextPiece;
    int aliveCount;

    void Awake()
    {
        instance = this;

        // its own canvas on top: moving pieces don't rebuild the main canvas
        GetComponent<Canvas>().overrideSorting = true;

        pieces = new Piece[poolSize];
        for (int i = 0; i < poolSize; i++)
        {
            GameObject pieceObj = new GameObject("Confetti", typeof(RectTransform), typeof(Image));
            pieceObj.transform.SetParent(transform, false);
            Image image = pieceObj.GetComponent<Image>();
            image.raycastTarget = false;
            image.enabled = false;
            ((RectTransform)pieceObj.transform).sizeDelta = pieceSize;
            pieces[i] = new Piece { rect = (RectTransform)pieceObj.transform, image = image };
        }
    }

    float ScreenScale => Screen.height / 1080f;

    /// <summary>
    /// Both corner cannons fire once
    /// </summary>
    public void Burst()
    {
        PlaySound();
        FireCannons(burstCount);
    }

    /// <summary>
    /// Both corner cannons fire a few times
    /// </summary>
    public void Celebrate()
    {
        PlaySound();
        StopAllCoroutines();
        StartCoroutine(CannonShots());
    }

    IEnumerator CannonShots()
    {
        for (int shot = 0; shot < cannonShots; shot++)
        {
            FireCannons(cannonCount);
            yield return new WaitForSecondsRealtime(cannonInterval);
        }
    }

    void PlaySound() => AudioManager.instance.PlaySFX(sound, soundVolume, soundPitch);

    void FireCannons(int countPerCorner)
    {
        Shoot(new Vector2(0f, 0f), countPerCorner, -cannonAngle, cannonSpread, cannonSpeed);
        Shoot(new Vector2(Screen.width, 0f), countPerCorner, cannonAngle, cannonSpread, cannonSpeed);
    }

    /// <summary>
    /// direction: degrees from straight up (positive = to the left), spread: random degrees around it
    /// </summary>
    void Shoot(Vector2 screenPosition, int count, float direction, float spread, float speed)
    {
        float scale = ScreenScale;
        for (int i = 0; i < count; i++)
        {
            // reusing the oldest piece when all are flying
            ref Piece piece = ref pieces[nextPiece];
            nextPiece = (nextPiece + 1) % pieces.Length;
            if (!piece.alive) aliveCount++;

            float angle = (direction + Random.Range(-spread, spread)) * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle));
            piece.velocity = dir * speed * Random.Range(0.8f, 1f) * scale;
            piece.spin = Random.Range(-maxSpin, maxSpin);
            piece.rotation = Random.Range(0f, 360f);
            piece.fallDrag = Random.Range(fallDrag.x, fallDrag.y);
            piece.drift = Random.Range(-fallDrift, fallDrift);
            piece.sway = Random.Range(0f, fallSway);
            piece.swayFrequency = Random.Range(fallSwayFrequency.x, fallSwayFrequency.y);
            piece.swayPhase = Random.Range(0f, Mathf.PI * 2f);
            piece.age = 0f;
            piece.alive = true;

            piece.image.sprite = (sprites != null && sprites.Length > 0) ? sprites[Random.Range(0, sprites.Length)] : null;
            piece.image.color = Colors.instance.GetRandomColor();
            piece.image.enabled = true;
            piece.rect.position = screenPosition;
        }
    }

    void Update()
    {
        if (aliveCount == 0) return;

        // freezes in hit stops like the rest of the clash, normal speed when animations are sped up
        float deltaTime = Time.deltaTime / GameSpeedButton.speed * playSpeed;
        if (deltaTime <= 0f) return;

        float scale = ScreenScale;
        float upDragFactor = Mathf.Exp(-drag * deltaTime);

        for (int i = 0; i < pieces.Length; i++)
        {
            ref Piece piece = ref pieces[i];
            if (!piece.alive) continue;

            piece.age += deltaTime;
            piece.velocity.y -= gravity * scale * deltaTime;
            bool falling = piece.velocity.y < 0f;
            piece.velocity *= falling ? Mathf.Exp(-piece.fallDrag * deltaTime) : upDragFactor;
            Vector2 position = (Vector2)piece.rect.position + piece.velocity * deltaTime;

            // falling: each piece drifts and sways its own way, so the two clouds spread out
            if (falling)
            {
                piece.swayPhase += piece.swayFrequency * deltaTime;
                position.x += (piece.drift + Mathf.Sin(piece.swayPhase) * piece.sway) * scale * deltaTime;
            }
            piece.rect.position = position;
            piece.rotation += piece.spin * deltaTime;
            piece.rect.localRotation = Quaternion.Euler(0f, 0f, piece.rotation);

            // put away once it falls back off the bottom of the screen
            bool fellOff = falling && position.y < -pieceSize.y * scale;
            if (fellOff || piece.age >= maxLifeTime)
            {
                piece.alive = false;
                piece.image.enabled = false;
                aliveCount--;
            }
        }
    }
}
