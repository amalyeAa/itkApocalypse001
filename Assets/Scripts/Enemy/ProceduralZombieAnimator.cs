
using UnityEngine;
using UnityEngine.AI;

public class ProceduralZombieAnimator : MonoBehaviour
{
    private NavMeshAgent agent;

    private Transform visual;
    private Transform leftArm;
    private Transform rightArm;
    private Transform leftLeg;
    private Transform rightLeg;
    private Transform head;

    private float animationTime;
    private float attackTimer;

    private bool isDead = false;

    private float deathTimer;

    private Material skinMat;
    private Material shirtMat;
    private Material pantsMat;
    private Material eyeMat;

    [Header("Animation Settings")]
    public float attackAnimationDuration = 0.7f;
    public float deathAnimationSpeed = 3f;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();

        skinMat = CreateMaterial(
            new Color(0.48f, 0.58f, 0.40f)
        );

        shirtMat = CreateMaterial(
            new Color(0.25f, 0.12f, 0.13f)
        );

        pantsMat = CreateMaterial(
            new Color(0.12f, 0.13f, 0.16f)
        );

        eyeMat = CreateMaterial(
            new Color(0.8f, 0.05f, 0.03f)
        );

        Transform oldModel = transform.Find("default");

        if (oldModel != null)
        {
            oldModel.gameObject.SetActive(false);
        }

        BuildZombie();
    }

    Material CreateMaterial(Color color)
    {
        Shader shader = Shader.Find(
            "Universal Render Pipeline/Lit"
        );

        if (shader == null)
        {
            shader = Shader.Find("Standard");
        }

        Material mat = new Material(shader);
        mat.color = color;

        return mat;
    }

    Transform CreatePart(
        string partName,
        Transform parent,
        Vector3 position,
        Vector3 scale,
        Material material)
    {
        GameObject part = GameObject.CreatePrimitive(
            PrimitiveType.Cube
        );

        part.name = partName;

        part.transform.SetParent(parent);
        part.transform.localPosition = position;
        part.transform.localRotation = Quaternion.identity;
        part.transform.localScale = scale;

        Renderer renderer = part.GetComponent<Renderer>();
        renderer.material = material;

        Collider partCollider = part.GetComponent<Collider>();

        if (partCollider != null)
        {
            Destroy(partCollider);
        }

        return part.transform;
    }

    void BuildZombie()
    {
        GameObject body = new GameObject("ZombieVisual");

        visual = body.transform;
        visual.SetParent(transform);

        visual.localPosition = Vector3.zero;
        visual.localRotation = Quaternion.identity;
        visual.localScale = Vector3.one;

        // TORSO
        CreatePart(
            "Torso",
            visual,
            new Vector3(0, 1.15f, 0),
            new Vector3(0.65f, 0.8f, 0.35f),
            shirtMat
        );

        // HEAD
        head = CreatePart(
            "Head",
            visual,
            new Vector3(0, 1.8f, 0),
            new Vector3(0.42f, 0.42f, 0.4f),
            skinMat
        );

        // EYES
        CreatePart(
            "LeftEye",
            head,
            new Vector3(-0.11f, 0.04f, 0.51f),
            new Vector3(0.07f, 0.07f, 0.025f),
            eyeMat
        );

        CreatePart(
            "RightEye",
            head,
            new Vector3(0.11f, 0.04f, 0.51f),
            new Vector3(0.07f, 0.07f, 0.025f),
            eyeMat
        );

        // ARMS
        leftArm = CreatePart(
            "LeftArm",
            visual,
            new Vector3(-0.43f, 1.35f, 0),
            new Vector3(0.2f, 0.75f, 0.22f),
            skinMat
        );

        rightArm = CreatePart(
            "RightArm",
            visual,
            new Vector3(0.43f, 1.35f, 0),
            new Vector3(0.2f, 0.75f, 0.22f),
            skinMat
        );

        // LEGS
        leftLeg = CreatePart(
            "LeftLeg",
            visual,
            new Vector3(-0.18f, 0.45f, 0),
            new Vector3(0.25f, 0.8f, 0.3f),
            pantsMat
        );

        rightLeg = CreatePart(
            "RightLeg",
            visual,
            new Vector3(0.18f, 0.45f, 0),
            new Vector3(0.25f, 0.8f, 0.3f),
            pantsMat
        );
    }

    void Update()
    {
        if (visual == null) return;

        if (isDead)
        {
            HandleDeathAnimation();
            return;
        }

        HandleMovementAnimation();
        HandleAttackAnimation();
    }

    void HandleMovementAnimation()
    {
        float movement = 0f;

        if (agent != null &&
            agent.enabled &&
            agent.isOnNavMesh)
        {
            movement = agent.velocity.magnitude;
        }

        if (movement > 0.15f)
        {
            animationTime +=
                Time.deltaTime * movement * 2.5f;

            float swing =
                Mathf.Sin(animationTime) * 30f;

            leftLeg.localRotation =
                Quaternion.Euler(swing, 0, 0);

            rightLeg.localRotation =
                Quaternion.Euler(-swing, 0, 0);

            if (attackTimer <= 0f)
            {
                leftArm.localRotation =
                    Quaternion.Euler(-swing, 0, 0);

                rightArm.localRotation =
                    Quaternion.Euler(swing, 0, 0);
            }
        }
        else
        {
            animationTime += Time.deltaTime * 2f;

            float idle =
                Mathf.Sin(animationTime) * 4f;

            leftLeg.localRotation =
                Quaternion.identity;

            rightLeg.localRotation =
                Quaternion.identity;

            if (attackTimer <= 0f)
            {
                leftArm.localRotation =
                    Quaternion.Euler(-idle, 0, -5f);

                rightArm.localRotation =
                    Quaternion.Euler(idle, 0, 5f);
            }
        }
    }

    public void PlayAttack()
    {
        if (isDead) return;

        attackTimer = attackAnimationDuration;
    }

    void HandleAttackAnimation()
    {
        if (attackTimer <= 0f) return;

        attackTimer -= Time.deltaTime;

        float progress =
            1f - (attackTimer / attackAnimationDuration);

        // Gerakan tangan maju dan kembali.
        float attackSwing;

        if (progress < 0.5f)
        {
            attackSwing =
                Mathf.Lerp(0f, -75f, progress * 2f);
        }
        else
        {
            attackSwing =
                Mathf.Lerp(-75f, 0f, (progress - 0.5f) * 2f);
        }

        leftArm.localRotation =
            Quaternion.Euler(attackSwing, 0, -10f);

        rightArm.localRotation =
            Quaternion.Euler(attackSwing, 0, 10f);
    }

    public void PlayDeath()
    {
        if (isDead) return;

        isDead = true;
        deathTimer = 0f;

        attackTimer = 0f;
    }

    void HandleDeathAnimation()
    {
        deathTimer += Time.deltaTime;

        Quaternion fallenRotation =
            Quaternion.Euler(0f, 0f, 85f);

        visual.localRotation = Quaternion.Slerp(
            visual.localRotation,
            fallenRotation,
            Time.deltaTime * deathAnimationSpeed
        );
    }
}
