// SPDX-License-Identifier: MPL-2.0
'use strict';
// Runs inside VS Code (--extensionTestsPath) on a game created from the template.
// Chooses PAL, exports into SNESCS_TEST_EXPORT, and checks that the copy is the
// Release ROM, with the PAL region byte in its header ($7FD9 = 2).
const assert = require('assert');
const fs = require('fs');
const path = require('path');
const vscode = require('vscode');

exports.run = async function () {
  await vscode.extensions.getExtension('animapix.snescs').activate();
  const project = (await vscode.workspace.findFiles('*.csproj'))[0].fsPath;
  const destination = path.join(process.env.SNESCS_TEST_EXPORT, 'My great game.sfc');
  fs.mkdirSync(path.dirname(destination), { recursive: true });

  await vscode.commands.executeCommand('snescs.chooseRegion', 'PAL');
  const result = await vscode.commands.executeCommand('snescs.exportGame', { project, destination });
  console.log(`SNESCS-TEST result=${JSON.stringify(result)}`);
  assert.ok(result, 'export failed');
  assert.strictEqual(result.rom, destination);
  assert.strictEqual(result.region, 'PAL');

  const exported = fs.readFileSync(destination);
  const release = fs.readFileSync(path.join(path.dirname(project), 'bin', 'Release', 'net10.0', path.basename(project, '.csproj') + '.sfc'));
  console.log(`SNESCS-TEST size=${exported.length} header=${exported[0x7fd9]} sameAsRelease=${exported.equals(release)}`);
  assert.ok(exported.equals(release), 'the exported file is not the Release ROM');
  assert.strictEqual(exported[0x7fd9], 2, 'PAL region byte');

  await vscode.commands.executeCommand('snescs.chooseRegion', 'project');
  console.log('SNESCS-TEST all checks passed');
};
