// SPDX-License-Identifier: MPL-2.0
'use strict';
// Runs inside VS Code (--extensionTestsPath) on a game without <SnesRegion> (so NTSC).
// The workspace settings replace the emulator by a command that exits at once.
// Chooses PAL, then NTSC, then the project's region, plays each time and reads the
// region byte of the ROM header ($7FD9: 1 = NTSC, 2 = PAL). The .csproj must not change.
const assert = require('assert');
const fs = require('fs');
const vscode = require('vscode');

const HEADER_REGION = 0x7fd9;

exports.run = async function () {
  const api = await vscode.extensions.getExtension('animapix.snescs').activate();
  const view = api.view;
  const shown = () => view.state().region;
  const project = (await vscode.workspace.findFiles('*.csproj'))[0].fsPath;
  const csproj = fs.readFileSync(project, 'utf8');

  console.log(`SNESCS-TEST start=${JSON.stringify(shown())}`);
  assert.deepStrictEqual(shown(), { active: 'NTSC', fromProject: true, own: 'NTSC' });

  for (const [choice, expected, byte] of [['PAL', 'PAL', 2], ['NTSC', 'NTSC', 1], ['project', 'NTSC', 1]]) {
    // Same message as a click on PAL, NTSC or "Use the project's region" in the panel.
    await view.handleMessage({ type: 'region', value: choice });
    const item = shown();
    const launched = await vscode.commands.executeCommand('snescs.play');
    assert.ok(launched && launched.rom, `play failed after choosing ${choice}`);
    const region = fs.readFileSync(launched.rom)[HEADER_REGION];
    console.log(`SNESCS-TEST choice=${choice} panel=${item.active}${item.fromProject ? ' (project)' : ''} header=${region}`);
    assert.strictEqual(item.active, expected, 'panel region');
    assert.strictEqual(item.fromProject, choice === 'project');
    assert.strictEqual(region, byte, `ROM header region after choosing ${choice}`);
  }

  assert.strictEqual(fs.readFileSync(project, 'utf8'), csproj, 'the .csproj was modified');
  const tasks = vscode.workspace.getConfiguration('snescs').inspect('region');
  console.log(`SNESCS-TEST setting workspace=${tasks.workspaceValue}`);
  assert.strictEqual(tasks.workspaceValue, undefined, '"Use the project\'s region" should remove the setting');
  console.log('SNESCS-TEST all checks passed');
};
