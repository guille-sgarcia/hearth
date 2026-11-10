import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { describe, it } from 'node:test';
import { fileURLToPath } from 'node:url';

const sourceDir = join(dirname(fileURLToPath(import.meta.url)), '../src');

describe('decision module boundaries', () => {
  it('imports only local modules and does not call a language model', () => {
    const files = readdirSync(sourceDir).filter((name) => name.endsWith('.ts'));
    assert.ok(files.length > 0);
    const banned = /openai|anthropic|langchain|@ai-sdk|node:http|node:https|child_process|fetch\(/i;
    for (const name of files) {
      const source = readFileSync(join(sourceDir, name), 'utf8');
      assert.equal(banned.test(source), false, name);
      for (const line of source.split('\n')) {
        if (!/\bfrom\s+['"]/.test(line)) continue;
        assert.match(line, /from '\./, name);
      }
    }
  });
});
