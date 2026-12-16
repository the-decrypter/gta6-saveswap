const assert = require('node:assert/strict');
const { mkdtempSync, writeFileSync, rmSync } = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync } = require('node:child_process');

const root = path.resolve(__dirname, '../build/engine');
const name = process.platform === 'win32' ? 'savestate-engine.exe' : 'savestate-engine';
const temp = mkdtempSync(path.join(os.tmpdir(), 'savestate-engine-test-'));
try {
  const source = path.join(temp, 'unknown.sav');
  writeFileSync(source, 'A synthetic file with an unrecognized format.');
  const child = spawnSync(path.join(root, 'helper', name), [path.join(root, 'source')], {
    input: JSON.stringify({ method: 'scan', source }) + '\n',
    encoding: 'utf8',
    timeout: 30_000
  });
  assert.equal(child.status, 0, child.error?.message || child.stderr);
  const result = JSON.parse(child.stdout).result;
  assert.equal(result.format, 'unknown');
  assert.deepEqual(result.saves, []);
} finally {
  rmSync(temp, { recursive: true, force: true });
}
