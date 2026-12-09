
using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Movement")]
    public float walkSpeed = 4f;
    public float runSpeed = 7f;
    public float jumpHeight = 1.5f;
    public float gravity = -20f;

    [Header("Mouse Look")]
    public Transform playerCamera;
    public float mouseSensitivity = 150f;
    public float minLookAngle = -80f;
    public float maxLookAngle = 80f;

    [Header("Footstep Audio")]
    public AudioSource footstepAudioSource;
    public AudioClip walkClip;
    public AudioClip runClip;
    [Range(0f, 1f)] public float walkVolume = 0.55f;
    [Range(0f, 1f)] public float runVolume = 0.75f;

    private CharacterController controller;
    private SurvivalStats survivalStats;

    private Vector3 velocity;
    private float cameraRotationX = 0f;

    void Start()
    {
        controller = GetComponent<CharacterController>();
        survivalStats = GetComponent<SurvivalStats>();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (survivalStats == null)
        {
            Debug.LogError("SurvivalStats belum terpasang pada Player!");
        }

        if (footstepAudioSource == null)
        {
            footstepAudioSource = gameObject.AddComponent<AudioSource>();
            footstepAudioSource.loop = true;
            footstepAudioSource.playOnAwake = false;
            footstepAudioSource.spatialBlend = 0f;
        }
    }

    void OnDisable()
    {
        StopFootsteps();
    }

    void Update()
    {
        if (Time.timeScale == 0f)
        {
            StopFootsteps();
            return;
        }

        MovePlayer();
        LookAround();
    }

    void MovePlayer()
    {
        bool isGrounded = controller.isGrounded;

        if (isGrounded && velocity.y < 0)
        {
            velocity.y = -2f;
        }

        float x = Input.GetAxis("Horizontal");
        float z = Input.GetAxis("Vertical");

        Vector3 move = transform.right * x + transform.forward * z;

        bool isMoving = move.magnitude > 0.1f;

        bool wantsToRun =
            Input.GetKey(KeyCode.LeftShift) && isMoving;

        // Periksa dan kurangi stamina terlebih dahulu.
        bool canRun = survivalStats != null &&
                      survivalStats.UpdateStamina(wantsToRun);

        // Tentukan kecepatan berdasarkan stamina terbaru.
        float currentSpeed = canRun ? runSpeed : walkSpeed;

        controller.Move(
            move.normalized * currentSpeed * Time.deltaTime
        );

        UpdateFootsteps(isGrounded && isMoving, canRun);

        if (Input.GetKeyDown(KeyCode.Space) && isGrounded)
        {
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }

        velocity.y += gravity * Time.deltaTime;

        controller.Move(velocity * Time.deltaTime);
    }

    void UpdateFootsteps(bool shouldPlay, bool isRunning)
    {
        if (footstepAudioSource == null)
            return;

        AudioClip resolvedWalk = walkClip != null
            ? walkClip
            : (GameAudioManager.Instance != null ? GameAudioManager.Instance.walkClip : null);

        AudioClip resolvedRun = runClip != null
            ? runClip
            : (GameAudioManager.Instance != null ? GameAudioManager.Instance.runClip : null);

        AudioClip targetClip = isRunning ? resolvedRun : resolvedWalk;
        if (targetClip == null)
            targetClip = resolvedWalk;

        if (!shouldPlay || targetClip == null)
        {
            StopFootsteps();
            return;
        }

        footstepAudioSource.volume = isRunning ? runVolume : walkVolume;

        if (footstepAudioSource.clip != targetClip)
        {
            footstepAudioSource.clip = targetClip;
            footstepAudioSource.Play();
        }
        else if (!footstepAudioSource.isPlaying)
        {
            footstepAudioSource.Play();
        }
    }

    void StopFootsteps()
    {
        if (footstepAudioSource != null && footstepAudioSource.isPlaying)
        {
            footstepAudioSource.Stop();
        }
    }

    void LookAround()
    {
        float mouseX = Input.GetAxis("Mouse X") *
                       mouseSensitivity * Time.deltaTime;

        float mouseY = Input.GetAxis("Mouse Y") *
                       mouseSensitivity * Time.deltaTime;

        cameraRotationX -= mouseY;

        cameraRotationX = Mathf.Clamp(
            cameraRotationX,
            minLookAngle,
            maxLookAngle
        );

        playerCamera.localRotation =
            Quaternion.Euler(cameraRotationX, 0f, 0f);

        transform.Rotate(Vector3.up * mouseX);
    }
}
