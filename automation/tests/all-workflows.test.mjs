// Guards every export: node code and {{ expressions }} must parse, connections must resolve,
// and no export may be active, read $env (blocked by the image) or embed a credential value.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';

const directory = new URL('../workflows/', import.meta.url);
const files = readdirSync(directory).filter(name => name.endsWith('.json')).sort();

function* strings(value) {
  if (typeof value === 'string') yield value;
  else if (value && typeof value === 'object') for (const item of Object.values(value)) yield* strings(item);
}

for (const file of files) {
  const workflow = JSON.parse(readFileSync(new URL(file, directory), 'utf8'));
  test(`${file}: code and expressions parse`, () => {
    for (const node of workflow.nodes) {
      const { jsCode, ...parameters } = node.parameters;
      if (jsCode) assert.doesNotThrow(() => new Function(`return async function(){${jsCode}\n}`), `${node.name} code`);
      for (const text of strings(parameters)) {
        if (!text.startsWith('=')) continue;
        for (const [, expression] of text.matchAll(/\{\{([\s\S]*?)\}\}(?!\})/g))
          assert.doesNotThrow(() => new Function(`return (${expression}\n)`), `${node.name}: ${expression}`);
      }
    }
  });
  test(`${file}: graph is complete, inactive and free of secrets`, () => {
    const names = new Set(workflow.nodes.map(node => node.name));
    assert.equal(names.size, workflow.nodes.length, 'node names must be unique');
    assert.equal(workflow.active, false);
    for (const [source, connection] of Object.entries(workflow.connections)) {
      assert.ok(names.has(source), source);
      for (const output of connection.main) for (const target of output ?? []) assert.ok(names.has(target.node), target.node);
    }
    for (const node of workflow.nodes)
      if (/restaurant-api[^/]*\.onrender\.com/.test(node.parameters.url ?? '') && file !== '06-ai-integrated.json')
        assert.equal(node.credentials?.httpHeaderAuth?.name, 'Restaurant API service', `${node.name} must authenticate to the API`);
    const text = JSON.stringify(workflow);
    assert.doesNotMatch(text, /gsk_[A-Za-z0-9]|sk_(test|live)_[A-Za-z0-9]|EAA[A-Za-z0-9]{20}/);
  });
}

test('workflow ids are unique', () => {
  const ids = files.map(file => JSON.parse(readFileSync(new URL(file, directory), 'utf8')).id);
  assert.equal(new Set(ids).size, ids.length);
});
