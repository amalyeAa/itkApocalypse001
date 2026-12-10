const http = require('http');
const {
  getCoinPackage,
  listCoinPackages,
  getCoinItem,
  listCoinItems,
} = require('./products');
const {
  generateOrderId,
  verifySignature,
  evaluateTransactionStatus,
  createSnapTransaction,
  fetchMidtransStatus,
} = require('./midtransService');
const {
  detectFaces,
  generateZombieFace,
} = require('./zombieFaceService');

function sendJson(res, statusCode, payload) {
  const body = JSON.stringify(payload);
  res.writeHead(statusCode, {
    'Content-Type': 'application/json; charset=utf-8',
    'Access-Control-Allow-Origin': '*',
    'Access-Control-Allow-Methods': 'GET, POST, OPTIONS',
    'Access-Control-Allow-Headers': 'Content-Type, Authorization',
  });
  res.end(body);
}

function readJsonBody(req, maxBytes = 1024 * 1024) {
  return new Promise((resolve, reject) => {
    const chunks = [];
    let total = 0;

    req.on('data', (chunk) => {
      total += chunk.length;
      if (total > maxBytes) {
        reject(Object.assign(new Error('Payload terlalu besar.'), { statusCode: 413 }));
        req.destroy();
        return;
      }
      chunks.push(chunk);
    });

    req.on('end', () => {
      const raw = Buffer.concat(chunks).toString('utf8').trim();
      if (!raw) {
        resolve({});
        return;
      }
      try {
        resolve(JSON.parse(raw));
      } catch (_err) {
        reject(Object.assign(new Error('Format JSON tidak valid.'), { statusCode: 400 }));
      }
    });

    req.on('error', (err) => {
      reject(err);
    });
  });
}

function sanitizeTransaction(tx) {
  if (!tx) return null;
  return {
    orderId: tx.orderId,
    playerId: tx.playerId || '',
    packageId: tx.packageId || tx.productId || '',
    productId: tx.productId || tx.packageId || '',
    productName: tx.productName || '',
    rewardType: tx.rewardType || 'coin_topup',
    coinAmount: Number(tx.coinAmount || 0),
    grossAmount: Number(tx.grossAmount || 0),
    paymentState: tx.paymentState,
    midtransStatus: tx.midtransStatus || 'pending',
    fraudStatus: tx.fraudStatus || '',
    paymentType: tx.paymentType || '',
    statusMessage: tx.statusMessage || '',
    snapToken: tx.snapToken || '',
    redirectUrl: tx.redirectUrl || '',
    rewardClaimed: Boolean(tx.rewardClaimed),
    rewardClaimedAt: tx.rewardClaimedAt || null,
    createdAt: tx.createdAt,
    updatedAt: tx.updatedAt,
  };
}

function parseAmountMatches(incomingAmount, expectedAmount) {
  const numeric = Number(incomingAmount);
  if (!Number.isFinite(numeric)) return false;
  return Math.round(numeric) === Math.round(expectedAmount);
}

async function refreshTransactionFromMidtrans({ tx, config, store, fetchImpl }) {
  if (!config.isConfigured || !tx || tx.rewardClaimed) {
    return tx;
  }

  const shouldPoll = tx.paymentState === 'pending' || tx.paymentState === 'unknown';
  if (!shouldPoll) {
    return tx;
  }

  const remoteResult = await fetchMidtransStatus({
    orderId: tx.orderId,
    config,
    fetchImpl,
  });

  if (!remoteResult.foundOnMidtrans) {
    return tx;
  }

  const remote = remoteResult.raw || {};
  if (
    remote.gross_amount !== undefined &&
    !parseAmountMatches(remote.gross_amount, tx.grossAmount)
  ) {
    return store.update(tx.orderId, {
      paymentState: 'failed',
      midtransStatus: 'amount_mismatch',
      statusMessage: 'Nominal transaksi dari Midtrans tidak cocok dengan harga paket.',
    });
  }

  const evalResult = evaluateTransactionStatus(
    remote.transaction_status,
    remote.fraud_status
  );

  return store.update(tx.orderId, {
    paymentState: evalResult.paymentState,
    midtransStatus: remote.transaction_status || tx.midtransStatus,
    fraudStatus: remote.fraud_status || '',
    paymentType: remote.payment_type || tx.paymentType || '',
    statusMessage: evalResult.message,
  });
}

function createRequestHandler({ config, store, fetchImpl, catalogPath, detectorImpl, processorImpl }) {
  return async (req, res) => {
    try {
      if (req.method === 'OPTIONS') {
        res.writeHead(204, {
          'Access-Control-Allow-Origin': '*',
          'Access-Control-Allow-Methods': 'GET, POST, OPTIONS',
          'Access-Control-Allow-Headers': 'Content-Type, Authorization',
        });
        res.end();
        return;
      }

      const parsedUrl = new URL(req.url, 'http://localhost');
      const pathname = parsedUrl.pathname;

      if (req.method === 'GET' && pathname === '/') {
        sendJson(res, 200, {
          ok: true,
          service: 'itk-apocalypse-payment-backend',
          health: '/api/health',
        });
        return;
      }

      if (req.method === 'GET' && pathname === '/api/health') {
        sendJson(res, 200, {
          ok: true,
          environment: config.isProduction ? 'production' : 'sandbox',
          configured: config.isConfigured,
          hasServerKey: config.hasValidServerKey,
          hasClientKey: config.hasValidClientKey,
          zombieFaceConfigured: Boolean(config.isZombieFaceConfigured),
          coinSystem: true,
          port: config.port,
        });
        return;
      }

      if (req.method === 'GET' && pathname === '/api/zombie-face/health') {
        sendJson(res, 200, {
          ok: true,
          backendRunning: true,
          configured: true,
          engine: 'local',
          requiresApiKey: false,
          status: 'ready',
          message: 'Backend AI Zombie Face aktif (mode lokal tanpa API berbayar) dan siap menerima permintaan.',
          privacyNotice:
            'Foto wajah hanya diproses di memori server secara lokal untuk membuat tekstur wajah zombie dan tidak disimpan permanen.',
        });
        return;
      }

      if (req.method === 'POST' && pathname === '/api/zombie-face/detect') {
        const body = await readJsonBody(req, 10 * 1024 * 1024);
        const result = await detectFaces({
          imageBase64: body.imageBase64,
          mimeType: body.mimeType || 'image/png',
          detectorImpl,
        });
        sendJson(res, result.statusCode || (result.ok ? 200 : 500), result);
        return;
      }

      if (req.method === 'POST' && pathname === '/api/zombie-face/generate') {
        const body = await readJsonBody(req, 10 * 1024 * 1024);
        const result = await generateZombieFace({
          croppedFaceBase64: body.croppedFaceBase64 || body.imageBase64,
          mimeType: body.mimeType || 'image/png',
          processorImpl,
        });
        sendJson(res, result.statusCode || (result.ok ? 200 : 500), result);
        return;
      }

      if (req.method === 'GET' && pathname === '/api/products') {
        sendJson(res, 200, {
          ok: true,
          coinPackages: listCoinPackages(catalogPath),
          coinItems: listCoinItems(catalogPath),
        });
        return;
      }

      if (req.method === 'GET' && pathname === '/api/coins/balance') {
        const playerId = (parsedUrl.searchParams.get('playerId') || '').trim();
        if (!playerId) {
          sendJson(res, 400, {
            ok: false,
            error: 'Parameter playerId wajib diisi.',
          });
          return;
        }

        sendJson(res, 200, {
          ok: true,
          playerId,
          coinBalance: store.getBalance(playerId),
        });
        return;
      }

      if (req.method === 'GET' && pathname === '/api/coins/history') {
        const playerId = (parsedUrl.searchParams.get('playerId') || '').trim();
        if (!playerId) {
          sendJson(res, 400, {
            ok: false,
            error: 'Parameter playerId wajib diisi.',
          });
          return;
        }

        const limitParam = Number.parseInt(parsedUrl.searchParams.get('limit') || '50', 10);
        const limit = Number.isFinite(limitParam) && limitParam > 0 ? Math.min(limitParam, 200) : 50;

        sendJson(res, 200, {
          ok: true,
          playerId,
          coinBalance: store.getBalance(playerId),
          topups: store.list(limit, playerId).map(sanitizeTransaction),
          ledger: store.listLedger(limit, playerId),
        });
        return;
      }

      if (req.method === 'POST' && pathname === '/api/coins/spend') {
        const body = await readJsonBody(req);
        const playerId = typeof body.playerId === 'string' ? body.playerId.trim() : '';
        if (!playerId) {
          sendJson(res, 400, {
            ok: false,
            error: 'playerId wajib diisi.',
          });
          return;
        }

        const item = getCoinItem(body.itemId, catalogPath);
        if (!item) {
          const validIds = listCoinItems(catalogPath)
            .map((entry) => entry.id)
            .join(', ');
          sendJson(res, 400, {
            ok: false,
            error: validIds
              ? `Item penggunaan Coin tidak valid. Pilihan yang tersedia: ${validIds}.`
              : 'Item penggunaan Coin tidak valid.',
          });
          return;
        }

        const result = store.spendCoins({
          playerId,
          item,
          requestId: body.requestId,
        });

        if (!result.ok) {
          sendJson(res, result.statusCode, {
            ok: false,
            code: result.code || '',
            duplicate: Boolean(result.duplicate),
            requiredCoins: result.requiredCoins || item.coinCost,
            coinBalance: result.coinBalance !== undefined ? result.coinBalance : store.getBalance(playerId),
            error: result.error,
          });
          return;
        }

        sendJson(res, 200, result);
        return;
      }

      if (req.method === 'POST' && pathname === '/api/coins/refund') {
        const body = await readJsonBody(req);
        const playerId = typeof body.playerId === 'string' ? body.playerId.trim() : '';
        const requestId = typeof body.requestId === 'string' ? body.requestId.trim() : '';
        const reason = typeof body.reason === 'string' ? body.reason.trim() : '';

        const result = store.refundSpend({ playerId, requestId, reason });
        if (!result.ok) {
          sendJson(res, result.statusCode, {
            ok: false,
            duplicate: Boolean(result.duplicate),
            coinBalance: result.coinBalance !== undefined ? result.coinBalance : store.getBalance(playerId),
            error: result.error,
          });
          return;
        }

        sendJson(res, 200, result);
        return;
      }

      if (req.method === 'GET' && pathname === '/api/payments/history') {
        const playerId = (parsedUrl.searchParams.get('playerId') || '').trim();
        const limitParam = Number.parseInt(parsedUrl.searchParams.get('limit') || '50', 10);
        const limit = Number.isFinite(limitParam) && limitParam > 0 ? Math.min(limitParam, 200) : 50;
        sendJson(res, 200, {
          ok: true,
          transactions: store.list(limit, playerId).map(sanitizeTransaction),
        });
        return;
      }

      if (req.method === 'POST' && pathname === '/api/payments/create') {
        const body = await readJsonBody(req);
        const playerId = typeof body.playerId === 'string' ? body.playerId.trim() : '';
        if (!playerId) {
          sendJson(res, 400, {
            ok: false,
            error: 'Identitas pemain (playerId) wajib disertakan untuk Top Up Coin.',
          });
          return;
        }

        const pkgId = body.packageId || body.productId;
        const coinPackage = getCoinPackage(pkgId, catalogPath);
        if (!coinPackage) {
          sendJson(res, 400, {
            ok: false,
            error: 'Paket Coin tidak valid.',
          });
          return;
        }

        if (!config.isConfigured) {
          sendJson(res, 503, {
            ok: false,
            error:
              'Midtrans Server Key / Client Key Sandbox belum dikonfigurasi di PaymentBackend/.env.',
          });
          return;
        }

        const orderId = generateOrderId(coinPackage.id);
        store.create({
          orderId,
          playerId,
          packageId: coinPackage.id,
          productId: coinPackage.id,
          productName: coinPackage.name,
          rewardType: 'coin_topup',
          coinAmount: coinPackage.coinAmount,
          grossAmount: coinPackage.priceIdr,
          paymentState: 'pending',
          midtransStatus: 'creating',
          statusMessage: 'Membuat transaksi Top Up Coin di Midtrans Sandbox...',
        });

        try {
          const snap = await createSnapTransaction({
            orderId,
            product: {
              id: coinPackage.id,
              name: `${coinPackage.name} (${coinPackage.coinAmount} Coin)`,
              priceIdr: coinPackage.priceIdr,
            },
            customerDetails: body.customerDetails,
            config,
            fetchImpl,
          });

          const updated = store.update(orderId, {
            paymentState: 'pending',
            midtransStatus: 'pending',
            snapToken: snap.token,
            redirectUrl: snap.redirectUrl,
            statusMessage:
              'Transaksi Top Up dibuat. Selesaikan pembayaran di halaman Midtrans Sandbox.',
          });

          sendJson(res, 201, {
            ok: true,
            orderId: updated.orderId,
            playerId: updated.playerId,
            packageId: updated.packageId,
            productId: updated.packageId,
            productName: updated.productName,
            rewardType: updated.rewardType,
            coinAmount: updated.coinAmount,
            grossAmount: updated.grossAmount,
            paymentState: updated.paymentState,
            snapToken: updated.snapToken,
            redirectUrl: updated.redirectUrl,
            clientKey: config.clientKey,
            environment: config.isProduction ? 'production' : 'sandbox',
            statusMessage: updated.statusMessage,
          });
        } catch (snapErr) {
          store.update(orderId, {
            paymentState: 'failed',
            midtransStatus: 'snap_error',
            statusMessage: snapErr.message,
          });
          sendJson(res, 502, {
            ok: false,
            orderId,
            error: snapErr.message,
          });
        }
        return;
      }

      if (req.method === 'POST' && pathname === '/api/midtrans/notification') {
        if (!config.hasValidServerKey) {
          sendJson(res, 503, {
            ok: false,
            error: 'Server Key Midtrans belum dikonfigurasi.',
          });
          return;
        }

        const body = await readJsonBody(req);
        if (typeof body.order_id === 'string' && body.order_id.startsWith('payment_notif_test_')) {
          console.log('[Midtrans Notification] Test ping received:', body.order_id);
          sendJson(res, 200, {
            ok: true,
            testNotification: true,
            orderId: body.order_id,
            message: 'Midtrans test notification received.',
          });
          return;
        }

        if (!verifySignature(body, config.serverKey)) {
          console.warn('[Midtrans Notification] Invalid signature for order:', body.order_id);
          sendJson(res, 403, {
            ok: false,
            error: 'Signature key Midtrans tidak valid.',
          });
          return;
        }

        const existing = store.get(body.order_id);
        if (!existing) {
          sendJson(res, 404, {
            ok: false,
            error: 'Order ID tidak ditemukan di riwayat transaksi.',
          });
          return;
        }

        if (!parseAmountMatches(body.gross_amount, existing.grossAmount)) {
          sendJson(res, 400, {
            ok: false,
            error: 'Nominal gross_amount tidak sesuai dengan transaksi server.',
          });
          return;
        }

        const evalResult = evaluateTransactionStatus(
          body.transaction_status,
          body.fraud_status
        );

        let updated = store.update(existing.orderId, {
          paymentState: existing.rewardClaimed ? 'paid' : evalResult.paymentState,
          midtransStatus: body.transaction_status || existing.midtransStatus,
          fraudStatus: body.fraud_status || '',
          paymentType: body.payment_type || existing.paymentType || '',
          transactionId: body.transaction_id || existing.transactionId || '',
          statusMessage: evalResult.message,
        });

        let coinBalance = store.getBalance(updated.playerId);
        let creditedNow = false;
        if (updated.paymentState === 'paid') {
          const creditRes = store.claimTopupCoins(updated.orderId, updated.playerId);
          if (creditRes.ok) {
            updated = creditRes.transaction;
            coinBalance = creditRes.coinBalance;
            creditedNow = Boolean(creditRes.creditedNow);
          }
        }

        sendJson(res, 200, {
          ok: true,
          orderId: updated.orderId,
          paymentState: updated.paymentState,
          creditedNow,
          coinBalance,
          canClaim: updated.paymentState === 'paid' && !updated.rewardClaimed,
          transaction: sanitizeTransaction(updated),
        });
        return;
      }

      const statusMatch = pathname.match(/^\/api\/payments\/([^/]+)\/status$/);
      if (req.method === 'GET' && statusMatch) {
        const orderId = decodeURIComponent(statusMatch[1]);
        let tx = store.get(orderId);
        if (!tx) {
          sendJson(res, 404, {
            ok: false,
            error: 'Transaksi tidak ditemukan.',
          });
          return;
        }

        const skipRefresh = parsedUrl.searchParams.get('refresh') === 'false';
        if (!skipRefresh) {
          try {
            tx = await refreshTransactionFromMidtrans({ tx, config, store, fetchImpl });
            if (tx && tx.paymentState === 'paid' && !tx.rewardClaimed) {
              const creditRes = store.claimTopupCoins(tx.orderId, tx.playerId);
              if (creditRes.ok && creditRes.transaction) {
                tx = creditRes.transaction;
              }
            }
          } catch (_pollErr) {
            tx = store.get(orderId);
          }
        }

        sendJson(res, 200, {
          ok: true,
          coinBalance: store.getBalance(tx.playerId),
          transaction: sanitizeTransaction(tx),
        });
        return;
      }

      const claimMatch = pathname.match(/^\/api\/payments\/([^/]+)\/claim$/);
      if (req.method === 'POST' && claimMatch) {
        const orderId = decodeURIComponent(claimMatch[1]);
        const body = await readJsonBody(req);
        const playerId = typeof body.playerId === 'string' ? body.playerId.trim() : '';

        let tx = store.get(orderId);
        if (!tx) {
          sendJson(res, 404, {
            ok: false,
            error: 'Transaksi tidak ditemukan.',
          });
          return;
        }

        if (tx.paymentState === 'pending' && !tx.rewardClaimed) {
          try {
            tx = await refreshTransactionFromMidtrans({ tx, config, store, fetchImpl });
          } catch (_err) {
            // Ignore transient polling error; claimTopupCoins rejects non-paid state
          }
        }

        const claimResult = store.claimTopupCoins(orderId, playerId);
        if (!claimResult.ok) {
          sendJson(res, claimResult.statusCode, {
            ok: false,
            error: claimResult.error,
            coinBalance: claimResult.coinBalance,
            transaction: sanitizeTransaction(store.get(orderId)),
          });
          return;
        }

        sendJson(res, 200, {
          ok: true,
          orderId: claimResult.transaction.orderId,
          rewardType: 'coin_topup',
          creditedNow: Boolean(claimResult.creditedNow),
          alreadyCredited: Boolean(claimResult.alreadyCredited),
          coinAdded: claimResult.coinAdded,
          coinBalance: claimResult.coinBalance,
          transaction: sanitizeTransaction(claimResult.transaction),
        });
        return;
      }

      sendJson(res, 404, {
        ok: false,
        error: 'Endpoint tidak ditemukan.',
      });
    } catch (err) {
      const statusCode = err && err.statusCode ? err.statusCode : 500;
      sendJson(res, statusCode, {
        ok: false,
        error: err ? err.message : 'Terjadi kesalahan internal server.',
      });
    }
  };
}

function createApp({ config, store, fetchImpl, catalogPath, detectorImpl, processorImpl }) {
  const handler = createRequestHandler({ config, store, fetchImpl, catalogPath, detectorImpl, processorImpl });
  return http.createServer(handler);
}

module.exports = {
  createApp,
  createRequestHandler,
  sanitizeTransaction,
};
