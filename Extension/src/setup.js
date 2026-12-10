// SPDX-License-Identifier: MPL-2.0
'use strict';
// "Get started": checks the tools, creates a new game, and keeps the context keys
// that tick the walkthrough steps (snescs.dotnetReady, snescs.emulatorReady, snescs.hasPlayed,
// snescs.errorExplained, snescs.musicExported). Each step has a "done" twin in package.json, shown once its key is true,
// and a notification congratulates the student when a step gets done during the session.
const vscode = require('vscode');
const childProcess = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { DOWNLOAD, REQUIRED_MAJOR, findDotnet, validateGameName } = require('./dotnet');
const sdkVersion = require('./sdkVersion');
const { celebration, newlyDone } = require('./progress');

const WALKTHROUGH = 'animapix.snescs#start';
const TEMPLATE_PACKAGE = 'SnesCS.Templates';
let dotnet = null;
let output = null;
let extensionContext = null;
let hasProject = () => false;
let emulatorReady = false;
let lastChecked = null; // the steps found done at the previous check, null before the first one

function run(command, args, options = {}) {
  return new Promise((resolve, reject) => {
    const env = { ...process.env, DOTNET_NOLOGO: '1', DOTNET_SKIP_FIRST_TIME_EXPERIENCE: '1' };
    childProcess.execFile(command, args, { env, windowsHide: true, timeout: 300000, ...options }, (error, stdout, stderr) => {
      if (output && options.log) output.appendLine(`> ${command} ${args.join(' ')}\n${stdout}${stderr}`);
      if (error) { error.output = `${stdout}${stderr}`; reject(error); } else resolve(stdout);
    });
  });
}

/** Finds .NET again and updates the walkthrough checks. */
async function checkSetup(detectEmulator) {
  // Once .NET 10 is found it stays; only look again while it is missing.
  if (!dotnet || !dotnet.ready) dotnet = await findDotnet({ platform: process.platform, env: process.env, homedir: os.homedir() }, run);
  const emulator = detectEmulator();
  emulatorReady = !!(emulator && !emulator.missing);
  await vscode.commands.executeCommand('setContext', 'snescs.dotnetReady', !!(dotnet && dotnet.ready));
  await vscode.commands.executeCommand('setContext', 'snescs.emulatorReady', emulatorReady);
  // Congratulate only for a step done since the last check, not for what was already there.
  const now = doneSteps();
  if (lastChecked) for (const id of newlyDone(lastChecked, now)) if (id === 'dotnet' || id === 'emulator') celebrate(id);
  lastChecked = now;
  return { dotnet, emulator };
}

/** Which steps of the guide are done, by step id. */
function doneSteps() {
  const state = key => !!(extensionContext && extensionContext.globalState.get(key, false));
  return {
    dotnet: !!(dotnet && dotnet.ready), emulator: emulatorReady, newGame: hasProject(),
    play: state('snescs.hasPlayed'), error: state('snescs.errorExplained'), music: state('snescs.musicExported'),
  };
}

/** The notification for a step just done, with a button to the next step of the guide. */
function celebrate(stepId) {
  const message = celebration(stepId, doneSteps());
  if (!message) return;
  vscode.window.showInformationMessage(message.text, message.button)
    .then(choice => { if (choice) openWalkthrough(message.next); });
}

/** The dotnet command to run: the one found on the PATH or in its install folder. */
function dotnetCommand() {
  return dotnet ? dotnet.path : 'dotnet';
}

/** Explains what is missing about .NET, with a button to fix it. Returns true when .NET is ready. */
async function requireDotnet() {
  if (!dotnet || !dotnet.ready) dotnet = await findDotnet({ platform: process.platform, env: process.env, homedir: os.homedir() }, run);
  if (dotnet && dotnet.ready) return true;
  const message = dotnet
    ? `SnesCS needs the .NET ${REQUIRED_MAJOR} SDK. The one on this computer is too old (${dotnet.majors.join(', ') || 'no SDK'}).`
    : `SnesCS needs the .NET ${REQUIRED_MAJOR} SDK, which is not installed on this computer.`;
  const choice = await vscode.window.showWarningMessage(message, 'Download .NET', 'Get started');
  if (choice === 'Download .NET') vscode.env.openExternal(vscode.Uri.parse(DOWNLOAD));
  if (choice === 'Get started') openWalkthrough();
  return false;
}

/** Opens the Get started guide, on a given step when `stepId` is a step id. */
function openWalkthrough(stepId) {
  const target = typeof stepId === 'string' ? { category: WALKTHROUGH, step: `${WALKTHROUGH}#${stepId}` } : WALKTHROUGH;
  return vscode.commands.executeCommand('workbench.action.openWalkthrough', target, false);
}

/**
 * The SnesCS template lives in a template folder of the extension's own (--debug:custom-hive),
 * not in the computer's list: a template installed by hand, outdated or registered twice,
 * cannot break "Create a new game". Returns the hive folder, with the latest template in it.
 */
async function templateHive(progress) {
  const hive = path.join(extensionContext.globalStorageUri.fsPath, 'dotnet-templates');
  const installed = extensionContext.globalState.get('snescs.templateVersion');
  const latest = await sdkVersion.fetchLatest();
  // Offline, a template already in the folder is good enough.
  if (installed && fs.existsSync(hive) && (!latest || latest === installed)) return hive;
  progress.report({ message: 'installing the SnesCS template…' });
  const id = latest ? `${TEMPLATE_PACKAGE}::${latest}` : TEMPLATE_PACKAGE;
  await run(dotnetCommand(), ['new', 'install', id, '--debug:custom-hive', hive], { log: true });
  await extensionContext.globalState.update('snescs.templateVersion', latest || 'unknown');
  return hive;
}

/**
 * Creates a game from the SnesCS template, then offers to open it.
 * The test passes { name, parent, open: false } to skip the questions.
 */
async function newGame(options = {}) {
  if (!(await requireDotnet())) return null;

  const name = options.name || await vscode.window.showInputBox({
    title: 'New Super NES game',
    prompt: 'Name of your game. It is also used for the folder and the project.',
    value: 'MyGame',
    validateInput: validateGameName,
  });
  if (!name) return null;

  let parent = options.parent;
  if (!parent) {
    const workspace = vscode.workspace.workspaceFolders && vscode.workspace.workspaceFolders[0];
    const picked = await vscode.window.showOpenDialog({
      canSelectFiles: false, canSelectFolders: true, canSelectMany: false,
      title: `Where should the ${name} folder go?`, openLabel: 'Create the game here',
      defaultUri: vscode.Uri.file(workspace ? path.dirname(workspace.uri.fsPath) : os.homedir()),
    });
    if (!picked || !picked.length) return null;
    parent = picked[0].fsPath;
  }
  const target = path.join(parent, name);
  if (fs.existsSync(target)) {
    vscode.window.showErrorMessage(`The folder ${target} already exists. Choose another name or another location.`);
    return null;
  }

  try {
    await vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: `Creating ${name}` }, async progress => {
      const hive = await templateHive(progress);
      progress.report({ message: 'creating the files…' });
      await run(dotnetCommand(), ['new', 'snes', '-n', name, '-o', target, '--debug:custom-hive', hive], { log: true });
      // A template installed earlier still names its own SnesCS version: a new game starts on the latest.
      const csproj = path.join(target, `${name}.csproj`);
      const text = fs.existsSync(csproj) ? fs.readFileSync(csproj, 'utf8') : '';
      const status = sdkVersion.sdkStatus(text, await sdkVersion.fetchLatest());
      if (status) fs.writeFileSync(csproj, sdkVersion.withSdkVersion(text, status.latest));
    });
  } catch (error) {
    output.appendLine(error.output || error.message);
    // Not awaited: the command returns at once, whether or not the student clicks.
    vscode.window.showErrorMessage('Creating the game failed. Check your Internet connection: the SnesCS template is downloaded from NuGet.', 'Show details')
      .then(choice => { if (choice) output.show(); });
    return null;
  }

  if (options.open !== false) {
    const uri = vscode.Uri.file(target);
    if (!vscode.workspace.workspaceFolders) await vscode.commands.executeCommand('vscode.openFolder', uri);
    else {
      const choice = await vscode.window.showInformationMessage(`${name} is ready. Do you want to open it?`, 'Open', 'Open in a new window');
      if (choice) await vscode.commands.executeCommand('vscode.openFolder', uri, { forceNewWindow: choice !== 'Open' });
    }
  }
  return target;
}

/** Ticks the "Run your game" step, now and in the next sessions. */
async function markPlayed(context) {
  const first = !context.globalState.get('snescs.hasPlayed', false);
  await context.globalState.update('snescs.hasPlayed', true);
  await vscode.commands.executeCommand('setContext', 'snescs.hasPlayed', true);
  if (first) celebrate('play');
}

/** Ticks the "Understand an error" step, now and in the next sessions. */
async function markExplained(context) {
  const first = !context.globalState.get('snescs.errorExplained', false);
  await context.globalState.update('snescs.errorExplained', true);
  await vscode.commands.executeCommand('setContext', 'snescs.errorExplained', true);
  if (first) celebrate('error');
}

/** Ticks the "Add music to your game" step, now and in the next sessions. */
async function markMusic(context) {
  const first = !context.globalState.get('snescs.musicExported', false);
  await context.globalState.update('snescs.musicExported', true);
  await vscode.commands.executeCommand('setContext', 'snescs.musicExported', true);
  if (first) celebrate('music');
}

function register(context, channel, detectEmulator, onChange, projectOpen) {
  output = channel;
  extensionContext = context;
  if (projectOpen) hasProject = projectOpen;
  const check = async () => { await checkSetup(detectEmulator); if (onChange) onChange(); };
  context.subscriptions.push(
    vscode.commands.registerCommand('snescs.newGame', newGame),
    vscode.commands.registerCommand('snescs.checkSetup', check),
    vscode.commands.registerCommand('snescs.openWalkthrough', () => openWalkthrough()),
    // After installing .NET or an emulator, the student comes back to VS Code.
    vscode.window.onDidChangeWindowState(state => { if (state.focused) check(); }),
    vscode.workspace.onDidChangeConfiguration(event => { if (event.affectsConfiguration('snescs.emulator')) check(); }),
  );
  vscode.commands.executeCommand('setContext', 'snescs.hasPlayed', context.globalState.get('snescs.hasPlayed', false));
  vscode.commands.executeCommand('setContext', 'snescs.errorExplained', context.globalState.get('snescs.errorExplained', false));
  vscode.commands.executeCommand('setContext', 'snescs.musicExported', context.globalState.get('snescs.musicExported', false));

  // Show the walkthrough once, the first time the extension starts.
  if (!context.globalState.get('snescs.walkthroughShown')) {
    context.globalState.update('snescs.walkthroughShown', true);
    openWalkthrough();
  }
  return check();
}

/** What the last check found, for the integration test. */
function status() { return { dotnet, steps: doneSteps() }; }

module.exports = { status, register, checkSetup, dotnetCommand, requireDotnet, markPlayed, markExplained, markMusic, newGame, openWalkthrough };
