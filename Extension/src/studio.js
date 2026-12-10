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
const { studioHtml, newProject, validateMusicName } = require('./studioFiles');

const VIEW_TYPE = 'snescs.studio';
const EXTENSION = '.studiosnes.json';
// What the tests can check without reaching into the webview.
const sessions = new Map();

class StudioEditor {
  constructor(context) {
    this.context = context;
  }

  resolveCustomTextEditor(document, panel) {
    const folder = vscode.Uri.joinPath(this.context.extensionUri, 'media', 'studio');
    panel.webview.options = { enableScripts: true, localResourceRoots: [folder] };
    const source = fs.readFileSync(path.join(folder.fsPath, 'studio.html'), 'utf8');
    panel.webview.html = studioHtml(source, panel.webview.cspSource, crypto.randomBytes(16).toString('base64'));

    const session = { ready: false, edits: 0, invalid: false };
    sessions.set(document.uri.toString(), session);
    // The text the studio already shows: no need to send it back.
    let shown = null;
    const load = () => {
      const text = document.getText();
      if (text === shown) return;
      shown = text;
      panel.webview.postMessage({ type: 'load', text });
    };

    const subscriptions = [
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

function register(context) {
  return vscode.window.registerCustomEditorProvider(VIEW_TYPE, new StudioEditor(context), {
    webviewOptions: { retainContextWhenHidden: true },
    supportsMultipleEditorsPerDocument: false,
  });
}

module.exports = { VIEW_TYPE, EXTENSION, register, newMusic, sessions };
