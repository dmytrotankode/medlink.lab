#!/usr/bin/env node
// Auto-allow Write/StrReplace/Delete under laboratory git worktrees
// (sibling laboratory-wt and Cursor-managed ~/.cursor/worktrees/laboratory).

let input = '';
process.stdin.on('data', (d) => (input += d));
process.stdin.on('end', () => {
  let payload = {};
  try {
    payload = JSON.parse(input);
  } catch (_) {
    console.log(JSON.stringify({}));
    return;
  }

  const blob = JSON.stringify(payload.tool_input || payload);
  const normalized = blob.replace(/\//g, '\\');
  const allowed =
    /\\laboratory-wt\\/i.test(normalized) ||
    /\\worktrees\\laboratory\\/i.test(normalized) ||
    /\/laboratory-wt\//i.test(blob) ||
    /\/worktrees\/laboratory\//i.test(blob);

  if (allowed) {
    console.log(JSON.stringify({ permission: 'allow' }));
    return;
  }
  console.log(JSON.stringify({}));
});
