// SPDX-License-Identifier: MPL-2.0
'use strict';
// Finds a Super NES emulator and builds the command that opens a ROM with it.
// No dependency on the VS Code API, so the logic can be tested on its own.
const path = require('path');

// Known emulators, in order of preference.
const KNOWN_EMULATORS = [
  { name: 'Mesen', commands: ['Mesen', 'mesen'], windows: ['Mesen\\Mesen.exe'], mac: ['Mesen.app'] },
  { name: 'bsnes', commands: ['bsnes'], windows: ['bsnes\\bsnes.exe'], mac: ['bsnes.app'] },
  { name: 'Snes9x', commands: ['snes9x-gtk', 'snes9x', 'snes9x-x64'], windows: ['Snes9x\\snes9x-x64.exe', 'Snes9x\\snes9x.exe'], mac: ['Snes9x.app'] },
  { name: 'ares', commands: ['ares'], windows: ['ares\\ares.exe'], mac: ['ares.app'] },
];

// Removes the quotes students often keep when they paste a path.
function cleanPath(value) {
  return (value || '').trim().replace(/^"(.*)"$/, '$1').trim();
}

function installFolders(platform, env, homedir) {
  if (platform === 'win32') {
    return [
      env.ProgramFiles || 'C:\\Program Files',
      env['ProgramFiles(x86)'] || 'C:\\Program Files (x86)',
      env.LOCALAPPDATA ? path.win32.join(env.LOCALAPPDATA, 'Programs') : null,
      'C:\\snesdev',
    ].filter(Boolean);
  }
  if (platform === 'darwin') return ['/Applications', path.posix.join(homedir, 'Applications')];
  return [];
}

function searchPath(commands, platform, env, exists) {
  const p = platform === 'win32' ? path.win32 : path.posix;
  const folders = (env.PATH || env.Path || '').split(platform === 'win32' ? ';' : ':').filter(Boolean);
  const extensions = platform === 'win32' ? ['.exe'] : [''];
  for (const folder of folders)
    for (const command of commands)
      for (const extension of extensions) {
        const candidate = p.join(folder, command + extension);
        if (exists(candidate)) return candidate;
      }
  return null;
}

/**
 * Returns { path, source } or null.
 * source: 'setting', 'SNESCS_EMULATOR', 'MESEN_EXE', 'PATH' or 'install'.
 * A configured path that does not exist is returned with missing: true.
 */
function findEmulator({ configured, env, platform, homedir, exists }) {
  const setting = cleanPath(configured);
  if (setting) return exists(setting) ? { path: setting, source: 'setting' } : { path: setting, source: 'setting', missing: true };

  for (const name of ['SNESCS_EMULATOR', 'MESEN_EXE']) {
    const value = cleanPath(env[name]);
    if (value && exists(value)) return { path: value, source: name };
  }

  const p = platform === 'win32' ? path.win32 : path.posix;
  for (const emulator of KNOWN_EMULATORS) {
    const found = searchPath(emulator.commands, platform, env, exists);
    if (found) return { path: found, source: 'PATH', name: emulator.name };
    const relatives = platform === 'win32' ? emulator.windows : platform === 'darwin' ? emulator.mac : [];
    for (const folder of installFolders(platform, env, homedir))
      for (const relative of relatives) {
        const candidate = p.join(folder, relative);
        if (exists(candidate)) return { path: candidate, source: 'install', name: emulator.name };
      }
  }
  return null;
}

/** Builds { command, args } that open the ROM with the emulator. */
function buildLaunch(emulatorPath, argumentTemplate, rom, platform) {
  const template = Array.isArray(argumentTemplate) && argumentTemplate.length ? argumentTemplate : ['${rom}'];
  const args = template.map(argument => String(argument).split('${rom}').join(rom));
  if (!template.some(argument => String(argument).includes('${rom}'))) args.push(rom);
  // A macOS application bundle is a folder: let the system open it, in a new instance.
  if (platform === 'darwin' && /\.app\/?$/i.test(emulatorPath))
    return { command: 'open', args: ['-n', '-a', emulatorPath, '--args', ...args] };
  return { command: emulatorPath, args };
}

/** Short name shown to the user: the known emulator name, or the file name without extension. */
function emulatorLabel(found) {
  if (found.name) return found.name;
  const file = found.path.replace(/[\\/]+$/, '').split(/[\\/]/).pop();
  return file.replace(/\.(exe|app)$/i, '');
}

module.exports = { KNOWN_EMULATORS, cleanPath, findEmulator, buildLaunch, emulatorLabel };
