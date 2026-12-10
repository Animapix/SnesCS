// SPDX-License-Identifier: MPL-2.0
'use strict';
// Runs inside VS Code (--extensionTestsPath). Opens a SnesCS game folder,
// checks what the SnesCS panel shows, then clicks Play in the panel and checks
// that the emulator started with the ROM.
const assert = require('assert');
const vscode = require('vscode');

exports.run = async function () {
  const extension = vscode.extensions.getExtension('animapix.snescs');
  assert.ok(extension, 'extension not loaded');
  const { view } = await extension.activate();
  await vscode.commands.executeCommand('workbench.view.extension.snescs');
  for (let i = 0; i < 50 && !view.view; i++) await new Promise(resolve => setTimeout(resolve, 200));

  const state = view.state();
  assert.strictEqual(state.empty, false);
  assert.strictEqual(state.projects.length, 1, 'expected one game');
  assert.strictEqual(state.folder, '', 'a game at the workspace root has no folder');
  console.log(`SNESCS-TEST game=${state.name} region=${state.region.active}`);
  console.log(`SNESCS-TEST emulator=${state.emulator.name} (${state.emulator.detail})`);
  assert.ok(view.view, 'the panel was not drawn');
  assert.ok(view.view.webview.html.includes(state.name), 'the panel does not show the game');
  console.log(`SNESCS-TEST panel drawn, ${view.view.webview.html.length} characters`);

  // Same message as a click on Play in the panel.
  const result = await view.handleMessage({ type: 'play' });
  assert.ok(result, 'play returned nothing: build, ROM or emulator failed');
  assert.ok(result.rom.toLowerCase().endsWith('.sfc'), `unexpected ROM ${result.rom}`);
  assert.ok(result.pid > 0, 'emulator has no process id');
  const after = view.state();
  assert.ok(after.lastBuild && after.lastBuild.ok && after.busy === null, 'build status not shown');
  // The published SnesCS 0.4.1 package writes no budget report: the panel must say so.
  const html = require('../../src/panelHtml').renderBody(after);
  assert.ok(after.budget || html.includes('does not measure the budget yet'), 'budget message');
  console.log(`SNESCS-TEST budget=${after.budget ? 'yes' : 'SDK without a report'}`);
  console.log(`SNESCS-TEST rom=${result.rom}`);
  console.log(`SNESCS-TEST pid=${result.pid} lastBuild=${after.lastBuild.time}`);
};
