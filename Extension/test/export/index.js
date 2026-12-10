// SPDX-License-Identifier: MPL-2.0
'use strict';
// Runs inside VS Code (--extensionTestsPath) on a game created from the template.
// A region left in the settings by an older version is removed when PAL is chosen:
// PAL is saved in the .csproj. Then exports into SNESCS_TEST_EXPORT and checks that the
// copy is the Release ROM, with the PAL region byte in its header ($7FD9 = 2).
const assert = require('assert');
const fs = require('fs');
const path = require('path');
const vscode = require('vscode');

exports.run = async function () {
  await vscode.extensions.getExtension('animapix.snescs').activate();
  const project = (await vscode.workspace.findFiles('*.csproj'))[0].fsPath;
  const destination = path.join(process.env.SNESCS_TEST_EXPORT, 'My great game.sfc');
  fs.mkdirSync(path.dirname(destination), { recursive: true });

  await vscode.workspace.getConfiguration('snescs').update('region', 'NTSC', vscode.ConfigurationTarget.Workspace);
  await vscode.commands.executeCommand('snescs.chooseRegion', 'PAL');
  const csproj = fs.readFileSync(project, 'utf8');
  console.log(`SNESCS-TEST csproj region=${/<SnesRegion>(\w+)<\/SnesRegion>/.exec(csproj)?.[1]} setting=${vscode.workspace.getConfiguration('snescs').inspect('region').workspaceValue}`);
  assert.strictEqual(csproj.match(/<SnesRegion>/g).length, 1);
  assert.match(csproj, /<SnesRegion>PAL<\/SnesRegion>/, 'PAL is not saved in the .csproj');
  assert.strictEqual(vscode.workspace.getConfiguration('snescs').inspect('region').workspaceValue, undefined, 'the old setting is still there');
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

  await vscode.commands.executeCommand('snescs.chooseRegion', 'NTSC');
  assert.match(fs.readFileSync(project, 'utf8'), /<SnesRegion>NTSC<\/SnesRegion>/);
  console.log('SNESCS-TEST all checks passed');
};
