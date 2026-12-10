// SPDX-License-Identifier: MPL-2.0
'use strict';
// Explains SnesCS compiler errors where students see them: a hover on the
// underlined line, and a "Why?" quick fix that opens a full explanation.
const vscode = require('vscode');
const { explanationFor, codeOf, toMarkdown } = require('./explanations');

const SELECTOR = [{ language: 'csharp' }, { pattern: '**/*.cs' }];
let panel = null;

function explainedDiagnostics(uri, line) {
  return vscode.languages.getDiagnostics(uri)
    .filter(d => d.range.start.line <= line && line <= d.range.end.line && explanationFor(d));
}

const hovers = {
  provideHover(document, position) {
    const found = explainedDiagnostics(document.uri, position.line);
    if (!found.length) return null;
    const text = new vscode.MarkdownString(undefined, true);
    text.isTrusted = { enabledCommands: ['snescs.explainError'] };
    for (const diagnostic of found) {
      const code = codeOf(diagnostic);
      const explanation = explanationFor(diagnostic);
      const args = encodeURIComponent(JSON.stringify([code, diagnostic.message]));
      text.appendMarkdown(`**$(lightbulb) ${code}: ${explanation.title}**\n\n${explanation.short}\n\n`);
      text.appendMarkdown(`[Why? Read the explanation](command:snescs.explainError?${args})\n\n`);
    }
    return new vscode.Hover(text);
  },
};

const actions = {
  provideCodeActions(document, range, context) {
    return context.diagnostics.filter(explanationFor).map(diagnostic => {
      const code = codeOf(diagnostic);
      const action = new vscode.CodeAction(`Why this error? (${code})`, vscode.CodeActionKind.QuickFix);
      action.diagnostics = [diagnostic];
      action.isPreferred = true;
      action.command = { command: 'snescs.explainError', title: 'Explain the error', arguments: [code, diagnostic.message] };
      return action;
    });
  },
};

async function explain(code, message) {
  const { explanations } = require('./explanations');
  if (!code) {
    // From the command palette: explain the error on the current line, if any.
    const editor = vscode.window.activeTextEditor;
    const found = editor ? explainedDiagnostics(editor.document.uri, editor.selection.active.line)[0] : null;
    if (!found) {
      vscode.window.showInformationMessage('Put the cursor on a line underlined by a SnesCS error.');
      return null;
    }
    code = codeOf(found);
    message = found.message;
  }
  const explanation = explanations[code];
  if (!explanation) return null;

  const markdown = toMarkdown(code, explanation, message);
  const html = await vscode.commands.executeCommand('markdown.api.render', markdown);
  if (!panel) {
    panel = vscode.window.createWebviewPanel('snescs.explanation', 'SnesCS error',
      { viewColumn: vscode.ViewColumn.Beside, preserveFocus: true }, { enableFindWidget: true });
    panel.onDidDispose(() => { panel = null; });
  }
  panel.title = `${code}: ${explanation.title}`;
  panel.webview.html = page(html);
  panel.reveal(vscode.ViewColumn.Beside, true);
  return markdown;
}

function page(body) {
  return `<!DOCTYPE html><html lang="en"><head><meta charset="utf-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline';">
<style>
body { font-family: var(--vscode-font-family); font-size: var(--vscode-font-size); color: var(--vscode-foreground); line-height: 1.55; max-width: 46em; padding: 0 1.2em 2em; }
h1 { font-size: 1.5em; border-bottom: 1px solid var(--vscode-panel-border); padding-bottom: .3em; }
h2 { font-size: 1.15em; margin-top: 1.6em; }
code { font-family: var(--vscode-editor-font-family); background: var(--vscode-textCodeBlock-background); padding: .1em .3em; border-radius: 3px; }
pre { background: var(--vscode-textCodeBlock-background); padding: .8em 1em; border-radius: 4px; overflow-x: auto; }
pre code { padding: 0; background: none; }
blockquote { margin: 0; padding: .4em 1em; border-left: 4px solid var(--vscode-inputValidation-errorBorder, #be1100); background: var(--vscode-textBlockQuote-background); }
a { color: var(--vscode-textLink-foreground); }
</style></head><body>${body}</body></html>`;
}

/** `onExplained` runs after an explanation is shown, to tick the guide step. */
function register(context, onExplained) {
  context.subscriptions.push(
    vscode.languages.registerHoverProvider(SELECTOR, hovers),
    vscode.languages.registerCodeActionsProvider(SELECTOR, actions, { providedCodeActionKinds: [vscode.CodeActionKind.QuickFix] }),
    vscode.commands.registerCommand('snescs.explainError', async (code, message) => {
      const shown = await explain(code, message);
      if (shown && onExplained) await onExplained();
      return shown;
    }),
  );
}

module.exports = { register, explain };
