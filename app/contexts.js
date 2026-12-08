export const platformNames = { discord: 'Discord', messenger: 'Messenger', whatsapp: 'WhatsApp' };

const generalTypes = [
  ['any', 'All general assets'], ['icons', 'UI icons'], ['logos', 'Logos'], ['text', 'Text emoji'], ['gifs', 'GIFs']
];

const developmentTypes = generalTypes.slice(0, 3).map(([key, label]) =>
  [key, key === 'any' ? 'All SVGs' : label]);

const discordTypes = [
  ['text', 'Text emoji'], ['stickers', 'Sticker images'], ['gifs', 'GIFs'], ['blob', 'Blob Emoji']
];

export function contextTypes(context) {
  if (context === 'all') return generalTypes;
  if (context === 'development') return developmentTypes;
  if (context === 'discord') return discordTypes;
  return [['text', 'Text emoji']];
}

export function resultKind(item) {
  if (item.source.mode === 'icons' || item.source.mode === 'logos') return 'svg';
  if (item.source.mode === 'stickers') return item.gif ? 'gif' : 'png';
  return item.standard ? 'text' : '';
}

export function inContext(item, context, type, commonOnly) {
  const kind = resultKind(item);
  if (context === 'all' || context === 'development') {
    if (kind === 'svg') return type === 'any' || type === item.source.mode;
    if (context === 'all' && kind === 'gif') return type === 'any' || type === 'gifs';
    return context === 'all' && kind === 'text' && item.source.id === 'openmoji' &&
      (type === 'any' || type === 'text') && (!commonOnly || item.standard.common);
  }
  if (context !== 'discord' && context !== 'messenger' && context !== 'whatsapp') return false;
  if (type === 'text') {
    const pack = context === 'discord' ? 'twemoji' : 'openmoji';
    return kind === 'text' && item.source.id === pack && (!commonOnly || item.standard.common);
  }
  if (context !== 'discord') return false;
  return (type === 'stickers' && kind === 'png') || (type === 'gifs' && kind === 'gif') ||
    (type === 'blob' && item.source.id === 'blob-community' && (kind === 'png' || kind === 'gif'));
}

export function useLabel(kind) {
  if (kind === 'svg') return 'SVG · Design and code';
  if (kind === 'text') return 'Unicode · Pastes as text';
  if (kind === 'gif') return 'GIF · Animated image';
  return 'PNG · Discord image attachment';
}
