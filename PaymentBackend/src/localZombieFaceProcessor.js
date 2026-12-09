const fs = require('fs');
const path = require('path');

const sharp = require('sharp');
const Human = require(path.join(
  __dirname,
  '..',
  'node_modules',
  '@vladmandic',
  'human',
  'dist',
  'human.node-wasm.js'
)).default;
const tf = require('@tensorflow/tfjs-core');

// Exact sRGB match for ProceduralZombieAnimator.skinMat = new Color(0.48f, 0.58f, 0.40f)
const ZOMBIE_SKIN_RGB = [122, 148, 102];
const MAX_DETECT_SIDE = 1024;
const OUTPUT_SIZE = 512;
const MIN_FACE_RATIO = 0.08;
const MIN_FACE_PIXEL_SIZE = 40;
const MIN_BLUR_VARIANCE = 16;

let routerRegistered = false;
let humanInitPromise = null;

function ensureLocalModelLoadRouter(modelsDir) {
  if (routerRegistered) return;
  tf.io.registerLoadRouter((url) => {
    if (typeof url !== 'string' || !url.startsWith('localmodel://')) {
      return null;
    }
    return {
      load: async () => {
        const rel = url.slice('localmodel://'.length);
        const jsonPath = path.join(modelsDir, rel);
        const modelJson = JSON.parse(fs.readFileSync(jsonPath, 'utf8'));
        const modelDir = path.dirname(jsonPath);
        const weightSpecs = [];
        const weightBuffers = [];
        for (const group of modelJson.weightsManifest || []) {
          for (const spec of group.weights || []) {
            weightSpecs.push(spec);
          }
          for (const weightPath of group.paths || []) {
            weightBuffers.push(fs.readFileSync(path.join(modelDir, weightPath)));
          }
        }
        const weightData = Buffer.concat(weightBuffers);
        return {
          modelTopology: modelJson.modelTopology,
          format: modelJson.format,
          generatedBy: modelJson.generatedBy,
          convertedBy: modelJson.convertedBy,
          weightSpecs,
          weightData: weightData.buffer.slice(
            weightData.byteOffset,
            weightData.byteOffset + weightData.byteLength
          ),
        };
      },
    };
  });
  routerRegistered = true;
}

async function createAndInitHuman(backendName) {
  const backendRoot = path.resolve(__dirname, '..');
  const modelsDir = path.join(backendRoot, 'node_modules', '@vladmandic', 'human', 'models');
  const wasmDir =
    path.join(backendRoot, 'node_modules', '@tensorflow', 'tfjs-backend-wasm', 'dist') + path.sep;

  ensureLocalModelLoadRouter(modelsDir);

  const human = new Human({
    backend: backendName,
    wasmPath: wasmDir,
    modelBasePath: 'localmodel://',
    cacheSensitivity: 0,
    debug: false,
    filter: { enabled: false },
    face: {
      enabled: true,
      detector: {
        enabled: true,
        rotation: true,
        maxDetected: 10,
        minConfidence: 0.45,
        iouThreshold: 0.3,
        return: false,
      },
      mesh: { enabled: true },
      iris: { enabled: true },
      attention: { enabled: false },
      description: { enabled: false }, // Zero face recognition / identity embeddings
      emotion: { enabled: false },
      antispoof: { enabled: false },
      liveness: { enabled: false },
    },
    body: { enabled: false },
    hand: { enabled: false },
    object: { enabled: false },
    gesture: { enabled: false },
    segmentation: { enabled: false },
  });

  await human.init();
  await human.load();
  return human;
}

async function getHuman() {
  if (!humanInitPromise) {
    humanInitPromise = (async () => {
      try {
        return await createAndInitHuman('wasm');
      } catch (wasmErr) {
        console.warn('[ZombieFace][Local] WASM init gagal, fallback ke CPU:', wasmErr.message);
        return await createAndInitHuman('cpu');
      }
    })();
  }
  return humanInitPromise;
}

function clamp01(v) {
  const n = Number(v);
  if (!Number.isFinite(n)) return 0;
  return Math.max(0, Math.min(1, n));
}

function clampByte(v) {
  return v < 0 ? 0 : v > 255 ? 255 : Math.round(v);
}

function computeRegionLaplacianVariance(rgbData, imgW, imgH, normBox) {
  const x0 = Math.max(1, Math.floor(normBox.x * imgW));
  const y0 = Math.max(1, Math.floor(normBox.y * imgH));
  const x1 = Math.min(imgW - 2, Math.ceil((normBox.x + normBox.width) * imgW));
  const y1 = Math.min(imgH - 2, Math.ceil((normBox.y + normBox.height) * imgH));

  if (x1 <= x0 + 2 || y1 <= y0 + 2) return 0;

  const step = Math.max(1, Math.floor(Math.max(x1 - x0, y1 - y0) / 140));
  const lumaAt = (px, py) => {
    const i = (py * imgW + px) * 3;
    return 0.299 * rgbData[i] + 0.587 * rgbData[i + 1] + 0.114 * rgbData[i + 2];
  };

  let sum = 0;
  let sumSq = 0;
  let count = 0;

  for (let py = y0; py <= y1; py += step) {
    for (let px = x0; px <= x1; px += step) {
      const lap =
        4 * lumaAt(px, py) -
        lumaAt(px - 1, py) -
        lumaAt(px + 1, py) -
        lumaAt(px, py - 1) -
        lumaAt(px, py + 1);
      sum += lap;
      sumSq += lap * lap;
      count += 1;
    }
  }

  if (count === 0) return 0;
  const mean = sum / count;
  return sumSq / count - mean * mean;
}

async function runHumanDetectionOnRgb(rgbBuffer, width, height) {
  const human = await getHuman();
  const tensor = human.tf.tensor3d(new Uint8Array(rgbBuffer), [height, width, 3], 'int32');
  try {
    return await human.detect(tensor);
  } finally {
    tensor.dispose();
  }
}

async function detectFacesLocal(imageBuffer) {
  // Decode WITHOUT .rotate() so normalized boxes match Unity Texture2D.LoadImage pixel orientation 1:1
  const { data, info } = await sharp(imageBuffer, { failOn: 'error' })
    .resize({
      width: MAX_DETECT_SIDE,
      height: MAX_DETECT_SIDE,
      fit: 'inside',
      withoutEnlargement: true,
    })
    .removeAlpha()
    .raw()
    .toBuffer({ resolveWithObject: true });

  const result = await runHumanDetectionOnRgb(data, info.width, info.height);
  const rawFaces = Array.isArray(result && result.face) ? result.face : [];

  const mapped = rawFaces
    .map((f) => {
      const box = Array.isArray(f.boxRaw) && f.boxRaw.length >= 4
        ? f.boxRaw
        : Array.isArray(f.box) && f.box.length >= 4
        ? [
            f.box[0] / info.width,
            f.box[1] / info.height,
            f.box[2] / info.width,
            f.box[3] / info.height,
          ]
        : [0, 0, 0, 0];

      const x = clamp01(box[0]);
      const y = clamp01(box[1]);
      const width = Math.min(clamp01(box[2]), 1 - x);
      const height = Math.min(clamp01(box[3]), 1 - y);
      const confidence = clamp01(f.faceScore ?? f.boxScore ?? 0);

      const pixW = width * info.width;
      const pixH = height * info.height;
      const isTooSmall =
        width < MIN_FACE_RATIO ||
        height < MIN_FACE_RATIO ||
        pixW < MIN_FACE_PIXEL_SIZE ||
        pixH < MIN_FACE_PIXEL_SIZE;

      const lapVariance = computeRegionLaplacianVariance(data, info.width, info.height, {
        x,
        y,
        width,
        height,
      });
      const isBlurry = lapVariance < MIN_BLUR_VARIANCE;

      const hasMesh = Array.isArray(f.mesh) && f.mesh.length >= 100;
      const isOccluded = confidence < 0.50 && !hasMesh;
      const qualityOk = confidence >= 0.50 && !isTooSmall && !isBlurry && !isOccluded;

      let rejectionReason = '';
      if (isBlurry) rejectionReason = 'blurry';
      else if (isTooSmall) rejectionReason = 'too_small';
      else if (isOccluded) rejectionReason = 'occluded';
      else if (confidence < 0.50) rejectionReason = 'low_confidence';

      return {
        x,
        y,
        width,
        height,
        confidence,
        isBlurry,
        isOccluded,
        isTooSmall,
        qualityOk,
        rejectionReason,
      };
    })
    .filter((f) => f.confidence >= 0.45 && f.width > 0.02 && f.height > 0.02)
    .sort((a, b) => a.x - b.x);

  return mapped;
}

// Deterministic 2D value noise in [0, 1] for organic skin necrosis, cracks & blotches
function hash2D(ix, iy, seed = 1337) {
  let n = Math.imul(ix, 374761393) + Math.imul(iy, 668265263) + Math.imul(seed, 1442695041);
  n = (n ^ (n >>> 13)) >>> 0;
  n = Math.imul(n, 1274126177) >>> 0;
  return ((n ^ (n >>> 16)) >>> 0) / 4294967295;
}

function smoothNoise2D(x, y, seed = 1337) {
  const ix = Math.floor(x);
  const iy = Math.floor(y);
  const fx = x - ix;
  const fy = y - iy;
  const ux = fx * fx * (3 - 2 * fx);
  const uy = fy * fy * (3 - 2 * fy);
  const a = hash2D(ix, iy, seed);
  const b = hash2D(ix + 1, iy, seed);
  const c = hash2D(ix, iy + 1, seed);
  const d = hash2D(ix + 1, iy + 1, seed);
  return a + (b - a) * ux + (c - a) * uy + (a - b - c + d) * ux * uy;
}

function fbmNoise(x, y, seed = 1337) {
  return (
    0.55 * smoothNoise2D(x, y, seed) +
    0.30 * smoothNoise2D(x * 2.13 + 7.1, y * 2.13 + 3.4, seed + 17) +
    0.15 * smoothNoise2D(x * 4.41 + 13.7, y * 4.41 + 9.2, seed + 53)
  );
}

function pointToSegmentDistSq(px, py, ax, ay, bx, by) {
  const dx = bx - ax;
  const dy = by - ay;
  const lenSq = dx * dx + dy * dy;
  if (lenSq <= 1e-6) {
    const ex = px - ax;
    const ey = py - ay;
    return ex * ex + ey * ey;
  }
  const t = Math.max(0, Math.min(1, ((px - ax) * dx + (py - ay) * dy) / lenSq));
  const cx = ax + t * dx;
  const cy = ay + t * dy;
  const ex = px - cx;
  const ey = py - cy;
  return ex * ex + ey * ey;
}

function distanceToPolygonEdge(px, py, poly) {
  let minDistSq = Infinity;
  let inside = false;
  const n = poly.length;
  for (let i = 0, j = n - 1; i < n; j = i++) {
    const xi = poly[i][0];
    const yi = poly[i][1];
    const xj = poly[j][0];
    const yj = poly[j][1];
    const intersect = yi > py !== yj > py && px < ((xj - xi) * (py - yi)) / (yj - yi + 1e-9) + xi;
    if (intersect) inside = !inside;
    const dSq = pointToSegmentDistSq(px, py, xj, yj, xi, yi);
    if (dSq < minDistSq) minDistSq = dSq;
  }
  const dist = Math.sqrt(minDistSq);
  return inside ? dist : -dist;
}

function getAnnotationPoints(annotations, keys) {
  if (!annotations) return [];
  const pts = [];
  for (const key of keys) {
    const arr = annotations[key];
    if (Array.isArray(arr)) {
      for (const p of arr) {
        if (Array.isArray(p) && p.length >= 2 && Number.isFinite(p[0]) && Number.isFinite(p[1])) {
          pts.push([p[0], p[1]]);
        }
      }
    }
  }
  return pts;
}

function computePointsBounds(pts, fallbackCenter, fallbackHalfSize) {
  if (!pts || pts.length < 3) {
    return {
      cx: fallbackCenter[0],
      cy: fallbackCenter[1],
      rx: fallbackHalfSize[0],
      ry: fallbackHalfSize[1],
    };
  }
  let minX = Infinity;
  let minY = Infinity;
  let maxX = -Infinity;
  let maxY = -Infinity;
  for (const [px, py] of pts) {
    if (px < minX) minX = px;
    if (py < minY) minY = py;
    if (px > maxX) maxX = px;
    if (py > maxY) maxY = py;
  }
  return {
    cx: (minX + maxX) * 0.5,
    cy: (minY + maxY) * 0.5,
    rx: Math.max(12, (maxX - minX) * 0.5),
    ry: Math.max(8, (maxY - minY) * 0.5),
  };
}

function buildSilhouettePolygon(face, size) {
  const sil = face && face.annotations && face.annotations.silhouette;
  if (Array.isArray(sil) && sil.length >= 12) {
    // Expand forehead upward slightly so hairline/brow don't clip abruptly
    let minY = Infinity;
    let cx = 0;
    let cy = 0;
    for (const p of sil) {
      cx += p[0];
      cy += p[1];
      if (p[1] < minY) minY = p[1];
    }
    cx /= sil.length;
    cy /= sil.length;
    return sil.map(([px, py]) => {
      const dx = px - cx;
      const dy = py - cy;
      const upperBoost = py < cy ? 1.22 : 1.10;
      return [
        Math.max(10, Math.min(size - 11, cx + dx * 1.15)),
        Math.max(10, Math.min(size - 11, cy + dy * upperBoost)),
      ];
    });
  }

  // Anatomical fallback oval centered in 512x512 crop if landmarks weren't detected
  const poly = [];
  const steps = 32;
  const cx = size * 0.5;
  const cy = size * 0.5;
  const rx = size * 0.42;
  const ry = size * 0.46;
  for (let i = 0; i < steps; i++) {
    const a = (i / steps) * Math.PI * 2;
    poly.push([cx + Math.cos(a) * rx, cy + Math.sin(a) * ry]);
  }
  return poly;
}

function paintScratch(buf, size, points, widthPx, eyeZones) {
  const halfW = widthPx * 0.5;
  let minX = size - 1;
  let minY = size - 1;
  let maxX = 0;
  let maxY = 0;
  for (const [px, py] of points) {
    if (px < minX) minX = px;
    if (py < minY) minY = py;
    if (px > maxX) maxX = px;
    if (py > maxY) maxY = py;
  }
  const pad = Math.ceil(widthPx * 3 + 4);
  const xStart = Math.max(10, Math.floor(minX - pad));
  const yStart = Math.max(10, Math.floor(minY - pad));
  const xEnd = Math.min(size - 11, Math.ceil(maxX + pad));
  const yEnd = Math.min(size - 11, Math.ceil(maxY + pad));

  for (let y = yStart; y <= yEnd; y++) {
    for (let x = xStart; x <= xEnd; x++) {
      // Never paint scars directly on top of eye pupils/iris
      let insideEye = false;
      for (const ez of eyeZones) {
        const ex = (x - ez.cx) / (ez.rx * 1.15);
        const ey = (y - ez.cy) / (ez.ry * 1.35);
        if (ex * ex + ey * ey < 1.0) {
          insideEye = true;
          break;
        }
      }
      if (insideEye) continue;

      let bestDistSq = Infinity;
      let totalLen = 0;
      let bestPosFrac = 0.5;

      for (let i = 0; i < points.length - 1; i++) {
        const [ax, ay] = points[i];
        const [bx, by] = points[i + 1];
        const segLen = Math.hypot(bx - ax, by - ay);
        const dSq = pointToSegmentDistSq(x, y, ax, ay, bx, by);
        if (dSq < bestDistSq) {
          bestDistSq = dSq;
          const proj =
            segLen > 1e-4
              ? Math.max(0, Math.min(1, ((x - ax) * (bx - ax) + (y - ay) * (by - ay)) / (segLen * segLen)))
              : 0.5;
          bestPosFrac = totalLen + proj * segLen;
        }
        totalLen += segLen;
      }

      if (totalLen <= 1e-3) continue;
      const frac = bestPosFrac / totalLen;
      const taper = Math.sin(Math.PI * Math.max(0, Math.min(1, frac)));
      const localHalfW = Math.max(0.6, halfW * (0.35 + 0.85 * taper));
      const d = Math.sqrt(bestDistSq);
      const jitter = (smoothNoise2D(x * 0.25, y * 0.25, 901) - 0.5) * 0.85;
      const dj = d + jitter;

      if (dj > localHalfW * 3.1) continue;

      const idx = (y * size + x) * 4;
      const origR = buf[idx];
      const origG = buf[idx + 1];
      const origB = buf[idx + 2];

      if (dj <= localHalfW * 0.72) {
        // Dark laceration core + dried dark blood
        const t = 1 - dj / Math.max(0.5, localHalfW * 0.72);
        const mix = 0.62 + 0.25 * t;
        buf[idx] = clampByte(origR * (1 - mix) + 52 * mix);
        buf[idx + 1] = clampByte(origG * (1 - mix) + 12 * mix);
        buf[idx + 2] = clampByte(origB * (1 - mix) + 14 * mix);
      } else if (dj <= localHalfW * 1.55) {
        // Dried blood rim
        const u = (dj - localHalfW * 0.72) / Math.max(0.5, localHalfW * 0.83);
        const mix = (1 - u) * 0.55;
        buf[idx] = clampByte(origR * (1 - mix) + 108 * mix);
        buf[idx + 1] = clampByte(origG * (1 - mix) + 22 * mix);
        buf[idx + 2] = clampByte(origB * (1 - mix) + 20 * mix);
      } else {
        // Soft necrotic bruise halo around wound
        const u = (dj - localHalfW * 1.55) / Math.max(0.5, localHalfW * 1.55);
        const mix = (1 - u) * 0.24;
        buf[idx] = clampByte(origR * (1 - mix) + 58 * mix);
        buf[idx + 1] = clampByte(origG * (1 - mix) + 46 * mix);
        buf[idx + 2] = clampByte(origB * (1 - mix) + 52 * mix);
      }
    }
  }
}

async function transformToZombieFaceLocal(croppedBuffer) {
  const { data: rgbaRaw } = await sharp(croppedBuffer, { failOn: 'error' })
    .resize(OUTPUT_SIZE, OUTPUT_SIZE, { fit: 'cover' })
    .ensureAlpha()
    .raw()
    .toBuffer({ resolveWithObject: true });

  // Run local landmark detection on the exact 512x512 crop for pixel-accurate eye/lip/silhouette alignment
  const rgbForDetect = Buffer.allocUnsafe(OUTPUT_SIZE * OUTPUT_SIZE * 3);
  for (let i = 0, j = 0; i < rgbaRaw.length; i += 4, j += 3) {
    rgbForDetect[j] = rgbaRaw[i];
    rgbForDetect[j + 1] = rgbaRaw[i + 1];
    rgbForDetect[j + 2] = rgbaRaw[i + 2];
  }

  let face = null;
  try {
    const res = await runHumanDetectionOnRgb(rgbForDetect, OUTPUT_SIZE, OUTPUT_SIZE);
    if (res && Array.isArray(res.face) && res.face.length > 0) {
      face = res.face.reduce((best, cur) =>
        (cur.faceScore || cur.boxScore || 0) > (best.faceScore || best.boxScore || 0) ? cur : best
      );
    }
  } catch (err) {
    console.warn('[ZombieFace][Local] Deteksi landmark pada crop gagal, memakai proporsi anatomi:', err.message);
  }

  const ann = face && face.annotations ? face.annotations : null;
  const silhouette = buildSilhouettePolygon(face, OUTPUT_SIZE);

  const leftEyePts = getAnnotationPoints(ann, ['leftEyeUpper0', 'leftEyeLower0', 'leftEyeUpper1', 'leftEyeLower1']);
  const rightEyePts = getAnnotationPoints(ann, ['rightEyeUpper0', 'rightEyeLower0', 'rightEyeUpper1', 'rightEyeLower1']);
  const lipPts = getAnnotationPoints(ann, ['lipsUpperOuter', 'lipsLowerOuter', 'lipsUpperInner', 'lipsLowerInner']);
  const leftCheekPts = getAnnotationPoints(ann, ['leftCheek']);
  const rightCheekPts = getAnnotationPoints(ann, ['rightCheek']);

  const leftEye = computePointsBounds(leftEyePts, [OUTPUT_SIZE * 0.36, OUTPUT_SIZE * 0.41], [30, 14]);
  const rightEye = computePointsBounds(rightEyePts, [OUTPUT_SIZE * 0.64, OUTPUT_SIZE * 0.41], [30, 14]);
  const mouth = computePointsBounds(lipPts, [OUTPUT_SIZE * 0.50, OUTPUT_SIZE * 0.72], [54, 20]);
  const leftCheek = computePointsBounds(leftCheekPts, [OUTPUT_SIZE * 0.28, OUTPUT_SIZE * 0.58], [32, 26]);
  const rightCheek = computePointsBounds(rightCheekPts, [OUTPUT_SIZE * 0.72, OUTPUT_SIZE * 0.58], [32, 26]);

  // Compute grayscale luminance array for local micro-contrast & crack texture
  const totalPixels = OUTPUT_SIZE * OUTPUT_SIZE;
  const luma = new Float32Array(totalPixels);
  for (let p = 0; p < totalPixels; p++) {
    const i = p * 4;
    luma[p] = 0.299 * rgbaRaw[i] + 0.587 * rgbaRaw[i + 1] + 0.114 * rgbaRaw[i + 2];
  }

  const out = new Uint8ClampedArray(totalPixels * 4);

  for (let y = 0; y < OUTPUT_SIZE; y++) {
    for (let x = 0; x < OUTPUT_SIZE; x++) {
      const p = y * OUTPUT_SIZE + x;
      const idx = p * 4;

      const sr = rgbaRaw[idx];
      const sg = rgbaRaw[idx + 1];
      const sb = rgbaRaw[idx + 2];

      // Local unsharp contrast (3x3 Laplacian boost) so facial lines, pores, and brows read sharply
      let localAvg = luma[p];
      if (x > 0 && x < OUTPUT_SIZE - 1 && y > 0 && y < OUTPUT_SIZE - 1) {
        localAvg =
          (luma[p - 1] + luma[p + 1] + luma[p - OUTPUT_SIZE] + luma[p + OUTPUT_SIZE]) * 0.25;
      }
      const detail = (luma[p] - localAvg) * 0.65;
      const lum = Math.max(0, Math.min(255, luma[p] + detail));

      // Keep ~24% of source hue for recognizable eye/hair/shadow nuance, grade skin pale necrotic olive-gray
      const paleFactor = 0.76;
      const dr = sr + (lum - sr) * paleFactor;
      const dg = sg + (lum - sg) * paleFactor;
      const db = sb + (lum - sb) * paleFactor;

      const lumNorm = lum / 255;
      // Domain-warped procedural skin decay (mottled necrotic blotches + localized dry cracks on outer cheeks/forehead)
      const warpX = (fbmNoise(x * 0.025, y * 0.025, 311) - 0.5) * 16;
      const warpY = (fbmNoise(x * 0.025, y * 0.025, 617) - 0.5) * 16;
      const blotch = fbmNoise((x + warpX) * 0.028, (y + warpY) * 0.028, 404);
      const decayNoise = fbmNoise(x * 0.14, y * 0.14, 709);
      const crackMaskNoise = fbmNoise(x * 0.018, y * 0.018, 823);
      const distFromCenter = Math.hypot(x - OUTPUT_SIZE * 0.5, y - OUTPUT_SIZE * 0.48) / (OUTPUT_SIZE * 0.45);
      const outerDecayZone = Math.max(0, Math.min(1, (distFromCenter - 0.42) * 1.8));
      const crackSignal = Math.abs(fbmNoise((x + warpX * 0.5) * 0.065, (y + warpY * 0.5) * 0.065, 991) - 0.5);
      const crackLine =
        outerDecayZone > 0.1 && crackMaskNoise > 0.54 && crackSignal < 0.015
          ? ((0.015 - crackSignal) / 0.015) * outerDecayZone
          : 0;

      // Pale necrotic olive-gray tone tied to Zombie head skinMat [122, 148, 102]
      let zr = dr * 0.45 + (ZOMBIE_SKIN_RGB[0] * (0.64 + 0.56 * lumNorm)) * 0.55;
      let zg = dg * 0.45 + (ZOMBIE_SKIN_RGB[1] * (0.64 + 0.56 * lumNorm)) * 0.55;
      let zb = db * 0.42 + (ZOMBIE_SKIN_RGB[2] * (0.60 + 0.52 * lumNorm)) * 0.58;

      // Apply necrotic green-brown mottling & subtle outer skin cracks
      if (blotch > 0.55) {
        const bMix = Math.min(0.36, (blotch - 0.55) * 0.9);
        zr = zr * (1 - bMix) + 68 * bMix;
        zg = zg * (1 - bMix) + 82 * bMix;
        zb = zb * (1 - bMix) + 52 * bMix;
      } else if (blotch < 0.37) {
        const pMix = Math.min(0.26, (0.37 - blotch) * 0.72);
        zr = zr * (1 - pMix) + 158 * pMix;
        zg = zg * (1 - pMix) + 166 * pMix;
        zb = zb * (1 - pMix) + 136 * pMix;
      }

      if (crackLine > 0) {
        const cMix = crackLine * 0.30;
        zr = zr * (1 - cMix) + 42 * cMix;
        zg = zg * (1 - cMix) + 46 * cMix;
        zb = zb * (1 - cMix) + 34 * cMix;
      }

      // Micro-grain pore decay
      const grain = (decayNoise - 0.5) * 16;
      zr += grain;
      zg += grain;
      zb += grain * 0.8;

      // Dark sunken eye sockets & bruised under-eye rings
      for (const eye of [leftEye, rightEye]) {
        const ex = (x - eye.cx) / (eye.rx * 1.65);
        const ey = (y - (eye.cy + eye.ry * 0.25)) / (eye.ry * 2.45);
        const r2 = ex * ex + ey * ey;
        if (r2 < 1.0) {
          const socketStrength = Math.pow(1 - r2, 1.55) * 0.62;
          zr = zr * (1 - socketStrength) + 28 * socketStrength;
          zg = zg * (1 - socketStrength) + 20 * socketStrength;
          zb = zb * (1 - socketStrength) + 28 * socketStrength;
        }
        // Subtle bloodshot tint in outer sclera corners without erasing pupil/iris
        const sx = (x - eye.cx) / (eye.rx * 0.92);
        const sy = (y - eye.cy) / (eye.ry * 0.85);
        const sr2 = sx * sx + sy * sy;
        if (sr2 < 1.0 && lum > 135) {
          const bloodCorner = Math.min(0.45, Math.abs(sx) * 0.45);
          zr = zr * (1 - bloodCorner) + 168 * bloodCorner;
          zg = zg * (1 - bloodCorner) + 132 * bloodCorner;
          zb = zb * (1 - bloodCorner) + 114 * bloodCorner;
        }
      }

      // Gaunt hollow cheekbones
      for (const cheek of [leftCheek, rightCheek]) {
        const cxn = (x - cheek.cx) / (cheek.rx * 1.45);
        const cyn = (y - (cheek.cy + 14)) / (cheek.ry * 1.35);
        const cr2 = cxn * cxn + cyn * cyn;
        if (cr2 < 1.0) {
          const hollow = Math.pow(1 - cr2, 1.8) * 0.26;
          zr *= 1 - hollow;
          zg *= 1 - hollow * 0.88;
          zb *= 1 - hollow * 0.92;
        }
      }

      // Dark decayed lips + subtle dried blood stain at mouth corner
      const mx = (x - mouth.cx) / (mouth.rx * 1.15);
      const my = (y - mouth.cy) / (mouth.ry * 1.25);
      const mr2 = mx * mx + my * my;
      if (mr2 < 1.0) {
        const lipMix = Math.pow(1 - mr2, 1.4) * 0.46;
        zr = zr * (1 - lipMix) + 64 * lipMix;
        zg = zg * (1 - lipMix) + 24 * lipMix;
        zb = zb * (1 - lipMix) + 26 * lipMix;
      }

      // Subtle blood trickle below right corner of mouth
      const dripX = mouth.cx + mouth.rx * 0.82;
      const dripTopY = mouth.cy + mouth.ry * 0.3;
      const dripHeight = OUTPUT_SIZE * 0.085;
      if (y >= dripTopY && y <= dripTopY + dripHeight) {
        const wave = Math.sin((y - dripTopY) * 0.16) * 2.2;
        const dx = Math.abs(x - (dripX + wave));
        const taperW = 3.2 * (1 - (y - dripTopY) / dripHeight) + 0.8;
        if (dx < taperW) {
          const dMix = (1 - dx / taperW) * 0.68;
          zr = zr * (1 - dMix) + 88 * dMix;
          zg = zg * (1 - dMix) + 14 * dMix;
          zb = zb * (1 - dMix) + 14 * dMix;
        }
      }

      // Temporarily store pre-mask zombie pixel
      out[idx] = clampByte(zr);
      out[idx + 1] = clampByte(zg);
      out[idx + 2] = clampByte(zb);
      out[idx + 3] = 255;
    }
  }

  // Paint jagged organic forehead & cheek lacerations / scars BEFORE silhouette blend so edges fade cleanly
  const eyeZones = [leftEye, rightEye];
  const rightCheekScar = [
    [rightCheek.cx - 24, rightCheek.cy - 20],
    [rightCheek.cx - 10, rightCheek.cy - 9],
    [rightCheek.cx + 2, rightCheek.cy - 1],
    [rightCheek.cx + 15, rightCheek.cy + 14],
    [rightCheek.cx + 28, rightCheek.cy + 27],
    [rightCheek.cx + 37, rightCheek.cy + 39],
  ];
  const foreheadCenterY = Math.max(82, Math.min(leftEye.cy, rightEye.cy) - OUTPUT_SIZE * 0.19);
  const foreheadScar = [
    [OUTPUT_SIZE * 0.35, foreheadCenterY - 18],
    [OUTPUT_SIZE * 0.39, foreheadCenterY - 8],
    [OUTPUT_SIZE * 0.43, foreheadCenterY - 2],
    [OUTPUT_SIZE * 0.48, foreheadCenterY + 5],
  ];
  const leftTempleScar = [
    [leftCheek.cx - 18, leftCheek.cy + 6],
    [leftCheek.cx - 5, leftCheek.cy + 15],
    [leftCheek.cx + 7, leftCheek.cy + 21],
    [leftCheek.cx + 20, leftCheek.cy + 33],
  ];

  paintScratch(out, OUTPUT_SIZE, rightCheekScar, 3.8, eyeZones);
  paintScratch(out, OUTPUT_SIZE, foreheadScar, 3.0, eyeZones);
  paintScratch(out, OUTPUT_SIZE, leftTempleScar, 2.5, eyeZones);

  // Seamless blend: blend processed face into exact Zombie head skin color (#7A9466)
  // using landmark silhouette polygon + organic noise feathering and guaranteed clean 8px border
  for (let y = 0; y < OUTPUT_SIZE; y++) {
    for (let x = 0; x < OUTPUT_SIZE; x++) {
      const idx = (y * OUTPUT_SIZE + x) * 4;
      const borderDist = Math.min(x, y, OUTPUT_SIZE - 1 - x, OUTPUT_SIZE - 1 - y);
      const borderFade = Math.max(0, Math.min(1, (borderDist - 8) / 22));

      const polyDist = distanceToPolygonEdge(x, y, silhouette);
      const edgeWobble = (smoothNoise2D(x * 0.045, y * 0.045, 515) - 0.5) * 18;
      const feathered = Math.max(0, Math.min(1, (polyDist + edgeWobble + 24) / 52));
      const mask = borderFade * (feathered * feathered * (3 - 2 * feathered));

      // Subtle necrotic skin mottling right around the head skin fade, stopping strictly at borderDist <= 8
      const surroundGrain =
        borderDist > 8 ? (smoothNoise2D(x * 0.09, y * 0.09, 222) - 0.5) * 8 * borderFade : 0;
      const baseR = ZOMBIE_SKIN_RGB[0] + surroundGrain;
      const baseG = ZOMBIE_SKIN_RGB[1] + surroundGrain;
      const baseB = ZOMBIE_SKIN_RGB[2] + surroundGrain * 0.8;

      out[idx] = clampByte(baseR * (1 - mask) + out[idx] * mask);
      out[idx + 1] = clampByte(baseG * (1 - mask) + out[idx + 1] * mask);
      out[idx + 2] = clampByte(baseB * (1 - mask) + out[idx + 2] * mask);
      out[idx + 3] = 255;
    }
  }

  const pngBuffer = await sharp(Buffer.from(out.buffer, out.byteOffset, out.byteLength), {
    raw: {
      width: OUTPUT_SIZE,
      height: OUTPUT_SIZE,
      channels: 4,
    },
  })
    .png({ compressionLevel: 6 })
    .toBuffer();

  return {
    pngBuffer,
    mimeType: 'image/png',
    landmarksDetected: Boolean(ann),
  };
}

module.exports = {
  ZOMBIE_SKIN_RGB,
  detectFacesLocal,
  transformToZombieFaceLocal,
};
