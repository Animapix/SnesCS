// SPDX-License-Identifier: MPL-2.0
'use strict';
// The parts of StudioSNES in VS Code that do not need the VS Code API, so the unit tests
// can check them: the page given to the webview, a new project and the music names.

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

/** A file name the studio can use: letters, digits, spaces, dashes and underscores. */
function validateMusicName(name) {
  const value = (name || '').trim();
  if (!value) return 'Give the music a name.';
  if (value.length > 64) return 'Use 64 characters at most.';
  if (!/^[\p{L}\p{N}][\p{L}\p{N} _-]*$/u.test(value)) return 'Use letters, digits, spaces, - and _ only.';
  return null;
}

module.exports = { studioHtml, newProject, validateMusicName };
