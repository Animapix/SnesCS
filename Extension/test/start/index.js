// SPDX-License-Identifier: MPL-2.0
'use strict';
// Runs inside VS Code (--extensionTestsPath) in an empty folder with a fresh profile.
// Checks the first start: the walkthrough opens, .NET is found, and "Create a new game"
// creates a game from the SnesCS template that builds into a ROM.
// SNESCS_TEST_PARENT is the folder where the game is created.
const assert = require('assert');
const childProcess = require('child_process');
const fs = require('fs');
const path = require('path');
const vscode = require('vscode');
const setup = require('../../src/setup');

const wait = ms => new Promise(resolve => setTimeout(resolve, ms));

exports.run = async function () {
  const extension = vscode.extensions.getExtension('animapix.snescs');
  await extension.activate();
  await wait(1500);

  const tabs = vscode.window.tabGroups.all.flatMap(g => g.tabs).map(t => t.label);
  console.log(`SNESCS-TEST tabs=${tabs.join(' | ')}`);
  assert.ok(tabs.length > 0, 'the walkthrough did not open on first start');

  await vscode.commands.executeCommand('snescs.checkSetup');
  const { dotnet } = setup.status();
  console.log(`SNESCS-TEST dotnet=${dotnet && dotnet.path} majors=${dotnet && dotnet.majors} ready=${dotnet && dotnet.ready}`);
  assert.ok(dotnet && dotnet.ready, '.NET 10 not detected');

  const parent = process.env.SNESCS_TEST_PARENT;
  const target = await vscode.commands.executeCommand('snescs.newGame', { name: 'FirstGame', parent, open: false });
  console.log(`SNESCS-TEST created=${target}`);
  assert.strictEqual(target, path.join(parent, 'FirstGame'));
  const files = fs.readdirSync(target);
  console.log(`SNESCS-TEST files=${files.join(', ')}`);
  for (const file of ['FirstGame.csproj', 'Game.cs']) assert.ok(files.includes(file), `${file} missing`);

  const csproj = fs.readFileSync(path.join(target, 'FirstGame.csproj'), 'utf8');
  console.log(`SNESCS-TEST sdk=${/Include="SnesCS" Version="([^"]+)"/.exec(csproj)[1]}`);

  // The guide: a step opens by its id, and explaining an error ticks the last step.
  await vscode.commands.executeCommand('workbench.action.openWalkthrough', { category: 'animapix.snescs#start', step: 'animapix.snescs#start#play' }, false);
  assert.strictEqual(setup.status().steps.error, false);
  assert.ok(await vscode.commands.executeCommand('snescs.explainError', 'SNES011', 'float is not available'));
  assert.strictEqual(setup.status().steps.error, true, 'explaining an error did not tick the step');
  console.log(`SNESCS-TEST steps=${JSON.stringify(setup.status().steps)}`);

  // The snippets are known to VS Code for C# files.
  const document = await vscode.workspace.openTextDocument(path.join(target, 'Game.cs'));
  const editor = await vscode.window.showTextDocument(document);
  editor.selection = new vscode.Selection(document.lineCount - 1, 0, document.lineCount - 1, 0);
  await vscode.commands.executeCommand('editor.action.insertSnippet', { langId: 'csharp', name: 'Collision between two sprites' });
  const inserted = document.getText().includes('Collision.RectanglesOverlap(x, y, 32, 32, enemyX, enemyY, 32, 32)');
  console.log(`SNESCS-TEST snippet=${inserted} language=${document.languageId}`);
  assert.ok(inserted, 'the collision snippet was not inserted');
  await vscode.commands.executeCommand('workbench.action.revertAndCloseActiveEditor');

  // A second game with the same name must be refused, not overwrite the first.
  assert.strictEqual(await vscode.commands.executeCommand('snescs.newGame', { name: 'FirstGame', parent, open: false }), null);

  const build = childProcess.spawnSync(dotnet.path, ['build', '--nologo'], { cwd: target, encoding: 'utf8', timeout: 300000 });
  const rom = path.join(target, 'bin', 'Debug', 'net10.0', 'FirstGame.sfc');
  console.log(`SNESCS-TEST build=${build.status} rom=${fs.existsSync(rom)}`);
  if (build.status !== 0) console.log(build.stdout.split('\n').filter(l => /error/.test(l)).slice(0, 5).join('\n'));
  assert.strictEqual(build.status, 0, 'the new game does not build');
  assert.ok(fs.existsSync(rom), 'no ROM after building the new game');
  console.log('SNESCS-TEST all checks passed');
};
