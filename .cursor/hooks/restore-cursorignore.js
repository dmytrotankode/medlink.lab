#!/usr/bin/env node
// Put .cursorignore back if a branch switch or git clean removed it.
// Canonical copy lives next to this hook: .cursor/cursorignore.template

const fs = require('fs');
const path = require('path');

let input = '';
process.stdin.on('data', (d) => (input += d));
process.stdin.on('end', () => {
  try {
    const root = process.cwd();
    const template = path.join(root, '.cursor', 'cursorignore.template');
    const target = path.join(root, '.cursorignore');
    if (fs.existsSync(template) && !fs.existsSync(target)) {
      fs.copyFileSync(template, target);
    }
  } catch (_) {
    // Never block the session if restore fails.
  }
  console.log(JSON.stringify({}));
});
