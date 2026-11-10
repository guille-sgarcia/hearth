import { readFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

import { BUILDING_ASSET_FILES } from '../../src/building/assets.ts';

const assetDir = resolve(dirname(fileURLToPath(import.meta.url)), '../../src/building/assets');

export function readBuildingAssets() {
  const files = {} as Record<keyof typeof BUILDING_ASSET_FILES, ArrayBuffer>;
  for (const [key, name] of Object.entries(BUILDING_ASSET_FILES) as [keyof typeof BUILDING_ASSET_FILES, string][]) {
    const bytes = readFileSync(resolve(assetDir, name));
    files[key] = bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength) as ArrayBuffer;
  }
  return files;
}

export function gltfDocument(name: string): { asset?: { generator?: string }; nodes?: { name?: string }[]; accessors?: { count?: number }[] } {
  const bytes = readFileSync(resolve(assetDir, name));
  const jsonLength = bytes.readUInt32LE(12);
  return JSON.parse(bytes.subarray(20, 20 + jsonLength).toString('utf8')) as {
    asset?: { generator?: string };
    nodes?: { name?: string }[];
    accessors?: { count?: number }[];
  };
}
