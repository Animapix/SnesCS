// SPDX-License-Identifier: MPL-2.0
'use strict';
// Recognizes SnesCS projects and finds the ROM produced by a build.
// No dependency on the VS Code API, so the logic can be tested on its own.
const fs = require('fs');
const path = require('path');

/** A project uses SnesCS through the NuGet package or by importing SnesCS.targets. */
function isSnesProject(csprojText) {
  return /Include\s*=\s*"SnesCS"/i.test(csprojText) || /SnesCS\.targets/i.test(csprojText);
}

/** Returns the project whose folder contains the file, the closest one first. */
function findOwningProject(filePath, projects) {
  let best = null;
  for (const project of projects) {
    const relative = path.relative(path.dirname(project), filePath);
    if (relative.startsWith('..') || path.isAbsolute(relative)) continue;
    if (!best || path.dirname(project).length > path.dirname(best).length) best = project;
  }
  return best;
}

/**
 * Returns the most recent .sfc under the project's bin folder written at or after `since`
 * (milliseconds), or null. The SnesCS compiler rewrites the ROM on every build.
 */
function findNewestRom(projectFolder, since, fileSystem = fs) {
  let newest = null;
  const visit = (folder, depth) => {
    let entries;
    try { entries = fileSystem.readdirSync(folder, { withFileTypes: true }); } catch { return; }
    for (const entry of entries) {
      const full = path.join(folder, entry.name);
      if (entry.isDirectory()) { if (depth < 4) visit(full, depth + 1); continue; }
      if (!entry.name.toLowerCase().endsWith('.sfc')) continue;
      const time = fileSystem.statSync(full).mtimeMs;
      if (time >= since && (!newest || time > newest.time)) newest = { path: full, time };
    }
  };
  visit(path.join(projectFolder, 'bin'), 0);
  return newest ? newest.path : null;
}

const REGIONS = {
  PAL: { label: 'PAL', area: 'Europe', fps: 50 },
  NTSC: { label: 'NTSC', area: 'Japan and America', fps: 60 },
};

/** The region the .csproj asks for with <SnesRegion>, NTSC when absent, like CompileRom.targets. */
function projectRegion(csprojText) {
  const match = /<SnesRegion>\s*(PAL|NTSC)\s*<\/SnesRegion>/i.exec(csprojText || '');
  return match ? match[1].toUpperCase() : 'NTSC';
}

/**
 * The region of the next build: the setting ("PAL", "NTSC") wins over the project.
 * `override` is true when dotnet build must receive -p:SnesRegion. It is passed even when
 * it matches the .csproj, since a Directory.Build.props could also set the region.
 */
function buildRegion(setting, csprojText) {
  const own = projectRegion(csprojText);
  if (setting === 'PAL' || setting === 'NTSC') return { region: setting, override: true, own };
  return { region: own, override: false, own };
}

/**
 * The .csproj text with <SnesRegion> set to `region`: the existing property is changed,
 * otherwise it is added at the top of the first <PropertyGroup> (or of a new one).
 * The rest of the file, its line ends and its indentation are kept.
 */
function withRegion(csprojText, region) {
  const text = csprojText || '';
  const existing = /<SnesRegion>[^<]*<\/SnesRegion>/i;
  if (existing.test(text)) return text.replace(existing, `<SnesRegion>${region}</SnesRegion>`);
  const eol = text.includes('\r\n') ? '\r\n' : '\n';
  const group = /([ \t]*)<PropertyGroup\s*>/.exec(text);
  if (group) {
    const at = group.index + group[0].length;
    const after = /\r?\n([ \t]*)</.exec(text.slice(at));
    const indent = after ? after[1] : group[1] + '  ';
    return text.slice(0, at) + eol + indent + `<SnesRegion>${region}</SnesRegion>` + text.slice(at);
  }
  const project = /<Project\b[^>]*>/.exec(text);
  if (!project) return text;
  const at = project.index + project[0].length;
  return text.slice(0, at) + eol + `  <PropertyGroup>${eol}    <SnesRegion>${region}</SnesRegion>${eol}  </PropertyGroup>` + text.slice(at);
}

module.exports = { isSnesProject, findOwningProject, findNewestRom, REGIONS, projectRegion, buildRegion, withRegion };
