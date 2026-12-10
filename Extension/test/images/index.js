// SPDX-License-Identifier: MPL-2.0
'use strict';
// Runs inside VS Code (--extensionTestsPath) on a game whose Game.cs loads three images:
// line 7 "Resources/Hero.png" (10 colours), line 8 "Overflow.png" (16 colours),
// line 9 "Missing.png" (no such file). Checks the hover, the hints and the warnings.
const assert = require('assert');
const path = require('path');
const vscode = require('vscode');

const wait = ms => new Promise(resolve => setTimeout(resolve, ms));

exports.run = async function () {
  await vscode.extensions.getExtension('animapix.snescs').activate();
  const folder = vscode.workspace.workspaceFolders[0].uri.fsPath;
  const uri = vscode.Uri.file(path.join(folder, 'Game.cs'));
  const document = await vscode.workspace.openTextDocument(uri);
  await vscode.window.showTextDocument(document);
  await wait(1000);

  const hoverAt = async (line, text) => {
    const column = document.lineAt(line).text.indexOf(text) + 3;
    const hovers = await vscode.commands.executeCommand('vscode.executeHoverProvider', uri, new vscode.Position(line, column));
    return hovers.flatMap(h => h.contents).map(c => c.value || String(c)).join('\n');
  };

  const hero = await hoverAt(6, 'Resources/Hero.png');
  console.log(`SNESCS-TEST hero=${hero.split('\n')[0]}`);
  assert.match(hero, /Hero\.png\*\* · 32 × 32 pixels · 10 of 15 colors/);
  const image = /<img src="([^"]+)" width="(\d+)"/.exec(hero);
  assert.ok(image, 'no preview image');
  console.log(`SNESCS-TEST preview=${image[1]} width=${image[2]}`);
  assert.ok(require('fs').existsSync(vscode.Uri.parse(image[1]).fsPath), 'preview file missing');
  assert.strictEqual((hero.match(/background-color:#/g) || []).length, 10, 'palette swatches');

  const overflow = await hoverAt(7, 'Overflow.png');
  console.log(`SNESCS-TEST overflow=${overflow.split('\n').filter(l => /couleurs opaques/.test(l))[0]}`);
  assert.match(overflow, /16 opaque colors, 15 at most\. The 16th appears at pixel \(15,0\)/);

  const missing = await hoverAt(8, 'Missing.png');
  assert.match(missing, /Image not found: Missing\.png/);

  const hints = await vscode.commands.executeCommand('vscode.executeInlayHintProvider', uri, new vscode.Range(0, 0, document.lineCount, 0));
  const labels = hints.map(h => `${h.position.line + 1}:${typeof h.label === 'string' ? h.label : h.label.map(p => p.value).join('')}`);
  console.log(`SNESCS-TEST hints=${labels.join(' | ')}`);
  assert.deepStrictEqual(labels, ['7: 10/15', '8: ⚠ 16/15']);

  const warnings = vscode.languages.getDiagnostics(uri).filter(d => d.source === 'SnesCS');
  console.log(`SNESCS-TEST warnings=${warnings.map(d => `${d.range.start.line + 1}: ${d.message}`).join(' | ')}`);
  assert.deepStrictEqual(warnings.map(d => d.range.start.line + 1), [8, 9]);
  console.log('SNESCS-TEST all checks passed');
};
