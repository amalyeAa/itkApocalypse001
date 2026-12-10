const { loadConfig } = require('./src/config');
const { TransactionStore } = require('./src/transactionStore');
const { createApp } = require('./src/app');

const config = loadConfig();
const store = new TransactionStore(config.dataFilePath);
const server = createApp({ config, store });

server.on('error', (err) => {
  if (err && err.code === 'EADDRINUSE') {
    console.error(
      `[PaymentBackend] ERROR: Port ${config.port} sudah digunakan oleh proses lain. Tutup proses tersebut atau ubah PORT di PaymentBackend/.env.`
    );
  } else {
    console.error('[PaymentBackend] Server error:', err ? err.message : err);
  }
  process.exit(1);
});

server.listen(config.port, config.host, () => {
  const mode = config.isProduction ? 'PRODUCTION' : 'SANDBOX';
  const displayHost = config.host === '0.0.0.0' ? '127.0.0.1' : config.host;
  console.log(`[PaymentBackend] Server aktif di http://${displayHost}:${config.port} (listening on ${config.host}:${config.port}, Midtrans Mode: ${mode})`);
  console.log(`[PaymentBackend] Health Check : http://${displayHost}:${config.port}/api/health`);
  console.log(`[PaymentBackend] Zombie Face  : http://${displayHost}:${config.port}/api/zombie-face/health`);
  if (!config.isConfigured) {
    console.warn(
      '[PaymentBackend] PERINGATAN: MIDTRANS_SERVER_KEY / MIDTRANS_CLIENT_KEY belum diisi di PaymentBackend/.env'
    );
  }
  console.log(
    '[PaymentBackend] AI Zombie Face SIAP (Mode Lokal: Face Detection + Landmarks + Zombie Filter, tanpa API berbayar)'
  );
});
