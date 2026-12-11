// SPDX-License-Identifier: MPL-2.0
'use strict';
// SnesCS for VS Code: one button to build the game and open the ROM in an emulator.
const vscode = require('vscode');
const childProcess = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { findEmulator, buildLaunch } = require('./emulators');
const { isSnesProject, findOwningProject, findNewestRom } = require('./projects');
const { SnesView, relativeFolder } = require('./view');
const errorHelp = require('./errorHelp');
const setup = require('./setup');
const imagePreview = require('./imagePreview');
const region = require('./region');
const sdkVersion = require('./sdkVersion');
const profiler = require('./profiler');
const studio = require('./studio');
const { findBudgetFile, readReport } = require('./budget');

const EMULATOR_DOWNLOAD = 'https://www.mesen.ca/';
let output;
let projects = [];
let running = false;
let view;
// The game picked in the panel's list, until the student opens a file of another game.
let selected = null;

function activate(context) {
  output = vscode.window.createOutputChannel('SnesCS');

  const button = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Left, 100);
  button.text = '$(play) Play';
  button.tooltip = 'Build the game and run it in the Super NES emulator';
  button.command = 'snescs.play';

  const regionButton = region.createStatusItem();
  view = new SnesView({
    getProjects: () => projects,
    getCurrent: () => currentProject(context),
    setCurrent: project => { selected = project; context.workspaceState.update('snescs.lastProject', project); },
    detectEmulator,
    getRegion: project => region.regionFor(project),
    getRegionSetting: project => region.regionSetting(project),
  });
  const showRegion = () => { region.updateStatusItem(regionButton, projects); view.refresh(); };

  const refresh = async () => {
    projects = await findSnesProjects();
    await vscode.commands.executeCommand('setContext', 'snescs.projectOpen', projects.length > 0);
    if (projects.length) button.show(); else button.hide();
    showRegion();
    imagePreview.checkAll();
  };

  // The compiler rewrites snes-budget.json after each build, from VS Code or the terminal.
  const budgetWatcher = vscode.workspace.createFileSystemWatcher('**/obj/**/snes-budget.json');
  budgetWatcher.onDidChange(() => view.refresh());
  budgetWatcher.onDidCreate(() => view.refresh());
  // The Music and Sound effects sections list the StudioSNES projects and whether they are in the game.
  const musicWatcher = vscode.workspace.createFileSystemWatcher('**/*.{studiosnes.json,bank.json,wav}');
  musicWatcher.onDidCreate(() => view.refresh());
  musicWatcher.onDidDelete(() => view.refresh());
  const watcher = vscode.workspace.createFileSystemWatcher('**/*.csproj');
  watcher.onDidCreate(refresh);
  watcher.onDidChange(refresh);
  watcher.onDidDelete(refresh);

  context.subscriptions.push(
    output, button, regionButton, watcher, budgetWatcher, musicWatcher,
    vscode.window.onDidChangeActiveTextEditor(editor => {
      const owner = editor && findOwningProject(editor.document.uri.fsPath, projects);
      if (owner && owner !== selected) { selected = null; view.refresh(); }
    }),
    vscode.window.registerWebviewViewProvider('snescs.overview', view),
    vscode.workspace.onDidChangeConfiguration(event => { if (event.affectsConfiguration('snescs.emulator')) view.refresh(); }),
    vscode.workspace.onDidChangeWorkspaceFolders(refresh),
    vscode.workspace.onDidChangeConfiguration(event => { if (event.affectsConfiguration('snescs')) showRegion(); }),
    vscode.commands.registerCommand('snescs.chooseRegion', async value => { const chosen = await region.chooseRegion(() => (projects.includes(currentProject(context)) ? currentProject(context) : projects[0]), typeof value === 'string' ? value : undefined); showRegion(); return chosen; }),
    vscode.commands.registerCommand('snescs.play', () => play(context)),
    vscode.commands.registerCommand('snescs.playProject', item => play(context, item && item.project)),
    vscode.commands.registerCommand('snescs.exportGame', arg => exportGame(context, arg && arg.project ? arg : {})),
    vscode.commands.registerCommand('snescs.chooseEmulator', chooseEmulator),
    vscode.commands.registerCommand('snescs.refresh', refresh),
    vscode.commands.registerCommand('snescs.updateSdk', arg => updateSdk(context, arg && arg.project)),
    vscode.commands.registerCommand('snescs.measureTime', arg => measureTime(context, arg && arg.project)),
    studio.register(context, () => setup.markMusic(context)),
    vscode.commands.registerCommand('snescs.openInStudio', (arg = {}) => studio.openInStudio(arg.fsPath || arg.file)),
    vscode.commands.registerCommand('snescs.newMusic', async (arg = {}) => studio.newMusic(arg.project || await pickProject(context), arg)),
    vscode.commands.registerCommand('snescs.newSound', async (arg = {}) => studio.newSound(arg.project || await pickProject(context), arg)),
    vscode.commands.registerCommand('snescs.openMethod', arg => openMethod(arg && arg.project, arg && arg.method)),
  );
  // Once per session: a game on an older SnesCS gets an update notice in the panel.
  sdkVersion.fetchLatest().then(latest => view.setLatestSdk(latest));
  errorHelp.register(context, () => setup.markExplained(context));
  imagePreview.register(context, () => projects);
  const checked = setup.register(context, output, detectEmulator, () => view.refresh(), () => projects.length > 0);
  // The returned object is the extension's API, used by the integration test.
  return Promise.all([refresh(), checked]).then(() => ({ view, studio, setup }));
}

function deactivate() {}

async function findSnesProjects() {
  const files = await vscode.workspace.findFiles('**/*.csproj', '**/{bin,obj,node_modules,.git}/**', 100);
  const found = [];
  for (const file of files) {
    try { if (isSnesProject(fs.readFileSync(file.fsPath, 'utf8'))) found.push(file.fsPath); } catch { /* unreadable project */ }
  }
  return found.sort();
}

/** The game the panel describes: the one of the open file, the last one played, or the first. */
function currentProject(context) {
  const editor = vscode.window.activeTextEditor;
  const owner = editor && findOwningProject(editor.document.uri.fsPath, projects);
  const last = context.workspaceState.get('snescs.lastProject');
  if (selected && projects.includes(selected)) return selected;
  return owner || (projects.includes(last) ? last : projects[0]);
}

/** Picks the project of the open file, the only project, or asks. */
async function pickProject(context) {
  if (!projects.length) projects = await findSnesProjects();
  if (!projects.length) {
    vscode.window.showWarningMessage('No SnesCS project in this folder. Open the folder that contains your game\'s .csproj file.');
    return null;
  }
  const editor = vscode.window.activeTextEditor;
  const owner = editor && findOwningProject(editor.document.uri.fsPath, projects);
  if (owner) return owner;
  if (projects.length === 1) return projects[0];

  const last = context.workspaceState.get('snescs.lastProject');
  const items = projects.map(project => ({
    label: path.basename(project, '.csproj'),
    description: relativeFolder(project),
    project,
  })).sort((a, b) => (b.project === last) - (a.project === last));
  const choice = await vscode.window.showQuickPick(items, { placeHolder: 'Which game do you want to run?' });
  if (choice) await context.workspaceState.update('snescs.lastProject', choice.project);
  return choice ? choice.project : null;
}

async function play(context, chosenProject) {
  if (running) return null;
  running = true;
  try {
    const project = chosenProject || await pickProject(context);
    if (!project) return null;
    await vscode.workspace.saveAll(false);
    if (!(await setup.requireDotnet())) return null;

    const started = Date.now() - 1000;
    view.setBusy('build');
    const built = await build(project).finally(() => view.setBusy(null));
    view.setLastBuild(built, 'Debug', region.regionFor(project).region);
    if (!built) {
      // Not awaited: the Play button must work again while the message is still open.
      vscode.window.showErrorMessage('The build failed. The errors are listed in the Problems panel.', 'Show problems')
        .then(choice => { if (choice) vscode.commands.executeCommand('workbench.actions.view.problems'); });
      return null;
    }

    const rom = findNewestRom(path.dirname(project), started);
    if (!rom) {
      vscode.window.showErrorMessage('The build succeeded, but no .sfc ROM was found in the project\'s bin folder.');
      return null;
    }

    const emulator = await resolveEmulator();
    if (!emulator) return null;
    const launched = await launch(emulator, rom);
    if (launched) await setup.markPlayed(context);
    return launched;
  } finally {
    running = false;
  }
}

/**
 * "Where does my game spend its time?": builds the game, runs it in Mesen without a window
 * for a few seconds while it plays by itself, and shows the time of each method in the panel.
 * Returns the summary (see profiler.summarize), or null.
 */
async function measureTime(context, chosenProject) {
  if (running) return null;
  running = true;
  try {
    const project = chosenProject || await pickProject(context);
    if (!project) return null;
    await vscode.workspace.saveAll(false);
    if (!(await setup.requireDotnet())) return null;
    const emulator = await resolveEmulator();
    if (!emulator) return null;
    if (!profiler.isMesen(emulator.path)) {
      vscode.window.showWarningMessage('The measure needs Mesen: it plays the game without a window to time it. Your games still open in your own emulator.', 'Download Mesen', 'Choose the emulator…')
        .then(choice => {
          if (choice === 'Download Mesen') vscode.env.openExternal(vscode.Uri.parse(EMULATOR_DOWNLOAD));
          if (choice === 'Choose the emulator…') chooseEmulator();
        });
      return null;
    }

    const folder = path.dirname(project);
    const started = Date.now() - 1000;
    view.setBusy('profile');
    try {
      const built = await build(project);
      view.setLastBuild(built, 'Debug', region.regionFor(project).region);
      if (!built) {
        vscode.window.showErrorMessage('The build failed. Fix the errors in the Problems panel, then measure again.');
        return null;
      }
      const rom = findNewestRom(folder, started);
      const budget = findBudgetFile(folder);
      const codeFile = budget && path.join(path.dirname(budget.path), 'snes-code.json');
      if (!rom || !codeFile || !fs.existsSync(codeFile)) {
        vscode.window.showWarningMessage('This game\'s version of SnesCS does not describe its code yet. Update its SnesCS package to measure it.');
        return null;
      }
      const watch = profiler.plan(JSON.parse(fs.readFileSync(codeFile, 'utf8')));
      if (!watch) {
        vscode.window.showWarningMessage('The measure cannot find SnesConsole.WaitForFrame in this game.');
        return null;
      }
      const script = path.join(context.globalStorageUri.fsPath, 'measure-time.lua');
      fs.mkdirSync(path.dirname(script), { recursive: true });
      fs.writeFileSync(script, profiler.luaScript(watch));
      const text = await vscode.window.withProgress({
        location: vscode.ProgressLocation.Notification, cancellable: true,
        title: 'Measuring where the game spends its time (about 20 seconds)',
      }, (progress, token) => runMesen(profiler.mesenProgram(emulator.path, process.platform), rom, script, token));
      if (text === null) return null;
      const summary = profiler.summarize(watch, profiler.parseOutput(text), readReport(budget.path).region);
      if (!summary) {
        output.appendLine(text);
        vscode.window.showErrorMessage('Mesen did not return a measure. The details are in the SnesCS output.', 'Show details')
          .then(choice => { if (choice) output.show(); });
        return null;
      }
      view.setProfile(project, summary);
      vscode.commands.executeCommand('snescs.overview.focus');
      return summary;
    } finally {
      view.setBusy(null);
    }
  } finally {
    running = false;
  }
}

/** Runs Mesen's test mode on the ROM with the Lua script. Returns its output, or null. */
function runMesen(program, rom, script, token) {
  const args = ['--testRunner', '--timeout=300', rom, script];
  output.appendLine(`Measure: ${program} ${args.map(a => JSON.stringify(a)).join(' ')}`);
  return new Promise(resolve => {
    let text = '';
    const child = childProcess.spawn(program, args, { cwd: path.dirname(rom), windowsHide: true });
    token.onCancellationRequested(() => child.kill());
    child.stdout.on('data', chunk => { text += chunk; });
    child.stderr.on('data', chunk => output.append(String(chunk)));
    child.once('error', error => {
      output.appendLine(`Measure failed: ${error.message}`);
      vscode.window.showErrorMessage(`Cannot start Mesen for the measure: ${error.message}`);
      resolve(null);
    });
    child.once('close', () => resolve(token.isCancellationRequested ? null : text));
  });
}

/** Opens the C# file of a game method at its declaration (a click in the measure). */
async function openMethod(project, method) {
  if (!project || !method) return null;
  const pattern = new vscode.RelativePattern(path.dirname(project), '**/*.cs');
  const uris = await vscode.workspace.findFiles(pattern, '{**/bin/**,**/obj/**}');
  const files = uris.map(uri => ({ file: uri.fsPath, text: fs.readFileSync(uri.fsPath, 'utf8') }));
  const found = profiler.findMethod(method, files);
  if (!found) {
    vscode.window.showInformationMessage(`${method} was not found in the game's files.`);
    return null;
  }
  const position = new vscode.Position(found.line, 0);
  await vscode.window.showTextDocument(vscode.Uri.file(found.file), { selection: new vscode.Range(position, position) });
  return found;
}

/**
 * Builds in Release and copies the ROM where the student wants, under the game's name,
 * ready to share or to put on a flash cartridge.
 * The test passes { project, destination } to skip the questions.
 */
/**
 * Moves the game's SnesCS package reference to the latest version on NuGet.
 * Returns { version, latest } when the .csproj changed, or null.
 */
async function updateSdk(context, project) {
  project = project || currentProject(context);
  if (!project) return null;
  const latest = view.latestSdk || await sdkVersion.fetchLatest();
  const document = await vscode.workspace.openTextDocument(project);
  const text = document.getText();
  const status = sdkVersion.sdkStatus(text, latest);
  if (!status) {
    vscode.window.showInformationMessage(latest ? `This game already uses the latest SnesCS (${latest}).` : 'NuGet could not be reached. Check your Internet connection.');
    return null;
  }
  // An edit of the open document keeps any change the student has not saved yet.
  const edit = new vscode.WorkspaceEdit();
  edit.replace(document.uri, new vscode.Range(document.positionAt(0), document.positionAt(text.length)), sdkVersion.withSdkVersion(text, status.latest));
  if (!(await vscode.workspace.applyEdit(edit)) || !(await document.save())) {
    vscode.window.showErrorMessage(`The project file ${path.basename(project)} could not be changed.`);
    return null;
  }
  view.refresh();
  const name = path.basename(project, '.csproj');
  vscode.window.showInformationMessage(`${name} now uses SnesCS ${status.latest}. The next build downloads it.`, 'What\'s new')
    .then(choice => { if (choice) vscode.env.openExternal(vscode.Uri.parse(sdkVersion.CHANGES_URL)); });
  return status;
}

async function exportGame(context, options = {}) {
  if (running) return null;
  running = true;
  try {
    const project = options.project || await pickProject(context);
    if (!project) return null;
    await vscode.workspace.saveAll(false);
    if (!(await setup.requireDotnet())) return null;

    const name = path.basename(project, '.csproj');
    let destination = options.destination;
    if (!destination) {
      const desktop = path.join(os.homedir(), 'Desktop');
      const folder = context.globalState.get('snescs.exportFolder') || (fs.existsSync(desktop) ? desktop : os.homedir());
      const picked = await vscode.window.showSaveDialog({
        title: `Export ${name}`,
        saveLabel: 'Export',
        defaultUri: vscode.Uri.file(path.join(folder, `${name}.sfc`)),
        filters: { 'Super NES ROM': ['sfc'] },
      });
      if (!picked) return null;
      destination = picked.fsPath;
    }

    const started = Date.now() - 1000;
    view.setBusy('export');
    const built = await build(project, 'Release').finally(() => view.setBusy(null));
    view.setLastBuild(built, 'Release', region.regionFor(project).region);
    if (!built) {
      vscode.window.showErrorMessage('The build failed: the game was not exported. The errors are listed in the Problems panel.', 'Show problems')
        .then(choice => { if (choice) vscode.commands.executeCommand('workbench.actions.view.problems'); });
      return null;
    }
    const rom = findNewestRom(path.dirname(project), started);
    if (!rom) {
      vscode.window.showErrorMessage('The build succeeded, but no .sfc ROM was found in the project\'s bin folder.');
      return null;
    }
    try { fs.copyFileSync(rom, destination); }
    catch (error) {
      vscode.window.showErrorMessage(`Cannot write ${destination}: ${error.message}`);
      return null;
    }
    await context.globalState.update('snescs.exportFolder', path.dirname(destination));

    const size = Math.round(fs.statSync(destination).size / 1024);
    const consoleRegion = region.regionFor(project).region;
    output.appendLine(`Exported: ${destination} (${size} KB, ${consoleRegion}, Release)`);
    if (!options.destination) {
      vscode.window.showInformationMessage(`${path.basename(destination)} is ready (${size} KB, ${consoleRegion}).`, 'Open folder', 'Play this ROM')
        .then(async choice => {
          if (choice === 'Open folder') vscode.commands.executeCommand('revealFileInOS', vscode.Uri.file(destination));
          if (choice === 'Play this ROM') { const emulator = await resolveEmulator(); if (emulator) launch(emulator, destination); }
        });
    }
    return { rom: destination, size, region: consoleRegion };
  } finally {
    running = false;
  }
}

/** Runs `dotnet build` as a VS Code task so errors reach the Problems panel. */
async function build(project, configuration = 'Debug') {
  const folder = vscode.workspace.getWorkspaceFolder(vscode.Uri.file(project)) || vscode.TaskScope.Workspace;
  const target = region.regionFor(project);
  const release = configuration === 'Release';
  const task = new vscode.Task(
    { type: 'snescs', project, configuration },
    folder,
    `${release ? 'Export' : 'Build'} ${path.basename(project, '.csproj')} (${target.region})`,
    'SnesCS',
    new vscode.ProcessExecution(setup.dotnetCommand(),
      ['build', project, '--nologo', ...(release ? ['-c', 'Release'] : []), ...region.buildArguments(project)],
      { cwd: path.dirname(project) }),
    '$msCompile',
  );
  task.presentationOptions = { reveal: vscode.TaskRevealKind.Silent, clear: true, showReuseMessage: false };

  return new Promise(resolve => {
    let execution;
    const listener = vscode.tasks.onDidEndTaskProcess(event => {
      if (event.execution !== execution) return;
      listener.dispose();
      resolve(event.exitCode === 0);
    });
    vscode.tasks.executeTask(task).then(value => { execution = value; }, error => {
      listener.dispose();
      output.appendLine(`Cannot start dotnet: ${error.message}`);
      vscode.window.showErrorMessage('Cannot start the build. Check that the .NET SDK is installed.');
      resolve(false);
    });
  });
}

/** Finds the emulator without asking the user. */
function detectEmulator() {
  return findEmulator({
    configured: vscode.workspace.getConfiguration('snescs').get('emulator.path'),
    env: process.env,
    platform: process.platform,
    homedir: os.homedir(),
    exists: candidate => fs.existsSync(candidate),
  });
}

/** Finds the emulator, or asks the user to choose or install one. */
async function resolveEmulator() {
  const emulator = detectEmulator();
  if (emulator && !emulator.missing) return emulator;
  const message = emulator
    ? `The emulator set in the settings cannot be found: ${emulator.path}`
    : 'No Super NES emulator found. Install one, for example Mesen, or tell the extension which one you use.';
  const choice = await vscode.window.showWarningMessage(message, 'Choose the emulator…', 'Download Mesen');
  if (choice === 'Download Mesen') vscode.env.openExternal(vscode.Uri.parse(EMULATOR_DOWNLOAD));
  if (choice === 'Choose the emulator…' && await chooseEmulator()) return resolveEmulator();
  return null;
}

/** Lets the user pick the emulator and saves it in the user settings. */
async function chooseEmulator() {
  const options = { canSelectMany: false, openLabel: 'Use this emulator', title: 'Choose the Super NES emulator' };
  if (process.platform === 'win32') options.filters = { 'Programs': ['exe'] };
  if (process.platform === 'darwin') options.defaultUri = vscode.Uri.file('/Applications');
  const picked = await vscode.window.showOpenDialog(options);
  if (!picked || !picked.length) return false;
  await vscode.workspace.getConfiguration('snescs').update('emulator.path', picked[0].fsPath, vscode.ConfigurationTarget.Global);
  vscode.window.showInformationMessage(`Emulator saved: ${picked[0].fsPath}`);
  return true;
}

function launch(emulator, rom) {
  const template = vscode.workspace.getConfiguration('snescs').get('emulator.arguments');
  const { command, args } = buildLaunch(emulator.path, template, rom, process.platform);
  output.appendLine(`Emulator (${emulator.source}): ${command} ${args.map(a => JSON.stringify(a)).join(' ')}`);

  return new Promise(resolve => {
    const child = childProcess.spawn(command, args, { cwd: path.dirname(rom), detached: true, stdio: 'ignore' });
    child.once('error', error => {
      output.appendLine(`Launch failed: ${error.message}`);
      vscode.window.showErrorMessage(`Cannot start the emulator: ${error.message}`);
      resolve(null);
    });
    child.once('spawn', () => {
      child.unref();
      resolve({ rom, emulator: emulator.path, pid: child.pid });
    });
  });
}

module.exports = { activate, deactivate };
