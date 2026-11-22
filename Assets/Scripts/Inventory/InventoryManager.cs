
using UnityEngine;
using TMPro;

public class InventoryManager : MonoBehaviour
{
    [Header("Inventory UI")]
    public TMP_Text foodCountText;
    public TMP_Text bandageCountText;

    [Header("Survival System")]
    public SurvivalStats survivalStats;

    [Header("Item Restore Amount")]
    public float foodRestore = 30f;
    public float bandageRestore = 40f;

    private int foodCount = 0;
    private int bandageCount = 0;

    void Start()
    {
        UpdateInventoryUI();
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1))
        {
            UseFood();
        }

        if (Input.GetKeyDown(KeyCode.Alpha2))
        {
            UseBandage();
        }
    }

    public void AddItem(PickupItem.ItemType itemType, int amount)
    {
        switch (itemType)
        {
            case PickupItem.ItemType.Food:
                foodCount += amount;
                break;

            case PickupItem.ItemType.Bandage:
                bandageCount += amount;
                break;
        }

        UpdateInventoryUI();
    }

    void UseFood()
    {
        if (foodCount <= 0) return;

        foodCount--;
        survivalStats.RestoreHunger(foodRestore);

        UpdateInventoryUI();

        Debug.Log("Food digunakan!");
    }

    void UseBandage()
    {
        if (bandageCount <= 0) return;

        bandageCount--;
        survivalStats.RestoreHealth(bandageRestore);

        UpdateInventoryUI();

        Debug.Log("Bandage digunakan!");
    }

    void UpdateInventoryUI()
    {
        foodCountText.text = "[1] Food: " + foodCount;
        bandageCountText.text = "[2] Bandage: " + bandageCount;
    }
}
