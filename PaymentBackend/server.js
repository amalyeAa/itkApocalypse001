const { loadConfig } = require('./src/config');
const { TransactionStore } = require('./src/transactionStore');
const { createApp } = require('./src/app');

const config = loadConfig();
const store = new TransactionStore(config.dataFilePath);
const server = createApp({ config, store });

server.listen(config.port, '127.0.0.1', () => {
  const mode = config.isProduction ? 'PRODUCTION' : 'SANDBOX';
  console.log(`[PaymentBackend] Server aktif di http://127.0.0.1:${config.port} (Mode: ${mode})`);
  if (!config.isConfigured) {
    console.warn(
      '[PaymentBackend] PERINGATAN: MIDTRANS_SERVER_KEY / MIDTRANS_CLIENT_KEY belum diisi di PaymentBackend/.env'
    );
  }
});
