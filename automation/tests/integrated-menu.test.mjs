import test from 'node:test';
import assert from 'node:assert/strict';
import vm from 'node:vm';
import { readFileSync } from 'node:fs';

const workflow = JSON.parse(readFileSync(new URL('../workflows/06-ai-integrated.json', import.meta.url)));
const code = workflow.nodes.find(node => node.name === 'Format menu').parameters.jsCode;
function format(response) {
  return JSON.parse(JSON.stringify(vm.runInNewContext(`(function(){${code}\n})()`, {
    $input: { first: () => ({ json: response }) },
    $: () => ({ first: () => ({ json: { intent: 'menu' } }) }),
  }, { timeout: 1000 })[0].json));
}

test('menu failures distinguish upstream HTTP errors from transport failures without leaking details', () => {
  for (const statusCode of [400, 401, 404, 429, 500, 503]) {
    const result = format({ statusCode, body: { secret: 'do-not-expose' } });
    assert.equal(result.ok, false);
    assert.equal(result.upstreamStatus, statusCode);
    assert.equal(result.error, 'menu_api_http_error');
    assert.equal(result.httpStatus, 502);
    assert.ok(!JSON.stringify(result).includes('do-not-expose'));
  }
  const result = format({ error: 'private upstream connection string' });
  assert.equal(result.error, 'menu_api_unreachable');
  assert.equal(result.upstreamStatus, null);
  assert.equal(result.httpStatus, 503);
  assert.ok(!JSON.stringify(result).includes('private'));
});

test('unexpected successful response is an error rather than an empty menu', () => {
  assert.equal(format({ statusCode: 200, body: {} }).error, 'menu_api_invalid_response');
});

test('valid menu uses backend prices and hides unavailable items', () => {
  const result = format({ statusCode: 200, body: { items: [
    { name: 'Jollof', available: true, priceMinor: 5500 },
    { name: 'Sold out', available: false, priceMinor: 1000 },
  ] } });
  assert.equal(result.ok, true);
  assert.match(result.reply, /Jollof — GHS 55\.00/);
  assert.doesNotMatch(result.reply, /Sold out/);
  assert.equal(format({ statusCode: 200, body: { items: [] } }).ok, true);
});
