import { spawnSync } from 'node:child_process';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

import { householdLayout } from '../src/building/layout.ts';
import { sampleHousehold } from '../src/building/sample.ts';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const outDir = resolve(root, 'src/building/assets');
const layoutPath = resolve(outDir, 'layout.json');
const blender = process.env.BLENDER ?? 'blender';
const script = resolve(root, 'blender/export_household.py');

mkdirSync(outDir, { recursive: true });
writeFileSync(layoutPath, JSON.stringify(householdLayout(sampleHousehold()), null, 2));

const run = spawnSync(blender, ['--background', '--python', script, '--', layoutPath, outDir], {
  stdio: 'inherit',
});
if (run.error) throw run.error;
if (run.status !== 0) process.exit(run.status ?? 1);
