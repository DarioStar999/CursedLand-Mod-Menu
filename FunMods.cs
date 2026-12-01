using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class ModMenuOverlay
{
    private enum SizeMode { Normal, Tiny, Giant }
    private enum ChaosEffect { Moon, Turbo, HighJump, Tiny, Giant }
    private static readonly string[] ChaosNames = { "Moon Gravity", "Turbo Speed", "High Jump", "Tiny Mode", "Giant Mode" };

    private bool moonGravity;
    private bool turbo;
    private bool highJump;
    private bool rainbow;
    private bool upsideDown;
    private bool doubleJump;
    private bool checkpointEnabled;
    private bool chaos;
    private SizeMode size;
    private ChaosEffect chaosEffect;
    private float chaosTime;
    private Vector2 funScroll;

    private SCR_Player funPlayer;
    private Rigidbody2D funBody;
    private float originalGravity;
    private float originalSpeed;
    private float originalJump;
    private Vector3 originalScale;
    private SpriteRenderer[] funRenderers;
    private Color[] originalColors;
    private bool[] originalFlips;
    private bool rainbowApplied;
    private bool flipApplied;
    private bool sizeApplied;
    private bool airJumpUsed;
    private float nextPlayerSearch;
    private Vector2? checkpoint;
    private string checkpointStatus = "";

    private void ResetFunScene()
    {
        RestoreFunPlayer();
        funPlayer = null;
        funBody = null;
        nextPlayerSearch = 0f;
        checkpoint = null;
        checkpointStatus = "";
        chaosTime = 0f;
    }

    private void UpdateFunMods()
    {
        bool enabled = moonGravity || turbo || highJump || rainbow || upsideDown || doubleJump ||
            checkpointEnabled || chaos || size != SizeMode.Normal;
        if (!enabled)
        {
            if (funPlayer != null)
                ResetFunScene();
            return;
        }

        if (funPlayer == null || funBody == null)
        {
            if (Time.unscaledTime < nextPlayerSearch)
                return;
            nextPlayerSearch = Time.unscaledTime + 0.25f;
            var scene = SceneManager.GetActiveScene();
            foreach (var player in FindObjectsOfType<SCR_Player>())
            {
                if (player.gameObject.scene != scene || !player.CompareTag("Player") ||
                    !player.TryGetComponent(out Rigidbody2D body))
                    continue;

                funPlayer = player;
                funBody = body;
                originalGravity = body.gravityScale;
                originalSpeed = player.Speed;
                originalJump = player.JumpForce;
                originalScale = player.transform.localScale;
                funRenderers = player.GetComponentsInChildren<SpriteRenderer>(true);
                originalColors = new Color[funRenderers.Length];
                originalFlips = new bool[funRenderers.Length];
                for (int i = 0; i < funRenderers.Length; i++)
                {
                    originalColors[i] = funRenderers[i].color;
                    originalFlips[i] = funRenderers[i].flipY;
                }
                airJumpUsed = false;
                rainbowApplied = false;
                flipApplied = false;
                sizeApplied = false;
                break;
            }
        }

        if (funPlayer == null || funBody == null)
            return;

        if (chaos && funPlayer.Lives > 0)
        {
            chaosTime -= Time.deltaTime;
            if (chaosTime <= 0f)
            {
                int offset = Random.Range(1, ChaosNames.Length);
                chaosEffect = (ChaosEffect)(((int)chaosEffect + offset) % ChaosNames.Length);
                chaosTime = 15f;
            }
        }

        funBody.gravityScale = originalGravity * (moonGravity || (chaos && chaosEffect == ChaosEffect.Moon) ? 0.28f : 1f);
        funPlayer.Speed = originalSpeed * (turbo || (chaos && chaosEffect == ChaosEffect.Turbo) ? 1.8f : 1f);
        funPlayer.JumpForce = originalJump * (highJump || (chaos && chaosEffect == ChaosEffect.HighJump) ? 1.55f : 1f);
        if (funPlayer.IsGrounded)
            airJumpUsed = false;

        if (!Application.isFocused || Time.timeScale <= 0f || funPlayer.Lives <= 0)
            return;

        if (doubleJump && !airJumpUsed && !funPlayer.IsGrounded && Input.GetKeyDown(KeyCode.Space))
        {
            airJumpUsed = true;
            funBody.velocity = new Vector2(funBody.velocity.x, 0f);
            funBody.AddForce(Vector2.up * funPlayer.JumpForce, ForceMode2D.Impulse);
        }

        if (checkpointEnabled && Input.GetKeyDown(KeyCode.F6))
            SaveCheckpoint();
        if (checkpointEnabled && Input.GetKeyDown(KeyCode.F7))
            ReturnToCheckpoint();
    }

    private void LateUpdate()
    {
        if (funPlayer == null)
            return;

        SizeMode activeSize = size;
        if (chaos && chaosEffect == ChaosEffect.Tiny)
            activeSize = SizeMode.Tiny;
        else if (chaos && chaosEffect == ChaosEffect.Giant)
            activeSize = SizeMode.Giant;

        if (activeSize != SizeMode.Normal || sizeApplied)
            ApplySize(activeSize == SizeMode.Tiny ? 0.55f : activeSize == SizeMode.Giant ? 1.6f : 1f);
        sizeApplied = activeSize != SizeMode.Normal;
        UpdateFunSprites();
    }

    private void ApplySize(float multiplier)
    {
        var playerTransform = funPlayer.transform;
        var scale = originalScale * multiplier;
        scale.x = Mathf.Abs(scale.x) * Mathf.Sign(playerTransform.localScale.x);
        playerTransform.localScale = scale;
    }

    private void UpdateFunSprites()
    {
        if (rainbow || rainbowApplied || upsideDown || flipApplied)
        {
            Color tint = Color.HSVToRGB(Mathf.Repeat(Time.unscaledTime * 0.42f, 1f), 0.75f, 1f);
            for (int i = 0; i < funRenderers.Length; i++)
            {
                var sprite = funRenderers[i];
                if (sprite == null)
                    continue;
                if (rainbow || rainbowApplied)
                    sprite.color = rainbow ? new Color(tint.r, tint.g, tint.b, originalColors[i].a) : originalColors[i];
                if (upsideDown || flipApplied)
                    sprite.flipY = originalFlips[i] ^ upsideDown;
            }
        }
        rainbowApplied = rainbow;
        flipApplied = upsideDown;
    }

    private void RestoreFunPlayer()
    {
        if (funPlayer == null)
            return;
        if (funBody != null)
            funBody.gravityScale = originalGravity;
        funPlayer.Speed = originalSpeed;
        funPlayer.JumpForce = originalJump;
        if (sizeApplied)
            ApplySize(1f);
        for (int i = 0; i < funRenderers.Length; i++)
        {
            var sprite = funRenderers[i];
            if (sprite == null)
                continue;
            if (rainbowApplied)
                sprite.color = originalColors[i];
            if (flipApplied)
                sprite.flipY = originalFlips[i];
        }
    }

    private void SaveCheckpoint()
    {
        if (funBody == null || funPlayer.Lives <= 0 || !funPlayer.IsGrounded)
        {
            checkpointStatus = "Stand on solid ground to save a checkpoint.";
            return;
        }
        checkpoint = funBody.position;
        checkpointStatus = "Checkpoint saved.";
    }

    private void ReturnToCheckpoint()
    {
        if (!checkpoint.HasValue || funBody == null || funPlayer.Lives <= 0)
        {
            checkpointStatus = "No checkpoint available.";
            return;
        }
        funBody.velocity = Vector2.zero;
        funBody.position = checkpoint.Value;
        airJumpUsed = false;
        checkpointStatus = "Returned to checkpoint.";
    }

    private void DrawFunMods()
    {
        funScroll = GUILayout.BeginScrollView(funScroll);
        moonGravity = GUILayout.Toggle(moonGravity, "Moon Gravity");
        turbo = GUILayout.Toggle(turbo, "Turbo Speed");
        highJump = GUILayout.Toggle(highJump, "High Jump");
        if (GUILayout.Toggle(size == SizeMode.Tiny, "Tiny Mode") != (size == SizeMode.Tiny))
            size = size == SizeMode.Tiny ? SizeMode.Normal : SizeMode.Tiny;
        if (GUILayout.Toggle(size == SizeMode.Giant, "Giant Mode") != (size == SizeMode.Giant))
            size = size == SizeMode.Giant ? SizeMode.Normal : SizeMode.Giant;
        rainbow = GUILayout.Toggle(rainbow, "Rainbow Skin");
        upsideDown = GUILayout.Toggle(upsideDown, "Upside-Down Sprite");
        doubleJump = GUILayout.Toggle(doubleJump, "Double Jump (Space)");
        checkpointEnabled = GUILayout.Toggle(checkpointEnabled, "Practice Checkpoint");
        if (checkpointEnabled)
        {
            if (GUILayout.Button("Save Checkpoint (F6)"))
                SaveCheckpoint();
            if (GUILayout.Button("Return to Checkpoint (F7)"))
                ReturnToCheckpoint();
            if (checkpointStatus.Length > 0)
                GUILayout.Label(checkpointStatus);
        }
        chaos = GUILayout.Toggle(chaos, "Chaos Mode");
        if (chaos)
            GUILayout.Label(chaosTime > 0f ? $"{ChaosNames[(int)chaosEffect]} ({Mathf.CeilToInt(chaosTime)}s)" : "Starts in a level.");
        else
            chaosTime = 0f;
        GUILayout.EndScrollView();
    }
}
