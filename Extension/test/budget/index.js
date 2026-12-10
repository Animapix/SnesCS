// SPDX-License-Identifier: MPL-2.0
'use strict';
// Runs inside VS Code (--extensionTestsPath) on a game already built once (Mushroom Quest).
// Reads the "Cartridge budget" section of the panel, then rewrites the report as a
// build would, and checks that the panel follows.
const assert = require('assert');
const fs = require('fs');
const path = require('path');
const vscode = require('vscode');

const wait = ms => new Promise(resolve => setTimeout(resolve, ms));

exports.run = async function () {
  const { view } = await vscode.extensions.getExtension('animapix.snescs').activate();
  const gaugesShown = () => view.state().budget.gauges;
  const items = gaugesShown();
  for (const g of items) console.log(`SNESCS-TEST ${g.label}: ${g.percent}% · ${g.detail} (${g.level})`);
  assert.deepStrictEqual(items.map(g => g.label), ['Cartridge', 'Variables', 'Stack', 'Audio RAM']);
  for (const part of items[0].parts) console.log(`SNESCS-TEST   ${part.label}: ${part.bytes}`);
  assert.ok(items[0].parts.length >= 3, 'cartridge contents');

  // A build rewrites the report: the panel reads it again.
  const project = (await vscode.workspace.findFiles('*.csproj'))[0].fsPath;
  const file = (await vscode.workspace.findFiles('obj/**/snes-budget.json'))
    .map(u => u.fsPath).sort((a, b) => fs.statSync(b).mtimeMs - fs.statSync(a).mtimeMs)[0];
  const original = fs.readFileSync(file, 'utf8');
  try {
    const report = JSON.parse(original);
    report.variables.used = report.variables.limit - 100;
    fs.writeFileSync(file, JSON.stringify(report));
    await wait(1500);
    const variables = gaugesShown().find(g => g.label === 'Variables');
    console.log(`SNESCS-TEST after=${variables.percent} % level=${variables.level}`);
    assert.strictEqual(variables.level, 'full');
  } finally {
    fs.writeFileSync(file, original);
  }
  console.log(`SNESCS-TEST project=${path.basename(project)}`);
  console.log('SNESCS-TEST all checks passed');
};
