// SPDX-License-Identifier: MPL-2.0
'use strict';
// Runs inside VS Code (--extensionTestsPath) on a copy of a game, such as Templates/Game
// copied to a temporary folder (the test writes Music/ in it). Creates a music with
// "SnesCS: New music", checks that it opens in StudioSNES and that the page starts, then
// changes the file from outside, as Ctrl+Z or Git would, and opens a file that is not a
// project. The SnesCS panel lists the music and opens it again. Last, exports a music to the game on save and checks the MIDI, the bank and the
// looped WAV, then deletes the project and gets it back from the MIDI through the panel;
// then saves a sound effect in Sounds/ and checks that a WAV the studio did not write is
// replaced only when the user agrees. Last, creates a sound effect project with "SnesCS:
// New sound effect", exports it under its file name and again on save, then deletes the
// project and gets it back from the WAV through the panel. Set SNESCS_TEST_KEEP=1 to keep
// Music/Moon* and Sounds/ and build the game afterwards.
const assert = require('assert');
const fs = require('fs');
const path = require('path');
const vscode = require('vscode');

const wait = async (condition, what, ms = 15000) => {
  const end = Date.now() + ms;
  while (!condition()) {
    if (Date.now() > end) throw new Error(`timed out: ${what}`);
    await new Promise(resolve => setTimeout(resolve, 100));
  }
};

exports.run = async function () {
  const { studio, view, setup } = await vscode.extensions.getExtension('animapix.snescs').activate();
  const project = (await vscode.workspace.findFiles('*.csproj'))[0].fsPath;
  const folder = path.dirname(project);
  fs.rmSync(path.join(folder, 'Music'), { recursive: true, force: true });

  assert.strictEqual(await vscode.commands.executeCommand('snescs.newMusic', { project, name: '../Escape' }), null, 'a bad name was accepted');
  const file = await vscode.commands.executeCommand('snescs.newMusic', { project, name: 'Forest' });
  assert.strictEqual(file, path.join(folder, 'Music', 'Forest.studiosnes.json'));
  const created = JSON.parse(fs.readFileSync(file, 'utf8'));
  assert.strictEqual(created.format, 'StudioSNES');
  assert.strictEqual(created.title, 'Forest');
  assert.strictEqual(await vscode.commands.executeCommand('snescs.newMusic', { project, name: 'Forest' }), null, 'an existing music was replaced');

  // The music opens in the studio, and the page script runs despite the security policy.
  const uri = vscode.Uri.file(file);
  const tab = vscode.window.tabGroups.activeTabGroup.activeTab;
  assert.ok(tab.input instanceof vscode.TabInputCustom && tab.input.viewType === 'snescs.studio', 'not opened in the studio');
  await wait(() => studio.sessions.get(uri.toString()) && studio.sessions.get(uri.toString()).ready, 'the studio page did not start');
  console.log('SNESCS-TEST studio ready');

  // A change made outside the studio reaches it without coming back as an edit.
  const document = vscode.workspace.textDocuments.find(d => d.uri.toString() === uri.toString());
  const edit = new vscode.WorkspaceEdit();
  edit.replace(uri, new vscode.Range(0, 0, document.lineCount, 0), JSON.stringify({ ...created, tempo: 140 }, null, 2) + '\n');
  await vscode.workspace.applyEdit(edit);
  await new Promise(resolve => setTimeout(resolve, 1000));
  const session = studio.sessions.get(uri.toString());
  assert.strictEqual(session.edits, 0, 'the studio sent the change back');
  assert.strictEqual(session.invalid, false);
  assert.strictEqual(JSON.parse(document.getText()).tempo, 140);
  await vscode.commands.executeCommand('workbench.action.revertAndCloseActiveEditor');

  // A file that is not a project is refused by the page, which offers to open it as text.
  const broken = path.join(folder, 'Music', 'Broken.studiosnes.json');
  fs.writeFileSync(broken, '{"format": "Other"}\n');
  const brokenUri = vscode.Uri.file(broken);
  await vscode.commands.executeCommand('vscode.open', brokenUri);
  await wait(() => studio.sessions.get(brokenUri.toString()) && studio.sessions.get(brokenUri.toString()).invalid, 'the bad file was not refused');
  console.log('SNESCS-TEST bad file refused');
  await vscode.commands.executeCommand('workbench.action.closeAllEditors');

  // The panel lists the musics of the game; a click opens one in the studio, other files are refused.
  const listed = view.state().music;
  assert.deepStrictEqual(listed.map(m => m.name), ['Broken', 'Forest'], 'the panel does not list the musics');
  assert.strictEqual(await view.handleMessage({ type: 'openMusic', file: project }), undefined, 'the panel opened a file that is not a music');
  await view.handleMessage({ type: 'openMusic', file: listed[1].file });
  const reopened = vscode.window.tabGroups.activeTabGroup.activeTab;
  assert.ok(reopened && reopened.input instanceof vscode.TabInputCustom && reopened.input.uri.fsPath === file, 'the panel did not open the music in the studio');
  console.log('SNESCS-TEST panel opens a music');
  await vscode.commands.executeCommand('workbench.action.closeAllEditors');

  // Export to the game: once a .bank.json exists, each save writes the MIDI, the bank
  // and one WAV per instrument next to the project.
  const moon = await vscode.commands.executeCommand('snescs.newMusic', { project, name: 'Moon' });
  const moonUri = vscode.Uri.file(moon);
  await wait(() => studio.sessions.get(moonUri.toString()) && studio.sessions.get(moonUri.toString()).ready, 'the studio page did not start');
  const music = JSON.parse(fs.readFileSync(moon, 'utf8'));
  const flute = [[0, 72, 4], [4, 76, 4], [8, 79, 8]], bass = [[0, 48, 2], [8, 55, 2]], drum = [[0, 48, 1], [4, 48, 1], [8, 48, 1], [12, 48, 1]];
  music.patterns[0].notes = [
    ...flute.map(([step, pitch, duration]) => ({ track: 0, step, pitch, duration })),
    ...bass.map(([step, pitch, duration]) => ({ track: 1, step, pitch, duration })),
    ...drum.map(([step, pitch, duration]) => ({ track: 2, step, pitch, duration })),
  ];
  music.order = [0, 0];
  const moonDocument = vscode.workspace.textDocuments.find(d => d.uri.toString() === moonUri.toString());
  const moonEdit = new vscode.WorkspaceEdit();
  moonEdit.replace(moonUri, new vscode.Range(0, 0, moonDocument.lineCount, 0), JSON.stringify(music, null, 2) + '\n');
  await vscode.workspace.applyEdit(moonEdit);
  const musicFolder = path.dirname(moon);
  fs.writeFileSync(path.join(musicFolder, 'Moon.bank.json'), '[]\n');
  await moonDocument.save();
  await wait(() => studio.sessions.get(moonUri.toString()).exports === 1, 'the save did not export the music');
  const bank = JSON.parse(fs.readFileSync(path.join(musicFolder, 'Moon.bank.json'), 'utf8'));
  assert.deepStrictEqual(bank, [{ Wave: 'Moon-Flute.wav', Root: 72 }, { Wave: 'Moon-Bass.wav', Root: 48 }, { Wave: 'Moon-Drum.wav', Root: 48 }]);
  const midi = fs.readFileSync(path.join(musicFolder, 'Moon.mid'));
  assert.strictEqual(midi.subarray(0, 4).toString(), 'MThd');
  // The flute holds its notes with a loop on 16-sample blocks; the bass plays once.
  const loopOf = file => {
    const wav = fs.readFileSync(path.join(musicFolder, file));
    const at = wav.indexOf('smpl');
    return at < 0 ? null : { start: wav.readUInt32LE(at + 52), end: wav.readUInt32LE(at + 56), samples: wav.readUInt32LE(40) / 2 };
  };
  const loop = loopOf('Moon-Flute.wav');
  console.log(`SNESCS-TEST flute loop=${JSON.stringify(loop)}`);
  assert.ok(loop && loop.start % 16 === 0 && (loop.end + 1) % 16 === 0 && loop.end === loop.samples - 1, 'the flute loop is not on BRR blocks');
  assert.strictEqual(loopOf('Moon-Bass.wav'), null);
  assert.ok(view.state().music.find(m => m.name === 'Moon').exported, 'the panel does not show the music as exported');
  assert.strictEqual(setup.status().steps.music, true, 'exporting a music did not tick the guide step');
  await vscode.commands.executeCommand('workbench.action.closeAllEditors');

  // Round trip: without its project, the MIDI is listed, and opening it brings the project back.
  const saved = JSON.parse(fs.readFileSync(moon, 'utf8'));
  fs.rmSync(moon);
  const lone = view.state().music.find(m => m.name === 'Moon');
  assert.ok(lone && lone.project === false && lone.file.endsWith('Moon.mid'), 'the panel does not list the MIDI without project');
  assert.strictEqual(await view.handleMessage({ type: 'openMusic', file: lone.file }), moon);
  assert.deepStrictEqual(JSON.parse(fs.readFileSync(moon, 'utf8')), saved, 'the project from the MIDI is not the exported one');
  const back = vscode.window.tabGroups.activeTabGroup.activeTab;
  assert.ok(back.input instanceof vscode.TabInputCustom && back.input.uri.fsPath === moon, 'the project from the MIDI did not open in the studio');
  await wait(() => studio.sessions.get(moonUri.toString()) && studio.sessions.get(moonUri.toString()).ready && !studio.sessions.get(moonUri.toString()).invalid, 'the studio did not accept the project from the MIDI');
  console.log('SNESCS-TEST project back from the MIDI');

  // Sound effect to the game: the instrument of the selected track, in Sounds/.
  const moonSession = studio.sessions.get(moonUri.toString());
  const fluteWav = path.join(folder, 'Sounds', 'Flute.wav');
  fs.rmSync(path.join(folder, 'Sounds'), { recursive: true, force: true });
  moonSession.post({ type: 'exportSound' });
  await wait(() => moonSession.sounds === 1, 'the sound effect was not saved');
  const sound = fs.readFileSync(fluteWav);
  assert.strictEqual(sound.toString('latin1', 0, 4), 'RIFF');
  assert.strictEqual(sound.readUInt32LE(4), sound.length - 8);
  assert.strictEqual(sound.readUInt32LE(24), 32000);
  assert.ok(studio.madeByStudio(fluteWav), 'the studio does not recognize its own WAV');
  const comment = sound.indexOf('ICMT');
  assert.strictEqual(JSON.parse(sound.toString('utf8', comment + 8, comment + 8 + sound.readUInt32LE(comment + 4) - 1)).name, 'Flute');
  moonSession.post({ type: 'exportSound' });
  await wait(() => moonSession.sounds === 2, 'the studio did not replace its own sound effect');
  // A WAV of the student with the same name: kept unless the user agrees.
  const ask = studio.confirmReplace;
  fs.writeFileSync(fluteWav, 'RIFF mine');
  studio.confirmReplace = async () => false;
  moonSession.post({ type: 'exportSound' });
  await wait(() => moonSession.kept === 1, 'the studio did not ask before replacing a WAV');
  assert.strictEqual(fs.readFileSync(fluteWav, 'latin1'), 'RIFF mine');
  studio.confirmReplace = async () => true;
  moonSession.post({ type: 'exportSound' });
  await wait(() => moonSession.sounds === 3, 'the studio did not replace the WAV once allowed');
  studio.confirmReplace = ask;
  assert.ok(studio.madeByStudio(fluteWav));
  console.log('SNESCS-TEST sound effect saved in Sounds/');
  await vscode.commands.executeCommand('workbench.action.closeAllEditors');

  // New sound effect: a project of one instrument in Sounds/, exported under its file name.
  assert.strictEqual(await vscode.commands.executeCommand('snescs.newSound', { project, name: '../Escape' }), null, 'a bad sound name was accepted');
  const jump = await vscode.commands.executeCommand('snescs.newSound', { project, name: 'Jump' });
  assert.strictEqual(jump, path.join(folder, 'Sounds', 'Jump.studiosnes.json'));
  const jumpProject = JSON.parse(fs.readFileSync(jump, 'utf8'));
  assert.strictEqual(jumpProject.sound, true);
  const jumpUri = vscode.Uri.file(jump);
  await wait(() => studio.sessions.get(jumpUri.toString()) && studio.sessions.get(jumpUri.toString()).ready, 'the studio page did not start for a sound');
  const jumpSession = studio.sessions.get(jumpUri.toString());
  // Renaming the instrument does not rename the sound.
  const jumpDocument = vscode.workspace.textDocuments.find(d => d.uri.toString() === jumpUri.toString());
  const jumpEdit = new vscode.WorkspaceEdit();
  jumpProject.instruments[0] = { ...jumpProject.instruments[0], name: 'Boing', wave: 'triangle' };
  jumpEdit.replace(jumpUri, new vscode.Range(0, 0, jumpDocument.lineCount, 0), JSON.stringify(jumpProject, null, 2) + '\n');
  await vscode.workspace.applyEdit(jumpEdit);
  await new Promise(resolve => setTimeout(resolve, 500));
  jumpSession.post({ type: 'exportSound' });
  await wait(() => jumpSession.sounds === 1, 'the sound effect project was not exported');
  const jumpWav = path.join(folder, 'Sounds', 'Jump.wav');
  assert.ok(studio.madeByStudio(jumpWav), 'Jump.wav is missing or not from the studio');
  assert.ok(!fs.existsSync(path.join(folder, 'Sounds', 'Boing.wav')), 'the sound took the name of its instrument');
  // Once exported, each save exports it again.
  await jumpDocument.save();
  await wait(() => jumpSession.sounds === 2, 'the save did not export the sound effect again');
  assert.strictEqual(await vscode.commands.executeCommand('snescs.newSound', { project, name: 'Jump' }), null, 'an existing sound was replaced');
  const soundsListed = view.state().sounds;
  assert.deepStrictEqual(soundsListed.map(s => [s.name, s.project, s.exported, s.studio]), [['Flute', false, true, true], ['Jump', true, true, true]]);
  assert.ok(!view.state().music.some(m => m.name === 'Jump'), 'a sound effect is listed as a music');
  console.log('SNESCS-TEST sound effect project exported');
  await vscode.commands.executeCommand('workbench.action.closeAllEditors');

  // Without its project, the WAV of the studio opens again with its settings; another WAV does not.
  fs.rmSync(jump);
  const loneSound = view.state().sounds.find(s => s.name === 'Jump');
  assert.ok(loneSound && loneSound.project === false && loneSound.studio, 'the panel does not list the WAV without project');
  assert.strictEqual(await view.handleMessage({ type: 'openSound', file: loneSound.file }), jump);
  const rebuilt = JSON.parse(fs.readFileSync(jump, 'utf8'));
  assert.deepStrictEqual([rebuilt.sound, rebuilt.instruments[0].name, rebuilt.instruments[0].wave], [true, 'Jump', 'triangle']);
  await wait(() => studio.sessions.get(jumpUri.toString()) && studio.sessions.get(jumpUri.toString()).ready && !studio.sessions.get(jumpUri.toString()).invalid, 'the studio did not accept the sound from the WAV');
  fs.writeFileSync(path.join(folder, 'Sounds', 'Door.wav'), 'RIFF mine');
  const door = view.state().sounds.find(s => s.name === 'Door');
  assert.ok(door && !door.studio);
  assert.strictEqual(await view.handleMessage({ type: 'openSound', file: door.file }), undefined, 'the panel opened a WAV made elsewhere');
  console.log('SNESCS-TEST sound effect back from the WAV');
  await vscode.commands.executeCommand('workbench.action.closeAllEditors');
  if (!process.env.SNESCS_TEST_KEEP) fs.rmSync(path.join(folder, 'Sounds'), { recursive: true, force: true });
  if (!process.env.SNESCS_TEST_KEEP) for (const name of fs.readdirSync(musicFolder)) if (name.startsWith('Moon')) fs.rmSync(path.join(musicFolder, name));
  console.log('SNESCS-TEST all checks passed');
};
