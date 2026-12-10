// SPDX-License-Identifier: MPL-2.0
'use strict';
// "Where does my game spend its time?": runs the ROM in Mesen without a window, with a Lua
// script that counts the CPU cycles spent at each address, then groups them by C# method
// with obj/.../snes-code.json (the address of each method and SDK routine).
// No dependency on the VS Code API, so the logic can be tested on its own.

const WARMUP_FRAMES = 120;
const MEASURED_FRAMES = 300;
const PAL_CLOCK = 21281370;
const NTSC_CLOCK = 21477272;

/**
 * The SDK routines that only wait for the next picture: their cycles are free time.
 * The waits are inside "frame", the routine of SnesConsole.WaitForFrame (Native/console.asm),
 * between its label and "upload", plus the loop after "frame_transfers" ("pad_wait").
 */
function waitRange(code) {
  const label = name => (code.natives || []).find(n => n.label === name);
  const frame = label('frame');
  const upload = label('upload');
  const pad = label('pad_wait');
  if (!frame || !upload || upload.address <= frame.address) return null;
  return { start: frame.address, end: upload.address - 1, resume: pad ? pad.address : null };
}

/**
 * What the Lua script watches: the game methods (one range each), the rest of the code, and
 * the wait. `code` is the content of snes-code.json. Null if the ROM has no wait routine.
 */
function plan(code) {
  const wait = waitRange(code);
  if (!wait) return null;
  const methods = (code.methods || [])
    .filter(m => m.address >= 0 && m.code > 0 && isGameMethod({ name: m.method, native: false }))
    .map(m => ({ method: m.method, start: m.address, end: m.address + m.code - 1 }))
    .sort((x, y) => x.start - y.start);
  // The rest of the address space, without the methods and the wait.
  const taken = [...methods.map(m => [m.start, m.end]), [wait.start, wait.end]].sort((x, y) => x[0] - y[0]);
  const others = [];
  let next = 0;
  for (const [start, end] of taken) {
    if (start > next) others.push([next, start - 1]);
    next = Math.max(next, end + 1);
  }
  if (next <= 0xffffff) others.push([next, 0xffffff]);
  return { wait, methods, others };
}

/**
 * The Lua script given to Mesen. It plays by itself (Start now and then, right held, B and A
 * pressed in turn), skips the first frames, then counts the cycles of MEASURED_FRAMES frames.
 * The cycles of the SDK go to the game method that ran last, the one that called it.
 * The wait loop calls the script once per frame instead of once per instruction, and the
 * script reads the clock only when the code moves to another method, the SDK or the wait:
 * reading Mesen's state at every instruction made a busy game take minutes to measure. Prints "method index cycles in it cycles in the SDK it called",
 * then "sdk", "wait" and "frames" lines.
 */
function luaScript(watch, warmup = WARMUP_FRAMES, measured = MEASURED_FRAMES) {
  const { wait, methods, others } = watch;
  const lines = [];
  methods.forEach((m, i) => lines.push(`  on(${m.start}, ${m.end}, ${i + 1})`));
  for (const [start, end] of others) lines.push(`  on(${start}, ${end}, SDK)`);
  lines.push(`  on(${wait.start}, ${wait.start}, WAIT)`);
  if (wait.resume !== null) lines.push(`  on(${wait.resume}, ${wait.resume}, WAIT)`);
  return `-- Written by the SnesCS extension: where the game spends its time.
local warmup, measured = ${warmup}, ${measured}
local SDK, WAIT = 0, -1
local frame = 0
local own, called = {}, {}
local sdk, wait = 0, 0
local current = 0     -- the game method that ran last
local kind = nil      -- what runs now: a method index, SDK or WAIT
local lastClock = nil

local function count(clock)
  if kind == nil then return end
  local spent = clock - lastClock
  if kind == WAIT then wait = wait + spent
  elseif kind == SDK then
    sdk = sdk + spent
    if current > 0 then called[current] = (called[current] or 0) + spent end
  else own[kind] = (own[kind] or 0) + spent end
end

local function on(first, last, what)
  emu.addMemoryCallback(function()
    if what == kind then return end -- still in the same place: nothing to count yet
    local clock = emu.getState().masterClock
    count(clock)
    kind, lastClock = what, clock
    if what > 0 then current = what end
  end, emu.callbackType.exec, first, last)
end

local function start()
${lines.join('\n')}
end

emu.addEventCallback(function()
  local input = {}
  if frame % 150 >= 30 and frame % 150 < 36 then input.start = true end
  if frame >= 60 then input.right = true end
  if frame >= 60 and frame % 40 < 10 then input.b = true end
  if frame >= 60 and frame % 64 >= 32 and frame % 64 < 38 then input.a = true end
  emu.setInput(input, 0)
end, emu.eventType.inputPolled)

emu.addEventCallback(function()
  frame = frame + 1
  if frame == warmup then start() end
  if frame == warmup + measured then
    count(emu.getState().masterClock)
    for index = 1, ${methods.length} do
      if own[index] or called[index] then print("method " .. index .. " " .. (own[index] or 0) .. " " .. (called[index] or 0)) end
    end
    print("sdk " .. sdk)
    print("wait " .. wait)
    print("frames " .. measured)
    emu.stop(0)
  end
end, emu.eventType.endFrame)
`;
}

/** Reads Mesen's output: { frames, sdk, wait, methods: Map(index → { own, called }) }. */
function parseOutput(text) {
  const result = { frames: 0, sdk: 0, wait: 0, methods: new Map() };
  for (const raw of text.split(/\r?\n/)) {
    const line = raw.trim();
    const method = /^method (\d+) (\d+) (\d+)$/.exec(line);
    if (method) result.methods.set(Number(method[1]), { own: Number(method[2]), called: Number(method[3]) });
    const total = /^(sdk|wait|frames) (\d+)$/.exec(line);
    if (total) result[total[1]] = Number(total[2]);
  }
  return result;
}

/** C# methods of the game, as opposed to the SnesCS SDK (namespace SuperNes) and its routines. */
function isGameMethod(symbol) {
  return !symbol.native && !symbol.name.startsWith('SuperNes.') && !symbol.name.startsWith('<');
}

/** { owner, member } of a compiler method name: Player.Update, Player..ctor (constructor). */
function splitMethod(method) {
  const special = /^(.*)\.\.(c?ctor)$/.exec(method);
  if (special) return { owner: special[1].split('.').pop(), member: special[2] };
  const parts = method.split('.');
  const member = parts.pop();
  return { owner: parts.pop() || '', member };
}

/** A readable name: Player.Update, "new Player" for a constructor, Player.Speed for a property. */
function displayName(method) {
  const { owner, member } = splitMethod(method);
  if (member === 'ctor') return `new ${owner}`;
  if (member === 'cctor') return `${owner} (static fields)`;
  const property = /^[gs]et_(.+)$/.exec(member);
  return `${owner ? owner + '.' : ''}${property ? property[1] : member}`;
}

/**
 * The measure, ready to show, in milliseconds per frame: busy and free time, and each game
 * method with the SDK calls it made, sorted from the most expensive.
 */
function summarize(watch, output, region) {
  const { frames } = output;
  if (!frames) return null;
  const ntsc = region === 'NTSC';
  const clock = ntsc ? NTSC_CLOCK : PAL_CLOCK;
  const frameMs = 1000 / (ntsc ? 60 : 50);
  const ms = value => value / frames / clock * 1000;
  let own = 0;
  const rows = [];
  for (const [index, value] of output.methods) {
    const method = watch.methods[index - 1];
    if (!method) continue;
    own += value.own;
    rows.push({ method: method.method, name: displayName(method.method), ms: ms(value.own + value.called), sdkMs: ms(value.called) });
  }
  rows.sort((x, y) => y.ms - x.ms);
  const busy = own + output.sdk;
  return {
    region: ntsc ? 'NTSC' : 'PAL', frames, frameMs,
    busyMs: ms(busy), freeMs: ms(output.wait),
    // Over 100 %: the game misses pictures, the TV shows some of them twice.
    load: ms(busy) / frameMs,
    methods: rows,
  };
}

/** Is this the Mesen emulator? Only Mesen can run the measure. */
function isMesen(emulatorPath) {
  return /mesen/i.test(String(emulatorPath).split(/[\\/]/).filter(Boolean).pop() || '');
}

/** The program to start for a measure: inside a macOS bundle, the executable itself. */
function mesenProgram(emulatorPath, platform) {
  if (platform === 'darwin' && /\.app\/?$/i.test(emulatorPath)) {
    const bundle = emulatorPath.replace(/\/$/, '');
    return `${bundle}/Contents/MacOS/${bundle.split('/').pop().replace(/\.app$/i, '')}`;
  }
  return emulatorPath;
}

/**
 * Where a method is written: { file, line } among `files` ({ file, text }), or null.
 * The search is textual: the class declaration, then the member inside the file.
 */
function findMethod(method, files) {
  const split = splitMethod(method);
  const owner = split.owner;
  let member = split.member;
  if (!owner) return null;
  if (member === 'ctor' || member === 'cctor') member = owner;
  const property = /^[gs]et_(.+)$/.exec(member);
  if (property) member = property[1];
  const escape = s => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const classPattern = new RegExp(`\\b(class|struct|record)\\s+${escape(owner)}\\b`);
  const memberPattern = property
    ? new RegExp(`^\\s*(?:[\\w<>\\[\\],?]+\\s+)+${escape(member)}\\s*(\\{|=>|$)`)
    : new RegExp(`^\\s*(?:[\\w<>\\[\\],?]+\\s+)*${escape(member)}\\s*\\(`);
  for (const { file, text } of files) {
    const lines = text.split(/\r?\n/);
    const classLine = lines.findIndex(line => classPattern.test(line));
    if (classLine < 0) continue;
    for (let i = classLine; i < lines.length; i++) {
      const line = lines[i];
      // A declaration, not a call: the name follows a type or a modifier, or opens a constructor.
      if (memberPattern.test(line) && !/^\s*(return|new|await|if|while|for|foreach|switch)\b/.test(line) && (property || !/;\s*$/.test(line)))
        return { file, line: i };
    }
    return { file, line: classLine };
  }
  return null;
}

module.exports = {
  WARMUP_FRAMES, MEASURED_FRAMES, waitRange, plan, luaScript, parseOutput,
  isGameMethod, displayName, summarize, isMesen, mesenProgram, findMethod,
};
