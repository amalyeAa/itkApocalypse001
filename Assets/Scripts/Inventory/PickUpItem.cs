
using UnityEngine;

public class PickupItem : MonoBehaviour
{
    public enum ItemType
    {
        Food,
        Bandage,
        Weapon,
        Ammo,
        Wood
    }

    [Header("Item Information")]
    public string itemName;
    public ItemType itemType;
    public int amount = 1;

    public void PickUp()
    {
        InventoryManager inventory =
            FindFirstObjectByType<InventoryManager>();

        if (inventory == null)
        {
            Debug.LogError("InventoryManager tidak ditemukan!");
            return;
        }

        inventory.AddItem(itemType, amount);

        Debug.Log("Picked Up: " + itemName);

        Destroy(gameObject);
    }
}
