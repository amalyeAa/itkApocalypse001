using System;
using System.Collections.Generic;

namespace ITKApocalypse.Payment
{
    public enum PaymentMethod
    {
        WoodResource
    }

    public enum PaymentStatus
    {
        Success,
        Failed,
        Cancelled
    }

    public enum WoodPaymentType
    {
        RepairWoodDurability,
        RevivePlayer
    }

    [Serializable]
    public class WoodPaymentOption
    {
        public string optionId;
        public string displayName;
        public string description;
        public WoodPaymentType type;
        public int woodCost;
    }

    [Serializable]
    public class PaymentTransaction
    {
        public string transactionId;
        public string optionId;
        public string optionName;
        public PaymentMethod method;
        public int woodSpent;
        public PaymentStatus status;
        public string timestamp;
        public string message;
    }

    /// <summary>
    /// Memproses validasi pembayaran berbasis Wood untuk perbaikan durability senjata kayu dan revive karakter.
    /// </summary>
    public class PaymentProcessor
    {
        public const string DurabilityOptionId = "wood_durability";
        public const string ReviveOptionId = "wood_revive";

        private readonly Dictionary<string, WoodPaymentOption> options = new Dictionary<string, WoodPaymentOption>();
        private readonly List<PaymentTransaction> history = new List<PaymentTransaction>();

        public IReadOnlyList<PaymentTransaction> TransactionHistory => history;

        public PaymentProcessor(IEnumerable<WoodPaymentOption> customOptions = null)
        {
            IEnumerable<WoodPaymentOption> source = customOptions ?? CreateDefaultOptions();
            foreach (WoodPaymentOption option in source)
            {
                if (option != null && !string.IsNullOrWhiteSpace(option.optionId))
                {
                    options[option.optionId] = option;
                }
            }
        }

        public IReadOnlyCollection<WoodPaymentOption> GetOptions()
        {
            return options.Values;
        }

        public WoodPaymentOption GetOption(string optionId)
        {
            if (string.IsNullOrWhiteSpace(optionId))
                return null;

            options.TryGetValue(optionId, out WoodPaymentOption option);
            return option;
        }

        public PaymentTransaction ProcessWoodPayment(
            string optionId,
            int availableWood,
            int currentDurability,
            int maxDurability,
            bool isGameOver,
            bool isCancelledByUser = false)
        {
            WoodPaymentOption option = GetOption(optionId);
            if (option == null)
            {
                return RecordTransaction(
                    optionId ?? string.Empty,
                    "Unknown Option",
                    0,
                    PaymentStatus.Failed,
                    "Opsi pembayaran Wood tidak ditemukan."
                );
            }

            if (isCancelledByUser)
            {
                return RecordTransaction(
                    option.optionId,
                    option.displayName,
                    0,
                    PaymentStatus.Cancelled,
                    "Pembayaran Wood dibatalkan oleh pemain."
                );
            }

            if (option.woodCost <= 0)
            {
                return RecordTransaction(
                    option.optionId,
                    option.displayName,
                    0,
                    PaymentStatus.Failed,
                    "Biaya Wood tidak valid."
                );
            }

            if (option.type == WoodPaymentType.RepairWoodDurability)
            {
                if (isGameOver)
                {
                    return RecordTransaction(
                        option.optionId,
                        option.displayName,
                        0,
                        PaymentStatus.Failed,
                        "Tidak dapat memperbaiki durability saat Game Over."
                    );
                }

                if (currentDurability >= maxDurability)
                {
                    return RecordTransaction(
                        option.optionId,
                        option.displayName,
                        0,
                        PaymentStatus.Failed,
                        "Durability senjata kayu sudah penuh."
                    );
                }

                if (availableWood < 1)
                {
                    return RecordTransaction(
                        option.optionId,
                        option.displayName,
                        0,
                        PaymentStatus.Failed,
                        "Belum ada Wood di inventory. Gunakan Bayar via Midtrans untuk mendapatkan & memperbaiki Wood."
                    );
                }

                int woodToConsume = availableWood > option.woodCost ? option.woodCost : 0;
                string repairMsg = woodToConsume > 0
                    ? $"Berhasil menggunakan {woodToConsume} Wood untuk memulihkan durability senjata kayu."
                    : "Durability 1 Wood yang dipegang berhasil dipulihkan penuh (10/10).";

                return RecordTransaction(
                    option.optionId,
                    option.displayName,
                    woodToConsume,
                    PaymentStatus.Success,
                    repairMsg
                );
            }

            // RevivePlayer
            if (!isGameOver)
            {
                return RecordTransaction(
                    option.optionId,
                    option.displayName,
                    0,
                    PaymentStatus.Failed,
                    "Revive hanya dapat digunakan saat karakter mati (Game Over)."
                );
            }

            if (availableWood < option.woodCost)
            {
                return RecordTransaction(
                    option.optionId,
                    option.displayName,
                    0,
                    PaymentStatus.Failed,
                    $"Wood tidak cukup untuk Revive (butuh {option.woodCost} Wood, tersedia {availableWood})."
                );
            }

            return RecordTransaction(
                option.optionId,
                option.displayName,
                option.woodCost,
                PaymentStatus.Success,
                $"Berhasil menggunakan {option.woodCost} Wood untuk menghidupkan kembali karakter!"
            );
        }

        private PaymentTransaction RecordTransaction(
            string optionId,
            string optionName,
            int woodSpent,
            PaymentStatus status,
            string message)
        {
            var tx = new PaymentTransaction
            {
                transactionId = "WD-" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant(),
                optionId = optionId,
                optionName = optionName,
                method = PaymentMethod.WoodResource,
                woodSpent = woodSpent,
                status = status,
                timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                message = message
            };

            history.Add(tx);
            return tx;
        }

        public static List<WoodPaymentOption> CreateDefaultOptions()
        {
            return new List<WoodPaymentOption>
            {
                new WoodPaymentOption
                {
                    optionId = DurabilityOptionId,
                    displayName = "Perbaiki Wood Durability",
                    description = "Gunakan 1 Wood cadangan untuk memulihkan penuh durability senjata kayu.",
                    type = WoodPaymentType.RepairWoodDurability,
                    woodCost = 1
                },
                new WoodPaymentOption
                {
                    optionId = ReviveOptionId,
                    displayName = "Revive Karakter",
                    description = "Gunakan 2 Wood untuk bangkit kembali saat Game Over (60% Health & 60% Hunger).",
                    type = WoodPaymentType.RevivePlayer,
                    woodCost = 2
                }
            };
        }
    }
}
