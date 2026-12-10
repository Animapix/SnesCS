// SPDX-License-Identifier: MPL-2.0
'use strict';
// Finds the .NET SDK. Kept free of the vscode module so it can be unit tested.
const path = require('path');

const REQUIRED_MAJOR = 10;
const DOWNLOAD = 'https://dotnet.microsoft.com/download/dotnet/10.0';

/**
 * Places to try, in order. Right after an installation, VS Code still has the old PATH
 * until it restarts, so the default install folders are tried too.
 */
function dotnetCandidates({ platform, env, homedir }) {
  const exe = platform === 'win32' ? 'dotnet.exe' : 'dotnet';
  const list = ['dotnet'];
  if (env.DOTNET_ROOT) list.push(path.join(env.DOTNET_ROOT, exe));
  if (platform === 'win32') {
    list.push(path.win32.join(env.ProgramFiles || 'C:\\Program Files', 'dotnet', exe));
  } else if (platform === 'darwin') {
    list.push('/usr/local/share/dotnet/dotnet', '/opt/homebrew/bin/dotnet');
  } else {
    list.push('/usr/share/dotnet/dotnet', '/usr/lib/dotnet/dotnet', '/snap/bin/dotnet');
  }
  list.push(path.join(homedir, '.dotnet', exe));
  return [...new Set(list)];
}

/** Major versions of the SDKs listed by `dotnet --list-sdks`, e.g. "10.0.405 [C:\...]". */
function parseSdkMajors(output) {
  return String(output).split(/\r?\n/)
    .map(line => /^\s*(\d+)\.\d+\.\d+/.exec(line))
    .filter(Boolean)
    .map(match => Number(match[1]));
}

/**
 * Returns { path, majors, ready, onPath } for the first dotnet that answers, or null.
 * @param run async (command, args) => stdout; rejects when the command cannot run.
 */
async function findDotnet(options, run) {
  for (const candidate of dotnetCandidates(options)) {
    let output;
    try { output = await run(candidate, ['--list-sdks']); } catch { continue; }
    const majors = parseSdkMajors(output);
    return {
      path: candidate,
      majors,
      ready: majors.some(major => major >= REQUIRED_MAJOR),
      onPath: candidate === 'dotnet',
    };
  }
  return null;
}

/** A game name usable as a C# project and folder name. */
function validateGameName(name) {
  if (!name || !name.trim()) return 'Give your game a name.';
  if (!/^[A-Za-z][A-Za-z0-9_]*$/.test(name)) return 'Use only unaccented letters, digits and _, starting with a letter.';
  if (name.length > 40) return 'Choose a shorter name (40 characters at most).';
  return null;
}

module.exports = { REQUIRED_MAJOR, DOWNLOAD, dotnetCandidates, parseSdkMajors, findDotnet, validateGameName };
