// SPDX-License-Identifier: MPL-2.0
'use strict';
// The SnesCS version a game uses, the latest one on NuGet, and the update of the .csproj.
// No dependency on the VS Code API, so the logic can be tested on its own.
const https = require('https');

const VERSIONS_URL = 'https://api.nuget.org/v3-flatcontainer/snescs/index.json';
const CHANGES_URL = 'https://github.com/Animapix/SnesCS/blob/main/CHANGELOG.md';

// <PackageReference Include="SnesCS" Version="0.4.1" />, attributes in either order.
const REFERENCE = /<PackageReference\b(?=[^>]*\bInclude\s*=\s*"SnesCS")[^>]*\bVersion\s*=\s*"([^"]*)"[^>]*>/i;

/** The SnesCS package version of the .csproj, or null (no package, or a game built from the SDK sources). */
function projectSdkVersion(csprojText) {
  const match = REFERENCE.exec(csprojText || '');
  return match && /^\d+(\.\d+)*$/.test(match[1].trim()) ? match[1].trim() : null;
}

/** Negative, zero or positive, like a sort comparator: '0.4.1' < '0.5.0' < '0.10.0'. */
function compareVersions(a, b) {
  const left = a.split('.').map(Number);
  const right = b.split('.').map(Number);
  for (let i = 0; i < Math.max(left.length, right.length); i++) {
    const difference = (left[i] || 0) - (right[i] || 0);
    if (difference) return difference;
  }
  return 0;
}

/** The highest stable version of a NuGet version list (previews such as 1.0.0-beta are left out). */
function latestStable(versions) {
  const stable = (versions || []).filter(v => /^\d+(\.\d+)*$/.test(v));
  return stable.length ? stable.reduce((best, v) => (compareVersions(v, best) > 0 ? v : best)) : null;
}

/** What the panel says: null when there is nothing to say. */
function sdkStatus(csprojText, latest) {
  const version = projectSdkVersion(csprojText);
  if (!version || !latest || compareVersions(latest, version) <= 0) return null;
  return { version, latest };
}

/** The .csproj text with the SnesCS reference moved to `version`; everything else is kept. */
function withSdkVersion(csprojText, version) {
  return csprojText.replace(REFERENCE, tag => tag.replace(/\bVersion\s*=\s*"[^"]*"/i, `Version="${version}"`));
}

/** The latest stable SnesCS version on nuget.org, or null when offline or on any error. */
function fetchLatest(get = getJson) {
  return get(VERSIONS_URL).then(json => latestStable(json && json.versions)).catch(() => null);
}

function getJson(url) {
  return new Promise((resolve, reject) => {
    const request = https.get(url, { timeout: 5000 }, response => {
      if (response.statusCode !== 200) { response.resume(); reject(new Error(`HTTP ${response.statusCode}`)); return; }
      let body = '';
      response.setEncoding('utf8');
      response.on('data', chunk => { body += chunk; });
      response.on('end', () => { try { resolve(JSON.parse(body)); } catch (error) { reject(error); } });
    });
    request.on('timeout', () => request.destroy(new Error('timeout')));
    request.on('error', reject);
  });
}

module.exports = { CHANGES_URL, projectSdkVersion, compareVersions, latestStable, sdkStatus, withSdkVersion, fetchLatest };
