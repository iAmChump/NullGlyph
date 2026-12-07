export async function readCompressedJson(url) {
  const response = await fetch(url);
  if (!response.ok || !response.body) throw new Error('Could not read ' + url);
  return new Response(response.body.pipeThrough(new DecompressionStream('gzip'))).json();
}

const withoutPresentation = key => key.split('-').filter(part => part !== 'fe0f' && part !== 'fe0e').join('-');

export function createEmojiIndex(sequences) {
  const exact = new Map();
  const equivalents = new Map();
  for (const [key, [version, name, category]] of Object.entries(sequences)) {
    const points = key.split('-').map(code => Number.parseInt(code, 16));
    const record = {
      key, name, category, unicode: String.fromCodePoint(...points),
      common: version <= 12.1 && !points.includes(0x200d) && !points.some(code => code >= 0xe0020 && code <= 0xe007f)
    };
    exact.set(key, record);
    const plain = withoutPresentation(key);
    if (!equivalents.has(plain)) equivalents.set(plain, record);
  }
  return { lookup: key => exact.get(key) || equivalents.get(withoutPresentation(key)) || null };
}

export function indexArtworkCharacters(pack, unicodeIndex) {
  const versions = new Map();
  for (const [hex, name] of Object.entries(pack.chars || {})) {
    const record = unicodeIndex.lookup(hex);
    if (!record) continue;
    const parent = pack.aliases?.[name]?.parent || name;
    if (pack.icons[parent] && (!versions.has(parent) || hex === record.key)) versions.set(parent, record);
  }
  return versions;
}

const categoryOrder = [
  'Smileys & Emotion', 'People & Body', 'Animals & Nature', 'Food & Drink',
  'Travel & Places', 'Activities', 'Objects', 'Symbols', 'Flags', 'Other'
];
const categoryRanks = new Map(categoryOrder.map((label, index) => [label, index]));

export function compareCategories(a, b) {
  return (categoryRanks.get(a) ?? 99) - (categoryRanks.get(b) ?? 99) || a.localeCompare(b);
}
