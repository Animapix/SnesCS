// SPDX-License-Identifier: MPL-2.0
'use strict';
// Images in the C# code: hovering "Resources/Player.png" shows the image as the SNES
// will see it, its colors out of 15, and the problems the compiler would report.
// A short hint after the string gives the color count, and problems are underlined
// before building.
const vscode = require('vscode');
const crypto = require('crypto');
const fs = require('fs');
const path = require('path');
const { MAX_COLORS, analyze, cssColor, previewScale, renderPreview, pngStrings, resolvePng } = require('./png');
const { findOwningProject } = require('./projects');

const SELECTOR = [{ language: 'csharp' }, { pattern: '**/*.cs' }];
const PREVIEW_PIXELS = 512 * 512;
const cache = new Map(); // file -> { stamp, info, preview }
let storage = null;
let getProjects = () => [];
let diagnostics = null;

function projectFolder(document) {
  const owner = findOwningProject(document.uri.fsPath, getProjects());
  return owner ? path.dirname(owner) : path.dirname(document.uri.fsPath);
}

/** Analysis of a PNG, reused until the file changes. */
function inspect(file) {
  let stat;
  try { stat = fs.statSync(file); } catch { return null; }
  const stamp = `${stat.mtimeMs}:${stat.size}`;
  const known = cache.get(file);
  if (known && known.stamp === stamp) return known;
  let info;
  try { info = analyze(fs.readFileSync(file)); }
  catch (error) { info = { width: 0, height: 0, colors: [], problems: [{ message: `Cannot read the file: ${error.message}` }] }; }
  const entry = { stamp, info, preview: null };
  cache.set(file, entry);
  return entry;
}

/** Writes the enlarged preview once per version of the file. */
function previewUri(file, entry) {
  const { info } = entry;
  if (!storage || !info.pixels || info.width * info.height > PREVIEW_PIXELS) return null;
  if (!entry.preview) {
    const name = crypto.createHash('sha1').update(`${file}|${entry.stamp}`).digest('hex').slice(0, 16) + '.png';
    const target = path.join(storage, name);
    try {
      fs.mkdirSync(storage, { recursive: true });
      if (!fs.existsSync(target)) fs.writeFileSync(target, renderPreview(info, previewScale(info.width, info.height)));
      entry.preview = { uri: vscode.Uri.file(target), width: info.width * previewScale(info.width, info.height) };
    } catch { return null; }
  }
  return entry.preview;
}

/** The PNG string under the position, with its file, if any. */
function pngAt(document, position) {
  const line = document.lineAt(position.line).text;
  const found = pngStrings(line).find(s => position.character >= s.start && position.character <= s.end);
  if (!found) return null;
  return { ...found, file: resolvePng(projectFolder(document), found.value) };
}

function colorSummary(info) {
  return `${info.colors.length} of ${MAX_COLORS} color${MAX_COLORS > 1 ? 's' : ''}`;
}

const hovers = {
  provideHover(document, position) {
    const found = pngAt(document, position);
    if (!found) return null;
    const range = new vscode.Range(position.line, found.start, position.line, found.end);
    const text = new vscode.MarkdownString(undefined, true);
    text.supportHtml = true;
    if (!found.file) {
      text.appendMarkdown(`**$(warning) Image not found: ${found.value}**\n\n`);
      text.appendMarkdown('The path starts from the project folder, for example `Resources/Player.png`. A bare name is looked up at the project root and in `Resources`.');
      return new vscode.Hover(text, range);
    }
    const entry = inspect(found.file);
    if (!entry) return null;
    const { info } = entry;
    const ok = info.problems.length === 0;
    text.appendMarkdown(`**${ok ? '$(pass)' : '$(warning)'} ${path.basename(found.file)}** · ${info.width} × ${info.height} pixels · ${colorSummary(info)}\n\n`);
    const preview = previewUri(found.file, entry);
    if (preview) text.appendMarkdown(`<img src="${preview.uri.toString(true)}" width="${preview.width}" alt="Preview"/>\n\n`);
    if (info.colors.length && info.colors.length <= 64) {
      const swatches = info.colors.map(c =>
        `<span style="background-color:${cssColor(c)};color:${cssColor(c)};">███</span>`);
      text.appendMarkdown(`Super NES palette: ${swatches.join('')}${info.transparent ? ' + transparent' : ''}\n\n`);
    }
    for (const problem of info.problems) text.appendMarkdown(`$(error) ${problem.message}\n\n`);
    if (info.colors.length > MAX_COLORS)
      text.appendMarkdown('Reduce the palette in your drawing program, for example with an "indexed colors" mode of 15 colors plus transparency.\n\n');
    if (ok) text.appendMarkdown('Colors are rounded like on the console, which only knows 32,768 of them.');
    return new vscode.Hover(text, range);
  },
};

const hints = {
  provideInlayHints(document, range) {
    const result = [];
    for (let line = range.start.line; line <= range.end.line && line < document.lineCount; line++) {
      for (const found of pngStrings(document.lineAt(line).text)) {
        const file = resolvePng(projectFolder(document), found.value);
        const entry = file && inspect(file);
        if (!entry) continue;
        const { info } = entry;
        const label = info.problems.length ? ` ⚠ ${info.colors.length}/${MAX_COLORS}` : ` ${info.colors.length}/${MAX_COLORS}`;
        const hint = new vscode.InlayHint(new vscode.Position(line, found.end), label, vscode.InlayHintKind.Type);
        hint.tooltip = `${info.width} × ${info.height} pixels, ${colorSummary(info)}. Hover over the image name to see the preview.`;
        hint.paddingLeft = true;
        result.push(hint);
      }
    }
    return result;
  },
};

/** Underlines PNG strings that the compiler would refuse, before building. */
function check(document) {
  if (!diagnostics || !(document.languageId === 'csharp' || document.uri.fsPath.endsWith('.cs'))) return;
  const found = [];
  const folder = projectFolder(document);
  for (let line = 0; line < document.lineCount; line++) {
    for (const item of pngStrings(document.lineAt(line).text)) {
      const range = new vscode.Range(line, item.start, line, item.end);
      const file = resolvePng(folder, item.value);
      let message = null;
      if (!file) message = `Image not found: ${item.value}. The path starts from the project folder.`;
      else {
        const entry = inspect(file);
        if (entry && entry.info.problems.length) message = `${path.basename(file)}: ${entry.info.problems.map(p => p.message).join(' ')}`;
      }
      if (!message) continue;
      const diagnostic = new vscode.Diagnostic(range, message, vscode.DiagnosticSeverity.Warning);
      diagnostic.source = 'SnesCS';
      found.push(diagnostic);
    }
  }
  diagnostics.set(document.uri, found);
}

function checkAll() {
  for (const document of vscode.workspace.textDocuments) check(document);
}

function register(context, projects) {
  getProjects = projects;
  storage = context.globalStorageUri ? path.join(context.globalStorageUri.fsPath, 'previews') : null;
  diagnostics = vscode.languages.createDiagnosticCollection('snescs-images');
  const changed = new vscode.EventEmitter();
  let timer = null;
  const onImageChange = uri => { cache.delete(uri.fsPath); checkAll(); changed.fire(); };
  const watcher = vscode.workspace.createFileSystemWatcher('**/*.png');
  watcher.onDidChange(onImageChange); watcher.onDidCreate(onImageChange); watcher.onDidDelete(onImageChange);
  hints.onDidChangeInlayHints = changed.event;
  context.subscriptions.push(
    diagnostics, watcher, changed,
    vscode.languages.registerHoverProvider(SELECTOR, hovers),
    vscode.languages.registerInlayHintsProvider(SELECTOR, hints),
    vscode.workspace.onDidOpenTextDocument(check),
    vscode.workspace.onDidChangeTextDocument(event => {
      clearTimeout(timer);
      timer = setTimeout(() => check(event.document), 400);
    }),
    vscode.workspace.onDidCloseTextDocument(document => diagnostics.delete(document.uri)),
  );
  checkAll();
}

module.exports = { register, check, checkAll };
