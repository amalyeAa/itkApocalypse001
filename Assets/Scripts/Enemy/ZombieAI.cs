using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class ZombieAI : MonoBehaviour
{
    private enum ZombieState
    {
        Patrol,
        Chase,
        Search,
        Attack
    }

    public static readonly HashSet<ZombieAI> ActiveZombies = new HashSet<ZombieAI>();

    [Header("Player Detection")]
    public Transform player;
    public float detectionRange = 8.5f;
    public float attackRange = 2f;
    [Tooltip("Pengali radius kehilangan target (hysteresis) saat sudah mengejar agar state tidak bolak-balik di batas radius.")]
    public float loseTargetRangeMultiplier = 1.35f;
    [Tooltip("Selisih tinggi maksimum (sumbu Y) agar player dianggap berada di lantai yang sama saat deteksi awal.")]
    public float maxDetectionVerticalDelta = 2.0f;
    [Tooltip("Selisih tinggi maksimum (sumbu Y) selama mengejar sebelum target dianggap pindah lantai.")]
    public float maxChaseVerticalDelta = 2.6f;
    [Tooltip("Jika aktif, zombie memerlukan garis pandang (Line of Sight) tanpa terhalang dinding/lantai untuk mendeteksi player.")]
    public bool requireLineOfSightToDetect = true;
    [Tooltip("Waktu tenggang (detik) saat garis pandang terputus di tengah pengejaran sebelum masuk mode Search.")]
    public float lineOfSightGraceDuration = 1.2f;
    [Tooltip("Jika aktif, zombie langsung kehilangan target dan kembali patroli saat player masuk ke ruangan/kelas yang tidak dapat dijangkau NavMesh.")]
    public bool loseTargetWhenPlayerEntersRoom = true;
    public LayerMask detectionObstructionMask = ~0;

    [Header("Movement")]
    public float moveSpeed = 3.2f;
    public float chaseAcceleration = 26f;
    public float patrolAcceleration = 10f;
    public float chaseAngularSpeed = 480f;
    public float patrolAngularSpeed = 200f;
    public float chaseTurnSpeed = 11f;
    public float chaseRepathInterval = 0.08f;
    [Tooltip("Prediksi arah gerak player (detik) saat mengejar agar zombie responsif ketika player berbelok.")]
    public float chaseLeadTime = 0.18f;

    [Header("Stage Difficulty")]
    [Range(1, 3)] public int stageLevel = 1;
    public bool applyStageScalingOnStart = true;

    [Header("Patrol")]
    public bool enablePatrol = true;
    public float patrolSpeed = 1.45f;
    public float patrolRadius = 10f;
    public float patrolWaitMin = 1.5f;
    public float patrolWaitMax = 4.0f;
    public float patrolReachDistance = 1.2f;

    [Header("Patrol & Search Behavior")]
    public float patrolStoppingDistance = 0.25f;
    public float minPatrolStepDistance = 2.2f;
    public float maxPatrolHeightDelta = 1.6f;
    public float minZombiePatrolSpacing = 2.2f;
    public float searchDurationMin = 3.0f;
    public float searchDurationMax = 5.0f;

    [Header("Attack")]
    public float attackDamage = 10f;
    public float attackCooldown = 2f;
    public float attackTurnSpeed = 13f;
    [Tooltip("Hysteresis keluar mode Attack agar state tidak bergetar di batas attackRange.")]
    public float attackExitBuffer = 0.35f;

    [Header("Zombie Audio")]
    public AudioSource zombieAudioSource;
    public AudioClip zombieGrowlClip;
    [Range(0f, 1f)] public float growlVolume = 0.9f;
    public float minGrowlInterval = 4.5f;
    public float maxGrowlInterval = 8.5f;

    private NavMeshAgent agent;
    private SurvivalStats playerStats;
    private ProceduralZombieAnimator zombieAnimator;

    private ZombieState currentState = ZombieState.Patrol;
    private float nextAttackTime;
    private float nextGrowlTime;
    private bool wasChasing = false;
    private bool isDead = false;

    private Vector3 patrolOrigin;
    private Vector3 currentPatrolTarget;
    private float patrolWaitTimer;
    private float patrolTimeoutTimer;
    private bool hasPatrolDestination = false;
    private float patrolSpeedMultiplier = 1f;
    private float effectivePatrolRadius = 10f;
    private float chaseStoppingDistance = 1.5f;
    private NavMeshPath patrolPath;

    private Vector3 lastKnownPlayerPosition;
    private float searchTimer = 0f;

    private Vector3 lastChaseDestination;
    private float nextChaseRepathTime = 0f;
    private Vector3 lastTrackedPlayerPos;
    private Vector3 estimatedPlayerVelocity;
    private bool hasTrackedPlayerPos = false;

    private Vector3 lastStuckCheckPos;
    private float nextStuckCheckTime = 0f;
    private float stuckDuration = 0f;

    private float losLostTimer = 0f;
    private float nextLosCheckTime = 0f;
    private bool cachedHasLineOfSight = false;

    private NavMeshPath chaseCheckPath;
    private bool cachedPlayerReachable = true;
    private float nextReachableCheckTime = 0f;

    public bool IsChasingPlayer =>
        !isDead &&
        (currentState == ZombieState.Chase || currentState == ZombieState.Attack) &&
        enabled &&
        gameObject.activeInHierarchy;

    void OnEnable()
    {
        ActiveZombies.Add(this);
    }

    void OnDisable()
    {
        ActiveZombies.Remove(this);
    }

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        zombieAnimator = GetComponent<ProceduralZombieAnimator>();

        if (player == null)
        {
            PlayerMovement playerMovement = FindAnyObjectByType<PlayerMovement>();
            if (playerMovement != null)
            {
                player = playerMovement.transform;
            }
        }

        if (player != null)
        {
            playerStats = player.GetComponent<SurvivalStats>();
        }

        if (applyStageScalingOnStart)
        {
            ApplyStageDifficulty(stageLevel);
        }

        patrolPath = new NavMeshPath();
        chaseCheckPath = new NavMeshPath();
        patrolSpeedMultiplier = Random.Range(0.82f, 1.18f);
        effectivePatrolRadius = Mathf.Clamp(
            patrolRadius * Random.Range(0.75f, 1.05f),
            3f,
            Mathf.Max(3f, patrolRadius)
        );
        patrolWaitTimer = Random.Range(0.15f, 1.8f);
        nextStuckCheckTime = Time.time + Random.Range(0.4f, 0.9f);

        if (agent != null)
        {
            chaseStoppingDistance = agent.stoppingDistance;

            if (agent.enabled && !agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit startHit, 2.5f, agent.areaMask))
                {
                    agent.Warp(startHit.position);
                }
            }

            agent.avoidancePriority = Random.Range(25, 75);
            agent.speed = enablePatrol ? patrolSpeed * patrolSpeedMultiplier : moveSpeed;
            agent.acceleration = enablePatrol ? patrolAcceleration : chaseAcceleration;
            agent.angularSpeed = enablePatrol ? patrolAngularSpeed : chaseAngularSpeed;
            agent.autoBraking = enablePatrol;
        }

        if (player != null)
        {
            lastTrackedPlayerPos = player.position;
            hasTrackedPlayerPos = true;
        }

        patrolOrigin = transform.position;
        lastStuckCheckPos = transform.position;

        if (zombieAudioSource == null)
        {
            zombieAudioSource = GetComponent<AudioSource>();
            if (zombieAudioSource == null)
                zombieAudioSource = gameObject.AddComponent<AudioSource>();
        }

        zombieAudioSource.playOnAwake = false;
        zombieAudioSource.loop = false;
        zombieAudioSource.spatialBlend = 1f;
        zombieAudioSource.minDistance = 2f;
        zombieAudioSource.maxDistance = 22f;
        zombieAudioSource.rolloffMode = AudioRolloffMode.Logarithmic;

        nextGrowlTime = Time.time + Random.Range(0.5f, 2f);
    }

    void Update()
    {
        if (isDead || Time.timeScale == 0f || player == null || agent == null)
            return;

        if (!agent.enabled || !agent.isOnNavMesh)
            return;

        // Estimasi kecepatan horizontal player untuk respons cepat saat player berubah arah
        if (hasTrackedPlayerPos && Time.deltaTime > 0.0001f)
        {
            Vector3 instantVel = (player.position - lastTrackedPlayerPos) / Time.deltaTime;
            instantVel.y = 0f;
            if (instantVel.sqrMagnitude > 64f)
                instantVel = instantVel.normalized * 8f;
            estimatedPlayerVelocity = Vector3.Lerp(estimatedPlayerVelocity, instantVel, Mathf.Clamp01(Time.deltaTime * 12f));
        }
        lastTrackedPlayerPos = player.position;
        hasTrackedPlayerPos = true;

        Vector3 delta = player.position - transform.position;
        float horizontalDistance = new Vector2(delta.x, delta.z).magnitude;
        float verticalDelta = Mathf.Abs(delta.y);
        float fullDistance = delta.magnitude;

        bool isActivelyEngaged = currentState == ZombieState.Chase || currentState == ZombieState.Attack;

        // Bedakan lantai menggunakan selisih elevasi vertikal (sumbu Y) dengan hysteresis saat mengejar
        float allowedVerticalDelta = isActivelyEngaged ? maxChaseVerticalDelta : maxDetectionVerticalDelta;
        bool onSameFloor = verticalDelta <= allowedVerticalDelta;

        // Hysteresis radius masuk (detectionRange) vs radius lepas target (detectionRange * loseTargetRangeMultiplier)
        float activeRange = isActivelyEngaged
            ? detectionRange * Mathf.Max(1.1f, loseTargetRangeMultiplier)
            : detectionRange;
        bool withinHorizontalRange = horizontalDistance <= activeRange;

        bool hasValidDetection = false;
        bool playerUnreachableInRoom = false;

        if (onSameFloor && withinHorizontalRange)
        {
            if (loseTargetWhenPlayerEntersRoom)
            {
                bool activePathBlocked =
                    isActivelyEngaged &&
                    !agent.pathPending &&
                    agent.hasPath &&
                    agent.pathStatus != NavMeshPathStatus.PathComplete;

                if (Time.time >= nextReachableCheckTime || activePathBlocked)
                {
                    cachedPlayerReachable = IsPlayerReachableOnNavMesh(allowedVerticalDelta);
                    nextReachableCheckTime = Time.time + 0.12f;
                }

                if (!cachedPlayerReachable)
                {
                    playerUnreachableInRoom = true;
                    losLostTimer = 0f;
                    cachedHasLineOfSight = false;
                }
            }

            if (!playerUnreachableInRoom)
            {
                bool hasLineOfSight = true;
                if (requireLineOfSightToDetect)
                {
                    if (Time.time >= nextLosCheckTime || currentState == ZombieState.Attack)
                    {
                        cachedHasLineOfSight = HasLineOfSightToPlayer();
                        nextLosCheckTime = Time.time + 0.08f;
                    }

                    hasLineOfSight = cachedHasLineOfSight;
                }

                if (hasLineOfSight)
                {
                    losLostTimer = 0f;
                    hasValidDetection = true;
                }
                else if (isActivelyEngaged)
                {
                    losLostTimer += Time.deltaTime;
                    hasValidDetection = losLostTimer <= lineOfSightGraceDuration;
                }
            }
        }
        else
        {
            losLostTimer = 0f;
            cachedHasLineOfSight = false;
            nextLosCheckTime = 0f;
            cachedPlayerReachable = true;
            nextReachableCheckTime = 0f;
        }

        if (hasValidDetection)
        {
            hasPatrolDestination = false;
            patrolWaitTimer = 0f;
            stuckDuration = 0f;
            lastKnownPlayerPosition = player.position;
            searchTimer = Random.Range(searchDurationMin, searchDurationMax);

            if (!wasChasing)
            {
                wasChasing = true;
                nextChaseRepathTime = 0f;
                lastChaseDestination = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                TryPlayGrowl(forceImmediate: true);
            }

            float effectiveAttackRange = currentState == ZombieState.Attack
                ? attackRange + Mathf.Max(0f, attackExitBuffer)
                : attackRange;

            if (fullDistance > effectiveAttackRange ||
                (requireLineOfSightToDetect && !cachedHasLineOfSight))
            {
                currentState = ZombieState.Chase;
                ChasePlayer(horizontalDistance);
                TryPlayGrowl(forceImmediate: false);
            }
            else
            {
                currentState = ZombieState.Attack;
                AttackPlayer();
            }
        }
        else
        {
            if (playerUnreachableInRoom &&
                (currentState == ZombieState.Chase ||
                 currentState == ZombieState.Attack ||
                 currentState == ZombieState.Search))
            {
                // Player masuk ruangan/kelas: zombie langsung lepas target dan kembali patroli menjauh dari pintu
                ReturnToPatrolFromRoomEscape();
            }
            else if (currentState == ZombieState.Chase || currentState == ZombieState.Attack)
            {
                BeginSearch();
            }
            else if (currentState == ZombieState.Search)
            {
                SearchLastKnownPosition();
            }
            else
            {
                wasChasing = false;
                currentState = ZombieState.Patrol;

                if (enablePatrol)
                {
                    Patrol();
                }
                else
                {
                    agent.isStopped = true;
                }
            }
        }
    }

    void Patrol()
    {
        agent.stoppingDistance = patrolStoppingDistance;
        agent.speed = patrolSpeed * patrolSpeedMultiplier;
        agent.acceleration = patrolAcceleration;
        agent.angularSpeed = patrolAngularSpeed;
        agent.autoBraking = true;

        if (hasPatrolDestination)
        {
            patrolTimeoutTimer += Time.deltaTime;

            float reachThreshold = Mathf.Max(patrolReachDistance, agent.stoppingDistance + 0.35f);
            if (!agent.pathPending)
            {
                bool arrived = agent.hasPath &&
                               agent.pathStatus == NavMeshPathStatus.PathComplete &&
                               agent.remainingDistance <= reachThreshold;
                bool failedOrTimedOut = !agent.hasPath ||
                                        agent.pathStatus != NavMeshPathStatus.PathComplete ||
                                        patrolTimeoutTimer >= 12f;

                if (arrived || failedOrTimedOut)
                {
                    agent.isStopped = true;
                    agent.ResetPath();
                    hasPatrolDestination = false;
                    stuckDuration = 0f;
                    patrolWaitTimer = arrived
                        ? Random.Range(patrolWaitMin, patrolWaitMax)
                        : Random.Range(0.35f, 0.85f);
                    return;
                }

                if (Time.time >= nextStuckCheckTime)
                {
                    nextStuckCheckTime = Time.time + 0.5f;
                    float moved = Vector3.Distance(transform.position, lastStuckCheckPos);
                    lastStuckCheckPos = transform.position;

                    if (moved < 0.18f)
                    {
                        stuckDuration += 0.5f;
                        if (stuckDuration >= 1.5f)
                        {
                            agent.isStopped = true;
                            agent.ResetPath();
                            hasPatrolDestination = false;
                            stuckDuration = 0f;
                            patrolWaitTimer = Random.Range(0.3f, 0.7f);
                            return;
                        }
                    }
                    else
                    {
                        stuckDuration = 0f;
                    }
                }
            }

            return;
        }

        if (patrolWaitTimer > 0f)
        {
            patrolWaitTimer -= Time.deltaTime;
            agent.isStopped = true;
            return;
        }

        if (TryPickPatrolDestination())
            return;

        patrolWaitTimer = Random.Range(0.6f, 1.3f);
    }

    private bool IsPlayerReachableOnNavMesh(float allowedVerticalDelta)
    {
        if (player == null || agent == null || !agent.enabled || !agent.isOnNavMesh)
            return false;

        if (!NavMesh.SamplePosition(player.position, out NavMeshHit playerNavHit, 1.5f, agent.areaMask))
            return false;

        // Pastikan sample NavMesh tidak "loncat" keluar pintu saat player berada di dalam kelas/ruangan tertutup
        float snapHorizDist = Vector2.Distance(
            new Vector2(player.position.x, player.position.z),
            new Vector2(playerNavHit.position.x, playerNavHit.position.z)
        );
        if (snapHorizDist > 0.75f)
            return false;

        if (Mathf.Abs(playerNavHit.position.y - transform.position.y) > allowedVerticalDelta)
            return false;

        if (chaseCheckPath == null)
            chaseCheckPath = new NavMeshPath();

        if (!agent.CalculatePath(playerNavHit.position, chaseCheckPath))
            return false;

        if (chaseCheckPath.status != NavMeshPathStatus.PathComplete ||
            chaseCheckPath.corners == null ||
            chaseCheckPath.corners.Length == 0)
        {
            return false;
        }

        Vector3 lastCorner = chaseCheckPath.corners[chaseCheckPath.corners.Length - 1];
        float endDist = Vector2.Distance(
            new Vector2(lastCorner.x, lastCorner.z),
            new Vector2(player.position.x, player.position.z)
        );
        return endDist <= 1.0f;
    }

    private void ReturnToPatrolFromRoomEscape()
    {
        wasChasing = false;
        currentState = ZombieState.Patrol;
        hasPatrolDestination = false;
        stuckDuration = 0f;
        losLostTimer = 0f;
        patrolWaitTimer = 0f;

        agent.stoppingDistance = patrolStoppingDistance;
        agent.speed = patrolSpeed * patrolSpeedMultiplier;
        agent.acceleration = patrolAcceleration;
        agent.angularSpeed = patrolAngularSpeed;
        agent.autoBraking = true;
        agent.isStopped = false;
        agent.ResetPath();

        if (enablePatrol)
        {
            if (!TryPickPatrolDestination(preferAwayFromPlayer: true))
            {
                patrolWaitTimer = 0.25f;
                agent.isStopped = true;
            }
        }
        else
        {
            agent.isStopped = true;
        }
    }

    private bool TryPickPatrolDestination(bool preferAwayFromPlayer = false)
    {
        if (patrolPath == null)
            patrolPath = new NavMeshPath();

        Vector2 currentXZ = new Vector2(transform.position.x, transform.position.z);
        Vector2 originXZ = new Vector2(patrolOrigin.x, patrolOrigin.z);
        bool outsidePatrolArea = Vector2.Distance(currentXZ, originXZ) > effectivePatrolRadius * 1.15f;
        float currentPlayerHorizDist = player != null
            ? Vector2.Distance(currentXZ, new Vector2(player.position.x, player.position.z))
            : 0f;

        for (int attempt = 0; attempt < 10; attempt++)
        {
            Vector3 candidate;
            if (outsidePatrolArea && attempt < 4)
            {
                // Jika zombie terlalu jauh dari area patroli (mis. setelah mengejar), arahkan kembali ke sekitar spawn
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float r = Random.Range(0f, effectivePatrolRadius * 0.55f);
                candidate = patrolOrigin + new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
            }
            else
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float r = Mathf.Sqrt(Random.Range(0.08f, 1f)) * effectivePatrolRadius;
                candidate = patrolOrigin + new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
            }

            if (!NavMesh.SamplePosition(candidate, out NavMeshHit navHit, 2.5f, agent.areaMask))
                continue;

            if (Mathf.Abs(navHit.position.y - patrolOrigin.y) > maxPatrolHeightDelta)
                continue;

            Vector2 hitXZ = new Vector2(navHit.position.x, navHit.position.z);
            if (Vector2.Distance(hitXZ, originXZ) > effectivePatrolRadius + 0.5f)
                continue;

            if (preferAwayFromPlayer && player != null && attempt < 6)
            {
                float distToPlayer = Vector2.Distance(hitXZ, new Vector2(player.position.x, player.position.z));
                if (distToPlayer < Mathf.Max(4.5f, currentPlayerHorizDist + 1.5f))
                    continue;
            }

            float requiredStep = attempt >= 8 ? 1.5f : minPatrolStepDistance;
            if (Vector3.Distance(transform.position, navHit.position) < requiredStep)
                continue;

            if (attempt < 7 && IsTooCloseToOtherZombies(navHit.position))
                continue;

            if (!agent.CalculatePath(navHit.position, patrolPath) ||
                patrolPath.status != NavMeshPathStatus.PathComplete)
                continue;

            float pathLength = ComputePathLength(patrolPath);
            if (pathLength > effectivePatrolRadius * 1.85f)
                continue;

            agent.isStopped = false;
            agent.SetPath(patrolPath);
            currentPatrolTarget = navHit.position;
            hasPatrolDestination = true;
            patrolTimeoutTimer = 0f;
            stuckDuration = 0f;
            lastStuckCheckPos = transform.position;
            nextStuckCheckTime = Time.time + 0.5f;
            return true;
        }

        return false;
    }

    private bool IsTooCloseToOtherZombies(Vector3 candidatePoint)
    {
        float minSq = minZombiePatrolSpacing * minZombiePatrolSpacing;
        foreach (ZombieAI other in ActiveZombies)
        {
            if (other == null || other == this || other.isDead)
                continue;

            if ((other.transform.position - candidatePoint).sqrMagnitude < minSq)
                return true;

            if (other.hasPatrolDestination &&
                (other.currentPatrolTarget - candidatePoint).sqrMagnitude < minSq)
                return true;
        }

        return false;
    }

    private static float ComputePathLength(NavMeshPath path)
    {
        if (path == null || path.corners == null || path.corners.Length < 2)
            return 0f;

        float total = 0f;
        Vector3[] corners = path.corners;
        for (int i = 1; i < corners.Length; i++)
        {
            total += Vector3.Distance(corners[i - 1], corners[i]);
        }

        return total;
    }

    private void BeginSearch()
    {
        currentState = ZombieState.Search;
        hasPatrolDestination = false;
        stuckDuration = 0f;

        agent.stoppingDistance = 0.6f;
        agent.speed = Mathf.Lerp(patrolSpeed, moveSpeed, 0.65f);
        agent.acceleration = Mathf.Lerp(patrolAcceleration, chaseAcceleration, 0.6f);
        agent.angularSpeed = chaseAngularSpeed;
        agent.autoBraking = true;
        agent.isStopped = false;

        Vector3 searchTarget = lastKnownPlayerPosition;
        if (NavMesh.SamplePosition(lastKnownPlayerPosition, out NavMeshHit hit, 2.5f, agent.areaMask))
        {
            searchTarget = hit.position;
        }

        agent.SetDestination(searchTarget);
        lastStuckCheckPos = transform.position;
        nextStuckCheckTime = Time.time + 0.5f;
    }

    private void SearchLastKnownPosition()
    {
        searchTimer -= Time.deltaTime;

        bool reachedTarget = !agent.pathPending && agent.hasPath && agent.remainingDistance <= 1.2f;
        bool invalidOrPartialPath =
            !agent.pathPending &&
            (agent.pathStatus == NavMeshPathStatus.PathInvalid || agent.pathStatus == NavMeshPathStatus.PathPartial);

        if (invalidOrPartialPath)
        {
            ReturnToPatrolFromRoomEscape();
            return;
        }

        if (searchTimer <= 0f || reachedTarget)
        {
            wasChasing = false;
            currentState = ZombieState.Patrol;
            hasPatrolDestination = false;
            stuckDuration = 0f;

            agent.isStopped = true;
            agent.ResetPath();
            patrolWaitTimer = Random.Range(0.9f, 1.8f);
        }
    }

    void ChasePlayer(float horizontalDistance)
    {
        agent.stoppingDistance = chaseStoppingDistance;
        agent.speed = moveSpeed;
        agent.acceleration = chaseAcceleration;
        agent.angularSpeed = chaseAngularSpeed;
        agent.autoBraking = false;
        agent.isStopped = false;

        Vector3 targetPoint = player.position;
        if (chaseLeadTime > 0f && horizontalDistance > attackRange * 1.4f && estimatedPlayerVelocity.sqrMagnitude > 0.25f)
        {
            Vector3 leadOffset = Vector3.ClampMagnitude(estimatedPlayerVelocity * chaseLeadTime, 1.4f);
            Vector3 predicted = player.position + leadOffset;
            if (NavMesh.SamplePosition(predicted, out NavMeshHit leadHit, 1.0f, agent.areaMask) &&
                Mathf.Abs(leadHit.position.y - player.position.y) <= maxDetectionVerticalDelta)
            {
                targetPoint = leadHit.position;
            }
        }

        if (Time.time >= nextChaseRepathTime ||
            (targetPoint - lastChaseDestination).sqrMagnitude > 0.12f)
        {
            agent.SetDestination(targetPoint);
            lastChaseDestination = targetPoint;
            nextChaseRepathTime = Time.time + Mathf.Max(0.04f, chaseRepathInterval);
        }

        Vector3 steerDir = agent.hasPath ? (agent.steeringTarget - transform.position) : (player.position - transform.position);
        steerDir.y = 0f;
        if (steerDir.sqrMagnitude > 0.02f)
        {
            Quaternion targetRot = Quaternion.LookRotation(steerDir.normalized);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * chaseTurnSpeed);
        }
    }

    void AttackPlayer()
    {
        agent.stoppingDistance = chaseStoppingDistance;
        agent.autoBraking = true;
        agent.isStopped = true;

        // Zombie menghadap ke arah Player dengan cepat.
        Vector3 direction = player.position - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude > 0.01f)
        {
            Quaternion targetRotation =
                Quaternion.LookRotation(direction);

            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                Time.deltaTime * attackTurnSpeed
            );
        }

        if (Time.time >= nextAttackTime)
        {
            if (!HasLineOfSightToPlayer())
                return;

            if (zombieAnimator != null)
            {
                zombieAnimator.PlayAttack();
            }

            if (zombieAudioSource != null && !zombieAudioSource.isPlaying)
            {
                TryPlayGrowl(forceImmediate: true, pitchMin: 0.96f, pitchMax: 1.08f);
            }

            if (playerStats != null)
            {
                if (playerStats.TryBlockZombieAttack())
                {
                    Debug.Log("Serangan zombie ditahan oleh Shield Anti-Zombie!");
                }
                else
                {
                    playerStats.TakeDamage(attackDamage);
                }
            }

            nextAttackTime = Time.time + attackCooldown;

            Debug.Log("Zombie menyerang Player!");
        }
    }

    private bool HasLineOfSightToPlayer()
    {
        if (player == null)
            return false;

        Vector3 origin = transform.position + Vector3.up * 1.35f;
        Vector3 target = player.position + Vector3.up * 0.55f;

        if (Physics.Linecast(origin, target, out RaycastHit hit, detectionObstructionMask, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform != player &&
                !hit.transform.IsChildOf(player) &&
                hit.transform != transform &&
                !hit.transform.IsChildOf(transform))
            {
                return false;
            }
        }

        return true;
    }

    private void TryPlayGrowl(bool forceImmediate, float pitchMin = 0.90f, float pitchMax = 1.06f)
    {
        if (isDead || zombieAudioSource == null)
            return;

        if (!forceImmediate && Time.time < nextGrowlTime)
            return;

        if (zombieAudioSource.isPlaying)
            return;

        AudioClip clip = zombieGrowlClip != null
            ? zombieGrowlClip
            : (GameAudioManager.Instance != null ? GameAudioManager.Instance.zombieGrowlClip : null);

        if (clip == null)
            return;

        zombieAudioSource.pitch = Random.Range(pitchMin, pitchMax);
        zombieAudioSource.PlayOneShot(clip, growlVolume);
        nextGrowlTime = Time.time + Random.Range(minGrowlInterval, maxGrowlInterval);
    }

    public void ApplyStageDifficulty(int stage)
    {
        stageLevel = Mathf.Clamp(stage, 1, 3);

        switch (stageLevel)
        {
            case 1:
                moveSpeed = 3.2f;
                patrolSpeed = 1.45f;
                attackDamage = 10f;
                attackCooldown = 2.0f;
                detectionRange = 9.5f;
                break;

            case 2:
                moveSpeed = 3.65f;
                patrolSpeed = 1.65f;
                attackDamage = 14f;
                attackCooldown = 1.75f;
                detectionRange = 10.5f;
                break;

            case 3:
                moveSpeed = 4.15f;
                patrolSpeed = 1.9f;
                attackDamage = 18f;
                attackCooldown = 1.5f;
                detectionRange = 12.0f;
                break;
        }

        if (agent != null)
        {
            agent.speed = currentState == ZombieState.Patrol && enablePatrol
                ? patrolSpeed * patrolSpeedMultiplier
                : moveSpeed;
        }

        ZombieHealth zombieHealth = GetComponent<ZombieHealth>();
        if (zombieHealth != null)
        {
            zombieHealth.ApplyStageHealth(stageLevel);
        }
    }

    public void StopZombie()
    {
        isDead = true;
        hasPatrolDestination = false;
        currentState = ZombieState.Patrol;
        wasChasing = false;

        if (zombieAudioSource != null && zombieAudioSource.isPlaying)
        {
            zombieAudioSource.Stop();
        }

        if (agent != null && agent.enabled)
        {
            agent.isStopped = true;
            agent.enabled = false;
        }

        enabled = false;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Vector3 origin = Application.isPlaying ? patrolOrigin : transform.position;
        Gizmos.DrawWireSphere(origin, patrolRadius);

        Gizmos.color = new Color(0.85f, 0.1f, 0.1f, 0.85f);
        Gizmos.DrawWireSphere(transform.position, detectionRange);
    }
}
