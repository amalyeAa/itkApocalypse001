
using UnityEngine;
using TMPro;

public class InventoryManager : MonoBehaviour
{
    [Header("Inventory UI")]
    public TMP_Text foodCountText;
    public TMP_Text bandageCountText;
    public TMP_Text woodCountText;
    public TMP_Text woodDurabilityText;

    [Header("Survival System")]
    public SurvivalStats survivalStats;

    [Header("Weapon")]
    public GameObject woodHeldObject;
    public int maxWoodDurability = 10;

    [Header("Item Restore Amount")]
    public float foodRestore = 30f;
    public float bandageRestore = 40f;

    private int foodCount = 0;
    private int bandageCount = 0;
    private int woodCount = 0;

    private int currentWoodDurability = 0;

    private bool isWoodEquipped = false;

    public bool HasWood => woodCount > 0;
    public bool IsWoodEquipped => isWoodEquipped;

    void Start()
    {
        isWoodEquipped = false;

        if (woodHeldObject != null)
            woodHeldObject.SetActive(false);

        UpdateInventoryUI();
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1))
            UseFood();

        if (Input.GetKeyDown(KeyCode.Alpha2))
            UseBandage();

        if (Input.GetKeyDown(KeyCode.Alpha3))
            EquipWood();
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

            case PickupItem.ItemType.Wood:
                woodCount += amount;
                break;
        }

        UpdateInventoryUI();
    }

    void UseFood()
    {
        if (foodCount <= 0 || survivalStats == null)
            return;

        foodCount--;
        survivalStats.RestoreHunger(foodRestore);

        UpdateInventoryUI();

        Debug.Log("Food digunakan!");
    }

    void UseBandage()
    {
        if (bandageCount <= 0 || survivalStats == null)
            return;

        bandageCount--;
        survivalStats.RestoreHealth(bandageRestore);

        UpdateInventoryUI();

        Debug.Log("Bandage digunakan!");
    }

    void EquipWood()
    {
        if (isWoodEquipped)
        {
            isWoodEquipped = false;

            if (woodHeldObject != null)
                woodHeldObject.SetActive(false);

            Debug.Log("Kayu disimpan!");

            UpdateInventoryUI();
            return;
        }

        if (!HasWood)
        {
            Debug.Log("Kamu belum memiliki kayu!");
            return;
        }

        if (currentWoodDurability <= 0)
        {
            currentWoodDurability = maxWoodDurability;
        }

        isWoodEquipped = true;

        if (woodHeldObject != null)
            woodHeldObject.SetActive(true);

        Debug.Log("Kayu siap digunakan!");

        UpdateInventoryUI();
    }

    public void UseWoodDurability()
    {
        if (!isWoodEquipped || currentWoodDurability <= 0)
            return;

        currentWoodDurability--;

        Debug.Log(
            "Durability Kayu: " +
            currentWoodDurability + "/" +
            maxWoodDurability
        );

        if (currentWoodDurability <= 0)
        {
            BreakWood();
        }

        UpdateInventoryUI();
    }

    void BreakWood()
    {
        Debug.Log("KAYU HANCUR!");

        isWoodEquipped = false;

        woodCount--;

        if (woodHeldObject != null)
            woodHeldObject.SetActive(false);

        currentWoodDurability = 0;
    }

    void UpdateInventoryUI()
    {
        if (foodCountText != null)
            foodCountText.text = "[1] Food: " + foodCount;

        if (bandageCountText != null)
            bandageCountText.text = "[2] Bandage: " + bandageCount;

        if (woodCountText != null)
        {
            woodCountText.text =
                "[3] Wood: " + woodCount +
                (isWoodEquipped ? " (Equipped)" : "");
        }

        if (woodDurabilityText != null)
        {
            if (isWoodEquipped)
            {
                woodDurabilityText.text =
                    "WOOD DURABILITY: " +
                    currentWoodDurability + "/" +
                    maxWoodDurability;
            }
            else
            {
                woodDurabilityText.text = "";
            }
        }
    }
}
