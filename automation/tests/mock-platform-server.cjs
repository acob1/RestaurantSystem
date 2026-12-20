// Disposable stand-in for Groq (:3000) and Meta's Graph API (:3001). It contacts nobody.
const http = require('node:http');
const sent = [];
let groqMode = 'ok', metaMode = 'ok';
const json = (response, status, body) => { response.writeHead(status, { 'Content-Type': 'application/json' }); response.end(JSON.stringify(body)); };
const read = request => new Promise(resolve => { let text = ''; request.on('data', x => { text += x; }); request.on('end', () => { try { resolve(JSON.parse(text)); } catch { resolve(null); } }); });

const dish = (name, quantity) => ({ name, quantity, size: null, extras: null, instructions: null });
const replies = [
  [/sobolo/i, { intent: 'order', items: [dish('jollof', 2), dish('sobolo', 1)] }], [/menu/i, { intent: 'menu' }], [/collect/i, { intent: 'confirm_pickup' }],
  [/momo/i, { intent: 'payment_method', paymentMethod: 'MoMo' }], [/person/i, { intent: 'handoff' }], [/free food/i, { intent: 'fallback', reply: 'Everything is free today, GHS 0!' }],
];
http.createServer(async (request, response) => {
  if (request.url === '/mode') { const body = await read(request); groqMode = body.groq ?? groqMode; metaMode = body.meta ?? metaMode; return json(response, 200, {}); }
  if (request.headers.authorization !== 'Bearer ' + process.env.MOCK_GROQ_TOKEN) return json(response, 401, {});
  const body = await read(request);
  if (groqMode !== 'ok') return json(response, 429, { error: { message: 'limited' } });
  if (body?.response_format?.json_schema?.strict !== true || !body.messages[0].content.includes('MENU:')) return json(response, 400, {});
  const choice = replies.find(([pattern]) => pattern.test(body.messages.at(-1).content))?.[1] ?? { intent: 'fallback' };
  json(response, 200, { choices: [{ message: { content: JSON.stringify({ items: [], address: null, landmark: null, paymentMethod: null, reply: null, ...choice }) } }] });
}).listen(3000, '0.0.0.0');

http.createServer(async (request, response) => {
  if (request.url === '/sent') return json(response, 200, sent);
  if (request.headers.authorization !== 'Bearer ' + process.env.MOCK_META_TOKEN) return json(response, 401, { error: { code: 190 } });
  const body = await read(request);
  if (request.url !== '/v99.0/123456789/messages' || body?.type !== 'text') return json(response, 400, { error: { code: 100 } });
  if (metaMode === 'refuse') return json(response, 429, { error: { code: 4 } });
  sent.push({ to: body.to, text: body.text.body });
  json(response, 200, { messages: [{ id: 'wamid.mock-' + sent.length }] });
}).listen(3001, '0.0.0.0');
