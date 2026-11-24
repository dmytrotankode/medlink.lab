#!/usr/bin/env node
const { spawn, spawnSync } = require('child_process');
const fs = require('fs');
const net = require('net');
const os = require('os');
const path = require('path');

const web = path.resolve(__dirname, '..');
const labRoot = path.resolve(process.env.E2E_LAB_ROOT || path.join(web, '..', '..'));
const hostProject = path.join(labRoot, 'tests', 'MedLink.LIS.E2eHost', 'MedLink.LIS.E2eHost.csproj');
const artifacts = process.env.E2E_ARTIFACTS_PATH ? path.resolve(process.env.E2E_ARTIFACTS_PATH) : null;
const authority = process.env.OIDC_AUTHORITY || 'https://identity.e2e.invalid';
const specs = process.argv.slice(2).length ? process.argv.slice(2) : [
  'tests/e2e/process.spec.js',
  'tests/e2e/matrix-processing.spec.js',
  'tests/e2e/dictionaries.spec.js',
  'tests/e2e/guide-anchors.spec.js'
];
const isWindows = process.platform === 'win32';

function freePort() {
  return new Promise((resolve, reject) => {
    const server = net.createServer();
    server.unref();
    server.on('error', reject);
    server.listen(0, '127.0.0.1', () => {
      const { port } = server.address();
      server.close(() => resolve(port));
    });
  });
}

function run(command, args, options) {
  const result = spawnSync(command, args, { stdio: 'inherit', shell: isWindows, ...options });
  if (result.status !== 0) throw new Error(`${command} ${args.join(' ')} завершився з кодом ${result.status}`);
}

function waitForLine(child, pattern, timeoutMs) {
  return new Promise((resolve, reject) => {
    let buffer = '';
    const timer = setTimeout(() => reject(new Error(`Хост E2E не запустився за ${timeoutMs / 1000} с`)), timeoutMs);
    child.stdout.on('data', chunk => {
      process.stdout.write(chunk);
      buffer += chunk.toString();
      if (pattern.test(buffer)) { clearTimeout(timer); resolve(); }
    });
    child.on('exit', code => { clearTimeout(timer); reject(new Error(`Хост E2E завершився з кодом ${code}`)); });
  });
}

function stop(child, timeoutMs) {
  return new Promise(resolve => {
    if (!child || child.exitCode !== null) { resolve(); return; }
    const timer = setTimeout(() => { child.kill('SIGKILL'); resolve(); }, timeoutMs);
    child.on('exit', () => { clearTimeout(timer); resolve(); });
    if (child.stdin && !child.stdin.destroyed) child.stdin.end();
    else child.kill('SIGTERM');
  });
}

async function main() {
  const work = fs.mkdtempSync(path.join(os.tmpdir(), 'medlink-e2e-real-'));
  const usersFile = path.join(work, 'e2e-users.json');
  let host = null;
  let spa = null;
  let exitCode = 1;
  try {
    run('npm', ['run', 'build'], { cwd: web, env: { ...process.env, OIDC_AUTHORITY: authority } });
    run('dotnet', ['build', hostProject, ...(artifacts ? ['--artifacts-path', artifacts] : [])], { cwd: labRoot });
    const hostDll = artifacts
      ? path.join(artifacts, 'bin', 'MedLink.LIS.E2eHost', 'debug', 'MedLink.LIS.E2eHost.dll')
      : path.join(labRoot, 'tests', 'MedLink.LIS.E2eHost', 'bin', 'Debug', 'net8.0', 'MedLink.LIS.E2eHost.dll');
    const hostPort = await freePort();
    host = spawn('dotnet', [hostDll, String(hostPort), usersFile], { cwd: path.dirname(hostDll), stdio: ['pipe', 'pipe', 'inherit'] });
    await waitForLine(host, /E2E host listening http:\/\/127\.0\.0\.1:\d+/, 300000);
    const users = JSON.parse(fs.readFileSync(usersFile, 'utf8')).users;
    const spaPort = await freePort();
    spa = spawn(process.execPath, [path.join(web, 'tools', 'serve-dist.js'), String(spaPort)], { cwd: web, env: { ...process.env, API_TARGET: `http://127.0.0.1:${hostPort}` }, stdio: ['ignore', 'inherit', 'inherit'] });
    await new Promise(resolve => setTimeout(resolve, 1000));
    const result = spawnSync('npx', ['playwright', 'test', ...specs], {
      cwd: web,
      stdio: 'inherit',
      shell: isWindows,
      env: { ...process.env, E2E_BASE: `http://localhost:${spaPort}`, OIDC_AUTHORITY: authority, E2E_TEST_USERS: JSON.stringify(users) }
    });
    exitCode = result.status === null ? 1 : result.status;
  } catch (e) {
    console.error(e.message);
  } finally {
    if (spa && spa.exitCode === null) spa.kill('SIGTERM');
    await stop(host, 60000);
    fs.rmSync(work, { recursive: true, force: true });
  }
  process.exit(exitCode);
}

main();
