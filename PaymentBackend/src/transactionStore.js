const crypto = require('crypto');
const fs = require('fs');
const path = require('path');

function resolveSpendLedgerType(itemId) {
  if (itemId === 'wood_revive') return 'SPEND_REVIVE';
  if (itemId === 'wood_durability' || itemId === 'wood_resource' || itemId === 'wood_pack') {
    return 'SPEND_WOOD';
  }
  if (itemId === 'bandage_pack' || itemId === 'bandage_item') return 'SPEND_BANDAGE';
  if (itemId === 'food_can_pack' || itemId === 'food_item') return 'SPEND_FOOD';
  if (itemId === 'anti_zombie_shield') return 'SPEND_SHIELD';
  return 'SPEND';
}

class TransactionStore {
  constructor(filePath) {
    this.filePath = filePath;
    this.records = new Map();
    this.wallets = new Map();
    this.coinLedger = [];
    this.spendRequests = new Map();
    this._loadFromDisk();
  }

  _loadFromDisk() {
    if (!this.filePath || !fs.existsSync(this.filePath)) {
      return;
    }

    try {
      const raw = fs.readFileSync(this.filePath, 'utf8');
      if (!raw.trim()) return;
      const parsed = JSON.parse(raw);

      if (Array.isArray(parsed)) {
        for (const item of parsed) {
          if (item && item.orderId) {
            this.records.set(item.orderId, item);
          }
        }
        return;
      }

      if (parsed && typeof parsed === 'object') {
        if (Array.isArray(parsed.transactions)) {
          for (const item of parsed.transactions) {
            if (item && item.orderId) {
              this.records.set(item.orderId, item);
            }
          }
        }
        if (Array.isArray(parsed.wallets)) {
          for (const w of parsed.wallets) {
            if (w && w.playerId) {
              this.wallets.set(w.playerId, {
                playerId: w.playerId,
                coinBalance: Math.max(0, Math.round(Number(w.coinBalance || 0))),
                createdAt: w.createdAt || new Date().toISOString(),
                updatedAt: w.updatedAt || new Date().toISOString(),
              });
            }
          }
        }
        if (Array.isArray(parsed.coinLedger)) {
          this.coinLedger = parsed.coinLedger;
        }
        if (Array.isArray(parsed.spendRequests)) {
          for (const reqItem of parsed.spendRequests) {
            if (reqItem && reqItem.key) {
              this.spendRequests.set(reqItem.key, reqItem);
            }
          }
        }
      }
    } catch (err) {
      console.error('[TransactionStore] Gagal membaca database transaksi/coin:', err.message);
    }
  }

  _saveToDisk() {
    if (!this.filePath) return;
    const dir = path.dirname(this.filePath);
    if (!fs.existsSync(dir)) {
      fs.mkdirSync(dir, { recursive: true });
    }

    const payload = {
      transactions: Array.from(this.records.values()),
      wallets: Array.from(this.wallets.values()),
      coinLedger: this.coinLedger,
      spendRequests: Array.from(this.spendRequests.values()),
    };

    const serialized = JSON.stringify(payload, null, 2);
    const tmpPath = `${this.filePath}.${process.pid}.${Date.now()}.tmp`;
    try {
      fs.writeFileSync(tmpPath, serialized, 'utf8');
      fs.renameSync(tmpPath, this.filePath);
    } catch (err) {
      try {
        if (fs.existsSync(tmpPath)) {
          fs.unlinkSync(tmpPath);
        }
      } catch (_cleanupErr) {
        // Ignore cleanup failure
      }
      if (err && (err.code === 'EPERM' || err.code === 'EBUSY')) {
        fs.writeFileSync(this.filePath, serialized, 'utf8');
        return;
      }
      throw err;
    }
  }

  _ensureWallet(playerId) {
    const existing = this.wallets.get(playerId);
    if (existing) {
      return existing;
    }
    const now = new Date().toISOString();
    const wallet = {
      playerId,
      coinBalance: 0,
      createdAt: now,
      updatedAt: now,
    };
    this.wallets.set(playerId, wallet);
    return wallet;
  }

  getBalance(playerId) {
    if (!playerId) return 0;
    const wallet = this.wallets.get(playerId);
    return wallet ? wallet.coinBalance : 0;
  }

  create(tx) {
    const now = new Date().toISOString();
    const record = {
      ...tx,
      createdAt: tx.createdAt || now,
      updatedAt: now,
      rewardClaimed: Boolean(tx.rewardClaimed),
      rewardClaimedAt: tx.rewardClaimedAt || null,
    };
    this.records.set(record.orderId, record);
    this._saveToDisk();
    return { ...record };
  }

  get(orderId) {
    const rec = this.records.get(orderId);
    return rec ? { ...rec } : null;
  }

  update(orderId, updater) {
    const existing = this.records.get(orderId);
    if (!existing) return null;

    const patch = typeof updater === 'function' ? updater({ ...existing }) : updater;
    const updated = {
      ...existing,
      ...patch,
      orderId: existing.orderId,
      createdAt: existing.createdAt,
      updatedAt: new Date().toISOString(),
    };
    this.records.set(orderId, updated);
    this._saveToDisk();
    return { ...updated };
  }

  claimTopupCoins(orderId, playerId) {
    const existing = this.records.get(orderId);
    if (!existing) {
      return {
        ok: false,
        statusCode: 404,
        error: 'Order ID tidak ditemukan.',
      };
    }

    if (existing.playerId && (!playerId || existing.playerId !== playerId)) {
      return {
        ok: false,
        statusCode: 403,
        error: 'Transaksi ini bukan milik akun pemain yang sedang aktif.',
      };
    }

    if (existing.paymentState !== 'paid') {
      return {
        ok: false,
        statusCode: 409,
        error: `Pembayaran belum berstatus berhasil (status saat ini: ${existing.paymentState}).`,
      };
    }

    const targetPlayer = existing.playerId || playerId;
    if (!targetPlayer) {
      return {
        ok: false,
        statusCode: 400,
        error: 'Identitas pemain tidak valid.',
      };
    }

    const coinAdded = Math.max(0, Math.round(Number(existing.coinAmount || 0)));

    if (existing.rewardClaimed) {
      return {
        ok: true,
        statusCode: 200,
        creditedNow: false,
        alreadyCredited: true,
        coinAdded,
        coinBalance: this.getBalance(targetPlayer),
        transaction: { ...existing },
      };
    }

    const now = new Date().toISOString();
    const wallet = this._ensureWallet(targetPlayer);
    wallet.coinBalance += coinAdded;
    wallet.updatedAt = now;

    const updatedTx = {
      ...existing,
      rewardClaimed: true,
      rewardClaimedAt: now,
      updatedAt: now,
    };
    this.records.set(orderId, updatedTx);

    const ledgerEntry = {
      entryId: `LED-${crypto.randomBytes(4).toString('hex').toUpperCase()}`,
      playerId: targetPlayer,
      type: 'TOPUP',
      amount: coinAdded,
      balanceAfter: wallet.coinBalance,
      referenceId: orderId,
      itemId: existing.packageId || existing.productId || 'coin_topup',
      description: `Top Up ${existing.productName || existing.packageName || 'Coin'} (+${coinAdded} Coin)`,
      createdAt: now,
    };
    this.coinLedger.push(ledgerEntry);
    this._saveToDisk();

    return {
      ok: true,
      statusCode: 200,
      creditedNow: true,
      alreadyCredited: false,
      coinAdded,
      coinBalance: wallet.coinBalance,
      transaction: { ...updatedTx },
      ledgerEntry: { ...ledgerEntry },
    };
  }

  spendCoins({ playerId, item, requestId }) {
    if (!playerId || typeof playerId !== 'string') {
      return {
        ok: false,
        statusCode: 400,
        error: 'playerId wajib diisi.',
      };
    }

    if (!item || typeof item.coinCost !== 'number' || item.coinCost <= 0) {
      return {
        ok: false,
        statusCode: 400,
        error: 'Item Coin tidak valid.',
      };
    }

    const safeRequestId = String(requestId || '').trim();
    if (!safeRequestId) {
      return {
        ok: false,
        statusCode: 400,
        error: 'requestId transaksi wajib disertakan untuk mencegah duplikasi.',
      };
    }

    const idempotencyKey = `${playerId}::${safeRequestId}`;
    if (this.spendRequests.has(idempotencyKey)) {
      return {
        ok: false,
        statusCode: 409,
        duplicate: true,
        coinBalance: this.getBalance(playerId),
        error: 'Permintaan penggunaan Coin ini sudah pernah diproses (duplikat ditolak).',
      };
    }

    const wallet = this._ensureWallet(playerId);
    if (wallet.coinBalance < item.coinCost) {
      return {
        ok: false,
        statusCode: 409,
        code: 'INSUFFICIENT_COINS',
        requiredCoins: item.coinCost,
        coinBalance: wallet.coinBalance,
        error: `Saldo Coin tidak mencukupi (butuh ${item.coinCost} Coin, tersedia ${wallet.coinBalance} Coin).`,
      };
    }

    const now = new Date().toISOString();
    wallet.coinBalance -= item.coinCost;
    wallet.updatedAt = now;

    const woodAmount = Math.max(0, Math.round(Number(item.woodAmount || 0)));
    const itemAmount = Math.max(0, Math.round(Number(item.itemAmount || 0)));
    const durationSeconds = Math.max(0, Number(item.durationSeconds || 0));
    const rewardType = item.rewardType || item.id;

    let rewardSuffix = '';
    if (woodAmount > 0) {
      rewardSuffix = ` (+${woodAmount} Wood)`;
    } else if (rewardType === 'bandage_item' && itemAmount > 0) {
      rewardSuffix = ` (+${itemAmount} Bandage)`;
    } else if (rewardType === 'food_item' && itemAmount > 0) {
      rewardSuffix = ` (+${itemAmount} Food Can)`;
    } else if (rewardType === 'anti_zombie_shield' && durationSeconds > 0) {
      rewardSuffix = ` (${durationSeconds}s)`;
    }

    const ledgerType = resolveSpendLedgerType(item.id);
    const ledgerEntry = {
      entryId: `LED-${crypto.randomBytes(4).toString('hex').toUpperCase()}`,
      playerId,
      type: ledgerType,
      amount: -item.coinCost,
      balanceAfter: wallet.coinBalance,
      referenceId: safeRequestId,
      itemId: item.id,
      description: `${item.name}${rewardSuffix} (-${item.coinCost} Coin)`,
      createdAt: now,
    };

    this.coinLedger.push(ledgerEntry);
    this.spendRequests.set(idempotencyKey, {
      key: idempotencyKey,
      playerId,
      itemId: item.id,
      coinsSpent: item.coinCost,
      woodAmount,
      itemAmount,
      durationSeconds,
      entryId: ledgerEntry.entryId,
      refunded: false,
      createdAt: now,
    });

    this._saveToDisk();

    return {
      ok: true,
      statusCode: 200,
      requestId: safeRequestId,
      itemId: item.id,
      rewardType,
      coinsSpent: item.coinCost,
      woodAmount,
      itemAmount,
      durationSeconds,
      coinBalance: wallet.coinBalance,
      ledgerEntry: { ...ledgerEntry },
    };
  }

  refundSpend({ playerId, requestId, reason }) {
    if (!playerId || !requestId) {
      return {
        ok: false,
        statusCode: 400,
        error: 'playerId dan requestId wajib diisi untuk refund.',
      };
    }

    const idempotencyKey = `${playerId}::${String(requestId).trim()}`;
    const spendRec = this.spendRequests.get(idempotencyKey);
    if (!spendRec) {
      return {
        ok: false,
        statusCode: 404,
        error: 'Transaksi penggunaan Coin tidak ditemukan.',
      };
    }

    if (spendRec.refunded) {
      return {
        ok: false,
        statusCode: 409,
        duplicate: true,
        coinBalance: this.getBalance(playerId),
        error: 'Transaksi ini sudah pernah di-refund sebelumnya.',
      };
    }

    const now = new Date().toISOString();
    const wallet = this._ensureWallet(playerId);
    wallet.coinBalance += spendRec.coinsSpent;
    wallet.updatedAt = now;
    spendRec.refunded = true;
    spendRec.refundedAt = now;

    const ledgerEntry = {
      entryId: `LED-${crypto.randomBytes(4).toString('hex').toUpperCase()}`,
      playerId,
      type: 'REFUND',
      amount: spendRec.coinsSpent,
      balanceAfter: wallet.coinBalance,
      referenceId: String(requestId).trim(),
      itemId: spendRec.itemId,
      description: `Refund ${spendRec.itemId} (+${spendRec.coinsSpent} Coin)${reason ? ': ' + reason : ''}`,
      createdAt: now,
    };
    this.coinLedger.push(ledgerEntry);
    this._saveToDisk();

    return {
      ok: true,
      statusCode: 200,
      coinsRefunded: spendRec.coinsSpent,
      coinBalance: wallet.coinBalance,
      ledgerEntry: { ...ledgerEntry },
    };
  }

  list(limit = 50, playerId = '') {
    let items = Array.from(this.records.values());
    if (playerId) {
      items = items.filter((item) => item.playerId === playerId);
    }
    items.sort((a, b) => String(b.createdAt).localeCompare(String(a.createdAt)));
    return items.slice(0, limit).map((item) => ({ ...item }));
  }

  listLedger(limit = 50, playerId = '') {
    let entries = this.coinLedger.slice();
    if (playerId) {
      entries = entries.filter((entry) => entry.playerId === playerId);
    }
    entries.sort((a, b) => String(b.createdAt).localeCompare(String(a.createdAt)));
    return entries.slice(0, limit).map((entry) => ({ ...entry }));
  }
}

module.exports = {
  TransactionStore,
  resolveSpendLedgerType,
};
