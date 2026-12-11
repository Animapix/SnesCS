// SPDX-License-Identifier: MPL-2.0
'use strict';
// HTML of the SnesCS panel, built from a plain state object (see view.js).
// No vscode module here: the unit tests and the preview page render it directly.
const { formatBytes } = require('./budget');

const PART_COLORS = {
  code: 'var(--vscode-charts-blue, #3794ff)',
  graphics: 'var(--vscode-charts-purple, #b180d7)',
  levels: 'var(--vscode-charts-green, #89d185)',
  audio: 'var(--vscode-charts-orange, #d18616)',
  text: 'var(--vscode-charts-yellow, #cca700)',
  other: 'var(--vscode-descriptionForeground, #888)',
};

const ICONS = {
  play: '<svg viewBox="0 0 16 16" aria-hidden="true"><path d="M4 2.5v11l9-5.5z" fill="currentColor"/></svg>',
  export: '<svg viewBox="0 0 16 16" aria-hidden="true"><path d="M8 1.5v8M4.5 6 8 9.5 11.5 6M2.5 11v2.5h11V11" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round"/></svg>',
  cartridge: '<svg viewBox="0 0 16 16" aria-hidden="true"><path d="M3 1.5h10v9.5l-1.5 1.5v2h-7v-2L3 11z" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linejoin="round"/><path d="M5 4h6v4H5z" fill="currentColor" opacity=".55"/><path d="M6 13.5v1M8 13.5v1M10 13.5v1" stroke="currentColor"/></svg>',
  chip: '<svg viewBox="0 0 16 16" aria-hidden="true"><rect x="4" y="4" width="8" height="8" rx="1" fill="none" stroke="currentColor" stroke-width="1.2"/><path d="M6 1.5V4M10 1.5V4M6 12v2.5M10 12v2.5M1.5 6H4M1.5 10H4M12 6h2.5M12 10h2.5" stroke="currentColor" stroke-width="1.2"/></svg>',
  screen: '<svg viewBox="0 0 16 16" aria-hidden="true"><rect x="1.5" y="2.5" width="13" height="9" rx="1" fill="none" stroke="currentColor" stroke-width="1.2"/><path d="M5.5 14h5M8 11.5V14" stroke="currentColor" stroke-width="1.2"/></svg>',
  ok: '<svg viewBox="0 0 16 16" aria-hidden="true"><path d="m3.5 8.5 3 3 6-7" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"/></svg>',
  clock: '<svg viewBox="0 0 16 16" aria-hidden="true"><circle cx="8" cy="8.5" r="6" fill="none" stroke="currentColor" stroke-width="1.2"/><path d="M8 5v3.5l2.5 1.5M6.5 1.5h3" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linecap="round"/></svg>',
  music: '<svg viewBox="0 0 16 16" aria-hidden="true"><path d="M6 12V3.5l7-1.5v8.5" fill="none" stroke="currentColor" stroke-width="1.3" stroke-linejoin="round"/><ellipse cx="4.3" cy="12.2" rx="2" ry="1.6" fill="currentColor"/><ellipse cx="11.3" cy="10.7" rx="2" ry="1.6" fill="currentColor"/></svg>',
  sound: '<svg viewBox="0 0 16 16" aria-hidden="true"><path d="M2 6h2.5L8 3v10L4.5 10H2z" fill="currentColor"/><path d="M10.5 5.5a3.5 3.5 0 0 1 0 5M12.5 3.5a6.5 6.5 0 0 1 0 9" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linecap="round"/></svg>',
  fail: '<svg viewBox="0 0 16 16" aria-hidden="true"><path d="m4 4 8 8M12 4l-8 8" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/></svg>',
};

const HELP_LINKS = [
  { label: 'Get started', message: { type: 'walkthrough' } },
  { label: 'New game', message: { type: 'newGame' } },
  { label: 'SDK reference', message: { type: 'link', id: 'sdk' } },
  { label: 'Mesen', message: { type: 'link', id: 'mesen' } },
];

function escape(text) {
  return String(text).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}

/** A button or link that sends `message` to the extension when clicked. */
function action(message, content, className = '', title = '') {
  return `<button type="button" class="${className}" data-message="${escape(JSON.stringify(message))}"${title ? ` title="${escape(title)}"` : ''}>${content}</button>`;
}

function logo() {
  // The four face buttons of the Super Famicom pad: X blue, A red, B yellow, Y green.
  return `<svg class="logo" viewBox="0 0 24 24" aria-hidden="true">
    <circle cx="12" cy="5" r="4" fill="#4f6fd8"/><circle cx="19" cy="12" r="4" fill="#d8383c"/>
    <circle cx="12" cy="19" r="4" fill="#e8b822"/><circle cx="5" cy="12" r="4" fill="#2f9e58"/></svg>`;
}

function header(state) {
  const choice = state.projects.length > 1
    ? `<label class="picker"><span class="sr">Game shown</span><select data-select="project">${state.projects.map(p =>
      `<option value="${escape(p.id)}"${p.id === state.current ? ' selected' : ''}>${escape(p.name)}${p.folder ? ` (${escape(p.folder)})` : ''}</option>`).join('')}</select></label>`
    : '';
  return `<header class="hero">
    ${logo()}
    <div class="title">
      <h1>${escape(state.name)}</h1>
      ${state.folder ? `<div class="sub">${escape(state.folder)}</div>` : ''}
    </div>
  </header>
  ${choice}`;
}

function playArea(state) {
  const busy = state.busy;
  const label = busy === 'build' ? 'Building…' : busy === 'export' ? 'Exporting…' : busy === 'profile' ? 'Measuring…' : 'Play';
  const play = action({ type: 'play' }, `${ICONS.play}<span>${label}</span>`, `play${busy ? ' busy' : ''}`,
    'Build the game and run it in the emulator');
  const exportButton = action({ type: 'export' }, `${ICONS.export}<span>Export</span>`, 'secondary',
    'Build the final version and save the ROM wherever you want');
  return `<section class="actions">
    ${play}
    <div class="row">${exportButton}${regionSwitch(state.region)}</div>
    ${lastBuild(state.lastBuild)}
  </section>`;
}

function regionSwitch(region) {
  if (!region) return '';
  const option = (value, fps) => action({ type: 'region', value },
    `<b>${value}</b><small>${fps} fps</small>`, `seg${region.active === value ? ' on' : ''}`,
    value === 'PAL' ? 'European console: 50 frames per second' : 'Japanese or American console: 60 frames per second');
  return `<div class="switch" role="group" aria-label="Console region">${option('PAL', 50)}${option('NTSC', 60)}</div>`;
}

function lastBuild(result) {
  if (!result) return '';
  if (result.ok) {
    return `<div class="status ok">${ICONS.ok}<span>${result.kind === 'Release' ? 'Exported' : 'Built'} at ${escape(result.time)} · ${escape(result.region)}</span></div>`;
  }
  return `<div class="status fail">${ICONS.fail}<span>The build failed.</span>${action({ type: 'problems' }, 'Show errors', 'link')}</div>`;
}

function regionNote(region) {
  if (!region || !region.active) return '';
  return region.fromProject
    ? ''
    : `<p class="note">The snescs.region setting overrides the project, which says ${escape(region.own)}. ${action({ type: 'region', value: 'project' }, 'Use the project\'s region', 'link')}</p>`;
}

function gaugeBlock(gauge) {
  const width = Math.min(100, gauge.ratio * 100);
  return `<details class="gauge ${gauge.level}" data-id="${gauge.id}">
    <summary>
      <span class="name">${escape(gauge.label)}</span>
      <span class="value">${escape(gauge.detail)}</span>
      <span class="track" role="meter" aria-label="${escape(gauge.label)}" aria-valuemin="0" aria-valuemax="100" aria-valuenow="${gauge.percent}">
        <span class="fill" data-id="${gauge.id}" style="width:${width.toFixed(1)}%"></span>
      </span>
      <span class="percent">${gauge.percent}%</span>
    </summary>
    <p class="help">${escape(gauge.help)}</p>
  </details>`;
}

function cartridge(rom) {
  const parts = rom.parts || [];
  const stack = parts.map(p =>
    `<span class="part" style="width:${(p.share * 100).toFixed(2)}%;background:${PART_COLORS[p.key]}" title="${escape(p.label)}: ${escape(formatBytes(p.bytes))}"></span>`).join('');
  const legend = parts.map(p =>
    `<li><i style="background:${PART_COLORS[p.key]}"></i>${escape(p.label)}<span>${escape(formatBytes(p.bytes))}</span></li>`).join('');
  return `<div class="cart">
    <div class="label">${stack}</div>
    <ul class="legend">${legend}</ul>
  </div>`;
}

function budget(state) {
  const title = `<h2>${ICONS.cartridge}Cartridge budget</h2>`;
  if (!state.budget) {
    const text = state.lastBuild && state.lastBuild.ok
      ? 'The game is built, but its version of the SnesCS SDK does not measure the budget yet. Update the project\'s SnesCS package to see the gauges.'
      : 'Run your game once: you will see here how much room it takes in the cartridge and in the console\'s memory.';
    return `<section class="card">${title}<p class="empty">${text}</p></section>`;
  }
  const [rom, ...memories] = state.budget.gauges;
  return `<section class="card">
    ${title}
    ${gaugeBlock(rom)}
    ${cartridge(rom)}
    <h3>${ICONS.chip}Console memory</h3>
    ${memories.map(gaugeBlock).join('')}
    <p class="foot">Build of ${escape(state.budget.time)}, ${escape(state.budget.region)}. Click a gauge to learn what it measures.</p>
  </section>`;
}

const ms = value => (value < 10 ? value.toFixed(2) : value.toFixed(1)).replace(/\.?0+$/, '') || '0';

/** "Time per frame": what share of each picture the game uses, and its most expensive methods. */
function timing(state) {
  const title = `<h2>${ICONS.clock}Time per frame</h2>`;
  const busy = state.busy === 'profile';
  const measure = action({ type: 'measure' }, busy ? 'Measuring…' : state.profile ? 'Measure again' : 'Measure',
    `secondary${state.profile ? ' small' : ' wide'}${busy ? ' busy' : ''}`, 'Play the game for a few seconds in Mesen, without a window, and time each method');
  const needsMesen = state.profileNeedsMesen ? '<p class="note">This measure runs the game in Mesen.</p>' : '';
  const profile = state.profile;
  if (!profile) {
    return `<section class="card timing">${title}
    <p class="empty">Find out how much of each frame your game uses, and which methods take the most time. The game plays by itself for a few seconds.</p>
    <div class="row space">${measure}</div>${needsMesen}
  </section>`;
  }
  const ratio = profile.load;
  const levelName = ratio >= 1 ? 'full' : ratio >= 0.75 ? 'warn' : 'ok';
  const verdict = ratio >= 1
    ? 'Too slow: the game misses frames, so it runs slower than planned.'
    : ratio >= 0.75 ? 'Close to the limit: keep an eye on it.' : 'Plenty of room left.';
  const top = profile.methods.slice(0, 6);
  const rows = top.map(m => {
    const own = Math.max(0, m.ms - m.sdkMs) / profile.frameMs * 100;
    const sdk = m.sdkMs / profile.frameMs * 100;
    return `<li>
      ${action({ type: 'openMethod', method: m.method }, escape(m.name), 'link method', `Open ${m.name}`)}
      <span class="ms">${ms(m.ms)} ms</span>
      <span class="track"><span class="fill own" data-id="own-${escape(m.method)}" style="width:${Math.min(100, own).toFixed(1)}%"></span><span class="fill sdk" data-id="sdk-${escape(m.method)}" style="left:${Math.min(100, own).toFixed(1)}%;width:${Math.min(100 - Math.min(100, own), sdk).toFixed(1)}%"></span></span>
    </li>`;
  }).join('');
  const list = top.length
    ? `<h3>Most expensive methods</h3><ul class="methods">${rows}</ul>
    <p class="foot"><i class="key own"></i>its own code <i class="key sdk"></i>the SnesCS functions it calls. Click a name to open its code.</p>`
    : '<p class="foot">No time spent in your code: the game waits for the next frame.</p>';
  return `<section class="card timing">
    ${title}
    <div class="gauge ${levelName}" data-id="frame">
      <div class="summary"><span class="name">Frame used</span><span class="value">${ms(profile.busyMs)} ms of ${ms(profile.frameMs)} ms</span>
      <span class="track" role="meter" aria-label="Frame used" aria-valuemin="0" aria-valuemax="100" aria-valuenow="${Math.round(ratio * 100)}"><span class="fill" data-id="frame" style="width:${Math.min(100, ratio * 100).toFixed(1)}%"></span></span></div>
    </div>
    <p class="verdict ${levelName}">${Math.round(ratio * 100)}% · ${verdict}</p>
    ${list}
    <div class="row space"><span class="foot">Measured at ${escape(profile.time)}, ${escape(profile.region)}, over ${Math.round(profile.frames * profile.frameMs / 1000)} seconds of play.</span>${measure}</div>
  </section>`;
}

/** "Music": the StudioSNES projects of the game, to open, and a button to create one. */
function music(state) {
  const title = `<h2>${ICONS.music}Music</h2>`;
  const list = state.music || [];
  const create = action({ type: 'newMusic' }, list.length ? 'New music' : 'Create a music', `secondary${list.length ? ' small' : ' wide'}`,
    'Create a StudioSNES project in the Music folder of the game and open it');
  if (!list.length) {
    return `<section class="card music">${title}
    <p class="empty">Compose the music of your game in StudioSNES, then export it to the game in one click.</p>
    <div class="row space">${create}</div>
  </section>`;
  }
  const rows = list.map(m => `<li>
      ${action({ type: 'openMusic', file: m.file }, escape(m.name), 'link song', `Open ${m.name} in StudioSNES`)}
      ${m.project === false
        ? '<span class="state" title="A MIDI file without its StudioSNES project: click to open it in the studio">MIDI only</span>'
        : `<span class="state ${m.exported ? 'in' : ''}" title="${m.exported ? 'Exported to the game: each save exports it again' : 'Not exported yet: click Export to the game in the studio'}">${m.exported ? `${ICONS.ok}in the game` : 'not exported'}</span>`}
      ${m.folder && m.folder !== 'Music' ? `<span class="where">${escape(m.folder)}</span>` : ''}
    </li>`).join('');
  return `<section class="card music">${title}
    <ul class="songs">${rows}</ul>
    <div class="row space"><span class="foot">Click a music to edit it.</span>${create}</div>
  </section>`;
}

/** "Sound effects": the sounds of the game, those of the studio to open, and a button to create one. */
function sounds(state) {
  const title = `<h2>${ICONS.sound}Sound effects</h2>`;
  const list = state.sounds || [];
  const create = action({ type: 'newSound' }, list.length ? 'New sound' : 'Create a sound effect', `secondary${list.length ? ' small' : ' wide'}`,
    'Create a sound effect in the Sounds folder of the game and open it in StudioSNES');
  if (!list.length) {
    return `<section class="card music">${title}
    <p class="empty">Make the jumps, coins and hits of your game in StudioSNES, then save them to the game in one click.</p>
    <div class="row space">${create}</div>
  </section>`;
  }
  const rows = list.map(s => `<li>
      ${s.studio
        ? action({ type: 'openSound', file: s.file }, escape(s.name), 'link song', `Open ${s.name} in StudioSNES`)
        : `<span class="song">${escape(s.name)}</span>`}
      ${!s.studio
        ? '<span class="state" title="A WAV made outside the studio: the game plays it, the studio cannot edit it">WAV</span>'
        : `<span class="state ${s.exported ? 'in' : ''}" title="${s.exported ? 'Saved in the game: each save in the studio saves it again' : 'Not saved yet: click Sound effect to the game in the studio'}">${s.exported ? `${ICONS.ok}in the game` : 'not exported'}</span>`}
      ${s.folder && s.folder !== 'Sounds' ? `<span class="where">${escape(s.folder)}</span>` : ''}
    </li>`).join('');
  return `<section class="card music">${title}
    <ul class="songs">${rows}</ul>
    <div class="row space"><span class="foot">Click a sound to edit it.</span>${create}</div>
  </section>`;
}

function emulator(info) {
  return `<section class="line">
    ${ICONS.screen}
    <div><div class="name">${escape(info.name)}</div><div class="sub">${escape(info.detail)}</div></div>
    ${action({ type: 'emulator' }, info.ok ? 'Change' : 'Choose', info.ok ? 'link' : 'secondary small')}
  </section>`;
}

function help() {
  return `<nav class="help-links">${HELP_LINKS.map(l => action(l.message, escape(l.label), 'chip')).join('')}</nav>`;
}

function empty() {
  return `<header class="hero">${logo()}<div class="title"><h1>SnesCS</h1><div class="sub">Program your Super Nintendo in C#</div></div></header>
  <section class="card welcome">
    <p>No SnesCS game in this folder.</p>
    ${action({ type: 'newGame' }, `${ICONS.play}<span>Create a new game</span>`, 'play')}
    ${action({ type: 'openFolder' }, 'Open a game folder', 'secondary wide')}
    <p class="note">First time? ${action({ type: 'walkthrough' }, 'Follow the Get started guide', 'link')}</p>
  </section>`;
}

/** The SDK update notice, when NuGet has a newer SnesCS than the game. */
function sdkNotice(sdk) {
  if (!sdk) return '';
  return `<section class="card update">
    <p><b>SnesCS ${escape(sdk.latest)} is available.</b> This game uses ${escape(sdk.version)}.</p>
    <div class="row">${action({ type: 'updateSdk' }, 'Update the game', 'secondary', `Use SnesCS ${sdk.latest} in this game`)}${action({ type: 'link', id: 'changes' }, 'What\'s new', 'link')}</div>
  </section>`;
}

/** The inside of <main>, sent again after each change. */
function renderBody(state) {
  if (state.empty) return empty();
  return [
    header(state),
    `<div class="stripe" aria-hidden="true"></div>`,
    playArea(state),
    regionNote(state.region),
    sdkNotice(state.sdk),
    budget(state),
    timing(state),
    music(state),
    sounds(state),
    emulator(state.emulator),
    help(),
  ].join('\n');
}

const STYLE = `
:root { --gap: 12px; --radius: 6px; --ok: var(--vscode-charts-green, #89d185); --warn: var(--vscode-charts-yellow, #cca700); --full: var(--vscode-charts-red, #f14c4c); }
* { box-sizing: border-box; }
body { margin: 0; padding: 12px 14px 20px; color: var(--vscode-foreground); font-family: var(--vscode-font-family); font-size: var(--vscode-font-size); }
button { font: inherit; color: inherit; cursor: pointer; }
svg { width: 16px; height: 16px; flex: none; }
.sr { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
.hero { display: flex; align-items: center; gap: 10px; }
.logo { width: 34px; height: 34px; transform: rotate(0deg); transition: transform .4s; }
.hero:hover .logo { transform: rotate(90deg); }
.title { min-width: 0; }
h1 { margin: 0; font-size: 1.45em; font-weight: 700; letter-spacing: .01em; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.sub { color: var(--vscode-descriptionForeground); font-size: .9em; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.picker select { margin-top: 10px; width: 100%; padding: 4px 6px; color: var(--vscode-dropdown-foreground); background: var(--vscode-dropdown-background); border: 1px solid var(--vscode-dropdown-border, transparent); border-radius: 4px; font: inherit; }
.stripe { height: 3px; margin: 12px 0 14px; border-radius: 3px; background: linear-gradient(90deg, #4f6fd8 0 25%, #d8383c 25% 50%, #e8b822 50% 75%, #2f9e58 75%); opacity: .85; }
.actions { display: grid; gap: 8px; }
.play { display: flex; align-items: center; justify-content: center; gap: 8px; width: 100%; padding: 10px; border: none; border-radius: var(--radius); font-size: 1.15em; font-weight: 600;
  color: var(--vscode-button-foreground); background: var(--vscode-button-background); box-shadow: 0 2px 0 rgba(0,0,0,.25); transition: transform .08s, filter .15s; }
.play:hover { filter: brightness(1.12); }
.play:active { transform: translateY(2px); box-shadow: none; }
.play svg { width: 18px; height: 18px; }
.play.busy { pointer-events: none; background-image: repeating-linear-gradient(-45deg, rgba(255,255,255,.14) 0 10px, transparent 10px 20px); background-size: 28px 28px; animation: stripes 0.8s linear infinite; }
@keyframes stripes { to { background-position: 28px 0; } }
.row { display: flex; gap: 8px; }
.secondary { display: flex; align-items: center; justify-content: center; gap: 6px; padding: 6px 10px; border: none; border-radius: var(--radius);
  color: var(--vscode-button-secondaryForeground); background: var(--vscode-button-secondaryBackground); }
.secondary:hover { background: var(--vscode-button-secondaryHoverBackground); }
.secondary.wide { width: 100%; }
.secondary.small { padding: 3px 8px; }
.row .secondary { flex: 1; }
.switch { display: flex; flex: 1.2; padding: 2px; gap: 2px; border-radius: var(--radius); background: var(--vscode-input-background); border: 1px solid var(--vscode-input-border, transparent); }
.seg { flex: 1; display: flex; flex-direction: column; align-items: center; line-height: 1.1; padding: 3px 4px; border: none; border-radius: 4px; background: transparent; color: var(--vscode-descriptionForeground); }
.seg small { font-size: .75em; }
.seg:hover { color: var(--vscode-foreground); }
.seg.on { color: var(--vscode-button-foreground); background: var(--vscode-button-background); }
.status { display: flex; align-items: center; gap: 6px; font-size: .9em; color: var(--vscode-descriptionForeground); }
.status.ok svg { color: var(--ok); }
.status.fail { color: var(--vscode-errorForeground); }
.status .link { margin-left: auto; }
.link { padding: 0; border: none; background: none; color: var(--vscode-textLink-foreground); }
.link:hover { text-decoration: underline; color: var(--vscode-textLink-activeForeground); }
.update p { margin: 0 0 10px; }
.update .row { align-items: center; }
.note { margin: 8px 0 0; font-size: .88em; color: var(--vscode-descriptionForeground); }
.card { margin-top: 16px; padding: 12px; border-radius: 8px; background: var(--vscode-editorWidget-background, rgba(127,127,127,.08)); border: 1px solid var(--vscode-widget-border, rgba(127,127,127,.2)); }
h2, h3 { display: flex; align-items: center; gap: 6px; margin: 0 0 10px; font-size: .8em; font-weight: 700; text-transform: uppercase; letter-spacing: .08em; color: var(--vscode-descriptionForeground); }
h3 { margin-top: 16px; }
.gauge { margin-bottom: 9px; }
.gauge summary { display: grid; grid-template-columns: 1fr auto; grid-template-areas: "name value" "track track"; column-gap: 8px; row-gap: 4px; align-items: baseline; list-style: none; cursor: pointer; }
.gauge summary::-webkit-details-marker { display: none; }
.gauge .name { grid-area: name; font-weight: 600; }
.gauge .value { grid-area: value; font-size: .85em; color: var(--vscode-descriptionForeground); font-variant-numeric: tabular-nums; }
.gauge .percent { display: none; }
.track { grid-area: track; position: relative; display: block; height: 8px; border-radius: 4px; overflow: hidden; background: var(--vscode-input-background, rgba(127,127,127,.2)); }
.fill { position: absolute; inset: 0 auto 0 0; border-radius: 4px; background: var(--ok); transition: width .7s cubic-bezier(.2,.8,.2,1); min-width: 3px; }
.warn .fill { background: var(--warn); }
.full .fill { background: var(--full); }
.full .value { color: var(--full); font-weight: 600; }
.gauge:hover .track { outline: 1px solid var(--vscode-focusBorder); outline-offset: 1px; }
.help { margin: 6px 0 2px; padding: 6px 8px; font-size: .88em; line-height: 1.4; border-left: 2px solid var(--vscode-textLink-foreground); color: var(--vscode-descriptionForeground); }
.cart { margin: 4px 0 2px; }
.label { display: flex; height: 14px; border-radius: 3px; overflow: hidden; gap: 1px; }
.part { min-width: 3px; transition: width .7s; }
.legend { display: grid; grid-template-columns: 1fr 1fr; gap: 3px 12px; margin: 8px 0 0; padding: 0; list-style: none; font-size: .86em; }
.legend li { display: flex; align-items: center; gap: 6px; }
.legend i { width: 9px; height: 9px; border-radius: 2px; flex: none; }
.legend span { margin-left: auto; color: var(--vscode-descriptionForeground); font-variant-numeric: tabular-nums; }
.foot, .empty { margin: 10px 0 0; font-size: .85em; color: var(--vscode-descriptionForeground); line-height: 1.4; }
.empty { margin: 0; }
.line { display: flex; align-items: center; gap: 10px; margin-top: 14px; padding: 0 2px; }
.line > svg { width: 20px; height: 20px; color: var(--vscode-descriptionForeground); }
.line > div { flex: 1; min-width: 0; }
.line .name { font-weight: 600; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.help-links { display: flex; flex-wrap: wrap; gap: 6px; margin-top: 16px; }
.chip { padding: 3px 10px; border-radius: 999px; border: 1px solid var(--vscode-widget-border, rgba(127,127,127,.35)); background: transparent; font-size: .88em; }
.chip:hover { border-color: var(--vscode-focusBorder); color: var(--vscode-textLink-activeForeground); }
.timing .summary { display: grid; grid-template-columns: 1fr auto; grid-template-areas: "name value" "track track"; column-gap: 8px; row-gap: 4px; align-items: baseline; }
.verdict { margin: 4px 0 0; font-size: .88em; color: var(--vscode-descriptionForeground); }
.verdict.full { color: var(--full); font-weight: 600; }
.verdict.warn { color: var(--warn); }
.methods { margin: 0; padding: 0; list-style: none; display: grid; gap: 7px; }
.methods li { display: grid; grid-template-columns: 1fr auto; grid-template-areas: "name ms" "track track"; column-gap: 8px; row-gap: 3px; }
.methods .method { grid-area: name; text-align: left; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; font-family: var(--vscode-editor-font-family); font-size: .92em; }
.methods .ms { grid-area: ms; font-size: .85em; color: var(--vscode-descriptionForeground); font-variant-numeric: tabular-nums; }
.methods .track { height: 6px; }
.methods .fill { min-width: 0; }
.fill.own { background: var(--vscode-charts-blue, #3794ff); }
.fill.sdk { background: var(--vscode-charts-blue, #3794ff); opacity: .45; border-radius: 0 4px 4px 0; }
.key { display: inline-block; width: 9px; height: 9px; margin: 0 4px 0 0; border-radius: 2px; background: var(--vscode-charts-blue, #3794ff); vertical-align: -1px; }
.key.sdk { opacity: .45; margin-left: 8px; }
.row.space { justify-content: space-between; align-items: center; margin-top: 10px; }
.row.space .foot { margin: 0; }
.secondary.busy { pointer-events: none; opacity: .7; }
.row.space .secondary { flex: none; white-space: nowrap; }
.row.space .secondary.wide { flex: 1; }
.songs { margin: 0; padding: 0; list-style: none; display: grid; gap: 6px; }
.songs li { display: grid; grid-template-columns: 1fr auto; grid-template-areas: "name state" "where where"; column-gap: 8px; align-items: baseline; }
.songs .song { grid-area: name; text-align: left; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; font-weight: 600; }
.songs .state { grid-area: state; font-size: .82em; color: var(--vscode-descriptionForeground); display: inline-flex; align-items: center; gap: 3px; }
.songs .state.in { color: var(--vscode-testing-iconPassed, #73c991); }
.songs .state svg { width: 12px; height: 12px; }
.songs .where { grid-area: where; font-size: .82em; color: var(--vscode-descriptionForeground); }
.welcome { display: grid; gap: 10px; }
.welcome p { margin: 0; }
button:focus-visible, select:focus-visible, summary:focus-visible { outline: 1px solid var(--vscode-focusBorder); outline-offset: 2px; }
@media (prefers-reduced-motion: reduce) { * { transition: none !important; animation: none !important; } }
`;

// Runs in the webview: forwards clicks, and keeps open gauges and gauge widths across updates
// so a new build makes the bars slide from their old size.
const SCRIPT = `
const vscode = acquireVsCodeApi();
const main = document.querySelector('main');
document.addEventListener('click', event => {
  const button = event.target.closest('[data-message]');
  if (button) vscode.postMessage(JSON.parse(button.dataset.message));
});
document.addEventListener('change', event => {
  if (event.target.dataset.select === 'project') vscode.postMessage({ type: 'selectProject', project: event.target.value });
});
function render(html) {
  const open = new Set([...document.querySelectorAll('details[open]')].map(d => d.dataset.id));
  const widths = new Map([...document.querySelectorAll('.fill')].map(f => [f.dataset.id, f.style.width]));
  main.innerHTML = html;
  document.querySelectorAll('details').forEach(d => { if (open.has(d.dataset.id)) d.open = true; });
  const fills = [...document.querySelectorAll('.fill')];
  const targets = fills.map(f => f.style.width);
  fills.forEach(f => { f.style.width = widths.get(f.dataset.id) || '0%'; });
  requestAnimationFrame(() => requestAnimationFrame(() => fills.forEach((f, i) => { f.style.width = targets[i]; })));
}
window.addEventListener('message', event => { if (event.data.type === 'render') render(event.data.html); });
render(main.innerHTML);
vscode.postMessage({ type: 'ready' });
`;

/** The whole page. `csp` is the webview's cspSource, '' for the preview page. */
function renderPage(state, nonce, csp) {
  const policy = csp === null ? '' :
    `<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; script-src 'nonce-${nonce}'; img-src ${csp} data:;">`;
  return `<!DOCTYPE html>
<html lang="en"><head><meta charset="UTF-8">${policy}
<meta name="viewport" content="width=device-width, initial-scale=1">
<style nonce="${nonce}">${STYLE}</style></head>
<body><main>${renderBody(state)}</main>
<script nonce="${nonce}">${SCRIPT}</script></body></html>`;
}

module.exports = { renderBody, renderPage, escape };
