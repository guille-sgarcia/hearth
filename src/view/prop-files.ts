/** glTF files dropped in public/models/props appear on the shelf without another code change. */
export function discoveredProps(): { stem: string; url: string }[] {
  const found = import.meta.glob('../../public/models/props/*.glb', {
    eager: true,
    query: '?url',
    import: 'default',
  }) as Record<string, string>;
  return Object.entries(found).map(([path, url]) => {
    const file = path.split('/').pop() ?? path;
    return { stem: file.replace(/\.glb$/i, ''), url };
  });
}
