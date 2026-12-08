using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

// The duel with a ghost once it is vacuumed: one of three small games, picked at random.
// Winning catches the ghost, losing lets it break free. Rarer ghosts are harder opponents.
// All three share one white screen: the ghost's hearts at the top, the player's at the bottom.
public class MiniGame : MonoBehaviour
{
    enum Kind { TugOfWar, Timing, RockPaperScissors }

    const int PlayerHearts = 3;
    const int TimingHits = 3;
    const float TugSeconds = 12f;

    // Night theme: light lines and pictures on a dark starry sky
    static readonly Color Accent = new Color(0.85f, 0.76f, 1f);
    static readonly Color ButtonColor = new Color(0.33f, 0.24f, 0.62f, 1f);
    static readonly Color HeartFull = new Color(0.9f, 0.2f, 0.3f);
    static readonly Color HeartLost = new Color(0.32f, 0.28f, 0.45f);
    static readonly Color WonTint = new Color(0.6f, 1f, 0.6f);
    static readonly Color LostTint = new Color(1f, 0.6f, 0.6f);

    GameObject panel;
    List<Image> ghostHearts, playerHearts;
    Sprite heartSprite;
    // Rock, paper, scissors
    GameObject rpsArea;
    Image ghostHand, playerHand;
    Button[] handButtons;
    Sprite[] handSprites;
    // Tug of war and timing: a little ghost running along a track with a cage on it
    GameObject track;
    RectTransform trackGhost, cage;
    Image timerBar;
    GameObject tapButton;

    Kind kind;
    int rarity;
    Action<bool> onDone;
    bool running;
    float endAt;

    // Tug of war: -1 the ghost escaped, 1 the ghost is in the cage
    float tug;
    float nextJerk;
    // Timing: where the ghost is (0..1), its direction and speed, the cage and the hits so far
    float ghostPos, ghostDir, ghostSpeed, cageCenter, cageHalf;
    int hits, misses;
    // Rock, paper, scissors: hearts left on each side
    int playerLives, ghostLives;
    bool revealing;

    public bool Running => running || showingResult;
    // The game of the last duel, so a ghost that broke free is fought with the same game again
    public int LastKind => (int)kind;

    bool showingResult;
    RectTransform resultGroup, resultGhost, resultCage;
    Image resultGlow, resultGhostImage;
    Image trackBackground;
    static readonly Color TrackColor = new Color(1f, 1f, 1f, 0.12f);
    Sprite rounded;
    RectTransform tapIcon;
    float tapPunch;

    public void Build(Transform canvas, Font font)
    {
        heartSprite = HandArt.Heart();
        handSprites = new[] { HandArt.Make(0), HandArt.Make(1), HandArt.Make(2) };
        rounded = HandArt.Rounded();
        var sky = HandArt.NightSky();

        // The whole screen, over the camera and all buttons
        var rect = Rect("Duel", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        rect.gameObject.AddComponent<Image>().sprite = sky;
        panel = rect.gameObject;

        ghostHearts = HeartRow(rect, new Vector2(0.5f, 1f), new Vector2(0, -170));
        playerHearts = HeartRow(rect, new Vector2(0.5f, 0f), new Vector2(0, 460));

        // Time left in the tug of war, a thin bar at the top
        var timer = Rect("Timer", rect, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -100), new Vector2(-60, -84));
        timerBar = timer.gameObject.AddComponent<Image>();
        timerBar.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
        timerBar.type = Image.Type.Filled;
        timerBar.fillMethod = Image.FillMethod.Horizontal;
        timerBar.color = Accent;

        BuildRps(rect);
        BuildTrack(rect, font);

        // The outcome of the duel, shown for a moment at the end: a picture instead of words
        resultGroup = Rect("Result", rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        resultGroup.gameObject.AddComponent<Image>().sprite = sky;
        resultGlow = Rect("Glow", resultGroup, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-420, -420), new Vector2(420, 420)).gameObject.AddComponent<Image>();
        resultGlow.sprite = GlowSprite();
        resultGlow.raycastTarget = false;
        resultGhost = Rect("Ghost", resultGroup, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-170, -170), new Vector2(170, 170));
        resultGhostImage = resultGhost.gameObject.AddComponent<Image>();
        resultGhostImage.sprite = HandArt.Ghost();
        resultGhostImage.raycastTarget = false;
        resultCage = Rect("Cage", resultGroup, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-230, -230), new Vector2(230, 230));
        var cageArt = resultCage.gameObject.AddComponent<Image>();
        cageArt.sprite = HandArt.Cage();
        cageArt.raycastTarget = false;
        resultGroup.gameObject.SetActive(false);

        panel.SetActive(false);
    }

    void BuildRps(RectTransform parent)
    {
        var area = Rect("RockPaperScissors", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        rpsArea = area.gameObject;
        // The ghost's hand at the top points down towards the player
        ghostHand = Picture(area, new Vector2(0.5f, 0.7f), 220f, handSprites[0], 180f);
        playerHand = Picture(area, new Vector2(0.5f, 0.42f), 220f, handSprites[0], 0f);

        var row = Rect("Hands", area, new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 90), new Vector2(-40, 330));
        var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 30;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = true;
        handButtons = new Button[3];
        for (int i = 0; i < 3; i++)
        {
            int hand = i;
            var b = Rect("Hand" + i, row, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            var back = b.gameObject.AddComponent<Image>();
            back.sprite = rounded;
            back.type = Image.Type.Sliced;
            back.color = ButtonColor;
            handButtons[i] = b.gameObject.AddComponent<Button>();
            handButtons[i].onClick.AddListener(() => PlayHand(hand));
            var icon = Rect("Icon", b, Vector2.zero, Vector2.one, new Vector2(20, 20), new Vector2(-20, -20)).gameObject.AddComponent<Image>();
            icon.sprite = handSprites[i];
            icon.preserveAspect = true;
            icon.raycastTarget = false;
        }
    }

    void BuildTrack(RectTransform parent, Font font)
    {
        var area = Rect("Track", parent, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(40, -120), new Vector2(-40, 160));
        trackBackground = area.gameObject.AddComponent<Image>();
        trackBackground.sprite = rounded;
        trackBackground.type = Image.Type.Sliced;
        trackBackground.color = TrackColor;
        track = area.gameObject;

        cage = Rect("Cage", area, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, Vector2.zero);
        var cageImage = cage.gameObject.AddComponent<Image>();
        cageImage.sprite = HandArt.Cage();
        cageImage.preserveAspect = true;
        cageImage.color = Accent;

        trackGhost = Rect("Ghost", area, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-75, -75), new Vector2(75, 75));
        var ghostImage = trackGhost.gameObject.AddComponent<Image>();
        ghostImage.sprite = HandArt.Ghost();
        ghostImage.preserveAspect = true;

        // A round button with a tapping finger instead of words
        var tap = Rect("Tap", parent, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-150, 90), new Vector2(150, 390));
        var tapBack = tap.gameObject.AddComponent<Image>();
        tapBack.sprite = HandArt.Disc();
        tapBack.color = ButtonColor;
        tap.gameObject.AddComponent<Button>().onClick.AddListener(Tap);
        tapIcon = Rect("Icon", tap, Vector2.zero, Vector2.one, new Vector2(40, 40), new Vector2(-40, -40));
        var tapImage = tapIcon.gameObject.AddComponent<Image>();
        tapImage.sprite = HandArt.Tap();
        tapImage.preserveAspect = true;
        tapImage.raycastTarget = false;
        tapButton = tap.gameObject;
    }

    // game: which game to play, or -1 for a random one
    public void Begin(GhostRarity ghostRarity, int game, Action<bool> done)
    {
        rarity = (int)ghostRarity;
        onDone = done;
        running = true;
        revealing = false;
        // A new ghost gets the next game in turn: tug of war, timing, rock-paper-scissors, and again;
        // a ghost that broke free gets the same game as before
        if (game >= 0)
            kind = (Kind)game;
        else
        {
            int next = PlayerPrefs.GetInt("next_duel", 0);
            kind = (Kind)(next % 3);
            PlayerPrefs.SetInt("next_duel", (next + 1) % 3);
            PlayerPrefs.Save();
        }
        panel.SetActive(true);
        // On top of everything else on the screen
        panel.transform.SetAsLastSibling();
        resultGroup.gameObject.SetActive(false);
        trackBackground.color = TrackColor;

        bool rps = kind == Kind.RockPaperScissors;
        rpsArea.SetActive(rps);
        track.SetActive(!rps);
        tapButton.SetActive(!rps);
        timerBar.gameObject.SetActive(kind == Kind.TugOfWar);
        SetHeartsVisible(ghostHearts, kind != Kind.TugOfWar);
        SetHeartsVisible(playerHearts, kind != Kind.TugOfWar);

        switch (kind)
        {
            case Kind.RockPaperScissors:
                // Rarer ghosts have more lives
                playerLives = PlayerHearts;
                ghostLives = 2 + rarity;
                ghostHand.sprite = playerHand.sprite = handSprites[0];
                ghostHand.color = playerHand.color = Color.white;
                ShowHearts(ghostHearts, 2 + rarity, ghostLives);
                ShowHearts(playerHearts, PlayerHearts, playerLives);
                SetHandButtons(true);
                break;

            case Kind.TugOfWar:
                // The cage waits on the left, the ghost tries to escape to the right
                SetCage(0.09f, 0.09f);
                tug = 0f;
                endAt = Time.time + TugSeconds;
                nextJerk = Time.time + Random.Range(2.5f, 3.5f);
                break;

            case Kind.Timing:
                hits = misses = 0;
                ghostPos = 0f;
                ghostDir = 1f;
                ghostSpeed = 0.5f + 0.15f * rarity;
                ShowHearts(ghostHearts, TimingHits, TimingHits);
                ShowHearts(playerHearts, PlayerHearts, PlayerHearts);
                NewCage();
                break;
        }
    }

    public void Cancel()
    {
        running = false;
        revealing = false;
        showingResult = false;
        StopAllCoroutines();
        panel.SetActive(false);
    }

    void Update()
    {
        // The tap button squashes a little when pressed
        tapPunch = Mathf.MoveTowards(tapPunch, 0f, Time.deltaTime * 6f);
        if (tapIcon != null)
            tapIcon.localScale = Vector3.one * (1f - 0.15f * tapPunch);
        if (!running)
            return;

        if (kind == Kind.TugOfWar)
        {
            // The ghost pulls away all the time and jerks now and then, harder the rarer it is
            tug -= (0.25f + 0.08f * rarity) * Time.deltaTime;
            if (Time.time >= nextJerk)
            {
                tug -= 0.06f + 0.02f * rarity;
                nextJerk = Time.time + Random.Range(2.5f, 3.5f);
            }
            SetGhostX(Mathf.Lerp(0.91f, 0.09f, (tug + 1f) / 2f));
            timerBar.fillAmount = Mathf.Clamp01((endAt - Time.time) / TugSeconds);
            if (tug >= 1f) Finish(true);
            else if (tug <= -1f || Time.time > endAt) Finish(false);
        }
        else if (kind == Kind.Timing)
        {
            ghostPos += ghostDir * ghostSpeed * Time.deltaTime;
            if (ghostPos > 1f) { ghostPos = 1f; ghostDir = -1f; }
            if (ghostPos < 0f) { ghostPos = 0f; ghostDir = 1f; }
            SetGhostX(ghostPos);
        }
    }

    void Tap()
    {
        if (!running)
            return;
        tapPunch = 1f;
        if (kind == Kind.TugOfWar)
        {
            tug += 0.1f;
        }
        else if (kind == Kind.Timing)
        {
            // It counts as soon as the ghost visibly overlaps the cage, not only with its centre
            float ghostHalf = trackGhost.rect.width * 0.5f / Mathf.Max(1f, ((RectTransform)track.transform).rect.width);
            if (Mathf.Abs(ghostPos - cageCenter) <= cageHalf + ghostHalf * 0.6f)
            {
                hits++;
                Flash(WonTint);
                ShowHearts(ghostHearts, TimingHits, TimingHits - hits);
                if (hits >= TimingHits) { Finish(true); return; }
                NewCage();
            }
            else
            {
                misses++;
                Flash(LostTint);
                ShowHearts(playerHearts, PlayerHearts, PlayerHearts - misses);
                if (misses >= PlayerHearts) Finish(false);
            }
        }
    }

    void NewCage()
    {
        cageHalf = 0.16f - 0.02f * rarity;
        cageCenter = Random.Range(cageHalf + 0.05f, 1f - cageHalf - 0.05f);
        SetCage(cageCenter, cageHalf);
    }

    void SetCage(float center, float half)
    {
        cage.anchorMin = new Vector2(center - half, 0.1f);
        cage.anchorMax = new Vector2(center + half, 0.9f);
        cage.offsetMin = cage.offsetMax = Vector2.zero;
    }

    void SetGhostX(float x)
    {
        trackGhost.anchorMin = trackGhost.anchorMax = new Vector2(x, 0.5f);
    }

    void PlayHand(int player)
    {
        if (!running || revealing)
            return;
        StartCoroutine(Reveal(player, Random.Range(0, 3)));
    }

    // Both hands shake three times, then show what each side picked; the winner's hand turns green
    IEnumerator Reveal(int player, int ghost)
    {
        revealing = true;
        SetHandButtons(false);
        ghostHand.sprite = playerHand.sprite = handSprites[0];
        ghostHand.color = playerHand.color = Color.white;
        var ghostRect = ghostHand.rectTransform;
        var playerRect = playerHand.rectTransform;
        var ghostStart = ghostRect.anchoredPosition;
        var playerStart = playerRect.anchoredPosition;
        for (int i = 0; i < 3; i++)
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.25f)
            {
                float bob = Mathf.Sin(t * Mathf.PI) * 60f;
                ghostRect.anchoredPosition = ghostStart + Vector2.up * bob;
                playerRect.anchoredPosition = playerStart - Vector2.up * bob;
                yield return null;
            }
        ghostRect.anchoredPosition = ghostStart;
        playerRect.anchoredPosition = playerStart;

        ghostHand.sprite = handSprites[ghost];
        playerHand.sprite = handSprites[player];
        // Rock beats scissors, paper beats rock, scissors beat paper
        int outcome = (player - ghost + 3) % 3;
        if (outcome == 1)
        {
            ghostLives--;
            playerHand.color = WonTint;
            ghostHand.color = LostTint;
        }
        else if (outcome == 2)
        {
            playerLives--;
            playerHand.color = LostTint;
            ghostHand.color = WonTint;
        }
        ShowHearts(ghostHearts, 2 + rarity, ghostLives);
        ShowHearts(playerHearts, PlayerHearts, playerLives);
        yield return new WaitForSeconds(1.2f);

        revealing = false;
        if (ghostLives <= 0) Finish(true);
        else if (playerLives <= 0) Finish(false);
        else SetHandButtons(true);
    }

    void SetHandButtons(bool on)
    {
        foreach (var b in handButtons)
            b.interactable = on;
    }

    // The track briefly lights up green on a hit and red on a miss
    void Flash(Color color) => StartCoroutine(FlashTrack(color));

    IEnumerator FlashTrack(Color color)
    {
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.35f)
        {
            trackBackground.color = Color.Lerp(color, TrackColor, t);
            yield return null;
        }
        trackBackground.color = TrackColor;
    }

    void Finish(bool won)
    {
        running = false;
        StartCoroutine(ShowResult(won));
    }

    // A picture for a moment, then back to the hunt: won, the ghost shrinks into the cage under a
    // green glow; lost, it slips out between the bars and flies away under a red one
    IEnumerator ShowResult(bool won)
    {
        showingResult = true;
        resultGroup.gameObject.SetActive(true);
        resultGlow.color = won ? new Color(0.3f, 0.85f, 0.4f, 0.8f) : new Color(0.95f, 0.25f, 0.3f, 0.8f);
        resultGhostImage.color = Color.white;
        const float duration = 1.6f;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.9f));
            if (won)
            {
                // From big outside to small inside the cage, with a little wobble at the end
                resultGhost.anchoredPosition = Vector2.Lerp(new Vector2(0f, 260f), Vector2.zero, k);
                resultGhost.localScale = Vector3.one * Mathf.Lerp(1.1f, 0.62f, k);
                resultGhost.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(t * 25f) * 8f * (1f - k));
                resultCage.localScale = Vector3.one * (1f + 0.08f * Mathf.Sin(Mathf.Clamp01((t - 0.8f) / 0.4f) * Mathf.PI));
            }
            else
            {
                // From inside the cage up and away, fading out
                resultGhost.anchoredPosition = Vector2.Lerp(Vector2.zero, new Vector2(320f, 620f), k);
                resultGhost.localScale = Vector3.one * Mathf.Lerp(0.62f, 0.9f, k);
                resultGhost.localEulerAngles = new Vector3(0f, 0f, -20f * k);
                resultGhostImage.color = new Color(1f, 1f, 1f, 1f - Mathf.Clamp01((t - 0.7f) / 0.8f));
                resultCage.localScale = Vector3.one;
            }
            resultGlow.rectTransform.localScale = Vector3.one * (1f + 0.06f * Mathf.Sin(t * 8f));
            yield return null;
        }
        resultGroup.gameObject.SetActive(false);
        panel.SetActive(false);
        showingResult = false;
        onDone?.Invoke(won);
    }

    static Sprite GlowSprite()
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Pow(Mathf.Clamp01(1f - d), 1.6f)));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    // ---------- Hearts ----------

    List<Image> HeartRow(Transform parent, Vector2 anchor, Vector2 position)
    {
        var row = Rect("Hearts", parent, anchor, anchor, position + new Vector2(-300, -45), position + new Vector2(300, 45));
        var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 16;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = layout.childControlHeight = false;
        var hearts = new List<Image>();
        for (int i = 0; i < 5; i++)
        {
            var heart = Rect("Heart", row, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(90, 90)).gameObject.AddComponent<Image>();
            heart.sprite = heartSprite;
            heart.raycastTarget = false;
            hearts.Add(heart);
        }
        return hearts;
    }

    static void ShowHearts(List<Image> hearts, int total, int left)
    {
        for (int i = 0; i < hearts.Count; i++)
        {
            hearts[i].gameObject.SetActive(i < total);
            hearts[i].color = i < left ? HeartFull : HeartLost;
        }
    }

    static void SetHeartsVisible(List<Image> hearts, bool visible)
    {
        hearts[0].transform.parent.gameObject.SetActive(visible);
    }

    // ---------- UI helpers ----------

    Image Picture(Transform parent, Vector2 anchor, float half, Sprite sprite, float rotation)
    {
        var rect = Rect("Picture", parent, anchor, anchor, new Vector2(-half, -half), new Vector2(half, half));
        rect.localEulerAngles = new Vector3(0f, 0f, rotation);
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
        return image;
    }

    static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
        return rect;
    }
}
