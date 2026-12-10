// SPDX-License-Identifier: MPL-2.0
'use strict';
// Runs inside VS Code (--extensionTestsPath) on a copy of a game, such as Templates/Game
// copied to a temporary folder (the test writes Music/ in it). Creates a music with
// "SnesCS: New music", checks that it opens in StudioSNES and that the page starts, then
// changes the file from outside, as Ctrl+Z or Git would, and opens a file that is not a
// project.
const assert = require('assert');
const fs = require('fs');
const path = require('path');
const vscode = require('vscode');

const wait = async (condition, what, ms = 15000) => {
  const end = Date.now() + ms;
  while (!condition()) {
    if (Date.now() > end) throw new Error(`timed out: ${what}`);
    await new Promise(resolve => setTimeout(resolve, 100));
  }
};

exports.run = async function () {
  const { studio } = await vscode.extensions.getExtension('animapix.snescs').activate();
  const project = (await vscode.workspace.findFiles('*.csproj'))[0].fsPath;
  const folder = path.dirname(project);
  fs.rmSync(path.join(folder, 'Music'), { recursive: true, force: true });

  assert.strictEqual(await vscode.commands.executeCommand('snescs.newMusic', { project, name: '../Escape' }), null, 'a bad name was accepted');
  const file = await vscode.commands.executeCommand('snescs.newMusic', { project, name: 'Forest' });
  assert.strictEqual(file, path.join(folder, 'Music', 'Forest.studiosnes.json'));
  const created = JSON.parse(fs.readFileSync(file, 'utf8'));
  assert.strictEqual(created.format, 'StudioSNES');
  assert.strictEqual(created.title, 'Forest');
  assert.strictEqual(await vscode.commands.executeCommand('snescs.newMusic', { project, name: 'Forest' }), null, 'an existing music was replaced');

  // The music opens in the studio, and the page script runs despite the security policy.
  const uri = vscode.Uri.file(file);
  const tab = vscode.window.tabGroups.activeTabGroup.activeTab;
  assert.ok(tab.input instanceof vscode.TabInputCustom && tab.input.viewType === 'snescs.studio', 'not opened in the studio');
  await wait(() => studio.sessions.get(uri.toString()) && studio.sessions.get(uri.toString()).ready, 'the studio page did not start');
  console.log('SNESCS-TEST studio ready');

  // A change made outside the studio reaches it without coming back as an edit.
  const document = vscode.workspace.textDocuments.find(d => d.uri.toString() === uri.toString());
  const edit = new vscode.WorkspaceEdit();
  edit.replace(uri, new vscode.Range(0, 0, document.lineCount, 0), JSON.stringify({ ...created, tempo: 140 }, null, 2) + '\n');
  await vscode.workspace.applyEdit(edit);
  await new Promise(resolve => setTimeout(resolve, 1000));
  const session = studio.sessions.get(uri.toString());
  assert.strictEqual(session.edits, 0, 'the studio sent the change back');
  assert.strictEqual(session.invalid, false);
  assert.strictEqual(JSON.parse(document.getText()).tempo, 140);
  await vscode.commands.executeCommand('workbench.action.revertAndCloseActiveEditor');

  // A file that is not a project is refused by the page, which offers to open it as text.
  const broken = path.join(folder, 'Music', 'Broken.studiosnes.json');
  fs.writeFileSync(broken, '{"format": "Other"}\n');
  const brokenUri = vscode.Uri.file(broken);
  await vscode.commands.executeCommand('vscode.open', brokenUri);
  await wait(() => studio.sessions.get(brokenUri.toString()) && studio.sessions.get(brokenUri.toString()).invalid, 'the bad file was not refused');
  console.log('SNESCS-TEST bad file refused');
  await vscode.commands.executeCommand('workbench.action.closeAllEditors');
  console.log('SNESCS-TEST all checks passed');
};
