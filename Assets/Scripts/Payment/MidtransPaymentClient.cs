using System;
using System.Collections;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace ITKApocalypse.Payment
{
    [Serializable]
    public class CoinPackageDto
    {
        public string id;
        public string name;
        public string description;
        public int coinAmount;
        public int priceIdr;
        public string rewardType;
    }

    [Serializable]
    public class CoinItemDto
    {
        public string id;
        public string name;
        public string description;
        public int coinCost;
        public int woodAmount;
        public int itemAmount;
        public float durationSeconds;
        public string rewardType;
    }

    [Serializable]
    public class CoinCatalogResponse
    {
        public bool ok;
        public CoinPackageDto[] coinPackages;
        public CoinItemDto[] coinItems;
        public string error;
    }

    [Serializable]
    public class CoinBalanceResponse
    {
        public bool ok;
        public string playerId;
        public int coinBalance;
        public string error;
    }

    [Serializable]
    public class CoinLedgerEntryDto
    {
        public string entryId;
        public string playerId;
        public string type;
        public int amount;
        public int balanceAfter;
        public string referenceId;
        public string itemId;
        public string description;
        public string createdAt;
    }

    [Serializable]
    public class CoinHistoryResponse
    {
        public bool ok;
        public string playerId;
        public int coinBalance;
        public MidtransTransactionDto[] topups;
        public CoinLedgerEntryDto[] ledger;
        public string error;
    }

    [Serializable]
    public class MidtransCreateRequest
    {
        public string playerId;
        public string packageId;
    }

    [Serializable]
    public class MidtransCreateResponse
    {
        public bool ok;
        public string orderId;
        public string playerId;
        public string packageId;
        public string productId;
        public string productName;
        public string rewardType;
        public int coinAmount;
        public int grossAmount;
        public string paymentState;
        public string snapToken;
        public string redirectUrl;
        public string clientKey;
        public string environment;
        public string statusMessage;
        public string error;
    }

    [Serializable]
    public class MidtransTransactionDto
    {
        public string orderId;
        public string playerId;
        public string packageId;
        public string productId;
        public string productName;
        public string rewardType;
        public int coinAmount;
        public int grossAmount;
        public string paymentState;
        public string midtransStatus;
        public string fraudStatus;
        public string paymentType;
        public string statusMessage;
        public string snapToken;
        public string redirectUrl;
        public bool rewardClaimed;
        public string rewardClaimedAt;
        public string createdAt;
        public string updatedAt;
    }

    [Serializable]
    public class MidtransStatusResponse
    {
        public bool ok;
        public MidtransTransactionDto transaction;
        public string error;
    }

    [Serializable]
    public class MidtransClaimRequest
    {
        public string playerId;
    }

    [Serializable]
    public class MidtransClaimResponse
    {
        public bool ok;
        public string orderId;
        public string rewardType;
        public int coinAdded;
        public int coinBalance;
        public MidtransTransactionDto transaction;
        public string error;
    }

    [Serializable]
    public class CoinSpendRequest
    {
        public string playerId;
        public string itemId;
        public string requestId;
    }

    [Serializable]
    public class CoinSpendResponse
    {
        public bool ok;
        public string code;
        public bool duplicate;
        public string requestId;
        public string itemId;
        public string rewardType;
        public int coinsSpent;
        public int woodAmount;
        public int itemAmount;
        public float durationSeconds;
        public int requiredCoins;
        public int coinBalance;
        public CoinLedgerEntryDto ledgerEntry;
        public string error;
    }

    [Serializable]
    public class CoinRefundRequest
    {
        public string playerId;
        public string requestId;
        public string reason;
    }

    [Serializable]
    public class CoinRefundResponse
    {
        public bool ok;
        public bool duplicate;
        public int coinsRefunded;
        public int coinBalance;
        public CoinLedgerEntryDto ledgerEntry;
        public string error;
    }

    [Serializable]
    public class MidtransErrorEnvelope
    {
        public bool ok;
        public string code;
        public int coinBalance;
        public string error;
    }

    [Serializable]
    internal class BackendConfigAsset
    {
        public string productionBackendUrl;
        public string localBackendUrl;
    }

    /// <summary>
    /// Client HTTP untuk berkomunikasi dengan PaymentBackend (cloud HTTPS maupun lokal).
    /// Tidak menyimpan kredensial rahasia Midtrans maupun saldo Coin utama di sisi client.
    /// </summary>
    public class MidtransPaymentClient : MonoBehaviour
    {
        private const string PlayerAccountPrefsKey = "ITK_PLAYER_ACCOUNT_ID";

        [Header("Backend Configuration")]
        [SerializeField] private string backendBaseUrl = "http://127.0.0.1:3001";
        [SerializeField] private int requestTimeoutSeconds = 45;

        [Header("Player Identity (Opsional Override)")]
        [SerializeField] private string playerIdOverride = string.Empty;

        private string cachedPlayerId;
        private string resolvedBackendUrl;

        public string BackendBaseUrl
        {
            get
            {
                if (!string.IsNullOrEmpty(resolvedBackendUrl))
                    return resolvedBackendUrl;

                resolvedBackendUrl = ResolveBackendBaseUrl();
                return resolvedBackendUrl;
            }
        }

        public string PlayerId
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(playerIdOverride))
                    return playerIdOverride.Trim();

                if (string.IsNullOrEmpty(cachedPlayerId))
                {
                    cachedPlayerId = BuildStablePlayerId();
                }

                return cachedPlayerId;
            }
        }

        public Coroutine GetCatalog(Action<bool, CoinCatalogResponse, string> onComplete)
        {
            return StartCoroutine(GetJsonRoutine("/api/products", onComplete));
        }

        public Coroutine GetCoinBalance(string playerId, Action<bool, CoinBalanceResponse, string> onComplete)
        {
            string route = $"/api/coins/balance?playerId={UnityWebRequest.EscapeURL(playerId)}";
            return StartCoroutine(GetJsonRoutine(route, onComplete));
        }

        public Coroutine GetCoinHistory(string playerId, Action<bool, CoinHistoryResponse, string> onComplete)
        {
            string route = $"/api/coins/history?playerId={UnityWebRequest.EscapeURL(playerId)}&limit=20";
            return StartCoroutine(GetJsonRoutine(route, onComplete));
        }

        public Coroutine CreateTopupTransaction(
            string playerId,
            string packageId,
            Action<bool, MidtransCreateResponse, string> onComplete)
        {
            var payload = new MidtransCreateRequest
            {
                playerId = playerId,
                packageId = packageId,
            };
            return StartCoroutine(PostJsonRoutine("/api/payments/create", JsonUtility.ToJson(payload), onComplete));
        }

        public Coroutine CheckStatus(
            string orderId,
            Action<bool, MidtransTransactionDto, string> onComplete)
        {
            if (string.IsNullOrWhiteSpace(orderId))
            {
                onComplete?.Invoke(false, null, "Order ID kosong.");
                return null;
            }

            string route = $"/api/payments/{UnityWebRequest.EscapeURL(orderId)}/status";
            return StartCoroutine(CheckStatusRoutine(route, onComplete));
        }

        public Coroutine ClaimTopupCoins(
            string orderId,
            string playerId,
            Action<bool, MidtransClaimResponse, string> onComplete)
        {
            string route = $"/api/payments/{UnityWebRequest.EscapeURL(orderId)}/claim";
            string body = JsonUtility.ToJson(new MidtransClaimRequest { playerId = playerId });
            return StartCoroutine(PostJsonRoutine(route, body, onComplete));
        }

        public Coroutine SpendCoins(
            string playerId,
            string itemId,
            string requestId,
            Action<bool, CoinSpendResponse, string> onComplete)
        {
            var payload = new CoinSpendRequest
            {
                playerId = playerId,
                itemId = itemId,
                requestId = requestId,
            };
            return StartCoroutine(PostJsonRoutine("/api/coins/spend", JsonUtility.ToJson(payload), onComplete));
        }

        public Coroutine RefundCoins(
            string playerId,
            string requestId,
            string reason,
            Action<bool, CoinRefundResponse, string> onComplete)
        {
            var payload = new CoinRefundRequest
            {
                playerId = playerId,
                requestId = requestId,
                reason = reason,
            };
            return StartCoroutine(PostJsonRoutine("/api/coins/refund", JsonUtility.ToJson(payload), onComplete));
        }

        private IEnumerator GetJsonRoutine<T>(string route, Action<bool, T, string> onComplete) where T : class
        {
            string url = $"{BackendBaseUrl}{route}";
            using (UnityWebRequest request = UnityWebRequest.Get(url))
            {
                request.timeout = requestTimeoutSeconds;
                yield return request.SendWebRequest();

                string rawResponse = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
                T parsed = TryParseJson<T>(rawResponse);

                if (request.result != UnityWebRequest.Result.Success)
                {
                    string errMsg = ExtractErrorMessage(request, rawResponse);
                    onComplete?.Invoke(false, parsed, errMsg);
                    yield break;
                }

                if (parsed == null)
                {
                    onComplete?.Invoke(false, null, "Respons server tidak valid.");
                    yield break;
                }

                onComplete?.Invoke(true, parsed, string.Empty);
            }
        }

        private IEnumerator PostJsonRoutine<T>(string route, string jsonBody, Action<bool, T, string> onComplete) where T : class
        {
            string url = $"{BackendBaseUrl}{route}";
            byte[] bodyRaw = Encoding.UTF8.GetBytes(string.IsNullOrEmpty(jsonBody) ? "{}" : jsonBody);

            using (UnityWebRequest request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(bodyRaw);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.timeout = requestTimeoutSeconds;

                yield return request.SendWebRequest();

                string rawResponse = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
                T parsed = TryParseJson<T>(rawResponse);

                if (request.result != UnityWebRequest.Result.Success)
                {
                    string errMsg = ExtractErrorMessage(request, rawResponse);
                    onComplete?.Invoke(false, parsed, errMsg);
                    yield break;
                }

                if (parsed == null)
                {
                    onComplete?.Invoke(false, null, "Respons server pembayaran tidak valid.");
                    yield break;
                }

                onComplete?.Invoke(true, parsed, string.Empty);
            }
        }

        private IEnumerator CheckStatusRoutine(
            string route,
            Action<bool, MidtransTransactionDto, string> onComplete)
        {
            string url = $"{BackendBaseUrl}{route}";
            using (UnityWebRequest request = UnityWebRequest.Get(url))
            {
                request.timeout = requestTimeoutSeconds;
                yield return request.SendWebRequest();

                string rawResponse = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
                if (request.result != UnityWebRequest.Result.Success)
                {
                    string errMsg = ExtractErrorMessage(request, rawResponse);
                    onComplete?.Invoke(false, null, errMsg);
                    yield break;
                }

                MidtransStatusResponse parsed = TryParseJson<MidtransStatusResponse>(rawResponse);
                if (parsed == null || !parsed.ok || parsed.transaction == null)
                {
                    string errMsg = parsed != null && !string.IsNullOrEmpty(parsed.error)
                        ? parsed.error
                        : "Status transaksi tidak valid.";
                    onComplete?.Invoke(false, null, errMsg);
                    yield break;
                }

                onComplete?.Invoke(true, parsed.transaction, string.Empty);
            }
        }

        private string ExtractErrorMessage(UnityWebRequest request, string rawResponse)
        {
            if (!string.IsNullOrEmpty(rawResponse))
            {
                MidtransErrorEnvelope err = TryParseJson<MidtransErrorEnvelope>(rawResponse);
                if (err != null && !string.IsNullOrEmpty(err.error))
                {
                    return err.error;
                }
            }

            if (request.result == UnityWebRequest.Result.ConnectionError)
            {
                string targetUrl = BackendBaseUrl;
                bool isLocal = targetUrl.Contains("127.0.0.1") || targetUrl.Contains("localhost");
                if (!Application.isEditor && isLocal)
                {
                    return "Game build masih mengarah ke localhost (127.0.0.1). Isi productionBackendUrl dengan URL HTTPS backend cloud di Assets/Resources/BackendConfig.json lalu build ulang.";
                }

                if (targetUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    return $"Tidak dapat terhubung ke server pembayaran ({targetUrl}). Server mungkin sedang bangun (cold start), tunggu beberapa detik lalu coba lagi.";
                }

                return $"Tidak dapat terhubung ke PaymentBackend ({targetUrl}): {request.error}. Pastikan PaymentBackend/StartPaymentBackend.bat atau 'node server.js' sedang berjalan.";
            }

            return $"HTTP {(int)request.responseCode}: {request.error}";
        }

        private string ResolveBackendBaseUrl()
        {
            BackendConfigAsset cfg = LoadBackendConfigAsset();
            if (cfg != null && !string.IsNullOrWhiteSpace(cfg.productionBackendUrl))
            {
                return cfg.productionBackendUrl.Trim().TrimEnd('/');
            }

            if (!string.IsNullOrWhiteSpace(backendBaseUrl))
            {
                string trimmed = backendBaseUrl.Trim().TrimEnd('/');
                if (!trimmed.Contains("127.0.0.1") && !trimmed.Contains("localhost"))
                {
                    return trimmed;
                }
            }

            if (!string.IsNullOrWhiteSpace(backendBaseUrl))
            {
                return backendBaseUrl.Trim().TrimEnd('/');
            }

            if (cfg != null && !string.IsNullOrWhiteSpace(cfg.localBackendUrl))
            {
                return cfg.localBackendUrl.Trim().TrimEnd('/');
            }

            return "http://127.0.0.1:3001";
        }

        private static BackendConfigAsset LoadBackendConfigAsset()
        {
            TextAsset asset = Resources.Load<TextAsset>("BackendConfig");
            if (asset == null || string.IsNullOrWhiteSpace(asset.text))
                return null;

            return TryParseJson<BackendConfigAsset>(asset.text);
        }

        private static string BuildStablePlayerId()
        {
            string rawId = SystemInfo.deviceUniqueIdentifier;
            if (string.IsNullOrWhiteSpace(rawId) || rawId == SystemInfo.unsupportedIdentifier)
            {
                // On WebGL (e.g. itch.io) deviceUniqueIdentifier is unsupported; persist only an anonymous account ID.
                string storedId = PlayerPrefs.GetString(PlayerAccountPrefsKey, string.Empty);
                if (!string.IsNullOrWhiteSpace(storedId))
                    return storedId;

                string generatedId = "itk-" + Guid.NewGuid().ToString("N").Substring(0, 12);
                PlayerPrefs.SetString(PlayerAccountPrefsKey, generatedId);
                PlayerPrefs.Save();
                return generatedId;
            }

            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(rawId));
                var sb = new StringBuilder("itk-");
                for (int i = 0; i < 6; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        private static T TryParseJson<T>(string rawJson) where T : class
        {
            if (string.IsNullOrWhiteSpace(rawJson))
            {
                return null;
            }

            try
            {
                return JsonUtility.FromJson<T>(rawJson);
            }
            catch
            {
                return null;
            }
        }
    }
}
