const test = require('node:test');
const assert = require('node:assert/strict');
const { EventEmitter } = require('node:events');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const { loadConfig } = require('../src/config');
const { TransactionStore } = require('../src/transactionStore');
const { computeSignature } = require('../src/midtransService');
const { createRequestHandler } = require('../src/app');

function createTestHarness(options = {}) {
  const tempDir = fs.mkdtempSync(path.join(os.tmpdir(), 'itk-midtrans-coin-test-'));
  const dataFilePath = path.join(tempDir, 'transactions.json');

  const config = loadConfig({
    backendRoot: tempDir,
    serverKey: options.serverKey !== undefined ? options.serverKey : 'SB-Mid-server-TESTKEY_UNIT_ONLY',
    clientKey: options.clientKey !== undefined ? options.clientKey : 'SB-Mid-client-TESTKEY_UNIT_ONLY',
    isProduction: false,
    port: 0,
    dataFilePath,
  });

  const store = new TransactionStore(dataFilePath);

  const calls = [];
  const fetchImpl =
    options.fetchImpl ||
    (async (url, init = {}) => {
      calls.push({ url, init });
      if (url.includes('/snap/v1/transactions')) {
        const reqBody = JSON.parse(init.body);
        return new Response(
          JSON.stringify({
            token: `snap-token-${reqBody.transaction_details.order_id}`,
            redirect_url: `https://app.sandbox.midtrans.com/snap/v2/vtweb/${reqBody.transaction_details.order_id}`,
          }),
          { status: 201, headers: { 'Content-Type': 'application/json' } }
        );
      }
      return new Response(JSON.stringify({ status_code: '404' }), {
        status: 404,
        headers: { 'Content-Type': 'application/json' },
      });
    });

  const handler = createRequestHandler({ config, store, fetchImpl });

  return {
    config,
    store,
    calls,
    dataFilePath,
    async start() {
      return {
        handler,
        cleanup: () => {
          fs.rmSync(tempDir, { recursive: true, force: true });
        },
      };
    },
  };
}

function requestJson(handler, method, route, body) {
  return new Promise((resolve, reject) => {
    const req = new EventEmitter();
    req.method = method;
    req.url = route;
    req.headers = { 'content-type': 'application/json' };
    req.destroy = () => {};

    let statusCode = 200;
    const chunks = [];
    const res = {
      writeHead(code) {
        statusCode = code;
      },
      end(chunk) {
        if (chunk !== undefined && chunk !== null) {
          chunks.push(Buffer.isBuffer(chunk) ? chunk : Buffer.from(String(chunk)));
        }
        const raw = Buffer.concat(chunks).toString('utf8');
        try {
          resolve({ status: statusCode, data: raw ? JSON.parse(raw) : {} });
        } catch (err) {
          reject(err);
        }
      },
    };

    const donePromise = handler(req, res);
    process.nextTick(() => {
      if (body !== undefined) {
        req.emit('data', Buffer.from(JSON.stringify(body), 'utf8'));
      }
      req.emit('end');
    });
    donePromise.catch(reject);
  });
}

test('Menolak top up dengan 503 jika key masih placeholder dan 400 jika playerId kosong', async () => {
  const harness = createTestHarness({
    serverKey: 'ISI_SERVER_KEY_SANDBOX',
    clientKey: 'ISI_CLIENT_KEY_SANDBOX',
  });
  const { handler, cleanup } = await harness.start();
  try {
    const noPlayer = await requestJson(handler, 'POST', '/api/payments/create', {
      packageId: 'coin_small',
    });
    assert.equal(noPlayer.status, 400);

    const createRes = await requestJson(handler, 'POST', '/api/payments/create', {
      playerId: 'player-1',
      packageId: 'coin_small',
    });
    assert.equal(createRes.status, 503);
    assert.equal(createRes.data.ok, false);
  } finally {
    cleanup();
  }
});

test('Mengabaikan manipulasi harga/coin dari client dan membuat Order ID unik', async () => {
  const harness = createTestHarness();
  const { handler, cleanup } = await harness.start();
  try {
    const r1 = await requestJson(handler, 'POST', '/api/payments/create', {
      playerId: 'player-1',
      packageId: 'coin_small',
      grossAmount: 1,
      coinAmount: 999999,
      paymentState: 'paid',
    });
    const r2 = await requestJson(handler, 'POST', '/api/payments/create', {
      playerId: 'player-1',
      packageId: 'coin_medium',
      priceIdr: 10,
    });

    assert.equal(r1.status, 201);
    assert.equal(r1.data.grossAmount, 5000);
    assert.equal(r1.data.coinAmount, 100);
    assert.equal(r1.data.paymentState, 'pending');
    assert.equal(r1.data.serverKey, undefined);

    assert.equal(r2.status, 201);
    assert.equal(r2.data.grossAmount, 10000);
    assert.equal(r2.data.coinAmount, 250);
    assert.notEqual(r1.data.orderId, r2.data.orderId);

    const snapPayload1 = JSON.parse(harness.calls[0].init.body);
    assert.equal(snapPayload1.transaction_details.gross_amount, 5000);
  } finally {
    cleanup();
  }
});

test('Top Up settlement menambah Coin ke saldo pemain, mencegah duplikat claim, dan bertahan setelah reload', async () => {
  const harness = createTestHarness();
  const { handler, cleanup } = await harness.start();
  try {
    const createRes = await requestJson(handler, 'POST', '/api/payments/create', {
      playerId: 'player-abc',
      packageId: 'coin_medium',
    });
    const { orderId, grossAmount } = createRes.data;

    // Belum dibayar -> claim ditolak
    const prematureClaim = await requestJson(
      handler,
      'POST',
      `/api/payments/${orderId}/claim`,
      { playerId: 'player-abc' }
    );
    assert.equal(prematureClaim.status, 409);

    // Webhook settlement valid -> otomatis mengkreditkan +250 Coin sekali saja
    const grossStr = `${grossAmount}.00`;
    const sig = computeSignature(orderId, '200', grossStr, harness.config.serverKey);
    const webhookRes = await requestJson(handler, 'POST', '/api/midtrans/notification', {
      order_id: orderId,
      status_code: '200',
      gross_amount: grossStr,
      transaction_status: 'settlement',
      payment_type: 'gopay',
      signature_key: sig,
    });
    assert.equal(webhookRes.status, 200);
    assert.equal(webhookRes.data.paymentState, 'paid');
    assert.equal(webhookRes.data.creditedNow, true);
    assert.equal(webhookRes.data.coinBalance, 250);

    // Notifikasi berulang dari Midtrans tidak menambah Coin lagi
    const repeatWebhook = await requestJson(handler, 'POST', '/api/midtrans/notification', {
      order_id: orderId,
      status_code: '200',
      gross_amount: grossStr,
      transaction_status: 'settlement',
      payment_type: 'gopay',
      signature_key: sig,
    });
    assert.equal(repeatWebhook.status, 200);
    assert.equal(repeatWebhook.data.creditedNow, false);
    assert.equal(repeatWebhook.data.coinBalance, 250);

    // Akun lain mencoba claim -> ditolak 403
    const wrongOwner = await requestJson(handler, 'POST', `/api/payments/${orderId}/claim`, {
      playerId: 'player-intruder',
    });
    assert.equal(wrongOwner.status, 403);

    // Claim idempoten -> mengembalikan saldo yang sudah masuk (250) tanpa menambah lagi
    const idempotentClaim = await requestJson(handler, 'POST', `/api/payments/${orderId}/claim`, {
      playerId: 'player-abc',
    });
    assert.equal(idempotentClaim.status, 200);
    assert.equal(idempotentClaim.data.alreadyCredited, true);
    assert.equal(idempotentClaim.data.coinBalance, 250);

    // Simulasikan restart backend (load ulang TransactionStore dari disk)
    const reloadedStore = new TransactionStore(harness.dataFilePath);
    assert.equal(reloadedStore.getBalance('player-abc'), 250);
  } finally {
    cleanup();
  }
});

test('Penggunaan Coin untuk Wood Durability dan Revive memvalidasi saldo dan mencegah double-spend', async () => {
  const harness = createTestHarness();
  const { handler, cleanup } = await harness.start();
  try {
    // Saldo awal 0 -> spend gagal 409 INSUFFICIENT_COINS
    const failSpend = await requestJson(handler, 'POST', '/api/coins/spend', {
      playerId: 'player-use',
      itemId: 'wood_revive',
      requestId: 'req-1',
    });
    assert.equal(failSpend.status, 409);
    assert.equal(failSpend.data.code, 'INSUFFICIENT_COINS');

    // Top up paket kecil (100 Coin)
    const created = await requestJson(handler, 'POST', '/api/payments/create', {
      playerId: 'player-use',
      packageId: 'coin_small',
    });
    const sig = computeSignature(
      created.data.orderId,
      '200',
      '5000.00',
      harness.config.serverKey
    );
    await requestJson(handler, 'POST', '/api/midtrans/notification', {
      order_id: created.data.orderId,
      status_code: '200',
      gross_amount: '5000.00',
      transaction_status: 'settlement',
      signature_key: sig,
    });
    await requestJson(handler, 'POST', `/api/payments/${created.data.orderId}/claim`, {
      playerId: 'player-use',
    });

    // Pakai 50 Coin untuk Beli Wood (+3 Wood)
    const spendDur = await requestJson(handler, 'POST', '/api/coins/spend', {
      playerId: 'player-use',
      itemId: 'wood_durability',
      requestId: 'req-dur-1',
    });
    assert.equal(spendDur.status, 200);
    assert.equal(spendDur.data.coinsSpent, 50);
    assert.equal(spendDur.data.woodAmount, 3);
    assert.equal(spendDur.data.rewardType, 'wood_resource');
    assert.equal(spendDur.data.coinBalance, 50);
    assert.equal(spendDur.data.ledgerEntry.type, 'SPEND_WOOD');

    // Refund jika pemberian manfaat gagal -> saldo kembali 100 dan duplicate refund ditolak 409
    const refundRes = await requestJson(handler, 'POST', '/api/coins/refund', {
      playerId: 'player-use',
      requestId: 'req-dur-1',
      reason: 'InventoryManager null',
    });
    assert.equal(refundRes.status, 200);
    assert.equal(refundRes.data.coinsRefunded, 50);
    assert.equal(refundRes.data.coinBalance, 100);
    assert.equal(refundRes.data.ledgerEntry.type, 'REFUND');

    const dupRefund = await requestJson(handler, 'POST', '/api/coins/refund', {
      playerId: 'player-use',
      requestId: 'req-dur-1',
      reason: 'Retry',
    });
    assert.equal(dupRefund.status, 409);

    // Pakai lagi 100 Coin untuk Revive -> SPEND_REVIVE
    const spendRev = await requestJson(handler, 'POST', '/api/coins/spend', {
      playerId: 'player-use',
      itemId: 'wood_revive',
      requestId: 'req-rev-ok',
    });
    assert.equal(spendRev.status, 200);
    assert.equal(spendRev.data.coinBalance, 0);
    assert.equal(spendRev.data.ledgerEntry.type, 'SPEND_REVIVE');

    // Retry requestId yang sama -> ditolak 409 (tidak double-spend!)
    const dupSpend = await requestJson(handler, 'POST', '/api/coins/spend', {
      playerId: 'player-use',
      itemId: 'wood_revive',
      requestId: 'req-rev-ok',
    });
    assert.equal(dupSpend.status, 409);
    assert.equal(dupSpend.data.duplicate, true);
    assert.equal(dupSpend.data.coinBalance, 0);

    // Coba Revive saat saldo 0 -> ditolak 409
    const failRevive = await requestJson(handler, 'POST', '/api/coins/spend', {
      playerId: 'player-use',
      itemId: 'wood_revive',
      requestId: 'req-rev-1',
    });
    assert.equal(failRevive.status, 409);
    assert.equal(failRevive.data.code, 'INSUFFICIENT_COINS');

    // Cek riwayat ledger tercatat lengkap
    const hist = await requestJson(handler, 'GET', '/api/coins/history?playerId=player-use');
    assert.equal(hist.status, 200);
    assert.equal(hist.data.coinBalance, 0);
    assert.equal(hist.data.ledger.length, 4);
    assert.equal(hist.data.topups.length, 1);
  } finally {
    cleanup();
  }
});

test('Menangani status pending, capture (accept/challenge), expire, cancel, deny dan webhook invalid', async () => {
  const harness = createTestHarness();
  const { handler, cleanup } = await harness.start();
  try {
    const scenarios = [
      { txStatus: 'pending', fraudStatus: '', statusCode: '201', expectedState: 'pending', claimable: false },
      { txStatus: 'capture', fraudStatus: 'challenge', statusCode: '200', expectedState: 'pending', claimable: false },
      { txStatus: 'capture', fraudStatus: 'accept', statusCode: '200', expectedState: 'paid', claimable: true },
      { txStatus: 'expire', fraudStatus: '', statusCode: '202', expectedState: 'expired', claimable: false },
      { txStatus: 'cancel', fraudStatus: '', statusCode: '200', expectedState: 'cancelled', claimable: false },
      { txStatus: 'deny', fraudStatus: '', statusCode: '202', expectedState: 'failed', claimable: false },
    ];

    for (const sc of scenarios) {
      const created = await requestJson(handler, 'POST', '/api/payments/create', {
        playerId: 'player-sc',
        packageId: 'coin_small',
      });
      const { orderId, grossAmount } = created.data;
      const grossStr = `${grossAmount}.00`;
      const sig = computeSignature(orderId, sc.statusCode, grossStr, harness.config.serverKey);

      const notif = await requestJson(handler, 'POST', '/api/midtrans/notification', {
        order_id: orderId,
        status_code: sc.statusCode,
        gross_amount: grossStr,
        transaction_status: sc.txStatus,
        fraud_status: sc.fraudStatus,
        signature_key: sig,
      });

      assert.equal(notif.status, 200);
      assert.equal(notif.data.paymentState, sc.expectedState);

      const claim = await requestJson(handler, 'POST', `/api/payments/${orderId}/claim`, {
        playerId: 'player-sc',
      });
      assert.equal(claim.status, sc.claimable ? 200 : 409);
    }

    // Signature palsu ditolak 403
    const badSig = await requestJson(handler, 'POST', '/api/midtrans/notification', {
      order_id: 'ITK-ANY',
      status_code: '200',
      gross_amount: '5000.00',
      transaction_status: 'settlement',
      signature_key: '0'.repeat(128),
    });
    assert.equal(badSig.status, 403);

    // Midtrans Dashboard "Test notification URL" (order_id payment_notif_test_*) -> 200 OK jika signature valid
    const testOrderId = 'payment_notif_test_12345';
    const testSig = computeSignature(testOrderId, '200', '10000.00', harness.config.serverKey);
    const testNotif = await requestJson(handler, 'POST', '/api/midtrans/notification', {
      order_id: testOrderId,
      status_code: '200',
      gross_amount: '10000.00',
      transaction_status: 'settlement',
      signature_key: testSig,
    });
    assert.equal(testNotif.status, 200);
    assert.equal(testNotif.data.testNotification, true);
  } finally {
    cleanup();
  }
});

test('Katalog dan pembelian Coin untuk Bandage, Food Can, dan Shield Anti-Zombie bekerja dengan benar', async () => {
  const harness = createTestHarness();
  const { handler, cleanup } = await harness.start();
  try {
    const productsRes = await requestJson(handler, 'GET', '/api/products');
    assert.equal(productsRes.status, 200);
    assert.equal(productsRes.data.ok, true);

    const itemMap = new Map(productsRes.data.coinItems.map((item) => [item.id, item]));
    assert.ok(itemMap.has('wood_durability'));
    assert.ok(itemMap.has('wood_revive'));
    assert.ok(itemMap.has('bandage_pack'));
    assert.ok(itemMap.has('food_can_pack'));
    assert.ok(itemMap.has('anti_zombie_shield'));

    assert.equal(itemMap.get('bandage_pack').coinCost, 40);
    assert.equal(itemMap.get('bandage_pack').itemAmount, 2);
    assert.equal(itemMap.get('food_can_pack').coinCost, 40);
    assert.equal(itemMap.get('food_can_pack').itemAmount, 2);
    assert.equal(itemMap.get('anti_zombie_shield').coinCost, 75);
    assert.equal(itemMap.get('anti_zombie_shield').durationSeconds, 20);

    // Isi saldo 250 Coin (coin_medium)
    const created = await requestJson(handler, 'POST', '/api/payments/create', {
      playerId: 'player-supplies',
      packageId: 'coin_medium',
    });
    const sig = computeSignature(
      created.data.orderId,
      '200',
      '10000.00',
      harness.config.serverKey
    );
    await requestJson(handler, 'POST', '/api/midtrans/notification', {
      order_id: created.data.orderId,
      status_code: '200',
      gross_amount: '10000.00',
      transaction_status: 'settlement',
      signature_key: sig,
    });
    await requestJson(handler, 'POST', `/api/payments/${created.data.orderId}/claim`, {
      playerId: 'player-supplies',
    });

    // 1. Beli Bandage (-40 Coin, sisa 210)
    const buyBandage = await requestJson(handler, 'POST', '/api/coins/spend', {
      playerId: 'player-supplies',
      itemId: 'bandage_pack',
      requestId: 'req-bandage-1',
    });
    assert.equal(buyBandage.status, 200);
    assert.equal(buyBandage.data.rewardType, 'bandage_item');
    assert.equal(buyBandage.data.itemAmount, 2);
    assert.equal(buyBandage.data.coinsSpent, 40);
    assert.equal(buyBandage.data.coinBalance, 210);
    assert.equal(buyBandage.data.ledgerEntry.type, 'SPEND_BANDAGE');

    // 2. Beli Food Can (-40 Coin, sisa 170)
    const buyFood = await requestJson(handler, 'POST', '/api/coins/spend', {
      playerId: 'player-supplies',
      itemId: 'food_can_pack',
      requestId: 'req-food-1',
    });
    assert.equal(buyFood.status, 200);
    assert.equal(buyFood.data.rewardType, 'food_item');
    assert.equal(buyFood.data.itemAmount, 2);
    assert.equal(buyFood.data.coinsSpent, 40);
    assert.equal(buyFood.data.coinBalance, 170);
    assert.equal(buyFood.data.ledgerEntry.type, 'SPEND_FOOD');

    // 3. Beli Shield Anti-Zombie (-75 Coin, sisa 95)
    const buyShield = await requestJson(handler, 'POST', '/api/coins/spend', {
      playerId: 'player-supplies',
      itemId: 'anti_zombie_shield',
      requestId: 'req-shield-1',
    });
    assert.equal(buyShield.status, 200);
    assert.equal(buyShield.data.rewardType, 'anti_zombie_shield');
    assert.equal(buyShield.data.durationSeconds, 20);
    assert.equal(buyShield.data.coinsSpent, 75);
    assert.equal(buyShield.data.coinBalance, 95);
    assert.equal(buyShield.data.ledgerEntry.type, 'SPEND_SHIELD');

    // 4. Sisa 95 Coin -> beli Shield kedua (75) berhasil, sisa 20 Coin
    const buyShield2 = await requestJson(handler, 'POST', '/api/coins/spend', {
      playerId: 'player-supplies',
      itemId: 'anti_zombie_shield',
      requestId: 'req-shield-2',
    });
    assert.equal(buyShield2.status, 200);
    assert.equal(buyShield2.data.coinBalance, 20);

    // 5. Sisa 20 Coin -> beli Bandage (40 Coin) ditolak 409 INSUFFICIENT_COINS
    const failBandage = await requestJson(handler, 'POST', '/api/coins/spend', {
      playerId: 'player-supplies',
      itemId: 'bandage_pack',
      requestId: 'req-bandage-fail',
    });
    assert.equal(failBandage.status, 409);
    assert.equal(failBandage.data.code, 'INSUFFICIENT_COINS');
    assert.equal(failBandage.data.coinBalance, 20);
  } finally {
    cleanup();
  }
});
