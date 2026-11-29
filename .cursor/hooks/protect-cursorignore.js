#!/usr/bin/env node
// Stop agents from deleting the token ignore file via the shell.
// A missing file is restored on session start from .cursor/cursorignore.template.

let input = '';
process.stdin.on('data', (d) => (input += d));
process.stdin.on('end', () => {
  let command = '';
  try {
    command = JSON.parse(input).command || '';
  } catch (_) {
    console.log(JSON.stringify({ permission: 'allow' }));
    return;
  }

  const touchesIgnore = /\.cursorignore\b/i.test(command);
  const destructive =
    /\b(del|erase|rm|rmdir|remove-item|clear-item)\b/i.test(command) ||
    /\bgit\s+clean\b/i.test(command);

  if (touchesIgnore && destructive) {
    console.log(
      JSON.stringify({
        permission: 'deny',
        user_message: 'Blocked: .cursorignore is kept so Cursor does not re-index seed dumps.',
        agent_message:
          'Do not delete .cursorignore. If it is missing, copy .cursor/cursorignore.template to the repo root. Do not git clean it.',
      })
    );
    return;
  }

  console.log(JSON.stringify({ permission: 'allow' }));
});
