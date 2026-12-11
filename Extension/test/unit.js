// SPDX-License-Identifier: MPL-2.0
'use strict';
// Unit tests without VS Code. Run with any Node, or with VS Code's own runtime:
//   ELECTRON_RUN_AS_NODE=1 Code.exe test/unit.js
const assert = require('assert');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { cleanPath, findEmulator, buildLaunch, emulatorLabel } = require('../src/emulators');
const { isSnesProject, findOwningProject, findNewestRom } = require('../src/projects');

let failures = 0;
const tests = [];
// Tests run in order once all are declared, so a body may be async.
function test(name, body) {
  tests.push(async () => {
    try { await body(); console.log(`ok   ${name}`); }
    catch (error) { failures++; console.log(`FAIL ${name}\n     ${error.message}`); }
  });
}
const existsIn = files => candidate => files.includes(candidate);

test('pasted quotes are removed', () => {
  assert.strictEqual(cleanPath(' "C:\\Program Files\\Mesen\\Mesen.exe" '), 'C:\\Program Files\\Mesen\\Mesen.exe');
});

test('the setting wins over everything else', () => {
  const found = findEmulator({ configured: 'C:\\bsnes\\bsnes.exe', env: { MESEN_EXE: 'C:\\M\\Mesen.exe' }, platform: 'win32', homedir: 'C:\\Users\\a',
    exists: existsIn(['C:\\bsnes\\bsnes.exe', 'C:\\M\\Mesen.exe']) });
  assert.deepStrictEqual(found, { path: 'C:\\bsnes\\bsnes.exe', source: 'setting' });
});

test('a missing configured emulator is reported, not replaced', () => {
  const found = findEmulator({ configured: 'C:\\nope.exe', env: { MESEN_EXE: 'C:\\M\\Mesen.exe' }, platform: 'win32', homedir: '', exists: existsIn(['C:\\M\\Mesen.exe']) });
  assert.strictEqual(found.missing, true);
});

test('SNESCS_EMULATOR comes before MESEN_EXE', () => {
  const found = findEmulator({ configured: '', env: { SNESCS_EMULATOR: '/opt/ares', MESEN_EXE: '/opt/Mesen' }, platform: 'linux', homedir: '/home/a',
    exists: existsIn(['/opt/ares', '/opt/Mesen']) });
  assert.strictEqual(found.source, 'SNESCS_EMULATOR');
});

test('Windows: Mesen in Program Files is detected', () => {
  const found = findEmulator({ configured: '', env: { ProgramFiles: 'C:\\Program Files', PATH: '' }, platform: 'win32', homedir: '',
    exists: existsIn(['C:\\Program Files\\Mesen\\Mesen.exe']) });
  assert.deepStrictEqual(found, { path: 'C:\\Program Files\\Mesen\\Mesen.exe', source: 'install', name: 'Mesen' });
});

test('Linux: an emulator on the PATH is detected', () => {
  const found = findEmulator({ configured: '', env: { PATH: '/usr/local/bin:/usr/bin' }, platform: 'linux', homedir: '/home/a',
    exists: existsIn(['/usr/bin/snes9x-gtk']) });
  assert.deepStrictEqual(found, { path: '/usr/bin/snes9x-gtk', source: 'PATH', name: 'Snes9x' });
});

test('macOS: an application in /Applications is detected', () => {
  const found = findEmulator({ configured: '', env: { PATH: '/usr/bin' }, platform: 'darwin', homedir: '/Users/a',
    exists: existsIn(['/Applications/bsnes.app']) });
  assert.strictEqual(found.path, '/Applications/bsnes.app');
});

test('nothing found returns null', () => {
  assert.strictEqual(findEmulator({ configured: '', env: { PATH: '' }, platform: 'linux', homedir: '/home/a', exists: () => false }), null);
});

test('${rom} is replaced in the arguments', () => {
  const launch = buildLaunch('retroarch', ['-L', 'snes9x_libretro.so', '${rom}'], '/g/game.sfc', 'linux');
  assert.deepStrictEqual(launch, { command: 'retroarch', args: ['-L', 'snes9x_libretro.so', '/g/game.sfc'] });
});

test('the ROM is appended when ${rom} is absent', () => {
  assert.deepStrictEqual(buildLaunch('mesen', ['--fullscreen'], 'g.sfc', 'linux').args, ['--fullscreen', 'g.sfc']);
});

test('a macOS .app is opened through open -n -a', () => {
  assert.deepStrictEqual(buildLaunch('/Applications/Mesen.app', ['${rom}'], '/g.sfc', 'darwin'),
    { command: 'open', args: ['-n', '-a', '/Applications/Mesen.app', '--args', '/g.sfc'] });
});

test('the emulator label is short and readable', () => {
  assert.strictEqual(emulatorLabel({ path: 'C:\\x\\Mesen.exe', name: 'Mesen' }), 'Mesen');
  assert.strictEqual(emulatorLabel({ path: 'C:\\RetroArch\\retroarch.exe' }), 'retroarch');
  assert.strictEqual(emulatorLabel({ path: '/Applications/bsnes.app/' }), 'bsnes');
});

test('SnesCS projects are recognized', () => {
  assert.ok(isSnesProject('<PackageReference Include="SnesCS" Version="0.4.1" />'));
  assert.ok(isSnesProject('<Import Project="..\\SnesCS\\SDK\\SnesCS.targets" />'));
  assert.ok(!isSnesProject('<PackageReference Include="SnesCS.Templates" />'));
  assert.ok(!isSnesProject('<Project Sdk="Microsoft.NET.Sdk"></Project>'));
});

test('the closest project owns the open file', () => {
  const root = path.join('W', 'Root.csproj');
  const game = path.join('W', 'Game', 'Game.csproj');
  assert.strictEqual(findOwningProject(path.join('W', 'Game', 'Player.cs'), [root, game]), game);
  assert.strictEqual(findOwningProject(path.join('Other', 'x.cs'), [root, game]), null);
});

test('the newest ROM written after the build start is found', () => {
  const folder = fs.mkdtempSync(path.join(os.tmpdir(), 'snescs-'));
  const out = path.join(folder, 'bin', 'Debug', 'net10.0');
  fs.mkdirSync(out, { recursive: true });
  const old = path.join(out, 'old.sfc');
  fs.writeFileSync(old, '');
  fs.utimesSync(old, new Date(2000, 0, 1), new Date(2000, 0, 1));
  const since = Date.now() - 1000;
  assert.strictEqual(findNewestRom(folder, since), null);
  const rom = path.join(out, 'game.sfc');
  fs.writeFileSync(rom, '');
  assert.strictEqual(findNewestRom(folder, since), rom);
  fs.rmSync(folder, { recursive: true, force: true });
});


const { explanations, explanationFor, codeOf, toMarkdown } = require('../src/explanations');

test('every compiler error code SNES010-SNES018 has a complete explanation', () => {
  for (let n = 10; n <= 18; n++) {
    const code = `SNES0${n}`;
    const e = explanations[code];
    assert.ok(e, `${code} missing`);
    for (const field of ['title', 'short', 'why', 'doc']) assert.ok(e[field], `${code}.${field} missing`);
    assert.ok(Array.isArray(e.fix) && e.fix.length, `${code}.fix missing`);
  }
});

test('explanations are found from diagnostic codes in either form', () => {
  assert.strictEqual(codeOf({ code: 'SNES011' }), 'SNES011');
  assert.strictEqual(codeOf({ code: { value: 'SNES016', target: {} } }), 'SNES016');
  assert.ok(explanationFor({ code: 'SNES012' }));
  assert.strictEqual(explanationFor({ code: 'CS0103' }), null);
  assert.strictEqual(explanationFor({ code: 'SNES001' }), null);
});

test('the explanation page quotes the message and shows the example', () => {
  const md = toMarkdown('SNES015', explanations.SNES015, 'Recursive call outside the profile');
  assert.match(md, /^# SNES015: /);
  assert.match(md, /> Recursive call outside the profile/);
  assert.match(md, /```csharp\n[\s\S]+\n```/);
});

const { dotnetCandidates, parseSdkMajors, findDotnet, validateGameName } = require('../src/dotnet');

test('SDK majors are read from dotnet --list-sdks', () => {
  const out = '8.0.404 [C:\\Program Files\\dotnet\\sdk]\r\n10.0.405 [C:\\Program Files\\dotnet\\sdk]\r\n';
  assert.deepStrictEqual(parseSdkMajors(out), [8, 10]);
  assert.deepStrictEqual(parseSdkMajors(''), []);
});

test('dotnet is looked for on the PATH first, then in its install folders', () => {
  const win = dotnetCandidates({ platform: 'win32', env: { ProgramFiles: 'C:\\Program Files' }, homedir: 'C:\\Users\\a' });
  assert.strictEqual(win[0], 'dotnet');
  assert.ok(win.includes('C:\\Program Files\\dotnet\\dotnet.exe'));
  const mac = dotnetCandidates({ platform: 'darwin', env: {}, homedir: '/Users/a' });
  assert.ok(mac.includes('/usr/local/share/dotnet/dotnet'));
});

test('an old SDK is found but not ready; .NET 10 is ready even outside the PATH', async () => {
  const options = { platform: 'win32', env: { ProgramFiles: 'C:\\PF' }, homedir: 'C:\\U' };
  const old = await findDotnet(options, async () => '8.0.1 [x]');
  assert.strictEqual(old.ready, false);
  const fresh = await findDotnet(options, async command => {
    if (command === 'dotnet') throw new Error('ENOENT');
    return '10.0.100 [x]';
  });
  assert.strictEqual(fresh.ready, true);
  assert.strictEqual(fresh.onPath, false);
  assert.strictEqual(await findDotnet(options, async () => { throw new Error('ENOENT'); }), null);
});

test('game names must be usable as project names', () => {
  assert.strictEqual(validateGameName('MyGame2'), null);
  assert.ok(validateGameName(''));
  assert.ok(validateGameName('My game'));
  assert.ok(validateGameName('2Game'));
  assert.ok(validateGameName('Épée'));
});

const zlib = require('zlib');
const { analyze, decode, renderPreview, pngStrings, resolvePng, cssColor, swatch, crc32 } = require('../src/png');

/** An RGBA PNG; pixel(x, y) returns [r, g, b, a]. */
function makePng(width, height, pixel) {
  const rows = Buffer.alloc((width * 4 + 1) * height);
  for (let y = 0; y < height; y++)
    for (let x = 0; x < width; x++) rows.set(pixel(x, y), y * (width * 4 + 1) + 1 + x * 4);
  const chunk = (name, body) => {
    const head = Buffer.alloc(8); head.writeUInt32BE(body.length, 0); head.write(name, 4, 'ascii');
    const crc = Buffer.alloc(4); crc.writeUInt32BE(crc32(Buffer.concat([head.subarray(4), body])), 0);
    return Buffer.concat([head, body, crc]);
  };
  const ihdr = Buffer.alloc(13); ihdr.writeUInt32BE(width, 0); ihdr.writeUInt32BE(height, 4); ihdr[8] = 8; ihdr[9] = 6;
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', ihdr), chunk('IDAT', zlib.deflateSync(rows)), chunk('IEND', Buffer.alloc(0))]);
}
// Colour n of a test image: 8 steps apart, so each one is a different SNES colour.
const shade = n => [n * 8, 0, 0, 255];

test('15 opaque colours plus transparency are accepted', () => {
  const info = analyze(makePng(16, 8, x => x === 15 ? [0, 0, 0, 0] : shade(x)));
  assert.strictEqual(info.colors.length, 15);
  assert.strictEqual(info.transparent, 8);
  assert.deepStrictEqual(info.problems, []);
});

test('the 16th colour is reported at its pixel and 8x8 tile, like the compiler', () => {
  const info = analyze(makePng(16, 8, (x, y) => y === 0 ? shade(x) : shade(0)));
  assert.strictEqual(info.colors.length, 16);
  assert.match(info.problems[0].message, /pixel \(15,0\), 8 × 8 tile \(1,0\)/);
});

test('colours the SNES cannot tell apart count once', () => {
  const info = analyze(makePng(8, 8, x => [16 + (x & 7), 0, 0, 255]));
  assert.strictEqual(info.colors.length, 1);
  assert.strictEqual(cssColor(info.colors[0]), '#100000');
});

const { studioHtml, newProject, newSoundProject, validateMusicName, findMusicFiles, findSoundFiles, projectFromMidi, embeddedProject, embeddedSound, madeByStudio } = require('../src/studioFiles');

test('the musics of a game are found, with whether they are in the game', () => {
  const game = fs.mkdtempSync(path.join(os.tmpdir(), 'snescs-music-'));
  for (const dir of ['Music', 'Sounds', 'bin/Debug', '.vscode']) fs.mkdirSync(path.join(game, dir), { recursive: true });
  for (const file of ['Music/Theme.studiosnes.json', 'Music/Theme.bank.json', 'Sounds/Coin.studiosnes.json', 'bin/Debug/Old.studiosnes.json', '.vscode/Hidden.studiosnes.json', 'Music/Theme.mid', 'Music/Old.mid', 'Music/Old.bank.json'])
    fs.writeFileSync(path.join(game, file), '{}');
  const found = findMusicFiles(game);
  assert.deepStrictEqual(found.map(m => [m.name, m.folder, m.exported, m.project]), [['Coin', 'Sounds', false, true], ['Old', 'Music', true, false], ['Theme', 'Music', true, true]]);
  assert.strictEqual(found[2].file, path.join(game, 'Music', 'Theme.studiosnes.json'));
  assert.deepStrictEqual(findMusicFiles(path.join(game, 'missing')), []);
  fs.rmSync(game, { recursive: true, force: true });
});
// Git may check the page out with CRLF line ends (Windows CI): the tests read it with LF.
const studioPage = fs.readFileSync(path.join(__dirname, '..', 'media', 'studio', 'studio.html'), 'utf8').replace(/\r\n/g, '\n');
/** The validate() function of the studio page, run outside the browser. */
function studioValidate() {
  const script = /<script>([\s\S]*)<\/script>/.exec(studioPage)[1];
  const waves = /const waves = (\[[^\]]*\])/.exec(script)[1];
  const body = /function validate\(q\) \{[\s\S]*?\n      \}\n/.exec(script)[0];
  return new Function(`const waves = ${waves}; ${body}; return validate;`)();
}

test('the studio page runs only its own script in the webview', () => {
  const html = studioHtml(studioPage, 'vscode-resource:', 'abc123');
  assert.match(html, /<meta http-equiv="Content-Security-Policy" content="default-src 'none'; [^"]*script-src 'nonce-abc123'"/);
  assert.strictEqual((html.match(/<script nonce="abc123">/g) || []).length, (studioPage.match(/<script>/g) || []).length);
  assert.ok(!/<script>/.test(html));
  assert.ok(!/https?:\/\//.test(studioPage.replace(/http:\/\/www\.w3\.org\/2000\/svg/g, '')), 'the studio loads something from the network');
  assert.match(studioPage, /<html lang="en">/);
});

test('a new music is a project the studio accepts', () => {
  const validate = studioValidate();
  assert.strictEqual(validate(newProject('Forest')), true);
  assert.strictEqual(validate({ ...newProject('Forest'), tempo: 500 }), false);
  assert.strictEqual(validate({ format: 'Other' }), false);
  assert.strictEqual(validateMusicName('Forest 2'), null);
  assert.ok(validateMusicName('../Forest'));
  assert.ok(validateMusicName(''));
});

/** The studio's own MIDI export, run on a project: what Export MIDI and Export to the game write. */
function studioMidi(project) {
  const script = /<script>([\s\S]*)<\/script>/.exec(studioPage)[1];
  const take = name => new RegExp(`function ${name}\\([^)]*\\) \\{[\\s\\S]*?\\n      \\}\\n`).exec(script)[0];
  return Buffer.from(new Function('p', `${take('events')}${take('midi')}; return midi(events());`)(project));
}

/** A project with notes: a held flute across bars, a bass line and a drum, bars reused. */
function songProject() {
  const project = newProject('Round trip');
  project.tempo = 96;
  project.instruments[0].wave = 'saw';
  project.patterns = [
    { name: 'A', notes: [{ track: 0, step: 0, pitch: 72, duration: 16 }, { track: 1, step: 0, pitch: 48, duration: 2 }, { track: 2, step: 4, pitch: 48, duration: 1 }] },
    { name: 'B', notes: [{ track: 0, step: 2, pitch: 76, duration: 6 }, { track: 1, step: 8, pitch: 43, duration: 4 }] },
  ];
  project.order = [0, 1, 0, 0];
  return project;
}

test('the studio hears the BRR compression of the compiler', () => {
  const script = /<script>([\s\S]*)<\/script>/.exec(studioPage)[1];
  const body = /function brr\(a\) \{[\s\S]*?\n      \}\n/.exec(script)[0];
  const brr = new Function('clamp', `${body}; return brr;`)((v, a, b) => Math.min(b, Math.max(a, v)));
  const play = ints => [...brr(Float32Array.from(ints, v => v / 32767))].map(v => Math.round(v * 32767));
  // Small peaks fit 4 bits as they are (shift 0).
  assert.deepStrictEqual(play([0, 7, -8, 3]), [0, 7, -8, 3]);
  // Peaks of 100 need a shift of 4 (steps of 16); halves round to even, as .NET does.
  assert.deepStrictEqual(play([100, 24, 40, -100, 8]), [96, 32, 32, -96, 0]);
  // Each block of 16 samples has its own shift.
  assert.deepStrictEqual(play([...Array(16).fill(1000), 5]), [...Array(16).fill(1024), 5]);
  // Loud samples clip at 7 << 12 = 28672, the most the compiler's 4 bits can hold.
  assert.deepStrictEqual(play([32767, -32767]), [28672, -32768]);
  assert.match(script, /const KEY_OFF = 0\.008;/);
});

test('the studio counts audio memory as the compiler lays it out', () => {
  const compiler = fs.readFileSync(path.join(__dirname, '..', '..', 'Compiler', 'Resources', 'AudioCompiler.cs'), 'utf8');
  // Samples start after the driver page and the DSP directory ($0200 + $500), end below
  // the IPL window ($FFC0) without echo, after the 9-byte built-in instrument.
  assert.match(compiler, /new byte\[0x500\]/);
  assert.match(compiler, /steps == 0 \? 0xffc0/);
  const script = /<script>([\s\S]*)<\/script>/.exec(studioPage)[1];
  assert.strictEqual(Number(/const AUDIO_RAM = (\d+);/.exec(script)[1]), 0xffc0 - 0x700 - 9);
  assert.match(script, /Math\.ceil\(s\.pcm\.length \/ 16\) \* 9/);
});

test('a MIDI the studio exported opens again as the same project', () => {
  const project = songProject();
  const midi = studioMidi(project);
  assert.strictEqual(midi.subarray(0, 4).toString(), 'MThd');
  const back = projectFromMidi(midi, 'Other name');
  assert.strictEqual(back.embedded, true);
  assert.deepStrictEqual(back.project, project);
  assert.deepStrictEqual(embeddedProject(midi), project);
});

test('the notes of any MIDI become a project the studio accepts', () => {
  const project = songProject();
  // The same MIDI without the hidden project, as another program would write it.
  const midi = studioMidi(project);
  const at = midi.indexOf(Buffer.from('StudioSNES')) - 6; // delta 0, FF 7F, length (2 bytes), then 7D 'StudioSNES'
  assert.strictEqual(midi[at + 1], 0xff);
  const length = (midi[at + 3] & 127) * 128 + midi[at + 4];
  const plain = Buffer.concat([midi.subarray(0, at), midi.subarray(at + 5 + length)]);
  plain.writeUInt32BE(plain.length - 22, 18);
  assert.strictEqual(embeddedProject(plain), null);
  const bank = [{ Wave: 'Lead.wav', Root: 72 }, { Wave: 'Bass.wav', Root: 50 }, { Wave: 'Percussion.wav', Root: 48 }];
  const { project: imported, embedded } = projectFromMidi(plain, 'Imported', bank);
  assert.strictEqual(embedded, false);
  assert.strictEqual(studioValidate()(imported), true);
  assert.strictEqual(imported.tempo, 96);
  assert.deepStrictEqual(imported.instruments.map(i => [i.name, i.wave, i.root]), [['Lead', 'triangle', 72], ['Bass', 'square', 50], ['Percussion', 'noise', 48]]);
  assert.deepStrictEqual(imported.order, [0, 1, 0, 0]);
  const notes = q => q.order.flatMap((id, bar) => q.patterns[id].notes.map(n => [bar, n.track, n.step, n.pitch, n.duration].join(':'))).sort();
  assert.deepStrictEqual(notes(imported), notes(project));
  assert.throws(() => projectFromMidi(Buffer.from('not a midi'), 'x'), /not a MIDI file/);
});

test('palette squares use a style the VS Code hover keeps', () => {
  // The pattern VS Code applies to <span style> in Markdown hovers (markdownRenderer).
  const allowed = /^(color\:(#[0-9a-fA-F]+|var\(--vscode(-[a-zA-Z0-9]+)+\));)?(background-color\:(#[0-9a-fA-F]+|var\(--vscode(-[a-zA-Z0-9]+)+\));)?(display\:inline-block;)?(border-radius:[0-9]+px;)?$/;
  const style = /style="([^"]*)"/.exec(swatch(0x7fff))[1];
  assert.ok(allowed.test(style), style);
  assert.match(style, /background-color:#ffffff;/);
});

test('half transparency and sizes that are not multiples of 8 are reported', () => {
  const half = analyze(makePng(8, 8, (x, y) => x === 2 && y === 3 ? [0, 0, 0, 128] : shade(1)));
  assert.match(half.problems[0].message, /Pixel \(2,3\).*half-transparent/);
  assert.match(analyze(makePng(12, 8, () => shade(1))).problems[0].message, /multiples of 8: 12 × 8/);
  assert.match(analyze(Buffer.from('not a png')).problems[0].message, /not a valid PNG/);
});

test('the SDK palette test image gives the same pixel as the compiler', () => {
  const file = path.join(__dirname, '..', '..', 'SnesCS', 'Tests', 'Graphics', 'PaletteOverflow.png');
  if (!fs.existsSync(file)) return;
  assert.match(analyze(fs.readFileSync(file)).problems[0].message, /pixel \(15,0\), 8 × 8 tile \(1,0\)/);
});

test('the preview is a valid PNG enlarged without smoothing', () => {
  const info = analyze(makePng(8, 8, x => shade(x)));
  const preview = decode(renderPreview(info, 4));
  assert.strictEqual(preview.width, 32);
  assert.strictEqual(preview.pixels[0], preview.pixels[3]);
  assert.notStrictEqual(preview.pixels[3], preview.pixels[4]);
});

test('PNG strings are found in C# lines', () => {
  const line = '        Graphics.LoadImage("Resources/Player.png"); var s = $"{x}.png"; LoadSprite(@"Hero.PNG");';
  assert.deepStrictEqual(pngStrings(line).map(s => s.value), ['Resources/Player.png', 'Hero.PNG']);
  assert.strictEqual(line.slice(pngStrings(line)[0].start, pngStrings(line)[0].end), '"Resources/Player.png"');
});

test('PNG paths resolve like the compiler: relative path, or bare name in the project or Resources', () => {
  const project = path.join('C:', 'game');
  const files = [path.join(project, 'Resources', 'Hero.png'), path.join(project, 'Sprites', 'Enemy.png')];
  const exists = f => files.includes(f);
  assert.strictEqual(resolvePng(project, 'Hero.png', exists), files[0]);
  assert.strictEqual(resolvePng(project, 'Sprites/Enemy.png', exists), files[1]);
  assert.strictEqual(resolvePng(project, '../Enemy.png', exists), null);
  assert.strictEqual(resolvePng(project, 'Enemy.png', exists), null);
});

const { projectRegion, buildRegion, withRegion } = require('../src/projects');

test('the region switch writes <SnesRegion> in the .csproj and keeps the rest of the file', () => {
  const template = '<Project Sdk="Microsoft.NET.Sdk">\r\n  <PropertyGroup>\r\n    <TargetFramework>net10.0</TargetFramework>\r\n  </PropertyGroup>\r\n</Project>\r\n';
  const pal = withRegion(template, 'PAL');
  assert.strictEqual(pal, '<Project Sdk="Microsoft.NET.Sdk">\r\n  <PropertyGroup>\r\n    <SnesRegion>PAL</SnesRegion>\r\n    <TargetFramework>net10.0</TargetFramework>\r\n  </PropertyGroup>\r\n</Project>\r\n');
  assert.strictEqual(projectRegion(pal), 'PAL');
  assert.strictEqual(withRegion(pal, 'NTSC'), pal.replace('PAL', 'NTSC'), 'the existing property is changed, not added twice');
  assert.strictEqual(withRegion(pal, 'PAL'), pal);
  const tabs = '<Project>\n\t<PropertyGroup>\n\t\t<A>1</A>\n\t</PropertyGroup>\n</Project>';
  assert.strictEqual(withRegion(tabs, 'PAL'), '<Project>\n\t<PropertyGroup>\n\t\t<SnesRegion>PAL</SnesRegion>\n\t\t<A>1</A>\n\t</PropertyGroup>\n</Project>');
  const bare = '<Project Sdk="Microsoft.NET.Sdk">\n  <Import Project="x.targets" />\n</Project>\n';
  assert.strictEqual(projectRegion(withRegion(bare, 'PAL')), 'PAL');
  assert.match(withRegion(bare, 'PAL'), /<Project Sdk="Microsoft.NET.Sdk">\n  <PropertyGroup>\n    <SnesRegion>PAL<\/SnesRegion>\n  <\/PropertyGroup>\n  <Import/);
});

test('the project region comes from <SnesRegion>, NTSC by default', () => {
  assert.strictEqual(projectRegion('<Project><PropertyGroup><SnesRegion>PAL</SnesRegion></PropertyGroup></Project>'), 'PAL');
  assert.strictEqual(projectRegion('<SnesRegion> ntsc </SnesRegion>'), 'NTSC');
  assert.strictEqual(projectRegion('<Project></Project>'), 'NTSC');
});

test('a region chosen in the extension is always passed to dotnet build', () => {
  const pal = '<SnesRegion>PAL</SnesRegion>';
  assert.deepStrictEqual(buildRegion('project', pal), { region: 'PAL', override: false, own: 'PAL' });
  assert.deepStrictEqual(buildRegion('NTSC', pal), { region: 'NTSC', override: true, own: 'PAL' });
  assert.deepStrictEqual(buildRegion('PAL', pal), { region: 'PAL', override: true, own: 'PAL' });
});

const { findBudgetFile, gauges, formatBytes, bar, level } = require('../src/budget');
// The report written by the compiler for Mushroom Quest.
const mushroomReport = {
  version: 1, cartridge: 'Standard', region: 'PAL',
  rom: { used: 290572, size: 524288, limit: 4194304, parts: { code: 99114, graphics: 94848, levels: 75726, audio: 19121, text: 3763, other: 0 } },
  variables: { used: 3068, limit: 5088 },
  stack: { used: 300, limit: 4060 },
  audio: { used: 18281, limit: 65536, banks: 1 },
};

test('sizes are written in KB and MB', () => {
  assert.strictEqual(formatBytes(300), '300 bytes');
  assert.strictEqual(formatBytes(3068), '3 KB');
  assert.strictEqual(formatBytes(1536), '1.5 KB');
  assert.strictEqual(formatBytes(4194304), '4 MB');
});

test('gauges fill and change colour at 75 % and 90 %', () => {
  assert.strictEqual(bar(0.6), '██████░░░░');
  assert.strictEqual(bar(1.4), '██████████');
  assert.deepStrictEqual([level(0.5), level(0.8), level(0.95)], ['ok', 'warn', 'full']);
});

test('the report gives four gauges and the cartridge contents, without empty parts', () => {
  const list = gauges(mushroomReport);
  assert.deepStrictEqual(list.map(g => `${g.id} ${g.percent}`), ['rom 7', 'variables 60', 'stack 7', 'audio 28']);
  assert.deepStrictEqual(list[0].parts.map(p => p.label), ['Code', 'Graphics', 'Levels', 'Sound', 'Text']);
  assert.strictEqual(list[1].detail, '3,068 bytes of 5,088 bytes');
  const noAudio = gauges({ ...mushroomReport, audio: null });
  assert.strictEqual(noAudio.length, 3);
});

test('the newest budget report is found under obj', () => {
  const folder = fs.mkdtempSync(path.join(os.tmpdir(), 'snescs-budget-'));
  assert.strictEqual(findBudgetFile(folder), null);
  for (const config of ['Debug', 'Release']) {
    const dir = path.join(folder, 'obj', config, 'net10.0');
    fs.mkdirSync(dir, { recursive: true });
    fs.writeFileSync(path.join(dir, 'snes-budget.json'), '{}');
  }
  const debug = path.join(folder, 'obj', 'Debug', 'net10.0', 'snes-budget.json');
  fs.utimesSync(debug, new Date(), new Date(Date.now() + 5000));
  assert.strictEqual(findBudgetFile(folder).path, debug);
  fs.rmSync(folder, { recursive: true, force: true });
});

const { renderBody, renderPage } = require('../src/panelHtml');
const panelState = {
  empty: false, projects: [{ id: 'C:/game/<a>.csproj', name: 'Game <b>', folder: '' }], current: 'C:/game/<a>.csproj', name: 'Game <b>', folder: '',
  busy: null, lastBuild: null, region: { active: 'PAL', fromProject: true, own: 'PAL' },
  budget: { time: '14:32', region: 'PAL', gauges: gauges(mushroomReport) },
  emulator: { ok: true, name: 'Mesen', detail: 'Detected automatically' },
};

test('the panel escapes names and shows play, the region and the gauges', () => {
  const html = renderBody(panelState);
  assert.ok(html.includes('Game &lt;b&gt;') && !html.includes('Game <b>'));
  assert.ok(html.includes('&quot;type&quot;:&quot;play&quot;'));
  assert.ok(/class="seg on"[^>]*>.*?<b>PAL<\/b>/.test(html), 'PAL is not selected');
  assert.strictEqual((html.match(/class="gauge /g) || []).length, 4);
  assert.ok(html.includes('class="gauge full"') === false);
  assert.ok(!html.includes('<select'), 'one game: no list');
});

test('the panel shows the build in progress, a failed build, the empty budget and the empty folder', () => {
  const html = renderBody({ ...panelState, busy: 'build', lastBuild: { ok: false }, budget: null });
  assert.ok(html.includes('Building…') && html.includes('play busy'));
  assert.ok(html.includes('Show errors'));
  assert.ok(html.includes('Run your game once'));
  assert.ok(renderBody({ empty: true }).includes('Create a new game'));
  assert.ok(renderBody({ ...panelState, budget: null, lastBuild: { ok: true, kind: 'Debug', region: 'PAL', time: '9:00' } }).includes('does not measure the budget yet'));
  assert.ok(renderPage(panelState, 'n0nce', 'vscode-resource:').includes("script-src 'nonce-n0nce'"));
});

const { projectSdkVersion, compareVersions, latestStable, sdkStatus, withSdkVersion, fetchLatest } = require('../src/sdkVersion');
const oldProject = '<Project Sdk="Microsoft.NET.Sdk">\r\n  <ItemGroup>\r\n    <PackageReference Include="Other" Version="1.0.0" />\r\n    <PackageReference Include="SnesCS" Version="0.4.1" />\r\n  </ItemGroup>\r\n</Project>\r\n';

test('the SnesCS version is read from the package reference, in either attribute order', () => {
  assert.strictEqual(projectSdkVersion(oldProject), '0.4.1');
  assert.strictEqual(projectSdkVersion('<PackageReference Version="0.5.0" Include="SnesCS"/>'), '0.5.0');
  assert.strictEqual(projectSdkVersion('<Import Project="../SDK/SnesCS.targets" />'), null, 'game built from the sources');
  assert.strictEqual(projectSdkVersion('<PackageReference Include="SnesCS" Version="$(SnesVersion)" />'), null);
  assert.strictEqual(projectSdkVersion('<PackageReference Include="SnesCS.Extra" Version="0.1.0" />'), null);
});

test('versions compare by number and previews are left out', () => {
  assert.ok(compareVersions('0.4.1', '0.5.0') < 0);
  assert.ok(compareVersions('0.10.0', '0.9.9') > 0);
  assert.strictEqual(compareVersions('1.0', '1.0.0'), 0);
  assert.strictEqual(latestStable(['0.2.1', '0.4.1', '0.10.0', '0.5.0', '1.0.0-beta']), '0.10.0');
  assert.strictEqual(latestStable([]), null);
});

test('the notice appears only when NuGet has a newer version', () => {
  assert.deepStrictEqual(sdkStatus(oldProject, '0.5.0'), { version: '0.4.1', latest: '0.5.0' });
  assert.strictEqual(sdkStatus(oldProject, '0.4.1'), null);
  assert.strictEqual(sdkStatus(oldProject, null), null, 'offline');
  assert.strictEqual(sdkStatus('<Import Project="SnesCS.targets" />', '0.5.0'), null);
});

test('the update changes only the SnesCS version', () => {
  const updated = withSdkVersion(oldProject, '0.5.0');
  assert.strictEqual(updated, oldProject.replace('Version="0.4.1"', 'Version="0.5.0"'));
  assert.ok(updated.includes('Include="Other" Version="1.0.0"'));
});

test('the latest version comes from the NuGet list, and nothing when offline', async () => {
  assert.strictEqual(await fetchLatest(() => Promise.resolve({ versions: ['0.4.1', '0.5.0'] })), '0.5.0');
  assert.strictEqual(await fetchLatest(() => Promise.reject(new Error('offline'))), null);
});

test('the panel shows the update notice with its button', () => {
  const html = renderBody({ ...panelState, sdk: { version: '0.4.1', latest: '0.5.0' } });
  assert.ok(html.includes('SnesCS 0.5.0 is available') && html.includes('uses 0.4.1'));
  assert.ok(html.includes('&quot;type&quot;:&quot;updateSdk&quot;'));
  assert.ok(!renderBody(panelState).includes('is available'), 'no notice without a newer version');
});

const { STEPS, nextStep, celebration, newlyDone } = require('../src/progress');

test('the guide steps match the walkthrough, each with its done twin', () => {
  const steps = require('../package.json').contributes.walkthroughs[0].steps;
  assert.deepStrictEqual(steps.filter(s => !s.id.endsWith('Done')).map(s => s.id), STEPS.map(s => s.id));
  for (const step of STEPS) {
    const todo = steps.find(s => s.id === step.id);
    const done = steps.find(s => s.id === `${step.id}Done`);
    assert.ok(done, `${step.id} has no done twin`);
    const key = todo.completionEvents[0].replace('onContext:', '');
    assert.strictEqual(todo.when, `!${key}`);
    assert.strictEqual(done.when, key);
    assert.deepStrictEqual(done.completionEvents, todo.completionEvents);
    assert.ok(!/[✅✔]/.test(done.title), `${step.id}: VS Code already draws the check mark of a done step`);
    assert.ok(fs.existsSync(path.join(__dirname, '..', done.media.image)));
  }
});

test('a step just done names the next step still to do', () => {
  assert.deepStrictEqual(celebration('dotnet', {}), { text: '✅ .NET 10 is installed! Next step: install a Super NES emulator.', button: 'Next step', next: 'emulator' });
  assert.strictEqual(celebration('dotnet', { emulator: true }).next, 'newGame', 'an emulator already found is skipped');
  assert.deepStrictEqual(celebration('error', { dotnet: true, emulator: true, newGame: true, play: true }).next, 'music');
  const last = celebration('music', { dotnet: true, emulator: true, newGame: true, play: true, error: true });
  assert.strictEqual(last.next, null);
  assert.match(last.text, /finished the Get started guide/);
  assert.strictEqual(nextStep({ dotnet: true }).id, 'emulator');
  assert.deepStrictEqual(newlyDone({ dotnet: false, emulator: true }, { dotnet: true, emulator: true }), ['dotnet']);
});

const profiler = require('../src/profiler');
const sampleCode = {
  methods: [
    { method: 'Game.Main', code: 100, address: 0x8100 },
    { method: 'Player.Update', code: 50, address: 0x8200 },
    { method: 'Player..ctor', code: 20, address: 0x8300 },
    { method: 'SuperNes.Graphics.DrawSprite', code: 40, address: 0x8400 },
    { method: 'Unused.Method', code: 10, address: -1 },
  ],
  natives: [{ label: 'frame', address: 0x8000 }, { label: 'pad_wait', address: 0x8012 }, { label: 'upload', address: 0x801c }],
};

test('the measure watches each game method, the SDK and the wait loop apart', () => {
  const watch = profiler.plan(sampleCode);
  assert.deepStrictEqual(watch.wait, { start: 0x8000, end: 0x801b, resume: 0x8012 });
  assert.deepStrictEqual(watch.methods.map(m => [m.method, m.start, m.end]),
    [['Game.Main', 0x8100, 0x8163], ['Player.Update', 0x8200, 0x8231], ['Player..ctor', 0x8300, 0x8313]]);
  // The other ranges cover everything else, once.
  assert.deepStrictEqual(watch.others[0], [0, 0x7fff]);
  assert.deepStrictEqual(watch.others[1], [0x801c, 0x80ff]);
  assert.deepStrictEqual(watch.others[watch.others.length - 1], [0x8314, 0xffffff]);
  const lua = profiler.luaScript(watch);
  assert.match(lua, /on\(33024, 33123, 1\)/);
  assert.match(lua, /on\(32768, 32768, WAIT\)/);
  assert.match(lua, /on\(32786, 32786, WAIT\)/);
  assert.strictEqual(profiler.plan({ methods: [], natives: [] }), null, 'no wait routine, no measure');
});

test('the measure gives milliseconds per frame, with the SDK calls in the method that made them', () => {
  const watch = profiler.plan(sampleCode);
  // PAL: 21,281,370 cycles per second, so 425,627.4 cycles per 20 ms frame.
  const output = profiler.parseOutput('method 2 4256274 2128137\r\nmethod 1 2128137 0\nsdk 2128137\nwait 34050192\nframes 100\nnoise');
  const summary = profiler.summarize(watch, output, 'PAL');
  assert.strictEqual(summary.frameMs, 20);
  const round = value => Math.round(value * 100) / 100;
  assert.deepStrictEqual(summary.methods.map(m => [m.name, round(m.ms), round(m.sdkMs)]), [['Player.Update', 3, 1], ['Game.Main', 1, 0]]);
  assert.strictEqual(round(summary.busyMs), 4);
  assert.strictEqual(round(summary.freeMs), 16);
  assert.strictEqual(round(summary.load), 0.2);
  assert.strictEqual(profiler.summarize(watch, profiler.parseOutput(''), 'PAL'), null);
  assert.strictEqual(profiler.summarize(watch, output, 'NTSC').region, 'NTSC');
});

test('method names are readable and only Mesen can measure', () => {
  assert.strictEqual(profiler.displayName('Player..ctor'), 'new Player');
  assert.strictEqual(profiler.displayName('Player.get_Speed'), 'Player.Speed');
  assert.strictEqual(profiler.displayName('Game.Main'), 'Game.Main');
  assert.ok(profiler.isMesen('C:\\Program Files\\Mesen\\Mesen.exe'));
  assert.ok(profiler.isMesen('/Applications/Mesen.app/'));
  assert.ok(!profiler.isMesen('/usr/bin/snes9x-gtk'));
  assert.strictEqual(profiler.mesenProgram('/Applications/Mesen.app', 'darwin'), '/Applications/Mesen.app/Contents/MacOS/Mesen');
  assert.strictEqual(profiler.mesenProgram('C:\\Mesen\\Mesen.exe', 'win32'), 'C:\\Mesen\\Mesen.exe');
});

test('a method is found at its declaration, not at a call', () => {
  const files = [
    { file: 'Game.cs', text: 'static class Game\n{\n    static void Main()\n    {\n        player.Update(pad);\n    }\n}' },
    { file: 'Player.cs', text: 'sealed class Player\n{\n    public int Speed => 2;\n    public Player(int x)\n    {\n        Update(0);\n    }\n\n    public void Update(int pad)\n    {\n    }\n}' },
  ];
  assert.deepStrictEqual(profiler.findMethod('Player.Update', files), { file: 'Player.cs', line: 8 });
  assert.deepStrictEqual(profiler.findMethod('Player..ctor', files), { file: 'Player.cs', line: 3 });
  assert.deepStrictEqual(profiler.findMethod('Player.get_Speed', files), { file: 'Player.cs', line: 2 });
  assert.deepStrictEqual(profiler.findMethod('Game.Main', files), { file: 'Game.cs', line: 2 });
  assert.strictEqual(profiler.findMethod('Enemy.Update', files), null);
});

test('the panel shows the time per frame and links each method to its code', () => {
  const none = renderBody(panelState);
  assert.ok(none.includes('Time per frame') && none.includes('&quot;type&quot;:&quot;measure&quot;'));
  const profile = { region: 'PAL', frames: 300, frameMs: 20, busyMs: 22, freeMs: 0, load: 1.1, time: '10:00',
    methods: [{ method: 'Player.Update', name: 'Player.Update', ms: 12.5, sdkMs: 2 }] };
  const html = renderBody({ ...panelState, profile });
  assert.ok(html.includes('22 ms of 20 ms'));
  assert.ok(html.includes('class="verdict full"') && html.includes('misses frames'));
  assert.ok(html.includes('&quot;type&quot;:&quot;openMethod&quot;,&quot;method&quot;:&quot;Player.Update&quot;'));
  assert.ok(html.includes('12.5 ms') && html.includes('over 6 seconds'));
  assert.ok(renderBody({ ...panelState, profile, busy: 'profile' }).includes('Measuring…'));
  assert.ok(renderBody({ ...panelState, profileNeedsMesen: true }).includes('runs the game in Mesen'));
});

test('the panel lists the musics of the game and creates one', () => {
  const none = renderBody({ ...panelState, music: [] });
  assert.ok(none.includes('Create a music') && none.includes('&quot;type&quot;:&quot;newMusic&quot;'));
  const html = renderBody({ ...panelState, music: [
    { file: 'C:\\Game\\Music\\Theme.studiosnes.json', name: 'Theme', folder: 'Music', exported: true },
    { file: 'C:\\Game\\Music\\<Boss>.studiosnes.json', name: '<Boss>', folder: 'Music', exported: false },
  ] });
  assert.ok(html.includes('New music') && html.includes('in the game') && html.includes('not exported'));
  assert.ok(html.includes('&quot;type&quot;:&quot;openMusic&quot;,&quot;file&quot;:&quot;C:\\\\Game\\\\Music\\\\Theme.studiosnes.json&quot;'));
  assert.ok(html.includes('&lt;Boss&gt;') && !html.includes('<Boss>'));
  assert.ok(!html.includes('class="where"'), 'the usual Music folder is shown');
  assert.ok(renderBody({ ...panelState, music: [{ file: 'b', name: 'Old', folder: 'Music', exported: true, project: false }] }).includes('MIDI only'));
  assert.ok(renderBody({ ...panelState, music: [{ file: 'a', name: 'Jump', folder: 'Sounds', exported: false }] }).includes('<span class="where">Sounds</span>'));
});

/** The studio's own WAV export of an instrument: what Sound effect to the game writes. */
function studioWav(instrument) {
  const script = /<script>([\s\S]*)<\/script>/.exec(studioPage)[1];
  const take = name => new RegExp(`function ${name}\\([^)]*\\) \\{[\\s\\S]*?\\n      \\}\\n`).exec(script)[0];
  // A short silence stands for the sound: only the chunks around it matter here.
  return Buffer.from(new Function('i', `const SR = 32000, clamp = (v, a, b) => Math.min(b, Math.max(a, v)); ${take('pcmFile')}${take('wavFile')}; return wavFile(new Float32Array(64), null, i.root, JSON.stringify(i));`)(instrument));
}

test('a new sound effect is a project the studio accepts, named after the sound', () => {
  const validate = studioValidate();
  const project = newSoundProject('Jump');
  assert.strictEqual(validate(project), true);
  assert.strictEqual(project.sound, true);
  assert.deepStrictEqual([project.instruments.length, project.instruments[0].name, project.instruments[0].mode], [1, 'Jump', 'once']);
  assert.strictEqual(newSoundProject('A'.repeat(64)).instruments[0].name.length, 40);
  assert.strictEqual(validate(newSoundProject('A'.repeat(64))), true);
  assert.strictEqual(validateMusicName('', 'sound effect'), 'Give the sound effect a name.');
});

test('a WAV of the studio gives back its instrument, another WAV does not', () => {
  const flute = newProject('').instruments[0];
  const data = studioWav({ ...flute, name: 'Flute' });
  assert.deepStrictEqual(embeddedSound(data), { ...flute, name: 'Flute' });
  const project = newSoundProject('Coin', embeddedSound(data));
  assert.strictEqual(project.instruments[0].name, 'Coin');
  assert.strictEqual(project.instruments[0].wave, flute.wave);
  assert.strictEqual(studioValidate()(project), true);
  // The same file without the LIST chunk: a WAV made elsewhere.
  const plain = Buffer.from(data.subarray(0, data.readUInt32LE(40) + 44));
  plain.writeUInt32LE(plain.length - 8, 4);
  assert.strictEqual(embeddedSound(plain), null);
  assert.strictEqual(embeddedSound(Buffer.from('not a wav')), null);
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'snescs-wav-'));
  fs.writeFileSync(path.join(dir, 'a.wav'), data);
  fs.writeFileSync(path.join(dir, 'b.wav'), plain);
  assert.deepStrictEqual([madeByStudio(path.join(dir, 'a.wav')), madeByStudio(path.join(dir, 'b.wav')), madeByStudio(path.join(dir, 'c.wav'))], [true, false, false]);
  fs.rmSync(dir, { recursive: true, force: true });
});

test('the sound effects of a game are found apart from the musics', () => {
  const game = fs.mkdtempSync(path.join(os.tmpdir(), 'snescs-sounds-'));
  for (const dir of ['Music', 'Sounds', 'Assets', 'bin/Debug/Sounds']) fs.mkdirSync(path.join(game, dir), { recursive: true });
  const sound = JSON.stringify(newSoundProject('Jump'));
  const studio = studioWav({ ...newProject('').instruments[2], name: 'Hit' });
  fs.writeFileSync(path.join(game, 'Sounds', 'Jump.studiosnes.json'), sound);
  fs.writeFileSync(path.join(game, 'Sounds', 'Jump.wav'), studio);
  fs.writeFileSync(path.join(game, 'Sounds', 'Coin.studiosnes.json'), sound);
  fs.writeFileSync(path.join(game, 'Sounds', 'Hit.wav'), studio);
  fs.writeFileSync(path.join(game, 'Sounds', 'Door.wav'), 'RIFF');
  fs.writeFileSync(path.join(game, 'Assets', 'Ambience.wav'), 'RIFF');
  fs.writeFileSync(path.join(game, 'bin', 'Debug', 'Sounds', 'Old.wav'), studio);
  fs.writeFileSync(path.join(game, 'Music', 'Theme.studiosnes.json'), JSON.stringify(newProject('Theme')));
  assert.deepStrictEqual(findSoundFiles(game).map(s => [s.name, s.folder, s.project, s.exported, s.studio]), [
    ['Coin', 'Sounds', true, false, true],
    ['Door', 'Sounds', false, true, false],
    ['Hit', 'Sounds', false, true, true],
    ['Jump', 'Sounds', true, true, true],
  ]);
  assert.deepStrictEqual(findMusicFiles(game).map(m => m.name), ['Theme']);
  fs.rmSync(game, { recursive: true, force: true });
});

test('the panel lists the sound effects and opens only those of the studio', () => {
  const none = renderBody({ ...panelState, sounds: [] });
  assert.ok(none.includes('Create a sound effect') && none.includes('&quot;type&quot;:&quot;newSound&quot;'));
  const html = renderBody({ ...panelState, sounds: [
    { file: 'C:\\Game\\Sounds\\Jump.studiosnes.json', name: 'Jump', folder: 'Sounds', project: true, exported: true, studio: true },
    { file: 'C:\\Game\\Sounds\\Door.wav', name: 'Door', folder: 'Sounds', project: false, exported: true, studio: false },
  ] });
  assert.ok(html.includes('New sound') && html.includes('Sound effects') && html.includes('in the game'));
  assert.ok(html.includes('&quot;type&quot;:&quot;openSound&quot;,&quot;file&quot;:&quot;C:\\\\Game\\\\Sounds\\\\Jump.studiosnes.json&quot;'));
  assert.ok(!html.includes('Door.wav'), 'a WAV made elsewhere opens in the studio');
  assert.ok(html.includes('<span class="song">Door</span>') && html.includes('>WAV</span>'));
});

(async () => {
  for (const run of tests) await run();
  console.log(failures ? `\n${failures} test(s) failed` : '\nAll tests passed');
  process.exitCode = failures ? 1 : 0;
})();
