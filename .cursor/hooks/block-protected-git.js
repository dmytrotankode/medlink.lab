#!/usr/bin/env node
// Deny pushes onto protected branches.
// LIS: feedback, main. EvoMis, when a command targets that repo: phrm-prod, phrm-prod-candidate, phrm-test.
// Force-push is always denied. Ticket-branch push stays allowed; the committer card still asks.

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

  const flat = command.replace(/\s+/g, ' ');
  const isPush = /\bgit(\.exe)?\s+push\b/i.test(flat);
  const force = /\s(--force|--force-with-lease|-f)(\s|$)/i.test(flat);
  const protectedRef =
    /(HEAD:|origin\s+)(feedback|main|master|phrm-prod|phrm-prod-candidate|phrm-test)(\s|$)/i.test(flat) ||
    /:(feedback|main|master|phrm-prod|phrm-prod-candidate|phrm-test)(\s|$)/i.test(flat);

  if (isPush && (force || protectedRef)) {
    console.log(
      JSON.stringify({
        permission: 'deny',
        user_message:
          'Blocked: push to a protected branch or a force-push. Push the working branch only and open a merge request.',
        agent_message:
          'Do not push feedback, main, or master, and do not push phrm-prod, phrm-prod-candidate, or phrm-test. Do not force-push. Push the ticket branch and open a GitLab MR. The user merges.',
      })
    );
    return;
  }

  console.log(JSON.stringify({ permission: 'allow' }));
});
