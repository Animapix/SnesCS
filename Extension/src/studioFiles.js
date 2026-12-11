// SPDX-License-Identifier: MPL-2.0
'use strict';
// The parts of StudioSNES in VS Code that do not need the VS Code API, so the unit tests
// can check them: the page given to the webview, a new project, the music names and the
// music and sound files of a game.
const fs = require('fs');
const path = require('path');

const EXTENSION = '.studiosnes.json';

/** The studio page with a Content Security Policy: only its own script, no network. */
function studioHtml(source, cspSource, nonce) {
  const policy = [
    "default-src 'none'",
    `img-src ${cspSource} data:`,
    "style-src 'unsafe-inline'",
    `script-src 'nonce-${nonce}'`,
  ].join('; ');
  return source
    .replace(/<head>/i, `<head>\n    <meta http-equiv="Content-Security-Policy" content="${policy}" />`)
    .replace(/<script>/g, `<script nonce="${nonce}">`);
}

/** A new project, empty, with the three instruments the studio starts with. */
function newProject(title) {
  const instrument = (name, wave, root, volume, attack, release, slide, length, mode) =>
    ({ name, wave, root, volume, attack, release, slide, length, mode, start: 0.34, end: 0.82 });
  return {
    format: 'StudioSNES',
    version: 1,
    title,
    tempo: 112,
    instruments: [
      instrument('Flute', 'triangle', 72, 68, 35, 100, 0, 500, 'loop'),
      instrument('Bass', 'square', 48, 45, 4, 36, 0, 165, 'once'),
      instrument('Drum', 'noise', 48, 56, 1, 25, -12, 110, 'once'),
    ],
    tracks: [0, 1, 2],
    patterns: [{ name: 'A', notes: [] }],
    order: [0],
  };
}

/**
 * A sound effect project: one instrument, played once, that carries the name of the sound.
 * `sound: true` makes the studio show the instrument alone and export Sounds/<title>.wav.
 * Without `instrument`, a short rising square, like a jump.
 */
function newSoundProject(title, instrument = null) {
  const sound = instrument || { wave: 'square', root: 72, volume: 70, attack: 1, release: 60, slide: 12, length: 250, mode: 'once', start: 0.34, end: 0.82 };
  return {
    format: 'StudioSNES',
    version: 1,
    title,
    sound: true,
    tempo: 112,
    instruments: [{ ...sound, name: title.slice(0, 40) }],
    tracks: [0],
    patterns: [{ name: 'A', notes: [] }],
    order: [0],
  };
}

/** True when the file is a sound effect project (`sound: true`). */
function isSoundProject(file) {
  try { return JSON.parse(fs.readFileSync(file, 'utf8')).sound === true; } catch { return false; }
}

/** The text of an INFO tag (ISFT, ICMT...) in the LIST chunk of a WAV file, or null. */
function wavInfo(data, tag) {
  if (data.length < 12 || data.toString('latin1', 0, 4) !== 'RIFF' || data.toString('latin1', 8, 12) !== 'WAVE') return null;
  for (let k = 12; k + 8 <= data.length;) {
    const id = data.toString('latin1', k, k + 4), size = data.readUInt32LE(k + 4), end = Math.min(data.length, k + 8 + size);
    if (id === 'LIST' && data.toString('latin1', k + 8, k + 12) === 'INFO') {
      for (let j = k + 12; j + 8 <= end;) {
        const length = data.readUInt32LE(j + 4);
        if (data.toString('latin1', j, j + 4) === tag)
          return data.toString('utf8', j + 8, Math.min(end, j + 8 + length)).replace(/\0+$/, '');
        j += 8 + length + (length & 1);
      }
    }
    k += 8 + size + (size & 1);
  }
  return null;
}

/** True when a WAV file was written by StudioSNES (its LIST chunk names the studio). */
function madeByStudio(file) {
  try { return wavInfo(fs.readFileSync(file), 'ISFT') === 'StudioSNES'; } catch { return false; }
}

/** The instrument a WAV of the studio keeps in its comment, or null. */
function embeddedSound(data) {
  if (wavInfo(data, 'ISFT') !== 'StudioSNES') return null;
  try {
    const instrument = JSON.parse(wavInfo(data, 'ICMT'));
    return instrument && typeof instrument === 'object' && typeof instrument.wave === 'string' ? instrument : null;
  } catch { return null; }
}

/** A file name the studio can use: letters, digits, spaces, dashes and underscores. */
function validateMusicName(name, what = 'music') {
  const value = (name || '').trim();
  if (!value) return `Give the ${what} a name.`;
  if (value.length > 64) return 'Use 64 characters at most.';
  if (!/^[\p{L}\p{N}][\p{L}\p{N} _-]*$/u.test(value)) return 'Use letters, digits, spaces, - and _ only.';
  return null;
}

/**
 * The musics of a game, under its folder (bin, obj and hidden folders left out), sorted
 * by name: { file, name, folder, exported, project } for each .studiosnes.json, and for
 * each .mid that has no project next to it (project: false), which the studio can import.
 * `exported` tells whether the music is in the game with its instruments (.bank.json).
 */
function findMusicFiles(folder, depth = 4) {
  const found = [];
  walkFiles(folder, depth, (file, dir, entry) => {
    const lower = entry.toLowerCase();
    const project = lower.endsWith(EXTENSION);
    if (!project && !lower.endsWith('.mid')) return;
    if (project && isSoundProject(file)) return;
    const name = entry.slice(0, -(project ? EXTENSION.length : 4));
    if (!project && fs.existsSync(path.join(dir, name + EXTENSION))) return;
    found.push({ file, name, folder: path.relative(folder, dir).split(path.sep).join('/'), exported: fs.existsSync(path.join(dir, name + '.bank.json')), project });
  });
  return found.sort((a, b) => a.name.localeCompare(b.name) || a.folder.localeCompare(b.folder));
}

/**
 * The sound effects of a game, sorted by name: { file, name, folder, project, exported,
 * studio } for each sound effect project, and for each WAV in a Sounds folder that has no
 * project next to it (project: false). `exported` tells whether the WAV is there, `studio`
 * whether the studio wrote it, so it can open it again.
 */
function findSoundFiles(folder, depth = 4) {
  const found = [];
  walkFiles(folder, depth, (file, dir, entry) => {
    const lower = entry.toLowerCase();
    const where = path.relative(folder, dir).split(path.sep).join('/');
    if (lower.endsWith(EXTENSION)) {
      if (!isSoundProject(file)) return;
      const name = entry.slice(0, -EXTENSION.length);
      found.push({ file, name, folder: where, project: true, exported: fs.existsSync(path.join(dir, name + '.wav')), studio: true });
    } else if (lower.endsWith('.wav') && path.basename(dir).toLowerCase() === 'sounds') {
      const name = entry.slice(0, -4);
      if (fs.existsSync(path.join(dir, name + EXTENSION))) return;
      found.push({ file, name, folder: where, project: false, exported: true, studio: madeByStudio(file) });
    }
  });
  return found.sort((a, b) => a.name.localeCompare(b.name) || a.folder.localeCompare(b.folder));
}

/** Calls visit(file, folder, name) for each file under folder, without bin, obj and hidden folders. */
function walkFiles(folder, depth, visit) {
  const walk = (dir, level) => {
    let entries = [];
    try { entries = fs.readdirSync(dir, { withFileTypes: true }); } catch { return; }
    for (const entry of entries) {
      const file = path.join(dir, entry.name);
      if (entry.isDirectory()) {
        if (level < depth && !/^(bin|obj|node_modules)$/i.test(entry.name) && !entry.name.startsWith('.')) walk(file, level + 1);
      } else visit(file, dir, entry.name);
    }
  };
  walk(folder, 0);
}

const SIGNATURE = Buffer.from([0x7d, ...Buffer.from('StudioSNES'), 0]);

/** The events of a standard MIDI file, every track merged: { tick, type, ... }. */
function readMidi(data) {
  const fail = () => { throw new Error('This file is not a MIDI file the studio can read.'); };
  if (data.length < 14 || data.toString('latin1', 0, 4) !== 'MThd') fail();
  const tracks = data.readUInt16BE(10), division = data.readUInt16BE(12);
  if (division & 0x8000 || !division) fail(); // SMPTE time is not used by music software
  const events = [];
  let at = 8 + data.readUInt32BE(4);
  for (let t = 0; t < tracks && at + 8 <= data.length; t++) {
    const length = data.readUInt32BE(at + 4);
    if (data.toString('latin1', at, at + 4) !== 'MTrk') { at += 8 + length; t--; continue; }
    let p = at + 8, tick = 0, running = 0, prefix = -1;
    const end = Math.min(data.length, p + length);
    at = end;
    const variable = () => { let v = 0, b; do { if (p >= end) fail(); b = data[p++]; v = v * 128 + (b & 127); } while (b & 128); return v; };
    while (p < end) {
      tick += variable();
      let status = data[p];
      if (status >= 0x80) { p++; if (status < 0xf0) running = status; } else if (running) status = running; else fail();
      if (status === 0xff) {
        const type = data[p++], count = variable(), body = data.subarray(p, p + count);
        p += count;
        if (type === 0x20 && count === 1) prefix = body[0];
        events.push({ tick, type: 'meta', meta: type, body, channel: prefix });
      } else if (status === 0xf0 || status === 0xf7) {
        p += variable();
      } else {
        const high = status >> 4, channel = status & 15;
        const a = data[p++], b = high === 12 || high === 13 ? 0 : data[p++];
        if (high === 9 && b > 0) events.push({ tick, type: 'on', channel, pitch: a });
        else if (high === 8 || high === 9) events.push({ tick, type: 'off', channel, pitch: a });
      }
    }
  }
  return { division, events: events.sort((x, y) => x.tick - y.tick) };
}

/** The project the studio hid in a MIDI it exported, or null. */
function embeddedProject(data) {
  for (const e of readMidi(data).events) {
    if (e.type === 'meta' && e.meta === 0x7f && e.body.subarray(0, SIGNATURE.length).equals(SIGNATURE)) {
      try { return JSON.parse(e.body.subarray(SIGNATURE.length).toString('utf8')); } catch { return null; }
    }
  }
  return null;
}

/**
 * A StudioSNES project from a MIDI file. A MIDI the studio exported gives back its whole
 * project. Any other MIDI gives its notes, on 16th-note steps, one track per channel,
 * bars cut into patterns (identical bars share one), and instruments of the studio
 * chosen by pitch: `bank` (the .bank.json next to it, if any) gives their names and
 * root notes. Returns { project, embedded, warnings }.
 */
function projectFromMidi(data, title, bank = null) {
  const hidden = embeddedProject(data);
  if (hidden) return { project: hidden, embedded: true, warnings: [] };
  const { division, events } = readMidi(data);
  const warnings = [];
  const tempoEvent = events.find(e => e.type === 'meta' && e.meta === 0x51 && e.body.length === 3);
  const bpm = tempoEvent ? Math.round(60000000 / tempoEvent.body.readUIntBE(0, 3)) : 120;
  const tempo = Math.min(240, Math.max(40, bpm));
  if (tempo !== bpm) warnings.push(`The tempo ${bpm} is out of the studio's range: ${tempo} is used.`);
  const step = tick => Math.round(tick * 4 / division);
  // Notes, paired on/off per channel and pitch.
  const open = new Map(), notes = [];
  let last = 0;
  for (const e of events) {
    if (e.type === 'meta' && e.meta === 0x2f) last = Math.max(last, step(e.tick));
    if (e.type !== 'on' && e.type !== 'off') continue;
    const key = e.channel * 128 + e.pitch;
    if (open.has(key)) {
      const start = open.get(key);
      notes.push({ channel: e.channel, pitch: e.pitch, start, end: Math.max(start + 1, step(e.tick)) });
      open.delete(key);
    }
    if (e.type === 'on') open.set(key, step(e.tick));
  }
  for (const [key, start] of open) notes.push({ channel: key >> 7, pitch: key & 127, start, end: start + 1 });
  const channels = [...new Set(notes.map(n => n.channel))].sort((a, b) => a - b);
  if (!channels.length) throw new Error('This MIDI file has no notes.');
  if (channels.length > 8) throw new Error(`This MIDI file uses ${channels.length} channels: the studio has 8 tracks at most.`);
  // One instrument per channel, from the studio's three.
  const names = new Map(events.filter(e => e.type === 'meta' && e.meta === 0x04 && e.channel >= 0).map(e => [e.channel, e.body.toString('utf8').trim()]));
  const presets = newProject('').instruments;
  const instruments = channels.map(channel => {
    const own = notes.filter(n => n.channel === channel);
    const average = own.reduce((sum, n) => sum + n.pitch, 0) / own.length;
    const entry = Array.isArray(bank) && bank[channel]; // one entry per MIDI channel, from the first
    const label = `${entry && entry.Wave || ''} ${names.get(channel) || ''}`;
    const drum = channel === 9 || /drum|perc|kick|snare|hat|cymbal|noise|batterie/i.test(label);
    const preset = drum ? presets[2] : average < 57 ? presets[1] : presets[0];
    const wave = entry && typeof entry.Wave === 'string' ? path.basename(entry.Wave, path.extname(entry.Wave)) : '';
    const name = (wave || names.get(channel) || preset.name).slice(0, 40);
    const root = entry && Number.isInteger(entry.Root) ? Math.min(96, Math.max(24, entry.Root)) : preset.root;
    return { ...preset, name, root };
  });
  // Bars of 16 steps; a note across a bar line is played again in the next bar.
  const bars = Math.max(1, Math.ceil(Math.max(last, ...notes.map(n => n.end)) / 16));
  if (bars > 256) throw new Error(`This MIDI file has ${bars} bars: the studio plays 256 at most.`);
  const bar = Array.from({ length: bars }, () => []);
  let dropped = 0;
  for (const n of notes) {
    if (n.pitch < 12 || n.pitch > 108) { dropped++; continue; }
    const track = channels.indexOf(n.channel);
    for (let s = n.start; s < n.end;) {
      const b = Math.floor(s / 16), stop = Math.min(n.end, (b + 1) * 16);
      bar[b].push({ track, step: s - b * 16, pitch: n.pitch, duration: stop - s });
      s = stop;
    }
  }
  if (dropped) warnings.push(`${dropped} note${dropped > 1 ? 's' : ''} out of the studio's range left out.`);
  // Same track and pitch: a note cannot start before the previous one ends.
  const patterns = [], order = [], seen = new Map();
  for (const list of bar) {
    list.sort((a, b) => a.track - b.track || a.pitch - b.pitch || a.step - b.step);
    const kept = [];
    for (const n of list) {
      const before = kept[kept.length - 1];
      if (before && before.track === n.track && before.pitch === n.pitch && before.step + before.duration > n.step) {
        if (before.step === n.step) continue;
        before.duration = n.step - before.step;
      }
      kept.push(n);
    }
    const key = JSON.stringify(kept);
    if (!seen.has(key)) {
      if (patterns.length === 64) throw new Error('This MIDI file has more than 64 different bars: the studio keeps 64 patterns at most.');
      seen.set(key, patterns.length);
      patterns.push({ name: patternName(patterns.length), notes: kept });
    }
    order.push(seen.get(key));
  }
  return {
    project: { format: 'StudioSNES', version: 1, title: title.slice(0, 64), tempo, instruments, tracks: instruments.map((_, j) => j), patterns, order },
    embedded: false,
    warnings,
  };
}

/** A, B… Z, then AA, AB… */
function patternName(index) {
  return index < 26 ? String.fromCharCode(65 + index) : patternName(Math.floor(index / 26) - 1) + String.fromCharCode(65 + index % 26);
}

module.exports = {
  EXTENSION, studioHtml, newProject, newSoundProject, isSoundProject, validateMusicName, findMusicFiles, findSoundFiles,
  projectFromMidi, embeddedProject, embeddedSound, madeByStudio,
};
