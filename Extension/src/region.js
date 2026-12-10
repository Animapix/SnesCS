// SPDX-License-Identifier: MPL-2.0
'use strict';
// PAL or NTSC for the game: the switch writes <SnesRegion> in its .csproj, so the region
// is the same for Play, Export and dotnet build. The snescs.region setting, when set by
// hand, still overrides the project without changing it.
const vscode = require('vscode');
const fs = require('fs');
const { REGIONS, buildRegion, withRegion } = require('./projects');

function readProject(project) {
  try { return fs.readFileSync(project, 'utf8'); } catch { return ''; }
}

function setting(project) {
  const scope = project ? vscode.Uri.file(project) : undefined;
  return vscode.workspace.getConfiguration('snescs', scope).get('region', 'project');
}

/** { region, override, own } for the next build of the project. */
function regionFor(project) {
  return buildRegion(setting(project), readProject(project));
}

/** Arguments to add to `dotnet build`. */
function buildArguments(project) {
  const { region, override } = regionFor(project);
  return override ? [`-p:SnesRegion=${region}`] : [];
}

/** What the panel and the status bar show for the open games. */
function summary(projects) {
  if (!projects.length) return null;
  const regions = projects.map(regionFor);
  const chosen = setting(projects[0]);
  const same = regions.every(r => r.region === regions[0].region);
  if (!same) return { text: 'PAL/NTSC', label: 'Each project\'s own', description: 'project settings', region: null };
  const info = REGIONS[regions[0].region];
  return {
    text: info.label,
    region: info.label,
    label: `${info.label} · ${info.fps} frames per second`,
    description: chosen === 'project' ? 'project setting' : 'snescs.region setting',
    tooltip: `${info.label} console (${info.area}), ${info.fps} frames per second.\n` +
      (chosen === 'project' ? 'Region saved in the .csproj file (<SnesRegion>, NTSC by default).' : 'Set by the snescs.region setting; the .csproj file says otherwise.') +
      '\nClick to change it.',
  };
}

/** Writes <SnesRegion> in the .csproj, through the editor so an open, unsaved file is not lost. */
async function saveRegion(project, value) {
  const document = await vscode.workspace.openTextDocument(vscode.Uri.file(project));
  const text = document.getText();
  const changed = withRegion(text, value);
  if (changed === text) return true;
  const edit = new vscode.WorkspaceEdit();
  edit.replace(document.uri, new vscode.Range(document.positionAt(0), document.positionAt(text.length)), changed);
  return (await vscode.workspace.applyEdit(edit)) && document.save();
}

/**
 * Asks PAL or NTSC and saves it in the .csproj of `getProject()`, the game of the panel.
 * "project" only removes a snescs.region setting. `value` skips the question (used by the tests).
 */
async function chooseRegion(getProject, value) {
  const project = getProject();
  const current = project ? regionFor(project).region : 'NTSC';
  const items = [
    { value: 'PAL', label: 'PAL', description: 'Europe · 50 frames per second',
      detail: 'Like a European console. Movement counted in pixels per frame looks slower.' },
    { value: 'NTSC', label: 'NTSC', description: 'Japan and America · 60 frames per second',
      detail: 'Like a Japanese or American console. The game runs a little faster.' },
  ].map(item => ({ ...item, picked: item.value === current, label: item.value === current ? `$(check) ${item.label}` : item.label }));
  const choice = value === 'project' ? { value } : value ? items.find(item => item.value === value) : await vscode.window.showQuickPick(items, {
    title: 'Console region',
    placeHolder: 'Which console should your game run on? It is saved in the .csproj file.',
  });
  if (!choice) return null;
  // A region chosen before 0.3.2 was kept in the settings: remove it, the .csproj decides now.
  const config = vscode.workspace.getConfiguration('snescs', project ? vscode.Uri.file(project) : undefined);
  const inspect = config.inspect('region') || {};
  if (inspect.workspaceFolderValue !== undefined) await config.update('region', undefined, vscode.ConfigurationTarget.WorkspaceFolder);
  if (inspect.workspaceValue !== undefined) await config.update('region', undefined, vscode.ConfigurationTarget.Workspace);
  if (inspect.globalValue !== undefined) await config.update('region', undefined, vscode.ConfigurationTarget.Global);
  if (choice.value !== 'project' && project && !(await saveRegion(project, choice.value))) {
    vscode.window.showErrorMessage(`The region could not be saved in ${project}.`);
    return null;
  }
  return choice.value;
}

/** The small "PAL" / "NTSC" button next to Play in the status bar. */
function createStatusItem() {
  const item = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Left, 99);
  item.command = 'snescs.chooseRegion';
  return item;
}

function updateStatusItem(item, projects) {
  const info = summary(projects);
  if (!info) { item.hide(); return; }
  item.text = `$(globe) ${info.text}`;
  item.tooltip = info.tooltip || 'The projects do not have the same region. Click to choose one for all of them.';
  item.show();
}

module.exports = { regionSetting: setting, regionFor, buildArguments, summary, chooseRegion, createStatusItem, updateStatusItem };
