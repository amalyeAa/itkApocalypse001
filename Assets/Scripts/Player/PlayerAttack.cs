
using UnityEngine;

public class PlayerAttack : MonoBehaviour
{
    public Camera playerCamera;
    public float attackRange = 3f;
    public float attackDamage = 25f;
    public float attackCooldown = 0.8f;

    private float nextAttackTime;

    void Update()
    {
        if (Input.GetMouseButtonDown(0))
        {
            Attack();
        }
    }

    void Attack()
    {
        if (playerCamera == null)
        {
            Debug.LogError("Player Camera belum dihubungkan!");
            return;
        }

        if (Time.time < nextAttackTime)
            return;

        nextAttackTime = Time.time + attackCooldown;

        Ray ray = new Ray(
            playerCamera.transform.position,
            playerCamera.transform.forward
        );

        Debug.DrawRay(ray.origin, ray.direction * attackRange, Color.red, 1f);

        if (Physics.Raycast(ray, out RaycastHit hit, attackRange))
        {
            Debug.Log("Raycast mengenai: " + hit.collider.name);

            ZombieHealth zombie =
                hit.collider.GetComponentInParent<ZombieHealth>();

            if (zombie != null)
            {
                zombie.TakeDamage(attackDamage);
                Debug.Log("Zombie terkena serangan!");
            }
            else
            {
                Debug.Log("Objek terkena serangan bukan Zombie.");
            }
        }
        else
        {
            Debug.Log("Serangan tidak mengenai objek apa pun.");
        }
    }
}
