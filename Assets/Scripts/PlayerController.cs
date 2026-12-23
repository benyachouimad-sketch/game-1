using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Hero movement for the Casablanca platformer.
///
/// IMPORTANT: this project is set to the new Input System only
/// (ProjectSettings.activeInputHandler = 1), so the legacy
/// Input.GetKey / Input.GetAxis API is disabled and would throw at runtime.
/// This class therefore polls UnityEngine.InputSystem.Keyboard directly.
///
/// Controls
///   A / D  or  Left / Right Arrow   walk
///   Left Shift                     run
///   Space / W / Up Arrow           jump  (release early for a short hop)
///   J                             punch
///   K                             kick
///   H                             hurt (preview - plays the HURT animation)
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(BoxCollider2D))]
public class PlayerController : MonoBehaviour
{
    [Header("Speeds (units per second)")]
    public float walkSpeed = 3.5f;
    public float runSpeed = 6f;

    [Header("Acceleration (units per second squared)")]
    public float groundAcceleration = 45f;
    public float groundDeceleration = 55f;
    public float airAcceleration = 30f;

    [Header("Jump")]
    [Tooltip("Apex height of a full jump, in world units (hero is 0.9 units tall).")]
    public float jumpHeight = 1.6f;
    [Tooltip("Downward acceleration applied to the rigidbody.")]
    public float gravity = 30f;
    [Range(0f, 0.3f)] public float coyoteTime = 0.10f;
    [Range(0f, 0.3f)] public float jumpBufferTime = 0.12f;
    [Range(0f, 1f)] public float jumpCutMultiplier = 0.45f;

    [Header("Ground check")]
    public LayerMask groundLayers = ~0;
    public float groundCheckWidthScale = 0.9f;

    // Thin box that sits just below the feet. Its top edge stays strictly
    // below the player's own collider, so it can never detect the player.
    const float CheckHeight = 0.06f;
    const float CheckGap = 0.02f;

    Rigidbody2D rb;
    BoxCollider2D col;
    SpriteRenderer sr;
    Animator animator;
    readonly Collider2D[] groundHits = new Collider2D[4];

    float moveInput;
    bool runHeld;
    bool jumpHeld;
    bool jumpPressed;
    bool jumpReleased;
    bool punchPressed;
    bool kickPressed;
    bool hurtPressed;
    bool punchHeld;
    bool kickHeld;
    bool hurtHeld;

    float jumpBufferTimer;
    float coyoteTimer;
    bool grounded;

    // The source art is drawn facing right, so "facing right" = no flip.
    bool facingRight = true;

    /// <summary>True while a ground collider is under the feet.</summary>
    public bool IsGrounded { get { return grounded; } }

    /// <summary>Current horizontal velocity, handy for driving an Animator later.</summary>
    public float HorizontalSpeed { get { return rb != null ? rb.linearVelocity.x : 0f; } }

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        col = GetComponent<BoxCollider2D>();
        sr = GetComponent<SpriteRenderer>();
        animator = GetComponent<Animator>();

        rb.freezeRotation = true;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        ApplyGravityScale();
    }

    void OnValidate()
    {
        // Keep the rigidbody in sync when gravity is tweaked in the Inspector.
        if (rb != null) ApplyGravityScale();
    }

    void ApplyGravityScale()
    {
        float baseGravity = Mathf.Abs(Physics2D.gravity.y);
        if (baseGravity > 0.0001f)
            rb.gravityScale = gravity / baseGravity;
    }

    void Update()
    {
        ReadInput();
        UpdateGroundCheck();
        UpdateTimers();
        UpdateFacing();
        UpdateAnimator();
    }

    // -------------------------------------------------------------- animator
    void UpdateAnimator()
    {
        if (animator == null) return;

        // Animations_player_v2 reads "Speed" to pick Idle / Move / Run
        // (0.5 = start walking, 4.75 = start running).
        // Velocity is used rather than the raw input so the hero also settles
        // back to Idle while decelerating.
        animator.SetFloat("Speed", Mathf.Abs(rb.linearVelocity.x));

        // Grounded drives the jump links (see JumpLinker):
        // locomotion -> Hero_Jump when airborne, back on landing.
        animator.SetBool("Grounded", grounded);

        // One-shot states. Triggers are consumed by the Animator, so the
        // pressed flag is cleared straight away: one key press = one hit.
        if (punchPressed) { animator.SetTrigger("Punch"); punchPressed = false; }
        if (kickPressed)  { animator.SetTrigger("Kick");  kickPressed = false; }
        if (hurtPressed)  { animator.SetTrigger("Hurt");  hurtPressed = false; }
    }

    void FixedUpdate()
    {
        ApplyHorizontalMovement();
        ApplyJump();
    }

    // ------------------------------------------------------------------ input
    void ReadInput()
    {
        var kb = Keyboard.current;
        if (kb == null)
        {
            moveInput = 0f;
            runHeld = false;
            jumpPressed = false;
            jumpReleased = false;
            punchPressed = false;
            kickPressed = false;
            hurtPressed = false;
            return;
        }

        float h = 0f;
        if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
        if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
        moveInput = Mathf.Clamp(h, -1f, 1f);

        runHeld = kb.leftShiftKey.isPressed;

        bool jumpNow = kb.spaceKey.isPressed || kb.wKey.isPressed || kb.upArrowKey.isPressed;
        jumpPressed = jumpNow && !jumpHeld;
        jumpReleased = !jumpNow && jumpHeld;
        jumpHeld = jumpNow;

        if (jumpPressed)
            jumpBufferTimer = jumpBufferTime;

        // Variable jump height: letting go early cuts the upward speed.
        if (jumpReleased && rb.linearVelocity.y > 0f)
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, rb.linearVelocity.y * jumpCutMultiplier);

        // One-shot attack keys, edge-detected so one press = one trigger.
        bool punchNow = kb.jKey.isPressed;
        punchPressed = punchNow && !punchHeld;
        punchHeld = punchNow;

        bool kickNow = kb.kKey.isPressed;
        kickPressed = kickNow && !kickHeld;
        kickHeld = kickNow;

        bool hurtNow = kb.hKey.isPressed;
        hurtPressed = hurtNow && !hurtHeld;
        hurtHeld = hurtNow;
    }

    // ------------------------------------------------------------ ground check
    void UpdateGroundCheck()
    {
        Bounds b = col.bounds;

        Vector2 size = new Vector2(b.size.x * groundCheckWidthScale, CheckHeight);
        Vector2 center = new Vector2(b.center.x, b.min.y - CheckGap - CheckHeight * 0.5f);

        var filter = new ContactFilter2D();
        filter.useTriggers = false;
        filter.useLayerMask = true;
        filter.layerMask = groundLayers;

        int count = Physics2D.OverlapBox(center, size, 0f, filter, groundHits);

        bool foundGround = false;
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = groundHits[i];
            if (hit != null && hit.transform != transform && !hit.isTrigger)
            {
                foundGround = true;
                break;
            }
        }

        grounded = foundGround;
        if (grounded)
            coyoteTimer = coyoteTime;
    }

    void UpdateTimers()
    {
        jumpBufferTimer -= Time.deltaTime;
        coyoteTimer -= Time.deltaTime;
    }

    // ---------------------------------------------------------------- facing
    void UpdateFacing()
    {
        // Holding a direction turns the hero; standing still keeps the last way.
        if (moveInput > 0.01f && !facingRight) SetFacing(true);
        else if (moveInput < -0.01f && facingRight) SetFacing(false);
    }

    void SetFacing(bool right)
    {
        facingRight = right;
        if (sr != null) sr.flipX = !right;
    }

    // --------------------------------------------------------------- physics
    void ApplyHorizontalMovement()
    {
        float maxSpeed = runHeld ? runSpeed : walkSpeed;
        float target = moveInput * maxSpeed;

        float rate;
        if (Mathf.Abs(moveInput) > 0.01f)
            rate = grounded ? groundAcceleration : airAcceleration;
        else
            rate = grounded ? groundDeceleration : airAcceleration * 0.5f;

        float vx = Mathf.MoveTowards(rb.linearVelocity.x, target, rate * Time.fixedDeltaTime);
        rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);
    }

    void ApplyJump()
    {
        bool canJump = grounded || coyoteTimer > 0f;
        if (jumpBufferTimer <= 0f || !canJump) return;

        // v = sqrt(2 * g * h) gives exactly `jumpHeight` of rise.
        float jumpSpeed = Mathf.Sqrt(2f * gravity * Mathf.Max(0.01f, jumpHeight));
        rb.linearVelocity = new Vector2(rb.linearVelocity.x, jumpSpeed);

        jumpBufferTimer = 0f;
        coyoteTimer = 0f;
        grounded = false;
    }
}
