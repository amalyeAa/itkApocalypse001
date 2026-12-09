const {
  detectFacesLocal,
  transformToZombieFaceLocal,
} = require('./localZombieFaceProcessor');

const ALLOWED_MIME_TYPES = new Set(['image/png', 'image/jpeg', 'image/jpg', 'image/webp']);
const MAX_IMAGE_BYTES = 6 * 1024 * 1024; // 6 MB
const MIN_FACE_RATIO = 0.08;
const MIN_FACE_CONFIDENCE = 0.50;

function normalizeMimeType(mimeType) {
  const lower = String(mimeType || '').trim().toLowerCase();
  if (lower === 'image/jpg') return 'image/jpeg';
  return lower;
}

function hasValidImageSignature(buffer) {
  if (!Buffer.isBuffer(buffer) || buffer.length < 12) return false;
  // PNG: 89 50 4E 47
  if (buffer[0] === 0x89 && buffer[1] === 0x50 && buffer[2] === 0x4e && buffer[3] === 0x47) {
    return true;
  }
  // JPEG: FF D8 FF
  if (buffer[0] === 0xff && buffer[1] === 0xd8 && buffer[2] === 0xff) {
    return true;
  }
  // WEBP: RIFF....WEBP
  if (
    buffer.toString('ascii', 0, 4) === 'RIFF' &&
    buffer.toString('ascii', 8, 12) === 'WEBP'
  ) {
    return true;
  }
  return false;
}

function validateImagePayload(imageBase64, mimeType) {
  const normalizedMime = normalizeMimeType(mimeType);
  if (!ALLOWED_MIME_TYPES.has(normalizedMime)) {
    return {
      ok: false,
      statusCode: 400,
      error: 'Format gambar tidak didukung. Gunakan file PNG, JPG, atau WEBP.',
    };
  }

  if (typeof imageBase64 !== 'string' || !imageBase64.trim()) {
    return {
      ok: false,
      statusCode: 400,
      error: 'Data gambar kosong. Silakan pilih file foto terlebih dahulu.',
    };
  }

  const cleaned = imageBase64.replace(/^data:image\/[a-zA-Z0-9.+-]+;base64,/, '').trim();
  const decoded = Buffer.from(cleaned, 'base64');

  if (!decoded || decoded.length < 12) {
    return {
      ok: false,
      statusCode: 400,
      error: 'File gambar rusak atau tidak dapat dibaca.',
    };
  }

  if (decoded.length > MAX_IMAGE_BYTES) {
    return {
      ok: false,
      statusCode: 413,
      error: 'Ukuran gambar terlalu besar (maksimal 6 MB).',
    };
  }

  if (!hasValidImageSignature(decoded)) {
    return {
      ok: false,
      statusCode: 400,
      error: 'File yang diunggah bukan gambar valid (PNG/JPG/WEBP).',
    };
  }

  return {
    ok: true,
    cleanBase64: cleaned,
    buffer: decoded,
    mimeType: normalizedMime,
  };
}

function clamp01(val) {
  const n = Number(val);
  if (!Number.isFinite(n)) return 0;
  return Math.max(0, Math.min(1, n));
}

function sanitizeFaceEntry(raw, index) {
  const x = clamp01(raw && raw.x);
  const y = clamp01(raw && raw.y);
  const width = clamp01(raw && raw.width);
  const height = clamp01(raw && raw.height);
  const confidence = clamp01(raw && raw.confidence !== undefined ? raw.confidence : 0.8);
  const isBlurry = Boolean(raw && raw.isBlurry);
  const isOccluded = Boolean(raw && raw.isOccluded);
  const isTooSmall = Boolean(raw && raw.isTooSmall) || width < MIN_FACE_RATIO || height < MIN_FACE_RATIO;
  const qualityOk =
    Boolean(raw && raw.qualityOk !== false) &&
    !isBlurry &&
    !isOccluded &&
    !isTooSmall &&
    confidence >= MIN_FACE_CONFIDENCE &&
    width >= MIN_FACE_RATIO &&
    height >= MIN_FACE_RATIO;

  return {
    id: index + 1,
    x,
    y,
    width: Math.min(width, 1 - x),
    height: Math.min(height, 1 - y),
    confidence,
    isBlurry,
    isOccluded,
    isTooSmall,
    qualityOk,
    rejectionReason: typeof (raw && raw.rejectionReason) === 'string' ? raw.rejectionReason.trim() : '',
  };
}

async function detectFaces({ imageBase64, mimeType, detectorImpl }) {
  const check = validateImagePayload(imageBase64, mimeType);
  if (!check.ok) {
    return {
      ok: false,
      statusCode: check.statusCode,
      code: 'INVALID_IMAGE',
      error: check.error,
    };
  }

  const runDetector = detectorImpl || detectFacesLocal;
  let rawFaces;
  try {
    rawFaces = await runDetector(check.buffer);
  } catch (err) {
    console.error('[ZombieFace][DetectError]', err ? err.message : err);
    return {
      ok: false,
      statusCode: 500,
      code: 'LOCAL_DETECT_FAILED',
      error: `Gagal menjalankan Face Detection lokal: ${err ? err.message : 'kesalahan internal'}`,
    };
  }

  if (!Array.isArray(rawFaces) || rawFaces.length === 0) {
    return {
      ok: true,
      statusCode: 200,
      valid: false,
      code: 'NO_FACE',
      requiresSelection: false,
      faces: [],
      message: 'Wajah tidak terdeteksi. Silakan unggah foto wajah yang jelas.',
    };
  }

  const sanitizedFaces = rawFaces.map((f, idx) => sanitizeFaceEntry(f, idx));
  const validFaces = sanitizedFaces.filter((f) => f.qualityOk);

  if (validFaces.length === 0) {
    const first = sanitizedFaces[0];
    let reason = 'Wajah terlalu kecil, buram, atau tertutup. Silakan unggah foto wajah lain yang lebih jelas.';
    if (first.isBlurry) {
      reason = 'Wajah terlihat buram. Silakan unggah foto wajah yang tajam dan jelas.';
    } else if (first.isOccluded) {
      reason = 'Wajah tertutup sebagian (masker/tangan/objek). Silakan unggah foto wajah yang terlihat utuh.';
    } else if (first.isTooSmall) {
      reason = 'Ukuran wajah terlalu kecil pada foto. Silakan unggah foto wajah yang lebih dekat dan jelas.';
    }

    return {
      ok: true,
      statusCode: 200,
      valid: false,
      code: 'LOW_QUALITY_FACE',
      requiresSelection: false,
      faces: [],
      message: reason,
    };
  }

  const reindexed = validFaces.map((f, idx) => ({ ...f, id: idx + 1 }));
  if (reindexed.length > 1) {
    return {
      ok: true,
      statusCode: 200,
      valid: true,
      code: 'MULTIPLE_FACES',
      requiresSelection: true,
      faces: reindexed,
      selectedFace: reindexed[0],
      message: `Terdeteksi ${reindexed.length} wajah. Silakan pilih satu wajah yang ingin digunakan.`,
    };
  }

  return {
    ok: true,
    statusCode: 200,
    valid: true,
    code: 'SINGLE_FACE',
    requiresSelection: false,
    faces: reindexed,
    selectedFace: reindexed[0],
    message: 'Wajah berhasil terdeteksi. Klik "Proses Zombie Face" untuk membuat wajah zombie.',
  };
}

async function generateZombieFace({ croppedFaceBase64, mimeType, processorImpl }) {
  const check = validateImagePayload(croppedFaceBase64, mimeType);
  if (!check.ok) {
    return {
      ok: false,
      statusCode: check.statusCode,
      code: 'INVALID_IMAGE',
      error: check.error,
    };
  }

  const runProcessor = processorImpl || transformToZombieFaceLocal;
  let processed;
  try {
    processed = await runProcessor(check.buffer);
  } catch (err) {
    console.error('[ZombieFace][ProcessError]', err ? err.message : err);
    return {
      ok: false,
      statusCode: 500,
      code: 'LOCAL_PROCESS_FAILED',
      error: `Gagal memproses wajah zombie secara lokal: ${err ? err.message : 'kesalahan internal'}`,
    };
  }

  if (!processed || !Buffer.isBuffer(processed.pngBuffer) || processed.pngBuffer.length < 32) {
    return {
      ok: false,
      statusCode: 500,
      code: 'NO_IMAGE_GENERATED',
      error: 'Pengolahan wajah zombie tidak menghasilkan gambar yang valid.',
    };
  }

  return {
    ok: true,
    statusCode: 200,
    engine: 'local',
    landmarksDetected: Boolean(processed.landmarksDetected),
    imageBase64: processed.pngBuffer.toString('base64'),
    mimeType: processed.mimeType || 'image/png',
    message: 'Zombie Face berhasil dibuat secara lokal! Klik "Gunakan Hasil" untuk menerapkannya di gameplay.',
  };
}

module.exports = {
  validateImagePayload,
  detectFaces,
  generateZombieFace,
};
