const test = require('node:test');
const assert = require('node:assert/strict');
const { Readable } = require('node:stream');
const path = require('node:path');
const fs = require('node:fs');
const os = require('node:os');

const sharp = require('sharp');
const { loadConfig } = require('../src/config');
const { TransactionStore } = require('../src/transactionStore');
const { createRequestHandler } = require('../src/app');

// Valid 1x1 PNG header + payload bytes
const SAMPLE_PNG_BASE64 =
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==';

function createTestContext({ detectorImpl, processorImpl } = {}) {
  const tempDir = fs.mkdtempSync(path.join(os.tmpdir(), 'itk-zf-test-'));
  const config = loadConfig({
    envPath: path.join(tempDir, 'nonexistent.env'),
    serverKey: 'SB-Mid-server-TEST',
    clientKey: 'SB-Mid-client-TEST',
    dataFilePath: path.join(tempDir, 'transactions.json'),
  });
  const store = new TransactionStore(config.dataFilePath);
  const handler = createRequestHandler({ config, store, detectorImpl, processorImpl });

  async function invoke(method, url, bodyObj) {
    const raw = bodyObj !== undefined ? JSON.stringify(bodyObj) : '';
    const req = Readable.from(raw ? [Buffer.from(raw, 'utf8')] : []);
    req.method = method;
    req.url = url;
    req.headers = { 'content-type': 'application/json' };

    let statusCode = 200;
    let bodyText = '';
    const res = {
      writeHead(code) {
        statusCode = code;
      },
      end(chunk) {
        bodyText += chunk ? String(chunk) : '';
      },
    };

    await handler(req, res);
    return { status: statusCode, json: bodyText ? JSON.parse(bodyText) : {} };
  }

  return {
    invoke,
    cleanup: () => fs.rmSync(tempDir, { recursive: true, force: true }),
  };
}

test('GET /api/zombie-face/health reports local engine ready without paid API key', async () => {
  const ctx = createTestContext();
  try {
    const { status, json } = await ctx.invoke('GET', '/api/zombie-face/health');
    assert.equal(status, 200);
    assert.equal(json.ok, true);
    assert.equal(json.configured, true);
    assert.equal(json.engine, 'local');
    assert.equal(json.requiresApiKey, false);
    assert.equal(json.status, 'ready');
  } finally {
    ctx.cleanup();
  }
});

test('POST /api/zombie-face/detect returns 400 when no image is provided', async () => {
  const ctx = createTestContext();
  try {
    const { status, json } = await ctx.invoke('POST', '/api/zombie-face/detect', {});
    assert.equal(status, 400);
    assert.equal(json.ok, false);
    assert.equal(json.code, 'INVALID_IMAGE');
  } finally {
    ctx.cleanup();
  }
});

test('POST /api/zombie-face/detect rejects non-image payload even with image/png mimeType', async () => {
  const ctx = createTestContext();
  try {
    const { status, json } = await ctx.invoke('POST', '/api/zombie-face/detect', {
      imageBase64: Buffer.from('not a real png file at all').toString('base64'),
      mimeType: 'image/png',
    });
    assert.equal(status, 400);
    assert.equal(json.ok, false);
    assert.equal(json.code, 'INVALID_IMAGE');
  } finally {
    ctx.cleanup();
  }
});

test('POST /api/zombie-face/detect rejects image with 0 faces', async () => {
  const ctx = createTestContext({ detectorImpl: async () => [] });
  try {
    const { status, json } = await ctx.invoke('POST', '/api/zombie-face/detect', {
      imageBase64: SAMPLE_PNG_BASE64,
      mimeType: 'image/png',
    });
    assert.equal(status, 200);
    assert.equal(json.ok, true);
    assert.equal(json.valid, false);
    assert.equal(json.code, 'NO_FACE');
    assert.match(json.message, /Wajah tidak terdeteksi/i);
  } finally {
    ctx.cleanup();
  }
});

test('POST /api/zombie-face/detect rejects blurry or too-small face', async () => {
  const ctx = createTestContext({
    detectorImpl: async () => [
      {
        x: 0.4,
        y: 0.4,
        width: 0.03,
        height: 0.03,
        confidence: 0.9,
        isBlurry: false,
        isOccluded: false,
        isTooSmall: true,
        qualityOk: false,
      },
    ],
  });
  try {
    const { status, json } = await ctx.invoke('POST', '/api/zombie-face/detect', {
      imageBase64: SAMPLE_PNG_BASE64,
      mimeType: 'image/png',
    });
    assert.equal(status, 200);
    assert.equal(json.ok, true);
    assert.equal(json.valid, false);
    assert.equal(json.code, 'LOW_QUALITY_FACE');
  } finally {
    ctx.cleanup();
  }
});

test('POST /api/zombie-face/detect returns requiresSelection=true when multiple faces detected', async () => {
  const ctx = createTestContext({
    detectorImpl: async () => [
      { x: 0.1, y: 0.2, width: 0.25, height: 0.35, confidence: 0.95, qualityOk: true },
      { x: 0.6, y: 0.2, width: 0.25, height: 0.35, confidence: 0.92, qualityOk: true },
    ],
  });
  try {
    const { status, json } = await ctx.invoke('POST', '/api/zombie-face/detect', {
      imageBase64: SAMPLE_PNG_BASE64,
      mimeType: 'image/png',
    });
    assert.equal(status, 200);
    assert.equal(json.valid, true);
    assert.equal(json.requiresSelection, true);
    assert.equal(json.faces.length, 2);
  } finally {
    ctx.cleanup();
  }
});

test('POST /api/zombie-face/generate returns generated PNG via local processor', async () => {
  const ctx = createTestContext({
    processorImpl: async () => ({
      pngBuffer: Buffer.from(SAMPLE_PNG_BASE64, 'base64'),
      mimeType: 'image/png',
      landmarksDetected: true,
    }),
  });
  try {
    const { status, json } = await ctx.invoke('POST', '/api/zombie-face/generate', {
      croppedFaceBase64: SAMPLE_PNG_BASE64,
      mimeType: 'image/png',
    });
    assert.equal(status, 200);
    assert.equal(json.ok, true);
    assert.equal(json.engine, 'local');
    assert.equal(json.imageBase64, SAMPLE_PNG_BASE64);
  } finally {
    ctx.cleanup();
  }
});

test('Real local ML face detection rejects non-face project images (HealthIcon & Concrete)', async () => {
  const ctx = createTestContext();
  try {
    const healthImg = fs.readFileSync(
      path.resolve(__dirname, '..', '..', 'Assets', 'Images', 'HealthIcon.jpg')
    );
    const concreteImg = fs.readFileSync(
      path.resolve(
        __dirname,
        '..',
        '..',
        'Assets',
        'Materials',
        'Weathered',
        'Textures',
        'T_Concrete_Weathered_Albedo.png'
      )
    );

    const r1 = await ctx.invoke('POST', '/api/zombie-face/detect', {
      imageBase64: healthImg.toString('base64'),
      mimeType: 'image/jpeg',
    });
    assert.equal(r1.status, 200);
    assert.equal(r1.json.valid, false);
    assert.equal(r1.json.code, 'NO_FACE');

    const r2 = await ctx.invoke('POST', '/api/zombie-face/detect', {
      imageBase64: concreteImg.toString('base64'),
      mimeType: 'image/png',
    });
    assert.equal(r2.status, 200);
    assert.equal(r2.json.valid, false);
    assert.equal(r2.json.code, 'NO_FACE');
  } finally {
    ctx.cleanup();
  }
});

test('Real local ML pipeline detects human face(s) in samples.jpg and generates valid 512x512 zombie PNG', async () => {
  const ctx = createTestContext();
  try {
    // Use top-left thumbnail #3 (frontal male face) from @vladmandic/human's bundled assets/samples.jpg
    const samplesPath = path.resolve(
      __dirname,
      '..',
      'node_modules',
      '@vladmandic',
      'human',
      'assets',
      'samples.jpg'
    );
    const meta = await sharp(samplesPath).metadata();
    const cellW = Math.floor(meta.width / 8);
    const cellH = Math.floor(meta.height * 0.14);
    const singleCrop = await sharp(samplesPath)
      .extract({ left: cellW * 2, top: 0, width: cellW, height: cellH })
      .jpeg()
      .toBuffer();

    const detectSingle = await ctx.invoke('POST', '/api/zombie-face/detect', {
      imageBase64: singleCrop.toString('base64'),
      mimeType: 'image/jpeg',
    });
    assert.equal(detectSingle.status, 200);
    assert.equal(detectSingle.json.ok, true);
    assert.equal(detectSingle.json.valid, true);
    assert.equal(detectSingle.json.faces.length >= 1, true);

    const gen = await ctx.invoke('POST', '/api/zombie-face/generate', {
      croppedFaceBase64: singleCrop.toString('base64'),
      mimeType: 'image/jpeg',
    });
    assert.equal(gen.status, 200);
    assert.equal(gen.json.ok, true);
    assert.equal(gen.json.engine, 'local');

    const outBuf = Buffer.from(gen.json.imageBase64, 'base64');
    const outMeta = await sharp(outBuf).metadata();
    assert.equal(outMeta.width, 512);
    assert.equal(outMeta.height, 512);
    assert.equal(outMeta.format, 'png');
  } finally {
    ctx.cleanup();
  }
});
