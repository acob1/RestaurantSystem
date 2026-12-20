// Runs the browser tests against the real API and a disposable PostgreSQL container.
// Only image storage is simulated. `--serve` keeps the API running for manual checks; other arguments go to Playwright.
import { spawn, spawnSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { createServer } from 'node:http';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('../../../', import.meta.url)), api = 'http://127.0.0.1:5090', storage = 'http://127.0.0.1:5091';
const name = `restaurant-e2e-${randomBytes(4).toString('hex')}`, secret = () => randomBytes(24).toString('hex');
const args = process.argv.slice(2), serve = args.includes('--serve');
const run = (command, options, env = {}) => {
  const result = spawnSync(command, options, { cwd: root, env: { ...process.env, ...env }, encoding: 'utf8' });
  if (result.status !== 0) throw new Error(`${command} ${options[0]} failed:\n${result.stdout}\n${result.stderr}`);
  return result.stdout.trim();
};

// A 1×1 PNG is enough to prove that the dashboard displays what storage returns.
const pixel = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==', 'base64');
const images = createServer((request, response) => {
  if (request.method === 'GET') { response.writeHead(200, { 'Content-Type': 'image/png' }); return response.end(pixel); }
  const chunks = [];
  request.on('data', chunk => chunks.push(chunk));
  request.on('end', () => {
    const body = Buffer.concat(chunks).toString('latin1'), id = /name="?public_id"?\r\n(?:[^\r\n]*\r\n)*?\r\n([^\r\n]+)/.exec(body)?.[1] ?? 'missing';
    const type = body.includes('authenticated') ? 'authenticated' : 'upload';
    response.writeHead(200, { 'Content-Type': 'application/json' });
    response.end(JSON.stringify(request.url.includes('destroy') ? { result: 'ok' } : { public_id: id, asset_id: secret(), type, secure_url: `${storage}/${id}.png`, format: 'png' }));
  });
});

let server, status = 1;
const cleanUp = () => { server?.kill(); images.close(); spawnSync('docker', ['rm', '--force', name]); };
process.on('SIGINT', () => { cleanUp(); process.exit(130); });
process.on('SIGTERM', () => { cleanUp(); process.exit(143); });
try {
  await new Promise((resolve, reject) => images.listen(5091, '127.0.0.1', resolve).on('error', reject));
  const password = secret();
  run('docker', ['run', '--detach', '--name', name, '--publish', '127.0.0.1::5432', '--env', 'POSTGRES_PASSWORD', '--env', 'POSTGRES_USER=restaurant', '--env', 'POSTGRES_DB=restaurant_e2e_test', 'postgres:17.6-alpine'], { POSTGRES_PASSWORD: password });
  const port = run('docker', ['port', name, '5432/tcp']).split('\n')[0].split(':').pop();
  for (let i = 0; ; i++) {
    // The image restarts PostgreSQL once during setup; only the final server listens on TCP.
    if (spawnSync('docker', ['exec', name, 'pg_isready', '-h', '127.0.0.1', '-U', 'restaurant', '-d', 'restaurant_e2e_test']).status === 0) break;
    if (i > 60) throw new Error('PostgreSQL did not start.');
    await new Promise(resolve => setTimeout(resolve, 500));
  }
  const env = {
    ASPNETCORE_ENVIRONMENT: 'Development', ConnectionStrings__DefaultConnection: `Host=127.0.0.1;Port=${port};Database=restaurant_e2e_test;Username=restaurant;Password=${password};SSL Mode=Disable`,
    OWNER_EMAIL: 'owner@example.test', OWNER_NAME: 'Test Owner', OWNER_PASSWORD: process.env.E2E_OWNER_PASSWORD ?? secret(), Automation__SharedSecret: secret(), RateLimits__LoginPerMinute: '500', RateLimits__UserPerMinute: '5000', RateLimits__AnonymousPerMinute: '5000',
    Cloudinary__CloudName: 'local', Cloudinary__ApiKey: 'local', Cloudinary__ApiSecret: secret(), Cloudinary__ApiBaseAddress: storage
  };
  const project = ['run', '--project', 'backend/src/Restaurant.API', '--no-launch-profile'];
  run('dotnet', [...project, '--', '--migrate', '--reset-test-database', '--seed'], env);
  run('dotnet', [...project, '--no-build', '--', '--create-owner'], env);
  server = spawn('dotnet', ['backend/src/Restaurant.API/bin/Debug/net10.0/Restaurant.API.dll', '--urls', api], { cwd: `${root}`, env: { ...process.env, ...env }, stdio: ['ignore', serve ? 'inherit' : 'ignore', 'inherit'] });
  for (let i = 0; ; i++) {
    if (await fetch(`${api}/health/ready`).then(x => x.ok, () => false)) break;
    if (i > 60 || server.exitCode !== null) throw new Error('The API did not start.');
    await new Promise(resolve => setTimeout(resolve, 500));
  }
  if (serve) { console.log(`API ready at ${api}. Press Ctrl+C to stop.`); await new Promise(resolve => server.on('exit', resolve)); }
  else {
    const tests = spawn('npx', ['playwright', 'test', ...args], { cwd: `${root}frontend/restaurant-admin`, stdio: 'inherit',
      env: { ...process.env, API_PROXY_TARGET: api, E2E_API: api, E2E_OWNER_PASSWORD: env.OWNER_PASSWORD, E2E_SERVICE_TOKEN: env.Automation__SharedSecret } });
    status = await new Promise(resolve => tests.on('exit', resolve)) ?? 1;
  }
} catch (error) { console.error(error.message); } finally { cleanUp(); }
process.exit(status);
