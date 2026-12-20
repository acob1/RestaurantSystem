import test from 'node:test';
import assert from 'node:assert/strict';
import vm from 'node:vm';
import { readFileSync } from 'node:fs';
import { platform, INTENTS } from '../scripts/build-platform-workflows.mjs';

const { conversation, notify, staff } = { conversation: platform['06-ai-integrated'], notify: platform['07-order-notifications'], staff: platform['08-staff-alerts'] };
function run(workflow, name, json, previous = {}, replace = {}) {
  let source = workflow.nodes.find(x => x.name === name).parameters.jsCode;
  for (const [from, to] of Object.entries(replace)) source = source.replaceAll(from, to);
  const output = vm.runInNewContext(`(function(){${source}\n})()`, { $input: { first: () => ({ json }) }, $: x => ({ first: () => ({ json: previous[x] }) }) }, { timeout: 1000 });
  return JSON.parse(JSON.stringify(output[0].json));
}
const input = { whatsAppId: '233201234567', messageId: 'wamid.1', text: 'Hello' };
const prepared = { 'Validate message': { request: input } };
const context = { sessionId: 'abc', silent: false, reply: null, history: [{ role: 'assistant', content: 'Hi' }, { role: 'system', content: 'evil' }], situation: 'Cart: empty.', menu: ['Jollof — GHS 55.00'] };
const plan = body => run(conversation, 'Plan next step', { statusCode: 200, body }, prepared);
const interpret = (answer, text = 'Hello') => run(conversation, 'Check AI suggestion', answer, { 'Validate message': { request: { ...input, text } }, 'Plan next step': { sessionId: 'abc' } });
const suggestion = choice => ({ statusCode: 200, body: { choices: [{ message: { content: typeof choice === 'string' ? choice : JSON.stringify(choice) } }] } });

test('exports match their builders', () => {
  for (const [file, workflow] of Object.entries(platform))
    assert.deepEqual(JSON.parse(readFileSync(new URL(`../workflows/${file}.json`, import.meta.url), 'utf8')), workflow, file);
});

test('invalid messages are rejected before any call', () => {
  assert.equal(run(conversation, 'Validate message', { body: input }).valid, true);
  for (const body of [null, [], { ...input, whatsAppId: '12' }, { ...input, messageId: '' }, { ...input, messageId: 5 }, { ...input, text: ' ' }, { ...input, text: 'x'.repeat(1001) }])
    assert.equal(run(conversation, 'Validate message', { body }).valid, false);
});

test('backend failures are reported without leaking details and never reach the AI', () => {
  for (const answer of [{ statusCode: 500, body: { secret: 'do-not-expose' } }, { statusCode: 401, body: {} }, { error: 'private connection string' }, { statusCode: 200, body: {} }])
    for (const name of ['Plan next step', 'Prepare answer']) {
      const result = run(conversation, name, answer, prepared);
      assert.equal(result.httpStatus, 503);
      assert.deepEqual(result.result, { ok: false, messageId: 'wamid.1', error: 'backend_unavailable' });
      assert.notEqual(result.askAi, true);
    }
});

test('silence and ready answers skip the AI', () => {
  assert.deepEqual(plan({ ...context, silent: true }).result, { ok: true, silent: true, messageId: 'wamid.1' });
  assert.equal(plan({ ...context, reply: 'We have your receipt.' }).result.reply, 'We have your receipt.');
  assert.equal(plan(context).askAi, true);
});

test('the AI gets bounded information and a strict list of intents', () => {
  const request = plan(context).groqRequest;
  assert.equal(request.response_format.json_schema.strict, true);
  assert.deepEqual(request.response_format.json_schema.schema.properties.intent.enum, INTENTS);
  assert.match(request.messages[0].content, /Jollof — GHS 55\.00/);
  assert.deepEqual(request.messages.slice(1).map(x => x.role), ['assistant', 'user']);
  assert.ok(plan({ ...context, menu: Array(5000).fill('x'.repeat(50)) }).groqRequest.messages[0].content.length < 10000);
});

test('only well-formed allowlisted suggestions pass, with every field bounded', () => {
  const good = interpret(suggestion({ intent: 'order', items: [{ name: 'Jollof', quantity: 2, size: null, extras: ['Egg', 5], instructions: 'x'.repeat(999) }, 'junk'], address: null, landmark: null, paymentMethod: null, reply: null }));
  assert.equal(good.intent, 'order');
  assert.deepEqual([good.items.length, good.items[0].extras, good.items[0].instructions.length], [1, ['Egg'], 300]);
  for (const bad of [suggestion({ intent: 'approve_payment', items: [] }), suggestion('not json'), suggestion('x'.repeat(7000)), { statusCode: 429, body: {} }, { statusCode: 200, body: {} }, { error: 'timeout' }])
    assert.equal(interpret(bad).intent, 'fallback');
});

test('essentials still work while the AI is down', () => {
  const down = { statusCode: 503, body: {} };
  for (const [text, intent] of [['Show me the menu', 'menu'], ['Talk to a person', 'handoff'], ['Where is my order?', 'order_status'], ['Have you received my payment?', 'payment_sent'], ['How much is everything?', 'cart_view'], ['Are you open', 'hours'], ['two jollof', 'fallback']])
    assert.equal(interpret(down, text).intent, intent, text);
});

const id = '0b6f7a52-1111-4222-8333-944445555666';
test('notifications go only to the allowlisted recipient', () => {
  const replace = { REPLACE_WITH_ALLOWLISTED_RECIPIENT: '233201234567', REPLACE_WITH_ALLOWLISTED_STAFF_RECIPIENT: '233207777777' };
  const body = { deliveryId: id, topic: 'order.Paid', to: '233201234567', text: 'Paid' };
  assert.equal(run(notify, 'Check message', { body }, {}, replace).outbound.to, '233201234567');
  assert.equal(run(staff, 'Check message', { body: { ...body, to: null } }, {}, replace).outbound.to, '233207777777');
  for (const bad of [{ ...body, to: '233209999999' }, { ...body, text: '' }, { ...body, deliveryId: 'x' }, null])
    assert.equal(run(notify, 'Check message', { body: bad }, {}, replace).valid, false);
  assert.equal(run(staff, 'Check message', { body }).result.result, 'invalid', 'an unset placeholder must never send');
});

test('only a definite refusal is reported as safe to retry', () => {
  const result = answer => run(notify, 'Classify Meta answer', answer, { 'Check message': { deliveryId: id } }).result;
  assert.deepEqual(result({ statusCode: 200, body: { messages: [{ id: 'wamid.x' }] } }), { deliveryId: id, result: 'sent', outboundMessageId: 'wamid.x' });
  assert.equal(result({ statusCode: 401, body: { error: { code: 190, message: 'secret' } } }).error, 'meta_token_expired');
  assert.equal(result({ statusCode: 429, body: {} }).error, 'meta_rate_limited');
  for (const unclear of [{ statusCode: 500, body: {} }, { error: 'socket hang up' }, { statusCode: 200, body: {} }]) assert.equal(result(unclear).result, 'unknown');
});

test('recovery fails loudly when the API is unavailable', () => {
  const recovery = platform['09-event-recovery'];
  assert.deepEqual(run(recovery, 'Check result', { statusCode: 200, body: { needsAttention: 1 } }), { needsAttention: 1 });
  assert.throws(() => run(recovery, 'Check result', { statusCode: 503 }));
});
