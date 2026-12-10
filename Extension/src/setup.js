// SPDX-License-Identifier: MPL-2.0
'use strict';
// "Get started": checks the tools, creates a new game, and keeps the context keys
// that tick the walkthrough steps (snescs.dotnetReady, snescs.emulatorReady, snescs.hasPlayed).
const vscode = require('vscode');
const childProcess = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { DOWNLOAD, REQUIRED_MAJOR, findDotnet, validateGameName } = require('./dotnet');
const sdkVersion = require('./sdkVersion');

const WALKTHROUGH = 'animapix.snescs#start';
const TEMPLATE_PACKAGE = 'SnesCS.Templates';
let dotnet = null;
let output = null;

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
  await vscode.commands.executeCommand('setContext', 'snescs.dotnetReady', !!(dotnet && dotnet.ready));
  await vscode.commands.executeCommand('setContext', 'snescs.emulatorReady', !!(emulator && !emulator.missing));
  return { dotnet, emulator };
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

function openWalkthrough() {
  return vscode.commands.executeCommand('workbench.action.openWalkthrough', WALKTHROUGH, false);
}

async function templateInstalled() {
  try { await run(dotnetCommand(), ['new', 'list', 'snes']); return true; } catch { return false; }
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
      if (!(await templateInstalled())) {
        progress.report({ message: 'installing the SnesCS template…' });
        await run(dotnetCommand(), ['new', 'install', TEMPLATE_PACKAGE], { log: true });
      }
      progress.report({ message: 'creating the files…' });
      await run(dotnetCommand(), ['new', 'snes', '-n', name, '-o', target], { log: true });
      // A template installed earlier still names its own SnesCS version: a new game starts on the latest.
      const csproj = path.join(target, `${name}.csproj`);
      const text = fs.existsSync(csproj) ? fs.readFileSync(csproj, 'utf8') : '';
      const status = sdkVersion.sdkStatus(text, await sdkVersion.fetchLatest());
      if (status) fs.writeFileSync(csproj, sdkVersion.withSdkVersion(text, status.latest));
    });
  } catch (error) {
    output.appendLine(error.output || error.message);
    const choice = await vscode.window.showErrorMessage('Creating the game failed. Check your Internet connection: the SnesCS template is downloaded from NuGet.', 'Show details');
    if (choice) output.show();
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
  await context.globalState.update('snescs.hasPlayed', true);
  await vscode.commands.executeCommand('setContext', 'snescs.hasPlayed', true);
}

function register(context, channel, detectEmulator, onChange) {
  output = channel;
  const check = async () => { await checkSetup(detectEmulator); if (onChange) onChange(); };
  context.subscriptions.push(
    vscode.commands.registerCommand('snescs.newGame', newGame),
    vscode.commands.registerCommand('snescs.checkSetup', check),
    vscode.commands.registerCommand('snescs.openWalkthrough', openWalkthrough),
    // After installing .NET or an emulator, the student comes back to VS Code.
    vscode.window.onDidChangeWindowState(state => { if (state.focused) check(); }),
    vscode.workspace.onDidChangeConfiguration(event => { if (event.affectsConfiguration('snescs.emulator')) check(); }),
  );
  vscode.commands.executeCommand('setContext', 'snescs.hasPlayed', context.globalState.get('snescs.hasPlayed', false));

  // Show the walkthrough once, the first time the extension starts.
  if (!context.globalState.get('snescs.walkthroughShown')) {
    context.globalState.update('snescs.walkthroughShown', true);
    openWalkthrough();
  }
  return check();
}

/** What the last check found, for the integration test. */
function status() { return { dotnet }; }

module.exports = { status, register, checkSetup, dotnetCommand, requireDotnet, markPlayed, newGame, openWalkthrough };
