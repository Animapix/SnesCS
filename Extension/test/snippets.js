// SPDX-License-Identifier: MPL-2.0
'use strict';
// Builds every snippet of snippets/csharp.json with the SnesCS sources of this repository:
// a snippet that no longer compiles fails here instead of in a student's first game.
// Each snippet is expanded with its default values, placed in a small game, then built.
// Run from the Extension folder (needs .NET 10):
//   node test/snippets.js
const assert = require('assert');
const childProcess = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');

const repo = path.resolve(__dirname, '..', '..');
const snippets = require('../snippets/csharp.json');

/** The text a snippet inserts when the student accepts every default value. */
function expand(body) {
  const values = {};
  let text = body.join('\n');
  // Choices and defaults, then the copies of a placeholder ($1 after ${1:x}).
  text = text.replace(/\$\{(\d+)\|([^,|}]*)[^}]*\}/g, (all, n, first) => (values[n] = first));
  text = text.replace(/\$\{(\d+):([^}]*)\}/g, (all, n, value) => (values[n] = value));
  text = text.replace(/\$(\d+)/g, (all, n) => values[n] || '');
  return text.replace(/\t/g, '    ');
}

// Where each snippet goes in the test game, and the variables it expects around it.
// A snippet missing from this table fails the test: add it here when adding a snippet.
const CONTEXT = {
  'snes-game': { file: true },
  'snes-loop': { body: '' },
  'snes-sprite-load': { body: '' },
  'snes-sprite-draw': { body: 'int x = 0, y = 0;' },
  'snes-move': { body: 'int pad = SnesConsole.ReadController(0), x = 0, y = 0;' },
  'snes-screen-limit': { body: 'int x = 300, y = -4;' },
  'snes-button': { body: 'int pad = SnesConsole.ReadController(0);' },
  'snes-button-pressed': { body: 'var controller = new Controller();\ncontroller.Read();' },
  'snes-collision': { body: 'int x = 0, y = 0, enemyX = 8, enemyY = 8;' },
  'snes-text': { body: '' },
  'snes-score': { body: 'var screenText = new Tilemap(8);\nint score = 120;' },
  'snes-sound': { body: 'Audio.Initialize();' },
  'snes-sound-init': { body: '' },
  'snes-random': { body: 'var random = new GameRandom();' },
  'snes-animation': { body: 'int x = 0, y = 0;' },
  'snes-animation-draw': { body: 'var hero = Graphics.LoadSheet("hero.png", 32);\nif (hero == null) return;\nvar walk = new AnimationClip(0, 2, 8);\nint x = 0, y = 0;' },
  'snes-class': { member: true, use: 'new Enemy(16, 16).Update(1);' },
};

const indent = (text, spaces) => text.split('\n').map(line => (line ? ' '.repeat(spaces) + line : line)).join('\n');

/** A game folder with the pictures and sound the snippets name by default. */
function makeGame(folder, code) {
  fs.mkdirSync(path.join(folder, 'Resources'), { recursive: true });
  fs.mkdirSync(path.join(folder, 'Sounds'), { recursive: true });
  const targets = path.join(repo, 'SDK', 'SnesCS.targets');
  fs.writeFileSync(path.join(folder, 'SnippetGame.csproj'),
    `<Project Sdk="Microsoft.NET.Sdk">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n    <OutputType>Exe</OutputType>\n  </PropertyGroup>\n  <Import Project="${targets}" />\n</Project>\n`);
  fs.copyFileSync(path.join(repo, 'Templates', 'Game', 'Resources', 'mushroom.png'), path.join(folder, 'Resources', 'mushroom.png'));
  fs.copyFileSync(path.join(repo, 'Tests', 'Graphics', 'latin-font.png'), path.join(folder, 'Resources', 'font.png'));
  fs.copyFileSync(path.join(repo, 'Tests', 'Graphics', 'dynamic-frames.png'), path.join(folder, 'Resources', 'hero.png'));
  fs.copyFileSync(path.join(repo, 'Examples', 'TheCrossing', 'Audio', 'impact.wav'), path.join(folder, 'Sounds', 'jump.wav'));
  fs.writeFileSync(path.join(folder, 'Game.cs'), code);
}

function build(folder) {
  const result = childProcess.spawnSync('dotnet', ['build', '--nologo', '-v:q'], { cwd: folder, encoding: 'utf8', timeout: 600000 });
  const errors = (result.stdout || '').split('\n').filter(line => /error/i.test(line)).slice(0, 8).join('\n');
  assert.strictEqual(result.status, 0, `build failed in ${folder}\n${errors || result.stderr}`);
  const rom = path.join(folder, 'bin', 'Debug', 'net10.0', 'SnippetGame.sfc');
  assert.ok(fs.existsSync(rom), `no ROM in ${folder}`);
}

let failures = 0;
function test(name, body) {
  try { body(); console.log(`ok   ${name}`); }
  catch (error) { failures++; console.log(`FAIL ${name}\n     ${error.message.split('\n').join('\n     ')}`); }
}

const entries = Object.entries(snippets);
const work = fs.mkdtempSync(path.join(os.tmpdir(), 'snescs-snippets-'));

test('every snippet has a snes- prefix, a description and a place in this test', () => {
  const prefixes = entries.map(([, s]) => s.prefix);
  assert.strictEqual(new Set(prefixes).size, prefixes.length, 'two snippets share a prefix');
  for (const [name, snippet] of entries) {
    assert.match(snippet.prefix, /^snes-[a-z-]+$/, name);
    assert.ok(snippet.description && snippet.description.length > 20, `${name}: no description`);
    assert.ok(CONTEXT[snippet.prefix], `${snippet.prefix} is not in the CONTEXT table of test/snippets.js`);
  }
  assert.deepStrictEqual(Object.keys(CONTEXT).sort(), prefixes.slice().sort());
});

test('snes-game builds on its own', () => {
  const game = entries.find(([, s]) => s.prefix === 'snes-game')[1];
  const folder = path.join(work, 'whole');
  makeGame(folder, expand(game.body) + '\n');
  build(folder);
});

test('the other snippets build inside a game', () => {
  const methods = [];
  const members = [];
  const calls = [];
  for (const [, snippet] of entries) {
    const context = CONTEXT[snippet.prefix];
    if (context.file) continue;
    if (context.member) {
      members.push(expand(snippet.body));
      calls.push(context.use);
      continue;
    }
    const name = snippet.prefix.replace(/(^|-)([a-z])/g, (all, dash, letter) => letter.toUpperCase());
    // A loop snippet never ends: give it its own method, called last.
    methods.push(`    static void ${name}()\n    {\n${indent(context.body, 8)}\n${indent(expand(snippet.body), 8)}\n    }`);
    calls.push(`${name}();`);
  }
  calls.sort((a, b) => (a === 'SnesLoop();') - (b === 'SnesLoop();'));
  const code = `using SuperNes;\n\nstatic class Game\n{\n    static void Main()\n    {\n        SnesConsole.InitializeBlank();\n${indent(calls.join('\n'), 8)}\n    }\n\n${methods.join('\n\n')}\n}\n\n${members.join('\n\n')}\n`;
  const folder = path.join(work, 'parts');
  makeGame(folder, code);
  build(folder);
});

if (failures) {
  console.log(`\n${failures} test(s) failed. The test games are in ${work}`);
  process.exit(1);
}
fs.rmSync(work, { recursive: true, force: true });
console.log('\nAll tests passed');
