// SPDX-License-Identifier: MPL-2.0
'use strict';
// The "SnesCS" panel in the activity bar, drawn as a small web page (panelHtml.js):
// Play button, region switch, cartridge budget, time per frame, music, emulator and help links.
const vscode = require('vscode');
const crypto = require('crypto');
const fs = require('fs');
const path = require('path');
const { emulatorLabel } = require('./emulators');
const { findBudgetFile, readReport, gauges } = require('./budget');
const { renderBody, renderPage } = require('./panelHtml');
const { CHANGES_URL, sdkStatus } = require('./sdkVersion');
const { isMesen } = require('./profiler');
const { findMusicFiles, findSoundFiles } = require('./studioFiles');

const LINKS = {
  sdk: 'https://github.com/Animapix/SnesCS/blob/main/docs/SDK.md',
  mesen: 'https://www.mesen.ca/',
  changes: CHANGES_URL,
};

const SOURCE_LABELS = {
  setting: 'Chosen in the settings',
  SNESCS_EMULATOR: 'Variable SNESCS_EMULATOR',
  MESEN_EXE: 'Variable MESEN_EXE',
  PATH: 'Detected automatically',
  install: 'Detected automatically',
};

const time = date => date.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' });

class SnesView {
  /**
   * @param {object} sources
   * @param {() => string[]} sources.getProjects SnesCS projects of the workspace.
   * @param {() => string} sources.getCurrent The game the panel describes.
   * @param {(project: string) => void} sources.setCurrent Called when the student picks another game.
   * @param {() => object|null} sources.detectEmulator Emulator found without asking the user.
   * @param {(project: string) => object} sources.getRegion region.regionFor().
   * @param {(project: string) => string} sources.getRegionSetting 'project', 'PAL' or 'NTSC'.
   */
  constructor(sources) {
    Object.assign(this, sources);
    this.busy = null;
    this.lastBuild = null;
    this.view = null;
    this.timer = null;
    this.latestSdk = null;
    this.profiles = new Map(); // project → last time measure
  }

  resolveWebviewView(view) {
    this.view = view;
    view.webview.options = { enableScripts: true };
    const nonce = crypto.randomBytes(16).toString('base64');
    view.webview.html = renderPage(this.state(), nonce, view.webview.cspSource);
    view.webview.onDidReceiveMessage(message => this.handleMessage(message));
    view.onDidChangeVisibility(() => { if (view.visible) this.refresh(); });
    view.onDidDispose(() => { this.view = null; });
  }

  /** Redraws the panel; several changes in a row give one redraw. */
  refresh() {
    clearTimeout(this.timer);
    this.timer = setTimeout(() => {
      if (this.view && this.view.visible) this.view.webview.postMessage({ type: 'render', html: renderBody(this.state()) });
    }, 30);
  }

  /** The latest SnesCS version on NuGet, or null while unknown (offline). */
  setLatestSdk(version) { this.latestSdk = version; this.refresh(); }

  /** 'build', 'export' or null, while play or export is running. */
  setBusy(kind) { this.busy = kind; this.refresh(); }

  /** The last time measure of a game (profiler.summarize), stamped with the time of day. */
  setProfile(project, summary) {
    this.profiles.set(project, { ...summary, time: time(new Date()) });
    this.refresh();
  }

  /** Result of the last build started from VS Code. */
  setLastBuild(ok, configuration, region) {
    this.lastBuild = { ok, kind: configuration, region, time: time(new Date()) };
    this.refresh();
  }

  /** Everything the page shows, as plain data (also read by the integration tests). */
  state() {
    const projects = this.getProjects();
    if (!projects.length) return { empty: true };
    const current = projects.includes(this.getCurrent()) ? this.getCurrent() : projects[0];
    const own = this.getRegion(current);
    const setting = this.getRegionSetting(current);
    const found = findBudgetFile(path.dirname(current));
    const report = found && readReport(found.path);
    const emulator = this.detectEmulator();
    const emulatorOk = Boolean(emulator && !emulator.missing);
    let csproj = '';
    try { csproj = fs.readFileSync(current, 'utf8'); } catch { /* deleted while drawing */ }
    return {
      empty: false,
      projects: projects.map(p => ({ id: p, name: path.basename(p, '.csproj'), folder: relativeFolder(p) })),
      current,
      name: path.basename(current, '.csproj'),
      folder: relativeFolder(current),
      busy: this.busy,
      lastBuild: this.lastBuild,
      region: { active: own.region, fromProject: setting === 'project', own: own.own },
      sdk: sdkStatus(csproj, this.latestSdk),
      profile: this.profiles.get(current) || null,
      music: findMusicFiles(path.dirname(current)),
      sounds: findSoundFiles(path.dirname(current)),
      profileNeedsMesen: !(emulatorOk && isMesen(emulator.path)),
      budget: report ? { time: time(new Date(found.time)), region: report.region, gauges: gauges(report) } : null,
      emulator: {
        ok: emulatorOk,
        name: emulatorOk ? emulatorLabel(emulator) : 'No emulator found',
        detail: emulatorOk ? SOURCE_LABELS[emulator.source] || emulator.path
          : emulator ? `Not found: ${emulator.path}` : 'Install Mesen or choose your emulator',
      },
    };
  }

  /** Clicks in the page. Returns what the command returned (used by the tests). */
  handleMessage(message) {
    const state = this.state();
    const project = state.current;
    switch (message && message.type) {
      case 'play': return vscode.commands.executeCommand('snescs.playProject', { project });
      case 'updateSdk': return vscode.commands.executeCommand('snescs.updateSdk', { project });
      case 'export': return vscode.commands.executeCommand('snescs.exportGame', { project });
      case 'measure': return vscode.commands.executeCommand('snescs.measureTime', { project });
      case 'newMusic': return vscode.commands.executeCommand('snescs.newMusic', { project });
      case 'openMusic':
        return state.music.some(m => m.file === message.file)
          ? vscode.commands.executeCommand('snescs.openInStudio', { file: message.file }) : undefined;
      case 'newSound': return vscode.commands.executeCommand('snescs.newSound', { project });
      case 'openSound':
        return state.sounds.some(s => s.file === message.file && s.studio)
          ? vscode.commands.executeCommand('snescs.openInStudio', { file: message.file }) : undefined;
      case 'openMethod': return vscode.commands.executeCommand('snescs.openMethod', { project, method: message.method });
      case 'region': return vscode.commands.executeCommand('snescs.chooseRegion', message.value);
      case 'selectProject':
        if (this.getProjects().includes(message.project)) { this.setCurrent(message.project); this.refresh(); }
        return undefined;
      case 'emulator': return vscode.commands.executeCommand('snescs.chooseEmulator');
      case 'problems': return vscode.commands.executeCommand('workbench.actions.view.problems');
      case 'walkthrough': return vscode.commands.executeCommand('snescs.openWalkthrough');
      case 'newGame': return vscode.commands.executeCommand('snescs.newGame');
      case 'openFolder': return vscode.commands.executeCommand('workbench.action.files.openFolder');
      case 'link': return LINKS[message.id] ? vscode.env.openExternal(vscode.Uri.parse(LINKS[message.id])) : undefined;
      case 'ready': this.refresh(); return undefined;
      default: return undefined;
    }
  }
}

/** Folder of the project relative to the workspace, or '' when it is the workspace folder itself. */
function relativeFolder(project) {
  const folder = path.dirname(project);
  const relative = vscode.workspace.asRelativePath(folder, false);
  return relative === folder || path.isAbsolute(relative) ? '' : relative;
}

module.exports = { SnesView, relativeFolder };
