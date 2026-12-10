// SPDX-License-Identifier: MPL-2.0
'use strict';
// PAL or NTSC for the games launched with Play, without editing the .csproj.
// The choice is the snescs.region setting, saved in the workspace.
const vscode = require('vscode');
const fs = require('fs');
const { REGIONS, buildRegion } = require('./projects');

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
    description: chosen === 'project' ? 'project setting' : 'chosen here',
    tooltip: `${info.label} console (${info.area}), ${info.fps} frames per second.\n` +
      (chosen === 'project' ? 'Region set by the project (<SnesRegion>, NTSC by default).' : 'Chosen in the extension; the .csproj file is not changed.') +
      '\nClick to change it.',
  };
}

/** Asks PAL, NTSC or the project's region. `value` skips the question (used by the tests). */
async function chooseRegion(getProjects, value) {
  const projects = getProjects();
  const own = projects.length ? buildRegion('project', readProject(projects[0])).own : 'NTSC';
  const current = setting(projects[0]);
  const items = [
    { value: 'PAL', label: 'PAL', description: 'Europe · 50 frames per second',
      detail: 'Like a European console. Movement counted in pixels per frame looks slower.' },
    { value: 'NTSC', label: 'NTSC', description: 'Japan and America · 60 frames per second',
      detail: 'Like a Japanese or American console. The game runs a little faster.' },
    { value: 'project', label: 'The project\'s region', description: `currently ${own}`,
      detail: 'Uses <SnesRegion> from the .csproj file, or NTSC if there is none.' },
  ].map(item => ({ ...item, picked: item.value === current, label: item.value === current ? `$(check) ${item.label}` : item.label }));
  const choice = value ? items.find(item => item.value === value) : await vscode.window.showQuickPick(items, {
    title: 'Console region',
    placeHolder: 'Which console should your game run on?',
  });
  if (!choice) return null;
  const target = vscode.workspace.workspaceFolders ? vscode.ConfigurationTarget.Workspace : vscode.ConfigurationTarget.Global;
  await vscode.workspace.getConfiguration('snescs').update('region', choice.value === 'project' ? undefined : choice.value, target);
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
