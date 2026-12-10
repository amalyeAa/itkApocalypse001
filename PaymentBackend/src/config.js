const fs = require('fs');
const path = require('path');

const PLACEHOLDER_VALUES = new Set([
  '',
  'ISI_SERVER_KEY_SANDBOX',
  'ISI_CLIENT_KEY_SANDBOX',
  'ISI_GEMINI_API_KEY',
  'YOUR_SERVER_KEY',
  'YOUR_CLIENT_KEY',
  'YOUR_GEMINI_API_KEY',
]);

function isPlaceholder(value) {
  if (typeof value !== 'string') return true;
  return PLACEHOLDER_VALUES.has(value.trim());
}

function parseDotEnv(content) {
  const parsed = {};
  const lines = content.split(/\r?\n/);
  for (const rawLine of lines) {
    const line = rawLine.trim();
    if (!line || line.startsWith('#')) continue;
    const eqIdx = line.indexOf('=');
    if (eqIdx <= 0) continue;
    const key = line.slice(0, eqIdx).trim();
    let val = line.slice(eqIdx + 1).trim();
    if (
      (val.startsWith('"') && val.endsWith('"')) ||
      (val.startsWith("'") && val.endsWith("'"))
    ) {
      val = val.slice(1, -1);
    }
    parsed[key] = val;
  }
  return parsed;
}

function loadConfig(options = {}) {
  const backendRoot = options.backendRoot || path.resolve(__dirname, '..');
  const envFilePath = options.envPath || path.join(backendRoot, '.env');
  const envFromFile = fs.existsSync(envFilePath)
    ? parseDotEnv(fs.readFileSync(envFilePath, 'utf8'))
    : {};

  const merged = {
    ...envFromFile,
    ...(options.envOverrides || {}),
  };

  const serverKey = (
    options.serverKey !== undefined
      ? options.serverKey
      : process.env.MIDTRANS_SERVER_KEY ?? merged.MIDTRANS_SERVER_KEY ?? ''
  ).trim();

  const clientKey = (
    options.clientKey !== undefined
      ? options.clientKey
      : process.env.MIDTRANS_CLIENT_KEY ?? merged.MIDTRANS_CLIENT_KEY ?? ''
  ).trim();

  const rawProd = String(
    options.isProduction !== undefined
      ? options.isProduction
      : process.env.MIDTRANS_IS_PRODUCTION ?? merged.MIDTRANS_IS_PRODUCTION ?? 'false'
  )
    .trim()
    .toLowerCase();

  const isProduction = rawProd === 'true' || rawProd === '1' || rawProd === 'yes';

  const portRaw =
    options.port !== undefined
      ? options.port
      : process.env.PORT ?? merged.PORT ?? '3001';
  const parsedPort = Number.parseInt(String(portRaw), 10);
  const port = Number.isFinite(parsedPort) && parsedPort > 0 ? parsedPort : 3001;

  const host = (
    options.host !== undefined
      ? options.host
      : process.env.HOST ?? merged.HOST ?? '0.0.0.0'
  ).trim() || '0.0.0.0';

  const snapTransactionsUrl = isProduction
    ? 'https://app.midtrans.com/snap/v1/transactions'
    : 'https://app.sandbox.midtrans.com/snap/v1/transactions';

  const coreApiBaseUrl = isProduction
    ? 'https://api.midtrans.com/v2'
    : 'https://api.sandbox.midtrans.com/v2';

  const hasValidServerKey = !isPlaceholder(serverKey);
  const hasValidClientKey = !isPlaceholder(clientKey);

  const geminiApiKey = (
    options.geminiApiKey !== undefined
      ? options.geminiApiKey
      : process.env.GEMINI_API_KEY ?? merged.GEMINI_API_KEY ?? ''
  ).trim();

  const zombieFaceDetectModel = (
    options.zombieFaceDetectModel !== undefined
      ? options.zombieFaceDetectModel
      : process.env.ZOMBIE_FACE_DETECT_MODEL ?? merged.ZOMBIE_FACE_DETECT_MODEL ?? 'gemini-2.5-flash'
  ).trim();

  const zombieFaceImageModel = (
    options.zombieFaceImageModel !== undefined
      ? options.zombieFaceImageModel
      : process.env.ZOMBIE_FACE_IMAGE_MODEL ?? merged.ZOMBIE_FACE_IMAGE_MODEL ?? 'gemini-2.5-flash-image'
  ).trim();

  const hasValidGeminiApiKey = !isPlaceholder(geminiApiKey);

  return {
    backendRoot,
    envFilePath,
    serverKey,
    clientKey,
    isProduction,
    port,
    host,
    snapTransactionsUrl,
    coreApiBaseUrl,
    hasValidServerKey,
    hasValidClientKey,
    isConfigured: hasValidServerKey && hasValidClientKey,
    geminiApiKey,
    hasValidGeminiApiKey,
    zombieFaceEngine: 'local',
    isZombieFaceConfigured: true,
    zombieFaceDetectModel,
    zombieFaceImageModel,
    dataFilePath:
      options.dataFilePath ||
      process.env.DATA_FILE_PATH ||
      merged.DATA_FILE_PATH ||
      path.join(backendRoot, 'data', 'transactions.json'),
  };
}

module.exports = {
  isPlaceholder,
  parseDotEnv,
  loadConfig,
};
