const crypto = require('crypto');

function generateOrderId(productId) {
  const prefix =
    productId === 'wood_revive'
      ? 'REVIVE'
      : productId === 'wood_durability'
        ? 'WOOD'
        : 'PAY';
  const ts = Date.now().toString(36).toUpperCase();
  const rand = crypto.randomBytes(4).toString('hex').toUpperCase();
  return `ITK-${prefix}-${ts}-${rand}`;
}

function computeSignature(orderId, statusCode, grossAmount, serverKey) {
  const raw = `${String(orderId)}${String(statusCode)}${String(grossAmount)}${String(serverKey)}`;
  return crypto.createHash('sha512').update(raw).digest('hex');
}

function verifySignature(notification, serverKey) {
  if (!notification || typeof notification !== 'object' || !serverKey) {
    return false;
  }

  const orderId = notification.order_id;
  const statusCode = notification.status_code;
  const grossAmount = notification.gross_amount;
  const incomingSignature = notification.signature_key;

  if (
    orderId === undefined ||
    statusCode === undefined ||
    grossAmount === undefined ||
    typeof incomingSignature !== 'string'
  ) {
    return false;
  }

  const expected = computeSignature(orderId, statusCode, grossAmount, serverKey);
  const actualBuf = Buffer.from(incomingSignature.trim().toLowerCase(), 'utf8');
  const expectedBuf = Buffer.from(expected.toLowerCase(), 'utf8');

  if (actualBuf.length !== expectedBuf.length || actualBuf.length === 0) {
    return false;
  }

  return crypto.timingSafeEqual(actualBuf, expectedBuf);
}

function evaluateTransactionStatus(transactionStatus, fraudStatus) {
  const status = String(transactionStatus || '').trim().toLowerCase();
  const fraud = String(fraudStatus || '').trim().toLowerCase();

  switch (status) {
    case 'settlement':
      return {
        paymentState: 'paid',
        canClaim: true,
        message: 'Pembayaran berhasil diselesaikan (settlement).',
      };
    case 'capture':
      if (!fraud || fraud === 'accept') {
        return {
          paymentState: 'paid',
          canClaim: true,
          message: 'Pembayaran kartu berhasil diterima (capture/accept).',
        };
      }
      if (fraud === 'challenge') {
        return {
          paymentState: 'pending',
          canClaim: false,
          message: 'Pembayaran berstatus challenge dan masih menunggu verifikasi.',
        };
      }
      return {
        paymentState: 'failed',
        canClaim: false,
        message: `Pembayaran ditolak sistem anti-fraud (capture/${fraud}).`,
      };
    case 'pending':
      return {
        paymentState: 'pending',
        canClaim: false,
        message: 'Menunggu penyelesaian pembayaran di Midtrans.',
      };
    case 'expire':
      return {
        paymentState: 'expired',
        canClaim: false,
        message: 'Waktu pembayaran telah kedaluwarsa (expire).',
      };
    case 'cancel':
      return {
        paymentState: 'cancelled',
        canClaim: false,
        message: 'Transaksi dibatalkan (cancel).',
      };
    case 'deny':
      return {
        paymentState: 'failed',
        canClaim: false,
        message: 'Pembayaran ditolak oleh penyedia pembayaran (deny).',
      };
    case 'authorize':
      return {
        paymentState: 'pending',
        canClaim: false,
        message: 'Pembayaran terotorisasi dan menunggu penyelesaian (authorize).',
      };
    case 'refund':
    case 'partial_refund':
      return {
        paymentState: 'failed',
        canClaim: false,
        message: `Transaksi telah di-refund (${status}).`,
      };
    default:
      return {
        paymentState: 'unknown',
        canClaim: false,
        message: `Status transaksi Midtrans belum dikenali: ${status || 'kosong'}.`,
      };
  }
}

function buildBasicAuthHeader(serverKey) {
  const token = Buffer.from(`${serverKey}:`).toString('base64');
  return `Basic ${token}`;
}

async function createSnapTransaction({ orderId, product, customerDetails, config, fetchImpl }) {
  const fetchFn = fetchImpl || global.fetch;
  if (typeof fetchFn !== 'function') {
    throw new Error('Global fetch tidak tersedia di runtime Node.js ini.');
  }

  const payload = {
    transaction_details: {
      order_id: orderId,
      gross_amount: product.priceIdr,
    },
    item_details: [
      {
        id: product.id,
        price: product.priceIdr,
        quantity: 1,
        name: product.name.slice(0, 50),
      },
    ],
    credit_card: {
      secure: true,
    },
  };

  if (customerDetails && typeof customerDetails === 'object') {
    payload.customer_details = {
      first_name: String(customerDetails.first_name || 'Survivor').slice(0, 50),
      email: String(customerDetails.email || 'survivor@itkapocalypse.local').slice(0, 80),
    };
  }

  let response;
  try {
    response = await fetchFn(config.snapTransactionsUrl, {
      method: 'POST',
      headers: {
        Accept: 'application/json',
        'Content-Type': 'application/json',
        Authorization: buildBasicAuthHeader(config.serverKey),
      },
      body: JSON.stringify(payload),
    });
  } catch (netErr) {
    const causeMsg = netErr && netErr.cause && netErr.cause.message ? ` (${netErr.cause.message})` : '';
    const err = new Error(`Gagal terhubung ke Midtrans Sandbox (${config.snapTransactionsUrl}): ${netErr.message}${causeMsg}`);
    err.statusCode = 502;
    throw err;
  }

  const data = await response.json().catch(() => ({}));
  if (!response.ok) {
    const errorDetail =
      Array.isArray(data.error_messages) && data.error_messages.length > 0
        ? data.error_messages.join('; ')
        : data.status_message || `HTTP ${response.status}`;
    const err = new Error(`Midtrans Snap error: ${errorDetail}`);
    err.statusCode = response.status;
    err.midtransResponse = data;
    throw err;
  }

  return {
    token: data.token || '',
    redirectUrl: data.redirect_url || '',
    raw: data,
  };
}

async function fetchMidtransStatus({ orderId, config, fetchImpl }) {
  const fetchFn = fetchImpl || global.fetch;
  if (typeof fetchFn !== 'function') {
    throw new Error('Global fetch tidak tersedia di runtime Node.js ini.');
  }

  const url = `${config.coreApiBaseUrl}/${encodeURIComponent(orderId)}/status`;
  const response = await fetchFn(url, {
    method: 'GET',
    headers: {
      Accept: 'application/json',
      Authorization: buildBasicAuthHeader(config.serverKey),
    },
  });

  const data = await response.json().catch(() => ({}));
  if (response.status === 404 || String(data.status_code) === '404') {
    return {
      foundOnMidtrans: false,
      raw: data,
    };
  }

  if (!response.ok) {
    const err = new Error(
      `Midtrans Status API error: ${data.status_message || `HTTP ${response.status}`}`
    );
    err.statusCode = response.status;
    err.midtransResponse = data;
    throw err;
  }

  return {
    foundOnMidtrans: true,
    raw: data,
  };
}

module.exports = {
  generateOrderId,
  computeSignature,
  verifySignature,
  evaluateTransactionStatus,
  createSnapTransaction,
  fetchMidtransStatus,
};
