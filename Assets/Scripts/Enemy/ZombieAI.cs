
using UnityEngine;
using UnityEngine.AI;

public class ZombieAI : MonoBehaviour
{
    [Header("Player Detection")]
    public Transform player;
    public float detectionRange = 15f;
    public float attackRange = 2f;

    [Header("Movement")]
    public float moveSpeed = 2f;

    [Header("Attack")]
    public float attackDamage = 10f;
    public float attackCooldown = 2f;

    private NavMeshAgent agent;
    private SurvivalStats playerStats;
    private ProceduralZombieAnimator zombieAnimator;

    private float nextAttackTime;
    private bool isDead = false;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        zombieAnimator = GetComponent<ProceduralZombieAnimator>();

        if (player != null)
        {
            playerStats = player.GetComponent<SurvivalStats>();
        }

        if (agent != null)
        {
            agent.speed = moveSpeed;
        }
    }

    void Update()
    {
        if (isDead || player == null || agent == null)
            return;

        if (!agent.enabled || !agent.isOnNavMesh)
            return;

        float distance = Vector3.Distance(
            transform.position,
            player.position
        );

        if (distance <= detectionRange)
        {
            if (distance > attackRange)
            {
                ChasePlayer();
            }
            else
            {
                AttackPlayer();
            }
        }
        else
        {
            agent.isStopped = true;
        }
    }

    void ChasePlayer()
    {
        agent.isStopped = false;
        agent.SetDestination(player.position);
    }

    void AttackPlayer()
    {
        agent.isStopped = true;

        // Zombie menghadap ke arah Player.
        Vector3 direction = player.position - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude > 0.01f)
        {
            Quaternion targetRotation =
                Quaternion.LookRotation(direction);

            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                Time.deltaTime * 5f
            );
        }

        if (Time.time >= nextAttackTime)
        {
            if (zombieAnimator != null)
            {
                zombieAnimator.PlayAttack();
            }

            if (playerStats != null)
            {
                playerStats.TakeDamage(attackDamage);
            }

            nextAttackTime = Time.time + attackCooldown;

            Debug.Log("Zombie menyerang Player!");
        }
    }

    public void StopZombie()
    {
        isDead = true;

        if (agent != null && agent.enabled)
        {
            agent.isStopped = true;
            agent.enabled = false;
        }

        enabled = false;
    }
}
