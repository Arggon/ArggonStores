// WebUSB thermal receipt printer for Blazor WASM POS.
// Uses WebUSB API to discover ESC/POS thermal printers and send receipt data.

/** Known ESC/POS thermal printer USB vendor IDs. */
const KNOWN_VENDOR_IDS = [0x0416, 0x0483, 0x04b8, 0x067b, 0x0fe6, 0x1504, 0x1fc9];

/** ESC/POS control bytes. */
const ESC = 0x1B;
const GS = 0x1D;

let cachedDevice = null;

/**
 * ESC/POS code page (#852). Printers boot into PC437, which has no Á/Í/Ó/Ú
 * and garbles UTF-8 multi-byte sequences, so every receipt selects PC858
 * (PC850 + €) with `ESC t 19` right after `ESC @` and all text is encoded to
 * match. n=19 is PC858 in Epson's ESC t table and is what common Epson-
 * compatible clones (Xprinter, 3nStar, Gadnic) use for it as well; PC858
 * covers every Spanish character (á é í ó ú Á É Í Ó Ú ñ Ñ ü Ü ¿ ¡ °).
 */
export const CODE_PAGE_PC858 = 19;

/** PC858 upper half: index i is the character at byte 0x80 + i. */
const PC858_HIGH =
  'ÇüéâäàåçêëèïîìÄÅÉæÆôöòûùÿÖÜø£Ø×ƒáíóúñÑªº¿®¬½¼¡«»░▒▓│┤ÁÂÀ©╣║╗╝¢¥┐└┴┬├─┼ãÃ╚╔╩╦╠═╬¤ðÐÊËÈ€ÍÎÏ┘┌█▄¦Ì▀ÓßÔÒõÕµþÞÚÛÙýÝ¯´\u00AD±‗¾¶§÷¸°¨·¹³²■\u00A0';

const PC858_ENCODE = new Map(Array.from(PC858_HIGH, (ch, i) => [ch, 0x80 + i]));

/** Typographic characters common in pasted product names, mapped to ASCII. */
const ASCII_FALLBACKS = new Map([
  ['\u2018', "'"], ['\u2019', "'"], ['\u201C', '"'], ['\u201D', '"'],
  ['\u2013', '-'], ['\u2014', '-'], ['\u2026', '...'],
]);

/** Map one code point to printable text whose characters are all one byte in PC858. */
function mapChar(ch) {
  const cp = ch.codePointAt(0);
  if (cp < 0x80 || PC858_ENCODE.has(ch)) return ch;
  const mapped = ASCII_FALLBACKS.get(ch);
  if (mapped !== undefined) return mapped;
  // Strip accents (e.g. "ő" -> "o"); the base letter is retried so a
  // decomposition that lands on a PC858 character still prints it.
  const base = ch.normalize('NFD').replace(/[\u0300-\u036f]/g, '');
  if (base && base !== ch) return Array.from(base, mapChar).join('');
  return '?'; // never send raw UTF-8 bytes (mojibake on PC858)
}

const graphemeSegmenter = typeof Intl !== 'undefined' && typeof Intl.Segmenter === 'function'
  ? new Intl.Segmenter(undefined, { granularity: 'grapheme' })
  : null;

/**
 * Split text into user-visible characters. Fallback for engines without
 * Intl.Segmenter: a base code point absorbs following marks, variation
 * selectors, skin-tone modifiers, tags, keycaps and ZWJ-joined code points.
 */
function graphemes(text) {
  if (graphemeSegmenter) return Array.from(graphemeSegmenter.segment(text), (s) => s.segment);
  const out = [];
  let joinNext = false;
  for (const ch of text) {
    const cp = ch.codePointAt(0);
    const extend = /\p{M}/u.test(ch) || (cp >= 0xFE00 && cp <= 0xFE0F)
      || (cp >= 0x1F3FB && cp <= 0x1F3FF) || (cp >= 0xE0020 && cp <= 0xE007F) || cp === 0x200D;
    if (out.length && (extend || joinNext)) out[out.length - 1] += ch;
    else out.push(ch);
    joinNext = cp === 0x200D;
  }
  return out;
}

/**
 * Apply the PC858 fallback mapping and return text in which every UTF-16
 * unit is exactly one printed byte, so `.length` is the printed width.
 * An emoji sequence (skin tone, ZWJ family, flag) becomes a single '?'.
 * @param {string} text
 * @returns {string}
 */
export function toPrintable(text) {
  let out = '';
  for (const g of graphemes(String(text).normalize('NFC'))) {
    if (/^[\x00-\x7F]+$/.test(g)) { out += g; continue; } // ASCII, incl. "\r\n"
    const cps = Array.from(g);
    if (cps.length === 1) { out += mapChar(g); continue; }
    // Base letter plus combining marks NFC could not compose: strip the marks.
    const base = Array.from(g.normalize('NFD').replace(/\p{M}/gu, ''));
    out += base.length === 1 && !/\p{Extended_Pictographic}/u.test(base[0]) ? mapChar(base[0]) : '?';
  }
  return out;
}

/**
 * Encode text for the PC858 code page. ASCII is unchanged, so receipts with
 * no accents produce the same bytes as before.
 * @param {string} text
 * @returns {Uint8Array}
 */
export function encodeCp858(text) {
  return Uint8Array.from(toPrintable(text), (ch) => {
    const cp = ch.charCodeAt(0);
    return cp < 0x80 ? cp : PC858_ENCODE.get(ch);
  });
}

function textEncoder() {
  return { encode: encodeCp858 };
}

function buildInit() {
  return new Uint8Array([ESC, 0x40]);
}

function buildCodePage() {
  return new Uint8Array([ESC, 0x74, CODE_PAGE_PC858]);
}

function buildCenter() {
  return new Uint8Array([ESC, 0x61, 0x01]);
}

function buildLeft() {
  return new Uint8Array([ESC, 0x61, 0x00]);
}

function buildDoubleHeight(on) {
  return new Uint8Array([GS, 0x21, on ? 0x11 : 0x00]);
}

function buildBold(on) {
  return new Uint8Array([ESC, 0x45, on ? 0x01 : 0x00]);
}

function buildText(text) {
  return textEncoder().encode(text + '\n');
}

function buildSeparator(char = '-', count = 48) {
  return textEncoder().encode(char.repeat(count) + '\n');
}

function buildCut() {
  return new Uint8Array([GS, 0x56, 0x00]);
}

function buildCashDrawer() {
  return new Uint8Array([ESC, 0x70, 0x00, 0x30, 0xFF]);
}

function buildBarcode(code) {
  // CODE128 barcode
  const data = textEncoder().encode(code);
  const buf = new Uint8Array(4 + data.length);
  buf[0] = GS;
  buf[1] = 0x6B;
  buf[2] = 0x49; // CODE128
  buf[3] = data.length;
  buf.set(data, 4);
  return buf;
}

// Layout works on toPrintable() text, so lengths are printed bytes (#852).
function formatLine(left, right, width = 48) {
  const r = toPrintable(String(right).trim());
  let l = toPrintable(String(left).trim());
  const dots = width - l.length - r.length;
  if (dots <= 0) {
    l = l.substring(0, Math.max(0, width - r.length - 1));
    return (l + ' ' + r).substring(0, width);
  }
  return l + '.'.repeat(dots) + r;
}

function formatItemLine(name, qty, total, width = 48) {
  name = toPrintable(name);
  qty = toPrintable(qty);
  total = toPrintable(total);
  const left = `${qty} ${name}`;
  const right = `$${total}`;
  if ((left + right).length <= width - 2) {
    return left + ' '.repeat(width - left.length - right.length) + right;
  }
  // Truncate name
  const avail = width - right.length - qty.toString().length - 3;
  const truncated = name.length > avail ? name.substring(0, avail) + '..' : name;
  const line = `${qty} ${truncated}` + ' '.repeat(Math.max(0, width - `${qty} ${truncated}`.length - right.length)) + right;
  return line.substring(0, width);
}

function formatQty(value) {
  const s = String(value);
  return s.includes('.') ? s.replace(/\.?0+$/, '') : s;
}

/**
 * Build the full ESC/POS receipt command buffer.
 * @param {Object} data - Receipt data with sale and store info
 * @returns {Uint8Array} Complete ESC/POS byte buffer
 */
export function buildReceiptCommands(data) {
  const chunks = [];

  chunks.push(buildInit());
  chunks.push(buildCodePage());
  chunks.push(buildCashDrawer());

  // Store header
  chunks.push(buildCenter());
  chunks.push(buildDoubleHeight(true));
  chunks.push(buildText(data.storeName || 'ARGGON STORES'));
  chunks.push(buildDoubleHeight(false));
  chunks.push(buildText(data.storeAddress || ''));
  if (data.storePhone) chunks.push(buildText(`Tel: ${data.storePhone}`));
  (data.fiscalLines || []).forEach((line) => chunks.push(buildText(line)));
  if (data.nonFiscalLegend) chunks.push(buildText(data.nonFiscalLegend));
  chunks.push(buildSeparator('='));

  // Sale info
  chunks.push(buildLeft());
  chunks.push(buildText(`Recibo: ${data.receiptNumber || ''}`));
  chunks.push(buildText(`Fecha: ${data.date || ''}`));
  chunks.push(buildText(`Cajero: ${data.cashierName || ''}`));
  chunks.push(buildSeparator('-'));

  // Items header
  chunks.push(buildBold(true));
  chunks.push(buildText('  Cant  Producto                 Total'));
  chunks.push(buildBold(false));

  // Items
  if (data.items) {
    for (const item of data.items) {
      const desc = item.weight ? `${item.name} ${formatQty(item.weight)}kg` : item.name;
      chunks.push(buildText(formatItemLine(desc, formatQty(item.quantity), item.lineTotal)));
    }
  }

  chunks.push(buildSeparator('-'));
  chunks.push(buildText(formatLine('Subtotal:', `$${data.subTotal || '0.00'}`)));
  chunks.push(buildText(formatLine('Impuesto:', `$${data.taxTotal || '0.00'}`)));
  chunks.push(buildBold(true));
  chunks.push(buildText(formatLine('TOTAL:', `$${data.total || '0.00'}`)));
  chunks.push(buildBold(false));
  chunks.push(buildSeparator('-'));

  // Payment
  chunks.push(buildText(`Metodo: ${data.paymentMethodLabel || data.paymentMethod || ''}`));
  if (!data.paymentMethod || data.paymentMethod.toLowerCase() === 'cash') {
    chunks.push(buildText(formatLine('Efectivo:', `$${data.cashTendered || '0.00'}`)));
    chunks.push(buildText(formatLine('Cambio:', `$${data.changeGiven || '0.00'}`)));
  }

  chunks.push(buildSeparator('='));

  // Barcode
  if (data.receiptNumber) {
    chunks.push(buildBarcode(data.receiptNumber));
    chunks.push(buildText(' '));
  }

  // Footer
  chunks.push(buildCenter());
  chunks.push(buildText(data.footerMessage || '¡Gracias por tu compra!'));

  // Cut
  chunks.push(buildCut());

  // Merge all chunks
  const totalLen = chunks.reduce((sum, c) => sum + c.length, 0);
  const result = new Uint8Array(totalLen);
  let offset = 0;
  for (const chunk of chunks) {
    result.set(chunk, offset);
    offset += chunk.length;
  }
  return result;
}

/**
 * Discover and request a thermal printer via WebUSB.
 * @returns {USBDevice|null}
 */
export async function discoverPrinter() {
  if (!navigator.usb) {
    throw new Error('WebUSB no soportado');
  }

  try {
    const device = await navigator.usb.requestDevice({
      filters: KNOWN_VENDOR_IDS.map(vid => ({ vendorId: vid }))
    });
    cachedDevice = device;
    return device;
  } catch (err) {
    if (err.name === 'NotFoundError') {
      throw new Error('No se encontró una impresora térmica compatible');
    }
    throw err;
  }
}

/**
 * Print receipt data to the connected thermal printer.
 * @param {USBDevice} device - The USB device to write to
 * @param {Object} receiptData - Receipt data for buildReceiptCommands
 */
export async function printReceipt(device, receiptData) {
  if (!device) throw new Error('No hay impresora conectada');

  const commands = buildReceiptCommands(receiptData);

  try {
    await device.open();
    if (device.configuration === null) {
      await device.selectConfiguration(1);
    }
    await device.claimInterface(0);

    const endpoint = getWriteEndpoint(device);
    if (!endpoint) throw new Error('No se encontró endpoint de escritura');

    // Write in chunks (max 64 bytes per packet for USB bulk transfer)
    const maxPacket = 64;
    for (let i = 0; i < commands.length; i += maxPacket) {
      const chunk = commands.slice(i, Math.min(i + maxPacket, commands.length));
      await device.transferOut(endpoint.endpointNumber, chunk);
    }

    await device.close();
  } catch (err) {
    try { await device.close(); } catch (_) {}
    throw err;
  }
}

function getWriteEndpoint(device) {
  for (const iface of device.configuration.interfaces) {
    for (const ep of iface.alternate.endpoints) {
      if (ep.direction === 'out') return ep;
    }
  }
  return null;
}

/**
 * Check if WebUSB is available in this browser.
 * @returns {boolean}
 */
export function isWebUsbSupported() {
  return !!navigator.usb;
}
