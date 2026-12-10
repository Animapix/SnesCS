// SPDX-License-Identifier: MPL-2.0
'use strict';
// Reads a PNG like the SnesCS compiler (Compiler/Resources/Images.cs) and checks the same rules,
// so the editor can warn before building. Also writes the enlarged preview shown on hover.
// No vscode module here: it is unit tested with plain Node.
const fs = require('fs');
const path = require('path');
const zlib = require('zlib');

const MAX_COLORS = 15;
const MAX_PIXELS = 65536;
const TRANSPARENT = -1;
const PARTIAL = -2;

const CRC_TABLE = Array.from({ length: 256 }, (_, n) => {
  let c = n;
  for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
  return c >>> 0;
});
function crc32(buffer) {
  let c = 0xffffffff;
  for (const byte of buffer) c = CRC_TABLE[(c ^ byte) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
}

class PngError extends Error {}

/** Pixels as SNES colors (BGR555), TRANSPARENT or PARTIAL. Throws PngError like the compiler. */
function decode(buffer) {
  const signature = [137, 80, 78, 71, 13, 10, 26, 10];
  if (buffer.length < 8 || signature.some((b, i) => buffer[i] !== b)) throw new PngError('This file is not a valid PNG.');
  let width = 0, height = 0, depth = 0, type = 0, interlace = 0;
  let palette = Buffer.alloc(0), alpha = Buffer.alloc(0);
  const data = [];
  for (let p = 8; p + 12 <= buffer.length;) {
    const length = buffer.readUInt32BE(p);
    const chunk = buffer.toString('ascii', p + 4, p + 8);
    const body = buffer.subarray(p + 8, p + 8 + length);
    if (crc32(buffer.subarray(p + 4, p + 8 + length)) !== buffer.readUInt32BE(p + 8 + length))
      throw new PngError(`The ${chunk} chunk of the PNG is damaged. Export the file again.`);
    if (chunk === 'IHDR') { width = body.readUInt32BE(0); height = body.readUInt32BE(4); depth = body[8]; type = body[9]; interlace = body[12]; }
    if (chunk === 'PLTE') palette = body;
    if (chunk === 'tRNS') alpha = body;
    if (chunk === 'IDAT') data.push(body);
    p += length + 12;
    if (chunk === 'IEND') break;
  }
  if (!width || !height) throw new PngError('Missing PNG header.');
  const format = interlace === 0 && (type === 3 && [1, 2, 4, 8].includes(depth) || (type === 2 || type === 6) && depth === 8);
  if (!format) throw Object.assign(new PngError('Format not accepted: export a non-interlaced PNG, in 8-bit RGB or RGBA, or with indexed colors.'), { width, height });

  const channels = type === 6 ? 4 : type === 2 ? 3 : 1;
  const stride = Math.ceil(width * channels * depth / 8);
  const step = Math.max(1, channels * depth / 8);
  const raw = zlib.inflateSync(Buffer.concat(data));
  const pixels = new Int32Array(width * height);
  let previous = Buffer.alloc(stride);
  for (let y = 0; y < height; y++) {
    const start = y * (stride + 1);
    const filter = raw[start];
    const row = Buffer.from(raw.subarray(start + 1, start + 1 + stride));
    for (let i = 0; i < stride; i++) {
      const a = i >= step ? row[i - step] : 0, b = previous[i], c = i >= step ? previous[i - step] : 0;
      let predictor = 0;
      if (filter === 1) predictor = a;
      else if (filter === 2) predictor = b;
      else if (filter === 3) predictor = (a + b) >> 1;
      else if (filter === 4) { const q = a + b - c, pa = Math.abs(q - a), pb = Math.abs(q - b), pc = Math.abs(q - c); predictor = pa <= pb && pa <= pc ? a : pb <= pc ? b : c; }
      else if (filter !== 0) throw new PngError('Unknown PNG filter.');
      row[i] = (row[i] + predictor) & 0xff;
    }
    for (let x = 0; x < width; x++) {
      let r, g, b, opacity;
      if (type === 3) {
        const i = (row[(x * depth) >> 3] >> (8 - depth - ((x * depth) % 8))) & ((1 << depth) - 1);
        r = palette[i * 3]; g = palette[i * 3 + 1]; b = palette[i * 3 + 2]; opacity = i < alpha.length ? alpha[i] : 255;
      } else {
        const i = x * channels;
        r = row[i]; g = row[i + 1]; b = row[i + 2]; opacity = type === 6 ? row[i + 3] : 255;
        if (type === 2 && alpha.length === 6 && r === alpha.readUInt16BE(0) && g === alpha.readUInt16BE(2) && b === alpha.readUInt16BE(4)) opacity = 0;
      }
      pixels[y * width + x] = opacity === 0 ? TRANSPARENT : opacity === 255 ? (r >> 3) | ((g >> 3) << 5) | ((b >> 3) << 10) : PARTIAL;
    }
    previous = row;
  }
  return { width, height, pixels };
}

/**
 * Everything the hover needs: size, SNES colors in order of appearance, and the
 * problems the compiler would report, each with its pixel and 8x8 tile.
 */
function analyze(buffer) {
  let image;
  try { image = decode(buffer); }
  catch (error) {
    if (!(error instanceof PngError)) throw error;
    return { width: error.width || 0, height: error.height || 0, colors: [], problems: [{ message: error.message }] };
  }
  const { width, height, pixels } = image;
  const problems = [];
  if (width % 8 || height % 8) problems.push({ message: `The dimensions must be multiples of 8: ${width} × ${height} pixels.` });
  if (width * height > MAX_PIXELS) problems.push({ message: `The image is too large: ${width * height} pixels, ${MAX_PIXELS} at most, for example 256 × 256.` });

  const colors = [];
  const seen = new Map();
  let partial = null, overflow = null, transparent = 0;
  for (let y = 0; y < height; y++)
    for (let x = 0; x < width; x++) {
      const color = pixels[y * width + x];
      if (color === TRANSPARENT) { transparent++; continue; }
      if (color === PARTIAL) { if (!partial) partial = { x, y }; continue; }
      if (!seen.has(color)) {
        seen.set(color, colors.length);
        colors.push(color);
        if (colors.length === MAX_COLORS + 1) overflow = { x, y };
      }
    }
  if (partial) problems.push({ ...partial, message: `Pixel (${partial.x},${partial.y}), 8 × 8 tile (${partial.x >> 3},${partial.y >> 3}): half-transparent pixel. Each pixel must be either opaque or fully transparent.` });
  if (overflow) problems.push({ ...overflow, message: `${colors.length} opaque colors, ${MAX_COLORS} at most. The 16th appears at pixel (${overflow.x},${overflow.y}), 8 × 8 tile (${overflow.x >> 3},${overflow.y >> 3}).` });
  return { width, height, pixels, colors, transparent, problems };
}

/** #rrggbb of a SNES color, as the console shows it. */
function cssColor(color) {
  const channel = shift => { const v = (color >> shift) & 31; return ((v << 3) | (v >> 2)).toString(16).padStart(2, '0'); };
  return `#${channel(0)}${channel(5)}${channel(10)}`;
}

/**
 * A colored square for a Markdown hover. VS Code keeps a style only if it matches its pattern
 * exactly: color first, then background-color, then border-radius, each ending with ";".
 */
function swatch(color) {
  const css = cssColor(color);
  return `<span style="color:${css};background-color:${css};border-radius:3px;">██</span>`;
}

/** Scale that makes the preview about `target` pixels wide, with crisp pixels. */
function previewScale(width, height, target = 256) {
  return Math.max(1, Math.min(8, Math.floor(target / Math.max(width, height, 1))));
}

/**
 * A PNG of the image enlarged without smoothing, with a checkerboard behind the
 * transparent pixels and a red frame around the pixel the compiler would refuse.
 */
function renderPreview(info, scale) {
  const w = info.width * scale, h = info.height * scale;
  const rows = Buffer.alloc((w * 3 + 1) * h);
  const marks = info.problems.filter(p => p.x !== undefined);
  for (let y = 0; y < h; y++) {
    const offset = y * (w * 3 + 1);
    for (let x = 0; x < w; x++) {
      const px = Math.floor(x / scale), py = Math.floor(y / scale);
      const color = info.pixels[py * info.width + px];
      let rgb;
      if (color >= 0) rgb = [(color & 31) << 3 | (color & 31) >> 2, (color >> 5 & 31) << 3 | (color >> 5 & 31) >> 2, (color >> 10 & 31) << 3 | (color >> 10 & 31) >> 2];
      else if (color === PARTIAL) rgb = [255, 0, 255];
      else rgb = ((x >> 3) + (y >> 3)) & 1 ? [204, 204, 204] : [153, 153, 153];
      // Frame the whole 8x8 tile of each problem pixel.
      for (const mark of marks) {
        const tx = (mark.x >> 3) * 8 * scale, ty = (mark.y >> 3) * 8 * scale, size = 8 * scale;
        const inside = x >= tx && x < tx + size && y >= ty && y < ty + size;
        const edge = inside && (x - tx < 2 || tx + size - x <= 2 || y - ty < 2 || ty + size - y <= 2);
        if (edge) rgb = [230, 30, 30];
      }
      rows.set(rgb, offset + 1 + x * 3);
    }
  }
  const chunk = (name, body) => {
    const head = Buffer.alloc(8); head.writeUInt32BE(body.length, 0); head.write(name, 4, 'ascii');
    const crc = Buffer.alloc(4); crc.writeUInt32BE(crc32(Buffer.concat([head.subarray(4), body])), 0);
    return Buffer.concat([head, body, crc]);
  };
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(w, 0); ihdr.writeUInt32BE(h, 4); ihdr[8] = 8; ihdr[9] = 2;
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', ihdr), chunk('IDAT', zlib.deflateSync(rows)), chunk('IEND', Buffer.alloc(0))]);
}

/** PNG strings of a C# line, with their columns: "Resources/Player.png", @"x.png", $"..." excluded. */
function pngStrings(line) {
  const found = [];
  const pattern = /(?<![$\w])@?"([^"\n]*?\.png)"/gi;
  let match;
  while ((match = pattern.exec(line))) found.push({ value: match[1], start: match.index, end: match.index + match[0].length });
  return found;
}

/** The file the compiler loads for a PNG string, like Resources.Adresse in the compiler. */
function resolvePng(projectFolder, value, exists = fs.existsSync) {
  if (value.includes('/')) {
    if (path.isAbsolute(value) || value.split('/').includes('..')) return null;
    const file = path.join(projectFolder, ...value.split('/'));
    return exists(file) ? file : null;
  }
  for (const folder of ['', 'Resources']) {
    const file = path.join(projectFolder, folder, value);
    if (exists(file)) return file;
  }
  return null;
}

module.exports = { MAX_COLORS, decode, analyze, cssColor, swatch, previewScale, renderPreview, pngStrings, resolvePng, crc32 };
