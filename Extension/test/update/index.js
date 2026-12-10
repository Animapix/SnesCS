// SPDX-License-Identifier: MPL-2.0
'use strict';
// Runs inside VS Code (--extensionTestsPath) on a game whose .csproj names an older SnesCS:
// the panel shows the update notice, its button moves the game to the latest version
// from NuGet, and the notice goes away. Needs an Internet connection.
const assert = require('assert');
const fs = require('fs');
const vscode = require('vscode');

const wait = async (condition, what) => {
  for (let i = 0; i < 100; i++) { if (condition()) return; await new Promise(resolve => setTimeout(resolve, 200)); }
  throw new Error(`timed out: ${what}`);
};

exports.run = async function () {
  const extension = vscode.extensions.getExtension('animapix.snescs');
  const { view } = await extension.activate();
  await wait(() => view.latestSdk, 'latest SnesCS version from NuGet');
  const before = view.state();
  assert.ok(before.sdk, 'no update notice for an older SnesCS');
  console.log(`SNESCS-TEST notice: uses ${before.sdk.version}, ${before.sdk.latest} available`);

  const result = await view.handleMessage({ type: 'updateSdk' });
  assert.deepStrictEqual(result, before.sdk);
  const text = fs.readFileSync(before.current, 'utf8');
  assert.ok(text.includes(`Include="SnesCS" Version="${before.sdk.latest}"`), 'the .csproj was not updated');
  assert.strictEqual(view.state().sdk, null, 'the notice is still shown');
  console.log(`SNESCS-TEST updated to ${before.sdk.latest}`);
};
