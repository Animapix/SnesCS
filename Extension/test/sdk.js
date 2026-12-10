// SPDX-License-Identifier: MPL-2.0
'use strict';
// Checks that the extension still matches the SnesCS sources of this repository:
// compiler error codes, documentation links and the budget report written by a build.
// Run from the Extension folder, after building Templates/Game once:
//   dotnet build ../Templates/Game/SnesGame.csproj
//   node test/sdk.js
const assert = require('assert');
const fs = require('fs');
const path = require('path');
const { explanations } = require('../src/explanations');
const { findBudgetFile, readReport, gauges } = require('../src/budget');

const repo = path.resolve(__dirname, '..', '..');
const read = file => fs.readFileSync(path.join(repo, file), 'utf8');
let failures = 0;
function test(name, body) {
  try { body(); console.log(`ok   ${name}`); }
  catch (error) { failures++; console.log(`FAIL ${name}\n     ${error.message}`); }
}

// The heading anchors of a Markdown file, with the GitHub rules (duplicates get -1, -2…).
function anchors(file) {
  const found = new Set();
  const seen = {};
  let fence = false;
  for (const line of read(file).split(/\r?\n/)) {
    if (/^```/.test(line)) fence = !fence;
    const heading = !fence && /^#{1,6} (.*)$/.exec(line);
    if (!heading) continue;
    const slug = heading[1].trim().toLowerCase().replace(/[^\p{L}\p{N}\s_-]/gu, '').replace(/ /g, '-');
    const count = seen[slug] || 0;
    seen[slug] = count + 1;
    found.add(count ? `${slug}-${count}` : slug);
  }
  return found;
}

test('every error code of the compiler has an explanation, and no explanation is left over', () => {
  const source = read('Compiler/Translation/SourceLocations.cs');
  const codes = [...source.matchAll(/public const string (\w+) = "(SNES\d+)"/g)]
    // Other is the code of refusals without a category: no single explanation fits it.
    .filter(match => match[1] !== 'Other')
    .map(match => match[2]);
  assert.ok(codes.length >= 9, `only ${codes.length} codes found in SourceLocations.cs`);
  for (const code of codes) assert.ok(explanations[code], `${code} has no explanation`);
  for (const code of Object.keys(explanations)) assert.ok(codes.includes(code), `${code} is no longer a compiler code`);
});

test('every documentation link of the extension points to an existing page and heading', () => {
  const prefix = 'https://github.com/Animapix/SnesCS/blob/main/';
  const links = [];
  for (const file of fs.readdirSync(path.join(__dirname, '..', 'src'))) {
    const text = fs.readFileSync(path.join(__dirname, '..', 'src', file), 'utf8');
    for (const match of text.matchAll(/'(https:\/\/github\.com\/Animapix\/SnesCS\/blob\/main\/[^']*)'/g)) {
      if (!match[1].endsWith('/')) links.push(match[1]);
    }
  }
  const { DOC } = require('../src/explanations');
  for (const explanation of Object.values(explanations)) links.push(DOC + explanation.doc);
  for (const link of links) {
    assert.ok(link.startsWith(prefix), `unexpected link ${link}`);
    const [file, anchor] = link.slice(prefix.length).split('#');
    assert.ok(fs.existsSync(path.join(repo, file)), `${link}: ${file} does not exist`);
    if (anchor) assert.ok(anchors(file).has(anchor), `${link}: no heading #${anchor} in ${file}`);
  }
});

test('the budget report written by the compiler gives its gauges', () => {
  const file = findBudgetFile(path.join(repo, 'Templates', 'Game'));
  assert.ok(file, 'no snes-budget.json: build Templates/Game/SnesGame.csproj first');
  const report = readReport(file.path);
  assert.ok(report, `${file.path} is not a version 1 report`);
  const list = gauges(report);
  // The audio gauge appears only for a game with sounds.
  assert.deepStrictEqual(list.map(g => g.id).slice(0, 3), ['rom', 'variables', 'stack']);
  for (const g of list) {
    assert.ok(Number.isFinite(g.ratio) && g.ratio > 0 && g.ratio < 1, `${g.id}: ratio ${g.ratio}`);
    assert.ok(!/undefined|NaN/.test(g.detail), `${g.id}: ${g.detail}`);
  }
  assert.ok(list[0].parts.some(part => part.key === 'code'), 'the ROM gauge has no code part');
});

if (failures) { console.log(`\n${failures} failure(s)`); process.exitCode = 1; }
else console.log('\nAll tests passed');
