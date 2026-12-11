// SPDX-License-Identifier: MPL-2.0
'use strict';
// StudioSNES in VS Code: a .studiosnes.json file opens in the music and sound studio
// (media/studio/studio.html, the same page that also works alone in a browser).
// The text document stays the source of truth: each edit in the studio replaces its
// text, so Ctrl+S, Ctrl+Z, Git and the dirty dot work as with any file.
const vscode = require('vscode');
const crypto = require('crypto');
const fs = require('fs');
const path = require('path');
const { EXTENSION, studioHtml, newProject, newSoundProject, isSoundProject, validateMusicName, projectFromMidi, embeddedSound, madeByStudio } = require('./studioFiles');

const VIEW_TYPE = 'snescs.studio';
// What the tests can check without reaching into the webview.
const sessions = new Map();

class StudioEditor {
  constructor(context, onExport) {
    this.context = context;
    this.onExport = onExport;
  }

  resolveCustomTextEditor(document, panel) {
    const folder = vscode.Uri.joinPath(this.context.extensionUri, 'media', 'studio');
    panel.webview.options = { enableScripts: true, localResourceRoots: [folder] };
    const source = fs.readFileSync(path.join(folder.fsPath, 'studio.html'), 'utf8');
    panel.webview.html = studioHtml(source, panel.webview.cspSource, crypto.randomBytes(16).toString('base64'));

    const session = { ready: false, edits: 0, invalid: false, exports: 0, sounds: 0, kept: 0, post: m => panel.webview.postMessage(m) };
    const base = path.basename(document.uri.fsPath).slice(0, -EXTENSION.length) || 'Music';
    sessions.set(document.uri.toString(), session);
    // The text the studio already shows: no need to send it back.
    let shown = null;
    const load = () => {
      const text = document.getText();
      if (text === shown) return;
      shown = text;
      panel.webview.postMessage({ type: 'load', text, base });
    };

    const subscriptions = [
      // Once the music or the sound effect has been exported to the game, each save exports
      // it again, so Play in the game always plays it as it is in the studio.
      vscode.workspace.onDidSaveTextDocument(saved => {
        if (saved !== document) return;
        const folder = path.dirname(document.uri.fsPath);
        if (isSoundProject(document.uri.fsPath)) {
          if (madeByStudio(path.join(soundsFolder(document.uri.fsPath), base + '.wav'))) panel.webview.postMessage({ type: 'exportSound' });
        } else if (fs.existsSync(path.join(folder, base + '.bank.json'))) panel.webview.postMessage({ type: 'exportForSnes' });
      }),
      vscode.workspace.onDidChangeTextDocument(event => {
        if (event.document === document && event.contentChanges.length) load();
      }),
      panel.webview.onDidReceiveMessage(async message => {
        if (message.type === 'ready') {
          session.ready = true;
          shown = null;
          load();
        } else if (message.type === 'edit' && typeof message.text === 'string') {
          if (message.text === document.getText()) return;
          shown = message.text;
          session.edits++;
          const edit = new vscode.WorkspaceEdit();
          edit.replace(document.uri, new vscode.Range(0, 0, document.lineCount, 0), message.text);
          await vscode.workspace.applyEdit(edit);
        } else if (message.type === 'invalid') {
          session.invalid = true;
          const choice = await vscode.window.showErrorMessage(
            `${path.basename(document.uri.fsPath)} is not a StudioSNES project, or its version is not supported.`,
            'Open as text');
          if (choice) vscode.commands.executeCommand('vscode.openWith', document.uri, 'default');
        } else if (message.type === 'exportForSnes' && Array.isArray(message.files)) {
          await exportForSnes(document, panel, message.files);
          session.exports++;
          if (this.onExport) this.onExport();
        } else if (message.type === 'exportSound' && typeof message.data === 'string') {
          if (await exportSound(document, panel, message)) session.sounds++; else session.kept++;
        } else if (message.type === 'export') {
          await exportFile(document, panel, message);
        }
      }),
    ];
    panel.onDidDispose(() => {
      sessions.delete(document.uri.toString());
      subscriptions.forEach(s => s.dispose());
    });
  }
}

/** Writes a MIDI or WAV file chosen by the student, next to the project by default. */
/**
 * "Sound effect to the game": writes the sound as Sounds/<Instrument>.wav in the game.
 * A WAV of the same name that the studio did not write is replaced only if the user
 * agrees. Returns true when the file was written.
 */
async function exportSound(document, panel, message) {
  const name = path.basename(String(message.name || '')).replace(/[<>:"/\\|?*]/g, '_');
  if (!/\.wav$/i.test(name)) return false;
  const game = gameFolder(document.uri.fsPath) || path.dirname(document.uri.fsPath);
  const target = path.join(soundsFolder(document.uri.fsPath), name);
  const relative = path.relative(game, target).split(path.sep).join('/');
  if (fs.existsSync(target) && !madeByStudio(target) && !await module.exports.confirmReplace(relative)) {
    panel.webview.postMessage({ type: 'status', text: `Not exported: ${relative} is kept.` });
    return false;
  }
  await vscode.workspace.fs.writeFile(vscode.Uri.file(target), Buffer.from(message.data, 'base64'));
  panel.webview.postMessage({ type: 'status', text: `Saved ${relative}. In your game, after Audio.Initialize(): Audio.Play("${relative}");` });
  return true;
}

/** Asks before replacing a WAV that the studio did not write (replaced by the tests). */
async function confirmReplace(relative) {
  const answer = await vscode.window.showWarningMessage(
    `${relative} already exists and was not made by StudioSNES. Replace it?`, { modal: true }, 'Replace');
  return answer === 'Replace';
}

async function exportFile(document, panel, message) {
  const name = path.basename(String(message.name || 'export')).replace(/[<>:"/\\|?*]/g, '_');
  const kinds = { '.mid': { 'MIDI music': ['mid'] }, '.wav': { 'WAV sound': ['wav'] } };
  const target = await vscode.window.showSaveDialog({
    defaultUri: vscode.Uri.file(path.join(path.dirname(document.uri.fsPath), name)),
    filters: kinds[path.extname(name).toLowerCase()],
    saveLabel: 'Export',
  });
  if (!target) {
    panel.webview.postMessage({ type: 'status', text: 'Export cancelled.' });
    return;
  }
  await vscode.workspace.fs.writeFile(target, Buffer.from(message.data, 'base64'));
  panel.webview.postMessage({ type: 'status', text: `Exported ${vscode.workspace.asRelativePath(target)}.` });
}

/** Where the sound effects of a project go: the Sounds folder of its game. */
function soundsFolder(file) {
  return path.join(gameFolder(file) || path.dirname(file), 'Sounds');
}

/** The folder of the game that contains `file`: the closest folder with a .csproj. */
function gameFolder(file) {
  for (let folder = path.dirname(file); ; folder = path.dirname(folder)) {
    try {
      if (fs.readdirSync(folder).some(name => name.toLowerCase().endsWith('.csproj'))) return folder;
    } catch { /* unreadable folder: keep going up */ }
    if (path.dirname(folder) === folder) return null;
  }
}

/**
 * Writes the MIDI, the WAV of each instrument and the .bank.json next to the project
 * file. They are made from the project, so they are replaced without asking.
 */
async function exportForSnes(document, panel, files) {
  const folder = path.dirname(document.uri.fsPath);
  const written = [];
  for (const file of files) {
    const name = path.basename(String(file.name));
    if (!/\.(mid|wav|bank\.json)$/i.test(name)) continue;
    await vscode.workspace.fs.writeFile(vscode.Uri.file(path.join(folder, name)), Buffer.from(file.data, 'base64'));
    written.push(name);
  }
  const midi = written.find(name => name.toLowerCase().endsWith('.mid'));
  const game = gameFolder(document.uri.fsPath);
  const relative = path.relative(game || folder, path.join(folder, midi || '')).split(path.sep).join('/');
  const sounds = written.filter(name => name.toLowerCase().endsWith('.wav')).length;
  panel.webview.postMessage({
    type: 'status',
    text: `Exported ${midi} and ${sounds} instrument${sounds > 1 ? 's' : ''}. In your game: Music.Play("${relative}", true); Each save exports again.`,
  });
  return written;
}

/**
 * SnesCS: New music. Creates Music/<name>.studiosnes.json in the game and opens it in the
 * studio. The tests give the name in `options` instead of typing it.
 */
async function newMusic(project, options = {}) {
  if (!project) return null;
  const name = options.name || await vscode.window.showInputBox({
    title: 'New music',
    prompt: 'Name of the music, for example Theme or Forest.',
    value: 'Theme',
    validateInput: validateMusicName,
  });
  if (!name || validateMusicName(name)) return null;
  const file = path.join(path.dirname(project), 'Music', name.trim() + EXTENSION);
  if (fs.existsSync(file)) {
    vscode.window.showErrorMessage(`${vscode.workspace.asRelativePath(file)} already exists.`);
    return null;
  }
  const uri = vscode.Uri.file(file);
  await vscode.workspace.fs.writeFile(uri, Buffer.from(JSON.stringify(newProject(name.trim()), null, 2) + '\n'));
  await vscode.commands.executeCommand('vscode.openWith', uri, VIEW_TYPE);
  return file;
}

/**
 * SnesCS: New sound effect. Creates Sounds/<name>.studiosnes.json in the game, a project
 * with one instrument, and opens it in the studio, which exports it as Sounds/<name>.wav.
 * The tests give the name in `options` instead of typing it.
 */
async function newSound(project, options = {}) {
  if (!project) return null;
  const check = name => validateMusicName(name, 'sound effect');
  const name = options.name || await vscode.window.showInputBox({
    title: 'New sound effect',
    prompt: 'Name of the sound effect, for example Jump or Coin.',
    value: 'Jump',
    validateInput: check,
  });
  if (!name || check(name)) return null;
  const folder = path.join(path.dirname(project), 'Sounds');
  const file = path.join(folder, name.trim() + EXTENSION);
  for (const taken of [file, path.join(folder, name.trim() + '.wav')]) {
    if (fs.existsSync(taken)) {
      vscode.window.showErrorMessage(`${vscode.workspace.asRelativePath(taken)} already exists.`);
      return null;
    }
  }
  const uri = vscode.Uri.file(file);
  await vscode.workspace.fs.writeFile(uri, Buffer.from(JSON.stringify(newSoundProject(name.trim()), null, 2) + '\n'));
  await vscode.commands.executeCommand('vscode.openWith', uri, VIEW_TYPE);
  return file;
}

/**
 * SnesCS: Open in StudioSNES, for a project or a MIDI file (explorer menu, SnesCS panel).
 * A MIDI opens through its project, Theme.studiosnes.json next to Theme.mid, which is
 * created from the MIDI when missing: the whole project when the studio exported this
 * MIDI, the notes alone otherwise. Returns the project file, or null.
 */
async function openInStudio(file) {
  if (!file) return null;
  if (file.toLowerCase().endsWith(EXTENSION)) {
    await vscode.commands.executeCommand('vscode.openWith', vscode.Uri.file(file), VIEW_TYPE);
    return file;
  }
  if (/\.wav$/i.test(file)) return openSound(file);
  const base = path.basename(file).replace(/\.midi?$/i, '');
  const target = path.join(path.dirname(file), base + EXTENSION);
  if (!fs.existsSync(target)) {
    let result;
    try {
      let bank = null;
      try { bank = JSON.parse(fs.readFileSync(path.join(path.dirname(file), base + '.bank.json'), 'utf8')); } catch { /* no bank */ }
      result = projectFromMidi(fs.readFileSync(file), base, bank);
    } catch (error) {
      vscode.window.showErrorMessage(`${path.basename(file)}: ${error.message}`);
      return null;
    }
    await vscode.workspace.fs.writeFile(vscode.Uri.file(target), Buffer.from(JSON.stringify(result.project, null, 2) + '\n'));
    const note = result.embedded
      ? `${path.basename(file)} holds its StudioSNES project: ${base}${EXTENSION} is back, as it was exported.`
      : `Notes of ${path.basename(file)} imported into ${base}${EXTENSION}. Its instruments are studio sounds chosen by pitch: adjust them. Export to the game replaces ${base}.mid and ${base}.bank.json.`;
    vscode.window.showInformationMessage([note, ...result.warnings].join(' '));
  }
  await vscode.commands.executeCommand('vscode.openWith', vscode.Uri.file(target), VIEW_TYPE);
  return target;
}

/**
 * A WAV opens through its sound effect project, Jump.studiosnes.json next to Jump.wav,
 * created from the settings the studio keeps in the WAV when missing. A WAV made
 * elsewhere cannot be edited in the studio. Returns the project file, or null.
 */
async function openSound(file) {
  const base = path.basename(file).slice(0, -4);
  const target = path.join(path.dirname(file), base + EXTENSION);
  if (!fs.existsSync(target)) {
    let instrument = null;
    try { instrument = embeddedSound(fs.readFileSync(file)); } catch { /* unreadable */ }
    if (!instrument) {
      vscode.window.showErrorMessage(`${path.basename(file)} was not made by StudioSNES: the studio cannot edit it.`);
      return null;
    }
    await vscode.workspace.fs.writeFile(vscode.Uri.file(target), Buffer.from(JSON.stringify(newSoundProject(base, instrument), null, 2) + '\n'));
  }
  await vscode.commands.executeCommand('vscode.openWith', vscode.Uri.file(target), VIEW_TYPE);
  return target;
}

/** `onExport` runs after each export of a music to the game (it ticks the guide step). */
function register(context, onExport) {
  return vscode.window.registerCustomEditorProvider(VIEW_TYPE, new StudioEditor(context, onExport), {
    webviewOptions: { retainContextWhenHidden: true },
    supportsMultipleEditorsPerDocument: false,
  });
}

module.exports = { VIEW_TYPE, EXTENSION, register, newMusic, newSound, openInStudio, gameFolder, sessions, confirmReplace, madeByStudio };
