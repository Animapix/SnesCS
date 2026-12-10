// SPDX-License-Identifier: MPL-2.0
'use strict';
// The steps of the Get started guide, in order, and the message shown when one is done.
// No dependency on the VS Code API, so the logic can be tested on its own.

const STEPS = [
  { id: 'dotnet', done: '.NET 10 is installed', todo: 'install .NET 10' },
  { id: 'emulator', done: 'Your emulator is ready', todo: 'install a Super NES emulator' },
  { id: 'newGame', done: 'Your game is open', todo: 'create your first game' },
  { id: 'play', done: 'Your game runs', todo: 'run your game' },
  { id: 'error', done: 'You know how to read an error', todo: 'understand an error' },
  { id: 'music', done: 'Your game has music', todo: 'add music to your game' },
];

/** The first step not done yet, or null when the guide is finished. `done` maps step ids to booleans. */
function nextStep(done) {
  return STEPS.find(step => !done[step.id]) || null;
}

/** The notification for a step just done: its text, and the step the button opens (null at the end). */
function celebration(stepId, done) {
  const step = STEPS.find(s => s.id === stepId);
  if (!step) return null;
  const next = nextStep({ ...done, [stepId]: true });
  return next
    ? { text: `✅ ${step.done}! Next step: ${next.todo}.`, button: 'Next step', next: next.id }
    : { text: `🎉 ${step.done}! You finished the Get started guide.`, button: 'Open the guide', next: null };
}

/** Ids of the steps done in `after` but not in `before`. */
function newlyDone(before, after) {
  return STEPS.map(step => step.id).filter(id => after[id] && !before[id]);
}

module.exports = { STEPS, nextStep, celebration, newlyDone };
