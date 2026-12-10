// SPDX-License-Identifier: MPL-2.0
'use strict';
// Runs inside VS Code (--extensionTestsPath) on a game such as The Crossing, with Mesen
// found by the extension (MESEN_EXE for example). Measures where the game spends its time,
// checks the panel, then opens the most expensive method of the game from the panel.
const assert = require('assert');
const vscode = require('vscode');

exports.run = async function () {
  const { view } = await vscode.extensions.getExtension('animapix.snescs').activate();
  const project = (await vscode.workspace.findFiles('*.csproj'))[0].fsPath;
  assert.strictEqual(view.state().profile, null);
  assert.strictEqual(view.state().profileNeedsMesen, false, 'Mesen not found');

  const started = Date.now();
  const summary = await view.handleMessage({ type: 'measure' });
  assert.ok(summary, 'no measure');
  console.log(`SNESCS-TEST seconds=${Math.round((Date.now() - started) / 1000)} frames=${summary.frames} region=${summary.region}`);
  console.log(`SNESCS-TEST busy=${summary.busyMs.toFixed(3)} free=${summary.freeMs.toFixed(3)} load=${(summary.load * 100).toFixed(1)}%`);
  for (const m of summary.methods) console.log(`SNESCS-TEST   ${m.name}: ${m.ms.toFixed(3)} ms (SDK ${m.sdkMs.toFixed(3)})`);
  assert.strictEqual(summary.frames, 300);
  assert.ok(summary.methods.length > 0 && summary.busyMs > 0);
  // Busy and free time make the whole frame.
  assert.ok(Math.abs(summary.busyMs + summary.freeMs - summary.frameMs) < 0.2, 'busy + free is not one frame');
  const total = summary.methods.reduce((sum, m) => sum + m.ms, 0);
  assert.ok(total <= summary.busyMs + 1e-9, 'the methods take more than the busy time');
  assert.ok(view.state().profile && view.state().profile.methods.length === summary.methods.length, 'the panel does not show the measure');

  const top = summary.methods.find(m => !m.method.endsWith('.Main')) || summary.methods[0];
  const found = await view.handleMessage({ type: 'openMethod', method: top.method });
  assert.ok(found, `${top.method} not found`);
  const editor = vscode.window.activeTextEditor;
  const line = editor.document.lineAt(editor.selection.active.line).text;
  console.log(`SNESCS-TEST open ${top.method} -> ${editor.document.fileName}:${found.line + 1} ${line.trim()}`);
  const member = top.method.split('.').pop();
  assert.ok(line.includes(member === 'ctor' ? top.method.split('.')[0] : member), 'the editor is not on the method');
  console.log('SNESCS-TEST all checks passed');
};
