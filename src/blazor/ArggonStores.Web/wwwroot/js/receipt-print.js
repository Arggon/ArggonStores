



const KNOWN_VENDOR_IDS = [0x0416, 0x0483, 0x04b8, 0x067b, 0x0fe6, 0x1504, 0x1fc9];


const ESC = 0x1B;
const GS = 0x1D;

let cachedDevice = null;









export const CODE_PAGE_PC858 = 19;


const PC858_HIGH =
  'ÇüéâäàåçêëèïîìÄÅÉæÆôöòûùÿÖÜø£Ø×ƒáíóúñÑªº¿®¬½¼¡«»░▒▓│┤ÁÂÀ©╣║╗╝¢¥┐└┴┬├─┼ãÃ╚╔╩╦╠═╬¤ðÐÊËÈ€ÍÎÏ┘┌█▄¦Ì▀ÓßÔÒõÕµþÞÚÛÙýÝ¯´\u00AD±‗¾¶§÷¸°¨·¹³²■\u00A0';

const PC858_ENCODE = new Map(Array.from(PC858_HIGH, (ch, i) => [ch, 0x80 + i]));


const ASCII_FALLBACKS = new Map([
  ['\u2018', "'"], ['\u2019', "'"], ['\u201C', '"'], ['\u201D', '"'],
  ['\u2013', '-'], ['\u2014', '-'], ['\u2026', '...'],
]);


function mapChar(ch) {
  const cp = ch.codePointAt(0);
  if (cp < 0x80 || PC858_ENCODE.has(ch)) return ch;
  const mapped = ASCII_FALLBACKS.get(ch);
  if (mapped !== undefined) return mapped;
  
  
  const base = ch.normalize('NFD').replace(/[\u0300-\u036f]/g, '');
  if (base && base !== ch) return Array.from(base, mapChar).join('');
  return '?'; 
}

const graphemeSegmenter = typeof Intl !== 'undefined' && typeof Intl.Segmenter === 'function'
  ? new Intl.Segmenter(undefined, { granularity: 'grapheme' })
  : null;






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








export function toPrintable(text) {
  let out = '';
  for (const g of graphemes(String(text).normalize('NFC'))) {
    if (/^[\x00-\x7F]+$/.test(g)) { out += g; continue; } 
    const cps = Array.from(g);
    if (cps.length === 1) { out += mapChar(g); continue; }
    
    const base = Array.from(g.normalize('NFD').replace(/\p{M}/gu, ''));
    out += base.length === 1 && !/\p{Extended_Pictographic}/u.test(base[0]) ? mapChar(base[0]) : '?';
  }
  return out;
}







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
  
  const data = textEncoder().encode(code);
  const buf = new Uint8Array(4 + data.length);
  buf[0] = GS;
  buf[1] = 0x6B;
  buf[2] = 0x49; 
  buf[3] = data.length;
  buf.set(data, 4);
  return buf;
}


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
  
  const avail = width - right.length - qty.toString().length - 3;
  const truncated = name.length > avail ? name.substring(0, avail) + '..' : name;
  const line = `${qty} ${truncated}` + ' '.repeat(Math.max(0, width - `${qty} ${truncated}`.length - right.length)) + right;
  return line.substring(0, width);
}

function formatQty(value) {
  const s = String(value);
  return s.includes('.') ? s.replace(/\.?0+$/, '') : s;
}






export function buildReceiptCommands(data) {
  const chunks = [];

  chunks.push(buildInit());
  chunks.push(buildCodePage());
  chunks.push(buildCashDrawer());

  
  chunks.push(buildCenter());
  chunks.push(buildDoubleHeight(true));
  chunks.push(buildText(data.storeName || 'ARGGON STORES'));
  chunks.push(buildDoubleHeight(false));
  chunks.push(buildText(data.storeAddress || ''));
  if (data.storePhone) chunks.push(buildText(`Tel: ${data.storePhone}`));
  (data.fiscalLines || []).forEach((line) => chunks.push(buildText(line)));
  if (data.nonFiscalLegend) chunks.push(buildText(data.nonFiscalLegend));
  chunks.push(buildSeparator('='));

  
  chunks.push(buildLeft());
  chunks.push(buildText(`Recibo: ${data.receiptNumber || ''}`));
  chunks.push(buildText(`Fecha: ${data.date || ''}`));
  chunks.push(buildText(`Cajero: ${data.cashierName || ''}`));
  chunks.push(buildSeparator('-'));

  
  chunks.push(buildBold(true));
  chunks.push(buildText('  Cant  Producto                 Total'));
  chunks.push(buildBold(false));

  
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

  
  chunks.push(buildText(`Metodo: ${data.paymentMethodLabel || data.paymentMethod || ''}`));
  if (!data.paymentMethod || data.paymentMethod.toLowerCase() === 'cash') {
    chunks.push(buildText(formatLine('Efectivo:', `$${data.cashTendered || '0.00'}`)));
    chunks.push(buildText(formatLine('Cambio:', `$${data.changeGiven || '0.00'}`)));
  }

  chunks.push(buildSeparator('='));

  
  if (data.receiptNumber) {
    chunks.push(buildBarcode(data.receiptNumber));
    chunks.push(buildText(' '));
  }

  
  chunks.push(buildCenter());
  chunks.push(buildText(data.footerMessage || '¡Gracias por tu compra!'));

  
  chunks.push(buildCut());

  
  const totalLen = chunks.reduce((sum, c) => sum + c.length, 0);
  const result = new Uint8Array(totalLen);
  let offset = 0;
  for (const chunk of chunks) {
    result.set(chunk, offset);
    offset += chunk.length;
  }
  return result;
}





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





export function isWebUsbSupported() {
  return !!navigator.usb;
}
