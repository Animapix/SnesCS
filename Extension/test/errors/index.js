// SPDX-License-Identifier: MPL-2.0
'use strict';
// Runs inside VS Code (--extensionTestsPath) on a game that uses C# the SNES refuses
// (a float at line 5 of Enemy.cs). Checks that Play fails without launching the emulator,
// that the error reaches the Problems panel at the right line with its own code, and
// that the hover, the quick fix and the explanation panel explain it.
const assert = require('assert');
const path = require('path');
const vscode = require('vscode');

exports.run = async function () {
  const extension = vscode.extensions.getExtension('animapix.snescs');
  await extension.activate();

  const result = await vscode.commands.executeCommand('snescs.play');
  assert.strictEqual(result, null, 'Play should stop when the build fails');

  // Problem matchers publish their markers shortly after the task ends.
  let found = null;
  for (let attempt = 0; attempt < 40 && !found; attempt++) {
    for (const [uri, diagnostics] of vscode.languages.getDiagnostics())
      for (const diagnostic of diagnostics)
        if (/SNES0/.test(String(diagnostic.code))) found = { uri, diagnostic };
    if (!found) await new Promise(resolve => setTimeout(resolve, 250));
  }
  assert.ok(found, 'no SnesCS diagnostic in the Problems panel');
  const { uri, diagnostic } = found;
  const line = diagnostic.range.start.line;
  console.log(`SNESCS-TEST file=${path.basename(uri.fsPath)} line=${line + 1} code=${diagnostic.code}`);
  console.log(`SNESCS-TEST message=${diagnostic.message}`);
  assert.strictEqual(path.basename(uri.fsPath), 'Enemy.cs');
  assert.strictEqual(line + 1, 5);
  assert.strictEqual(String(diagnostic.code), 'SNES011');
  assert.strictEqual(diagnostic.severity, vscode.DiagnosticSeverity.Error);

  const document = await vscode.workspace.openTextDocument(uri);
  await vscode.window.showTextDocument(document);
  const position = new vscode.Position(line, document.lineAt(line).firstNonWhitespaceCharacterIndex + 1);

  const hovers = await vscode.commands.executeCommand('vscode.executeHoverProvider', uri, position);
  const hoverText = hovers.flatMap(h => h.contents).map(c => c.value || String(c)).join('\n');
  console.log(`SNESCS-TEST hover=${hoverText.split('\n')[0]}`);
  assert.match(hoverText, /SNES011: Decimal number/);
  assert.match(hoverText, /command:snescs\.explainError/);

  const actions = await vscode.commands.executeCommand('vscode.executeCodeActionProvider', uri, diagnostic.range);
  const why = actions.find(a => a.title.startsWith('Why this error'));
  console.log(`SNESCS-TEST action=${why && why.title}`);
  assert.ok(why, 'no "Pourquoi ?" quick fix');

  const markdown = await vscode.commands.executeCommand(why.command.command, ...why.command.arguments);
  assert.match(markdown, /^# SNES011: /);
  assert.match(markdown, /Subpixel/);
  await new Promise(resolve => setTimeout(resolve, 500));
  const tabs = vscode.window.tabGroups.all.flatMap(g => g.tabs);
  const tab = tabs.find(t => t.label.startsWith('SNES011'));
  console.log(`SNESCS-TEST panel=${tab && tab.label}`);
  assert.ok(tab, 'explanation panel not opened');

  // From the command palette, with the cursor on the underlined line.
  vscode.window.activeTextEditor.selection = new vscode.Selection(position, position);
  assert.match(await vscode.commands.executeCommand('snescs.explainError'), /SNES011/);
  console.log('SNESCS-TEST all checks passed');
};
