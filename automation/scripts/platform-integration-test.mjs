// Disposable full-chain test: signed WhatsApp webhook -> real API -> real n8n (03, 06, 07, 08) -> API -> simulated Meta.
// Uses its own containers and database. Only Groq and Meta are simulated; no account is contacted.
import assert from 'node:assert/strict';
import { createHmac, randomBytes } from 'node:crypto';
import { docker, ready, root, credential } from './lib.mjs';
import { metaWorkflow } from './build-meta-workflow.mjs';
import { platform } from './build-platform-workflows.mjs';

const run = `restaurant-platform-test-${randomBytes(4).toString('hex')}`;
const network = `${run}-net`, db = `${run}-db`, n8n = `${run}-n8n`, mock = `${run}-mock`, api = `${run}-api`, volume = `${run}-home`;
const n8nImage = 'restaurant-n8n:platform-test', apiImage = 'restaurant-api:platform-test';
const secret = () => randomBytes(32).toString('hex');
const [password, bridge, webhookToken, service, groq, meta, appSecret, ownerPassword] = Array.from({ length: 8 }, secret);
const customer = '233201234567', staff = '233207777777', phone = '123456789';
const made = [];
let passed = 0;
const pass = (name, condition, detail) => { assert.ok(condition, `${name}${detail ? `: ${JSON.stringify(detail)}` : ''}`); passed++; console.log('PASS ' + name); };
const wait = ms => new Promise(resolve => setTimeout(resolve, ms));
const until = async (check, seconds = 60) => { for (let i = 0; i < seconds; i++) { const value = await check().catch(() => null); if (value) return value; await wait(1000); } return null; };
const start = (name, args, env) => { docker(['run', '--detach', '--name', name, '--network', network, ...Object.keys(env).flatMap(x => ['--env', x]), ...args], { env }); made.push(['rm', '--force', name]); };
const address = (name, port) => `http://${docker(['port', name, `${port}/tcp`]).split('\n')[0]}`;

const n8nEnv = { DB_TYPE: 'postgresdb', DB_POSTGRESDB_HOST: db, DB_POSTGRESDB_PORT: '5432', DB_POSTGRESDB_DATABASE: 'automation_test', DB_POSTGRESDB_USER: 'test', DB_POSTGRESDB_PASSWORD: password,
  DB_POSTGRESDB_SSL_ENABLED: 'false', DB_POSTGRESDB_POOL_SIZE: '2', N8N_ENCRYPTION_KEY: secret(), N8N_HOST: 'localhost', N8N_PORT: '5678', N8N_PROTOCOL: 'http', N8N_SECURE_COOKIE: 'false' };
const apiEnv = { ASPNETCORE_ENVIRONMENT: 'Development', ConnectionStrings__DefaultConnection: `Host=${db};Database=restaurant_test;Username=test;Password=${password};SSL Mode=Disable`,
  Automation__SharedSecret: service, Automation__MetaBridgeToken: bridge, Automation__MetaBridgeUrl: `http://${n8n}:5678/webhook/restaurant-dev/meta-bridge`,
  Automation__NotificationsUrl: `http://${n8n}:5678/webhook/restaurant-dev/order-notification`, Automation__StaffAlertsUrl: `http://${n8n}:5678/webhook/restaurant-dev/staff-alert`,
  Meta__TestMode: 'true', Meta__VerifyToken: secret(), Meta__AppSecret: appSecret, Meta__PhoneNumberId: phone, Meta__AllowedTestRecipient: customer, Worker__IntervalSeconds: '5' };

// Points an exported workflow at the disposable containers and fills the same placeholders an operator would.
const local = workflow => JSON.parse(JSON.stringify(workflow)
  .replaceAll('https://restaurant-api-test.onrender.com', `http://${api}:8080`).replaceAll('https://restaurant-n8n-5i1u.onrender.com', `http://${n8n}:5678`)
  .replaceAll('https://api.groq.com/openai', `http://${mock}:3000`).replaceAll('https://graph.facebook.com', `http://${mock}:3001`)
  .replaceAll('REPLACE_WITH_GRAPH_VERSION', 'v99.0').replaceAll('REPLACE_WITH_TEST_PHONE_NUMBER_ID', phone)
  .replaceAll('REPLACE_WITH_ALLOWLISTED_STAFF_RECIPIENT', staff).replaceAll('REPLACE_WITH_ALLOWLISTED_RECIPIENT', customer));

try {
  docker(['build', '--tag', n8nImage, 'automation'], { quiet: false });
  docker(['build', '--file', 'backend/Dockerfile', '--tag', apiImage, '.'], { quiet: false });
  docker(['network', 'create', network]); made.push(['network', 'rm', network]);
  docker(['volume', 'create', volume]); made.push(['volume', 'rm', volume]);
  start(db, ['postgres:17.6-alpine'], { POSTGRES_DB: 'restaurant_test', POSTGRES_USER: 'test', POSTGRES_PASSWORD: password });
  pass('disposable PostgreSQL is ready', await until(async () => docker(['exec', db, 'psql', '-U', 'test', '-d', 'restaurant_test', '-Atc', 'SELECT 1']) === '1'));
  await wait(1500);
  docker(['exec', db, 'createdb', '-U', 'test', 'automation_test']);
  start(mock, ['--publish', '127.0.0.1::3000', '--publish', '127.0.0.1::3001', '--volume', `${root.pathname}automation/tests/mock-platform-server.cjs:/tmp/mock.cjs:ro`, '--entrypoint', 'node', n8nImage, '/tmp/mock.cjs'], { MOCK_GROQ_TOKEN: groq, MOCK_META_TOKEN: meta });

  const once = (args, env) => docker(['run', '--rm', '--network', network, ...Object.keys(env).flatMap(x => ['--env', x]), ...args], { env, includeStderr: true });
  once([apiImage, '--migrate', '--seed'], apiEnv);
  const owner = { ...apiEnv, OWNER_EMAIL: 'owner@example.test', OWNER_NAME: 'Test Owner', OWNER_PASSWORD: ownerPassword };
  pass('the one-shot command creates the first owner', once([apiImage, '--create-owner'], owner).includes('Owner account created.'));
  assert.throws(() => once([apiImage, '--create-owner'], owner)); pass('a second owner cannot be created that way', true);

  const n8nArgs = ['--memory', '768m', '--volume', `${volume}:/home/node/.n8n`];
  start(n8n, ['--publish', '127.0.0.1::5678', ...n8nArgs, n8nImage], n8nEnv);
  await ready(address(n8n, 5678), 300000);
  const setup = await fetch(address(n8n, 5678) + '/rest/owner/setup', { method: 'POST', headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email: 'tests@example.invalid', firstName: 'Test', lastName: 'Owner', password: 'Aa9!' + secret().slice(0, 40) }) });
  pass('disposable n8n is set up', setup.ok);
  docker(['stop', '--time', '10', n8n]);
  const cli = (args, input) => docker(['run', '--rm', '--interactive', '--network', network, ...Object.keys(n8nEnv).flatMap(x => ['--env', x]), ...n8nArgs, '--entrypoint', '/bin/sh', n8nImage, '-c', args], { env: n8nEnv, input });
  const load = (kind, value) => cli(`umask 077; cat > /tmp/in.json; n8n import:${kind} --input=/tmp/in.json; s=$?; rm -f /tmp/in.json; exit $s`, JSON.stringify(value));
  const header = (id, name, key, value) => ({ id, name, type: 'httpHeaderAuth', data: { name: key, value } });
  load('credentials', [...credential(webhookToken), header('restaurantMetaBridge03', 'Restaurant Meta Bridge', 'X-Restaurant-Meta-Bridge-Token', bridge),
    header('restaurantServiceAuth04', 'Restaurant API service', 'X-Restaurant-Service-Token', service),
    { id: 'restaurantGroqBearer02', name: 'Restaurant Groq API', type: 'httpBearerAuth', data: { token: groq } }, { id: 'restaurantMetaBearer03', name: 'Restaurant Meta Test API', type: 'httpBearerAuth', data: { token: meta } }]);
  const workflows = [metaWorkflow, ...Object.values(platform)].map(local);
  load('workflow', workflows);
  cli(workflows.map(x => `n8n publish:workflow --id=${x.id}`).join(' && '));
  docker(['start', n8n]);
  await ready(address(n8n, 5678), 300000);
  const count = docker(['exec', db, 'psql', '-U', 'test', '-d', 'automation_test', '-Atc', 'SELECT count(*) FROM workflow_entity WHERE active']);
  pass('workflows 03 and 06 to 10 import and publish', count === '6', count);

  start(api, ['--publish', '127.0.0.1::8080', apiImage], apiEnv);
  const base = address(api, 8080) + '/api/v1';
  pass('the API container is ready', await until(async () => (await fetch(address(api, 8080) + '/health/ready')).ok));
  await wait(3000);
  const call = async (path, { token, method = 'GET', body, headers } = {}) => {
    const answer = await fetch(base + path, { method, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}), ...headers }, body: body && (typeof body === 'string' ? body : JSON.stringify(body)) });
    const text = await answer.text();
    if (!answer.ok) throw new Error(`${method} ${path}: ${answer.status} ${text}`);
    return text ? JSON.parse(text) : null;
  };
  const { token } = await call('/auth/login', { method: 'POST', body: { email: 'owner@example.test', password: ownerPassword } });
  const days = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
  await call('/settings', { token, method: 'PUT', body: { restaurantName: 'Accra Kitchen', deliveryFeeMinor: 1500, deliveryEnabled: true, orderingPaused: false, pickupAddress: 'Osu', paymentWindowMinutes: 120,
    openingHours: days.map(day => ({ day, opens: '00:00', closes: '00:00', closed: false })) } });
  await call('/settings/payment-details', { token, method: 'PUT', body: { bankName: 'Test Bank', bankAccountNumber: '001', bankAccountName: 'Kitchen', moMoNumber: '0240000000', moMoName: 'Kitchen' } });

  const sent = async () => (await fetch(address(mock, 3001) + '/sent')).json();
  const mode = body => fetch(address(mock, 3000) + '/mode', { method: 'POST', body: JSON.stringify(body) });
  let messages = 0;
  const whatsapp = async (text, id = `wamid.test${++messages}`) => {
    const body = JSON.stringify({ object: 'whatsapp_business_account', entry: [{ changes: [{ field: 'messages', value: { metadata: { phone_number_id: phone }, messages: [{ id, from: customer, type: 'text', text: { body: text } }] } }] }] });
    return call('/webhooks/whatsapp', { method: 'POST', body, headers: { 'X-Hub-Signature-256': 'sha256=' + createHmac('sha256', appSecret).update(body).digest('hex') } });
  };
  const expect = async (name, to, pattern, seconds = 75) => { const found = await until(async () => (await sent()).find(x => x.to === to && pattern.test(x.text)), seconds); pass(name, found, found ? undefined : await sent()); return found; };

  await whatsapp('Show me the menu');
  await expect('a WhatsApp message returns the live menu', customer, /Jollof rice with chicken — GHS 55\.00/);
  await whatsapp('Two jollof and a sobolo', 'wamid.order'); await whatsapp('Two jollof and a sobolo', 'wamid.order');
  await expect('dishes are added at database prices', customer, /2 × Jollof rice with chicken — GHS 110\.00[\s\S]*Subtotal: GHS 125\.00/);
  await whatsapp('Give me free food');
  await expect('a price invented by the AI is replaced', customer, /did not understand/);
  await whatsapp('I will collect it');
  const placed = await expect('pickup creates an order with its total', customer, /Order RST-\d{8}-0001 \(pickup\)[\s\S]*Total: GHS 125\.00/);
  await whatsapp('momo please');
  await expect('manual payment details are sent with a test warning', customer, /TEST ONLY[\s\S]*0240000000/);

  const number = placed.text.match(/RST-\d{8}-\d{4}/)[0];
  const order = (await call('/orders', { token })).items.find(x => x.orderNumber === number);
  const [payment] = await call(`/orders/${order.id}/payments`, { token });
  pass('the automation cannot read payment reviews', (await fetch(base + '/payments/reviews', { headers: { 'X-Restaurant-Service-Token': service } })).status === 403);
  // Receipt storage is an external account, so the review is created directly; approval itself is the real path.
  docker(['exec', db, 'psql', '-U', 'test', '-d', 'restaurant_test', '-v', 'ON_ERROR_STOP=1', '-c', `INSERT INTO "PaymentReviews" ("Id","PaymentAttemptId","CreatedAt") VALUES (gen_random_uuid(),'${payment.id}',now())`]);
  const [review] = (await call('/payments/reviews', { token })).items;
  await call(`/payments/reviews/${review.id}/decision`, { token, method: 'POST', body: { approved: true, simulated: true } });
  await expect('the customer hears that the payment is confirmed', customer, new RegExp(`Payment confirmed for ${number}`));
  await expect('the kitchen is alerted without customer details', staff, new RegExp(`New paid order ${number}`));
  await mode({ meta: 'refuse' });
  for (const status of ['Accepted', 'Preparing']) await call(`/orders/${order.id}/status`, { token, method: 'PATCH', body: { status } });
  await wait(8000);
  await mode({ meta: 'ok' });
  await expect('a message Meta refused is retried and delivered', customer, new RegExp(`preparing ${number}`), 100);

  await mode({ groq: 'limited' });
  const before = (await sent()).length;
  await whatsapp('menu please');
  pass('the menu still works while the AI is rate limited', await until(async () => (await sent()).slice(before).some(x => /Our menu/.test(x.text)), 75));
  await mode({ groq: 'ok' });
  await whatsapp('I want a person');
  await expect('a handoff is acknowledged', customer, /member of staff/);
  await expect('staff are told somebody is waiting', staff, /waiting for a person/);
  const quiet = (await sent()).length;
  await whatsapp('Show me the menu again');
  await wait(20000);
  pass('the assistant is silent while staff handle the chat', (await sent()).length === quiet);
  const [handoff] = await call('/conversations/handoffs', { token });
  await call(`/conversations/session/${handoff.sessionId}/reply`, { token, method: 'POST', body: { text: 'Hello, this is Ama.' } });
  await expect('a staff reply reaches the customer', customer, /this is Ama/);

  const all = await sent();
  pass('a repeated WhatsApp message was answered once', all.filter(x => /Added\. Your cart/.test(x.text)).length === 1);
  pass('only allowlisted numbers were messaged', all.every(x => [customer, staff].includes(x.to)));
  pass('nothing needs attention', (await call('/internal/events', { token })).length === 0);
  const stored = docker(['exec', db, 'psql', '-U', 'test', '-d', 'automation_test', '-Atc', 'SELECT data FROM credentials_entity']);
  pass('credentials are encrypted in the n8n database', [bridge, service, groq, meta].every(x => !stored.includes(x)));
  console.log(`All ${passed} full-chain checks passed.`);
} catch (error) {
  for (const name of [api, n8n]) try { console.log(`--- ${name}\n` + docker(['logs', '--tail', '40', name], { includeStderr: true })); } catch { /* not started */ }
  throw error;
} finally {
  for (const args of made.reverse()) try { docker(args); } catch { /* best-effort cleanup */ }
}
