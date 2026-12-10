const fs = require('fs');
const path = require('path');

const DEFAULT_COIN_PACKAGES = [
  {
    id: 'coin_small',
    name: 'Paket Coin Kecil',
    description: 'Cocok untuk membeli paket Wood atau cadangan Coin.',
    coinAmount: 100,
    priceIdr: 5000,
  },
  {
    id: 'coin_medium',
    name: 'Paket Coin Menengah',
    description: 'Cukup untuk 2x Revive atau kombinasi Revive + Beli Wood.',
    coinAmount: 250,
    priceIdr: 10000,
  },
  {
    id: 'coin_large',
    name: 'Paket Coin Besar',
    description: 'Paket hemat untuk bertahan hidup lebih lama di kampus ITK.',
    coinAmount: 600,
    priceIdr: 20000,
  },
];

const DEFAULT_COIN_ITEMS = [
  {
    id: 'wood_durability',
    name: 'Beli Wood',
    description:
      'Menambahkan +3 Wood langsung ke inventory Anda sebagai resource bertahan hidup.',
    coinCost: 50,
    woodAmount: 3,
    rewardType: 'wood_resource',
  },
  {
    id: 'wood_revive',
    name: 'Revive Karakter',
    description:
      'Menghidupkan kembali karakter saat Game Over (Health 60% & Hunger 60%).',
    coinCost: 100,
    rewardType: 'wood_revive',
  },
  {
    id: 'bandage_pack',
    name: 'Beli Bandage',
    description:
      'Menambahkan +2 Bandage langsung ke inventory untuk memulihkan Health.',
    coinCost: 40,
    woodAmount: 0,
    itemAmount: 2,
    durationSeconds: 0,
    rewardType: 'bandage_item',
  },
  {
    id: 'food_can_pack',
    name: 'Beli Food Can',
    description:
      'Menambahkan +2 Food Can langsung ke inventory untuk memulihkan Hunger.',
    coinCost: 40,
    woodAmount: 0,
    itemAmount: 2,
    durationSeconds: 0,
    rewardType: 'food_item',
  },
  {
    id: 'anti_zombie_shield',
    name: 'Shield Anti-Zombie',
    description:
      'Melindungi karakter dari serangan zombie selama 20 detik (kebal damage zombie sementara).',
    coinCost: 75,
    woodAmount: 0,
    itemAmount: 1,
    durationSeconds: 20,
    rewardType: 'anti_zombie_shield',
  },
];

function loadCatalog(configPath) {
  const targetPath = configPath || path.resolve(__dirname, '..', 'coinConfig.json');
  let rawPackages = DEFAULT_COIN_PACKAGES;
  let rawItems = DEFAULT_COIN_ITEMS;

  if (fs.existsSync(targetPath)) {
    try {
      const parsed = JSON.parse(fs.readFileSync(targetPath, 'utf8'));
      if (Array.isArray(parsed.coinPackages) && parsed.coinPackages.length > 0) {
        rawPackages = parsed.coinPackages;
      }
      if (Array.isArray(parsed.coinItems) && parsed.coinItems.length > 0) {
        rawItems = parsed.coinItems;
      }
    } catch (err) {
      console.error('[Catalog] Gagal membaca coinConfig.json, memakai default:', err.message);
    }
  }

  const coinPackages = rawPackages
    .filter((p) => p && typeof p.id === 'string' && Number(p.coinAmount) > 0 && Number(p.priceIdr) > 0)
    .map((p) => ({
      id: p.id.trim(),
      name: String(p.name || p.id),
      description: String(p.description || ''),
      coinAmount: Math.round(Number(p.coinAmount)),
      priceIdr: Math.round(Number(p.priceIdr)),
      rewardType: 'coin_topup',
    }));

  const coinItems = rawItems
    .filter((i) => i && typeof i.id === 'string' && Number(i.coinCost) > 0)
    .map((i) => ({
      id: i.id.trim(),
      name: String(i.name || i.id),
      description: String(i.description || ''),
      coinCost: Math.round(Number(i.coinCost)),
      woodAmount: Math.max(0, Math.round(Number(i.woodAmount || 0))),
      itemAmount: Math.max(0, Math.round(Number(i.itemAmount || 0))),
      durationSeconds: Math.max(0, Number(i.durationSeconds || 0)),
      rewardType: String(i.rewardType || i.id),
    }));

  return { coinPackages, coinItems };
}

function getCoinPackage(packageId, configPath) {
  if (typeof packageId !== 'string') return null;
  const key = packageId.trim();
  const { coinPackages } = loadCatalog(configPath);
  return coinPackages.find((p) => p.id === key) || null;
}

function listCoinPackages(configPath) {
  return loadCatalog(configPath).coinPackages;
}

function getCoinItem(itemId, configPath) {
  if (typeof itemId !== 'string') return null;
  const key = itemId.trim();
  const { coinItems } = loadCatalog(configPath);
  return coinItems.find((i) => i.id === key) || null;
}

function listCoinItems(configPath) {
  return loadCatalog(configPath).coinItems;
}

module.exports = {
  DEFAULT_COIN_PACKAGES,
  DEFAULT_COIN_ITEMS,
  loadCatalog,
  getCoinPackage,
  listCoinPackages,
  getCoinItem,
  listCoinItems,
};
