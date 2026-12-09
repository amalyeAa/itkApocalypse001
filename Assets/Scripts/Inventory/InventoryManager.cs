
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

    [Header("Item Audio")]
    public AudioSource itemAudioSource;
    public AudioClip foodEatClip;
    public AudioClip bandageUseClip;
    [Range(0f, 1f)] public float itemUseVolume = 0.85f;

    private int foodCount = 0;
    private int bandageCount = 0;
    private int woodCount = 0;

    private int currentWoodDurability = 0;

    private bool isWoodEquipped = false;

    public int FoodCount => foodCount;
    public int BandageCount => bandageCount;
    public int WoodCount => woodCount;
    public int CurrentWoodDurability => currentWoodDurability;
    public bool HasWood => woodCount > 0;
    public bool IsWoodEquipped => isWoodEquipped;

    void Start()
    {
        isWoodEquipped = false;

        if (woodHeldObject != null)
            woodHeldObject.SetActive(false);

        if (itemAudioSource == null)
        {
            itemAudioSource = gameObject.AddComponent<AudioSource>();
            itemAudioSource.playOnAwake = false;
            itemAudioSource.loop = false;
            itemAudioSource.spatialBlend = 0f;
        }

        UpdateInventoryUI();
    }

    void Update()
    {
        if (Time.timeScale == 0f)
            return;

        if (Input.GetKeyDown(KeyCode.Alpha1))
            UseFood();

        if (Input.GetKeyDown(KeyCode.Alpha2))
            UseBandage();

        if (Input.GetKeyDown(KeyCode.Alpha3))
            EquipWood();
    }

    public void AddItem(PickupItem.ItemType itemType, int amount)
    {
        if (amount <= 0)
            return;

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

    public void RepairOrAddWood()
    {
        if (woodCount <= 0)
        {
            woodCount = 1;
        }

        currentWoodDurability = maxWoodDurability;
        UpdateInventoryUI();
    }

    public bool ConsumeWood(int amount)
    {
        if (amount <= 0 || woodCount < amount)
            return false;

        woodCount -= amount;

        if (woodCount <= 0)
        {
            woodCount = 0;
            isWoodEquipped = false;
            currentWoodDurability = 0;

            if (woodHeldObject != null)
                woodHeldObject.SetActive(false);
        }

        UpdateInventoryUI();
        return true;
    }

    public bool RepairWoodWithCost(int woodCost)
    {
        if (woodCount <= 0 || currentWoodDurability >= maxWoodDurability)
            return false;

        if (woodCost > 0)
        {
            if (woodCount < woodCost)
                return false;

            woodCount = Mathf.Max(0, woodCount - woodCost);
        }

        if (woodCount <= 0)
        {
            isWoodEquipped = false;
            currentWoodDurability = 0;
            if (woodHeldObject != null)
                woodHeldObject.SetActive(false);
        }
        else
        {
            currentWoodDurability = maxWoodDurability;
        }

        UpdateInventoryUI();
        return true;
    }

    void UseFood()
    {
        if (foodCount <= 0 || survivalStats == null || survivalStats.IsGameOver)
            return;

        if (survivalStats.CurrentHunger >= survivalStats.maxHunger - 0.01f)
            return;

        foodCount--;
        survivalStats.RestoreHunger(foodRestore);

        AudioClip clip = foodEatClip != null
            ? foodEatClip
            : (GameAudioManager.Instance != null ? GameAudioManager.Instance.foodEatClip : null);
        PlayItemSound(clip);

        UpdateInventoryUI();

        Debug.Log("Food digunakan!");
    }

    void UseBandage()
    {
        if (bandageCount <= 0 || survivalStats == null || survivalStats.IsGameOver)
            return;

        if (survivalStats.CurrentHealth >= survivalStats.maxHealth - 0.01f)
            return;

        bandageCount--;
        survivalStats.RestoreHealth(bandageRestore);

        AudioClip clip = bandageUseClip != null
            ? bandageUseClip
            : (GameAudioManager.Instance != null ? GameAudioManager.Instance.bandageUseClip : null);
        PlayItemSound(clip);

        UpdateInventoryUI();

        Debug.Log("Bandage digunakan!");
    }

    void PlayItemSound(AudioClip clip)
    {
        if (itemAudioSource != null && clip != null)
        {
            itemAudioSource.PlayOneShot(clip, itemUseVolume);
        }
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

    public void UseWoodDurability(bool allowWhenUnequipped = false)
    {
        if ((!isWoodEquipped && !allowWhenUnequipped) || woodCount <= 0 || currentWoodDurability <= 0)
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

        woodCount = Mathf.Max(0, woodCount - 1);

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
