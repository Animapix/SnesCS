// SPDX-License-Identifier: MPL-2.0
'use strict';
// Reads snes-budget.json, written by the SnesCS compiler after each successful build
// (Compiler/Rom/Budget.cs), and turns it into gauges for the panel. No vscode module here.
const fs = require('fs');
const path = require('path');

const PARTS = [
  ['code', 'Code'],
  ['graphics', 'Graphics'],
  ['levels', 'Levels'],
  ['audio', 'Sound'],
  ['text', 'Text'],
  ['other', 'Other data'],
];

/** The newest snes-budget.json under the project's obj folder, or null. */
function findBudgetFile(projectFolder, fileSystem = fs) {
  let newest = null;
  const visit = (folder, depth) => {
    let entries;
    try { entries = fileSystem.readdirSync(folder, { withFileTypes: true }); } catch { return; }
    for (const entry of entries) {
      const full = path.join(folder, entry.name);
      if (entry.isDirectory()) { if (depth < 3) visit(full, depth + 1); continue; }
      if (entry.name !== 'snes-budget.json') continue;
      const time = fileSystem.statSync(full).mtimeMs;
      if (!newest || time > newest.time) newest = { path: full, time };
    }
  };
  visit(path.join(projectFolder, 'obj'), 0);
  return newest;
}

/** "18 KB", "1.5 MB", "300 bytes". */
function formatBytes(bytes) {
  const number = (value, digits) => value.toLocaleString('en-US', { maximumFractionDigits: digits });
  if (bytes < 1024) return `${number(bytes, 0)} byte${bytes === 1 ? '' : 's'}`;
  if (bytes < 1024 * 1024) return `${number(bytes / 1024, bytes < 10 * 1024 ? 1 : 0)} KB`;
  return `${number(bytes / 1024 / 1024, 1)} MB`;
}

/** Exact count for small memories, where each int counts: "3,068 bytes". */
function formatOctets(bytes) {
  return `${bytes.toLocaleString('en-US')} bytes`;
}

/** A text gauge such as "███████░░░". */
function bar(ratio, width = 10) {
  const filled = Math.max(0, Math.min(width, Math.round(ratio * width)));
  return '█'.repeat(filled) + '░'.repeat(width - filled);
}

/** ok below 75%, warn below 90%, full above. */
function level(ratio) {
  return ratio >= 0.9 ? 'full' : ratio >= 0.75 ? 'warn' : 'ok';
}

function gauge(id, label, used, limit, help) {
  const ratio = limit > 0 ? used / limit : 0;
  return { id, label, used, limit, ratio, percent: Math.round(ratio * 100), level: level(ratio), bar: bar(ratio), help };
}

/** The gauges of a report, in the panel's order. */
function gauges(report) {
  const list = [];
  const rom = report.rom;
  const romGauge = gauge('rom', 'Cartridge', rom.used, rom.limit,
    `Everything the cartridge holds: your code, images, levels, sounds and text. ` +
    `The ROM produced is ${formatBytes(rom.size)}. Its size doubles automatically as the game grows, up to ${formatBytes(rom.limit)}.`);
  romGauge.detail = `${formatBytes(rom.used)} of ${formatBytes(rom.limit)}`;
  romGauge.parts = PARTS
    .filter(([key]) => rom.parts && rom.parts[key] > 0)
    .map(([key, label]) => ({ key, label, bytes: rom.parts[key], share: rom.used ? rom.parts[key] / rom.used : 0 }));
  list.push(romGauge);

  const variables = gauge('variables', 'Variables', report.variables.used, report.variables.limit,
    'Memory reserved for static fields and for the local variables and parameters of each method. ' +
    'Each int variable takes 4 bytes. It is reserved once and for all at compile time.');
  variables.detail = `${formatOctets(report.variables.used)} of ${formatOctets(report.variables.limit)}`;
  list.push(variables);

  const stack = gauge('stack', 'Stack', report.stack.used, report.stack.limit,
    'Memory used by chained method calls: Main calls Update, which calls Move… ' +
    'The compiler measures the deepest call chain.');
  stack.detail = `${formatOctets(report.stack.used)} of ${formatOctets(report.stack.limit)}`;
  list.push(stack);

  if (report.audio) {
    const audio = gauge('audio', 'Audio RAM', report.audio.used, report.audio.limit,
      'Memory of the console\'s sound chip (64 KB): the audio driver and the samples of instruments and sound effects.' +
      (report.audio.banks > 1 ? ` The game has ${report.audio.banks} audio banks; the gauge shows the fullest one.` : ''));
    audio.detail = `${formatBytes(report.audio.used)} of ${formatBytes(report.audio.limit)}`;
    list.push(audio);
  }
  return list;
}

function readReport(file, fileSystem = fs) {
  try {
    const report = JSON.parse(fileSystem.readFileSync(file, 'utf8'));
    return report && report.version === 1 && report.rom ? report : null;
  } catch { return null; }
}

module.exports = { findBudgetFile, readReport, gauges, formatBytes, bar, level };
