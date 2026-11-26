export function batchBase64ToByteArray (base64) {
  const chars = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/';
  const lookup = new Uint8Array(256);
  for (let i = 0; i < chars.length; i++) lookup[chars.charCodeAt(i)] = i;
  let bufferLength = base64.length * 0.75;
  const len = base64.length;
  let p = 0;
  if (base64[base64.length - 1] === '=') {
    bufferLength--;
    if (base64[base64.length - 2] === '=') bufferLength--;
  }
  const arraybuffer = new ArrayBuffer(bufferLength);
  const bytes = new Uint8Array(arraybuffer);
  for (let j = 0; j < len; j += 4) {
    const encoded1 = lookup[base64.charCodeAt(j)];
    const encoded2 = lookup[base64.charCodeAt(j + 1)];
    const encoded3 = lookup[base64.charCodeAt(j + 2)];
    const encoded4 = lookup[base64.charCodeAt(j + 3)];
    bytes[p++] = (encoded1 << 2) | (encoded2 >> 4);
    bytes[p++] = ((encoded2 & 15) << 4) | (encoded3 >> 2);
    bytes[p++] = ((encoded3 & 3) << 6) | (encoded4 & 63);
  }
  return arraybuffer;
}
