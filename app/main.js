import { compareCategories, createEmojiIndex, indexArtworkCharacters, readCompressedJson } from './emoji.js';
import { contextTypes, inContext, platformNames, resultKind, useLabel } from './contexts.js';
import { exportDimensions, maximumEdge, presetSizes } from './export-size.js';

const $ = id => document.getElementById(id);
const bridge = window.chrome?.webview;
const send = (action, payload = {}) => bridge?.postMessage({ action, ...payload });

const themeNames = new Set(['violet', 'cyan', 'green', 'crimson']);

function applyTheme(theme, remember = false) {
  if (!themeNames.has(theme)) theme = 'violet';
  document.documentElement.dataset.theme = theme;
  for (const button of $('themes').querySelectorAll('[data-theme-choice]')) {
    button.setAttribute('aria-pressed', button.dataset.themeChoice === theme);
  }
  if (remember) {
    try { localStorage.setItem('nullglyph.theme', theme); }
    catch { announce('Theme applied for this session'); }
  }
}

function toggleThemes(open) {
  $('themes').hidden = !open;
  $('theme').setAttribute('aria-expanded', open);
  if (open) $('themes').querySelector('[aria-pressed="true"]')?.focus();
}

try { applyTheme(localStorage.getItem('nullglyph.theme')); }
catch { applyTheme('violet'); }

const sources = [
  { id: 'lucide', name: 'Lucide', mode: 'icons', site: 'https://lucide.dev/icons/', credit: 'Lucide Contributors and Feather contributors' },
  { id: 'tabler', name: 'Tabler', mode: 'icons', site: 'https://tabler.io/icons', credit: 'Paweł Kuna and Tabler Icons contributors' },
  { id: 'ph', name: 'Phosphor', mode: 'icons', site: 'https://phosphoricons.com/', credit: 'Phosphor Icons contributors' },
  { id: 'simple-icons', name: 'Simple Icons', mode: 'logos', site: 'https://simpleicons.org/', credit: 'Simple Icons contributors' },
  { id: 'fluent-emoji-flat', name: 'Microsoft Fluent Emoji', mode: 'stickers', site: 'https://github.com/microsoft/fluentui-emoji', credit: 'Microsoft Corporation' },
  { id: 'twemoji', name: 'Twemoji', mode: 'emoji', site: 'https://github.com/jdecked/twemoji', credit: 'Twitter, Inc. and Twemoji contributors' },
  { id: 'openmoji', name: 'OpenMoji', mode: 'emoji', site: 'https://openmoji.org/', credit: 'OpenMoji contributors' }
];

const animatedNoto = {
  id: 'noto-animated', name: 'Animated Noto Emoji', mode: 'stickers',
  site: 'https://googlefonts.github.io/noto-emoji-animation/', credit: 'Google',
  license: 'CC BY 4.0', licenseUrl: 'https://creativecommons.org/licenses/by/4.0/'
};

const communityBlob = {
  id: 'blob-community', name: 'Blob Emoji', mode: 'stickers',
  site: 'https://blobs.gg/', credit: 'Blob Emoji contributors',
  license: 'Apache 2.0', licenseUrl: 'https://www.apache.org/licenses/LICENSE-2.0'
};

const examples = {
  'fluent-emoji-flat': ['grinning-face', 'red-heart', 'thumbs-up', 'rocket', 'face-with-tears-of-joy', 'fire', 'party-popper', 'sparkles'],
  lucide: ['search', 'terminal', 'shield', 'zap', 'cloud', 'code', 'github', 'wifi', 'network', 'command', 'folder', 'settings', 'refresh-cw', 'plug', 'globe', 'database', 'cpu', 'server', 'lock', 'key-round', 'heart', 'arrow-right', 'copy', 'circle-play'],
  tabler: ['code', 'terminal-2', 'fingerprint', 'shield-lock', 'bolt', 'brand-windows', 'route', 'device-gamepad-2', 'api', 'braces', 'cloud-code', 'flame'],
  ph: ['terminal', 'code', 'lightning', 'globe', 'floppy-disk', 'game-controller', 'sparkle', 'plugs', 'gear', 'alien', 'lightning-duotone', 'heart-fill'],
  'simple-icons': ['github', 'react', 'typescript', 'python', 'rust', 'docker', 'figma', 'dotnet', 'playstation', 'linux', 'vuedotjs', 'nodejs'],
  twemoji: ['grinning-face', 'red-heart', 'thumbs-up', 'rocket', 'face-with-tears-of-joy', 'fire', 'party-popper', 'sparkles', 'smiling-face-with-heart-eyes'],
  openmoji: ['grinning-face', 'red-heart', 'thumbs-up', 'rocket', 'joystick', 'fire', 'sparkles', 'skull', 'alien', 'ghost', 'robot', 'laptop', 'game-die', 'lightning', 'globe-with-meridians']
};

const intent = new Map([
  ['reconnect', ['refresh', 'plug', 'wifi', 'link', 'network']],
  ['disconnect', ['unplug', 'plug-off', 'unlink', 'wifi-off']],
  ['protect', ['shield', 'lock', 'key', 'secure']],
  ['security', ['shield', 'lock', 'fingerprint', 'key']],
  ['console', ['terminal', 'controller', 'gamepad', 'playstation']],
  ['developer', ['code', 'terminal', 'braces', 'git']],
  ['coding', ['code', 'terminal', 'braces', 'git']],
  ['favorite', ['heart', 'bookmark', 'star']],
  ['settings', ['gear', 'cog', 'sliders', 'adjustments']],
  ['network', ['wifi', 'globe', 'router', 'connection']],
  ['send', ['paper-plane', 'arrow-up', 'upload']],
  ['remove', ['trash', 'delete', 'x', 'minus']],
  ['unknown', ['question', 'help', 'circle-help']],
  ['warning', ['triangle-alert', 'alert', 'exclamation']],
  ['anonymous', ['mask', 'ghost', 'user-secret', 'incognito']],
  ['happy', ['smile', 'grin', 'laugh']],
  ['celebrate', ['confetti', 'sparkles', 'party-popper', 'tada']]
]);
const stopWords = new Set('a an the of for to in on and with find show me give want need some icon icons glyph symbol emoji emojis logo logos that looks represents style simple rounded outline solid'.split(' '));
const inflections = new Map([
  ['reconnecting', 'reconnect'], ['disconnecting', 'disconnect'], ['connecting', 'connect'],
  ['protecting', 'protect'], ['connected', 'connect'], ['disconnected', 'disconnect']
]);
const queryWords = value => clean(value
  .replace(/\bc\+\+/gi, 'cplusplus')
  .replace(/\bc#/gi, 'csharp')
  .replace(/\bf#/gi, 'fsharp')
  .replace(/(^|[^\w])\.net\b/gi, '$1dotnet')
).replaceAll('-', ' ').split(' ').filter(word => word && !stopWords.has(word))
  .slice(0, 12).map(word => inflections.get(word) || word);
const clean = value => value.toLowerCase().replace(/[^a-z0-9-]+/g, ' ').trim();
const number = new Intl.NumberFormat();
const byKey = new Map();
let library = [];
let filtered = [];
let rendered = 0;
let context = 'all';
let type = 'any';
let installedPacks = 7;
let sourceFilter = 'all';
let commonOnly = true;
let savedOnly = false;
let suggestedType = 'stickers';
const viewNames = { all: 'All', alphabet: 'A–Z', categories: 'Categories' };
const browse = new Map();
const searchLabels = {
  all: 'Search general-use assets...',
  development: 'Search SVG icons and logos...',
  discord: 'Search Discord assets...',
  messenger: 'Search Messenger emoji...',
  whatsapp: 'Search WhatsApp emoji...'
};
let current = null;
let indexReady = false;
let failedSources = [];
let noticeTimer;
let toastTimer;
let dismissedUpdate = '';
let exportSession = null;
let exportFolder = '';
let exportSerial = 0;
try { exportFolder = localStorage.getItem('nullglyph.exportFolder') || ''; } catch {}
let autoPaste = false;
try { autoPaste = localStorage.getItem('nullglyph.autoPaste') === 'true'; } catch {}
let svgSerial = 0;
const licenseCache = new Map();
let favorites = new Set();

try {
  const stored = JSON.parse(localStorage.getItem('nullglyph.saved') || '[]');
  if (Array.isArray(stored)) favorites = new Set(stored.filter(value => typeof value === 'string'));
} catch {
  localStorage.removeItem('nullglyph.saved');
}

function announce(message) {
  $('notice').textContent = message;
  clearTimeout(noticeTimer);
  noticeTimer = setTimeout(() => { $('notice').textContent = 'Offline library'; }, 4200);
}

function showCopyToast(format, armed) {
  clearTimeout(toastTimer);
  $('copy-toast-title').textContent = 'Copied. Paste it where you’d like.';
  $('copy-toast-detail').textContent = armed
    ? format + ' · Click the destination window, then its text field.'
    : format;
  $('copy-toast').hidden = false;
  toastTimer = setTimeout(() => { $('copy-toast').hidden = true; }, armed ? 4500 : 2400);
}

function updateAutoPasteToggle() {
  $('auto-paste').setAttribute('aria-pressed', autoPaste);
  $('auto-paste').textContent = autoPaste ? 'Auto-paste on' : 'Auto-paste off';
  send('setAutoPaste', { enabled: autoPaste });
}

function renderBrandTabs() {
  for (const tab of $('contexts').querySelectorAll('[data-brand]')) {
    const icon = byKey.get('simple-icons:' + tab.dataset.context);
    if (!icon) continue;
    tab.innerHTML = svg(icon);
    tab.firstElementChild.setAttribute('aria-hidden', 'true');
    tab.dataset.iconReady = '';
  }
}

function svg(item, fill = '', dimensions = item) {
  const { width, height, flipped, rotated, body } = item;
  let content = body;
  if (body.includes('id="')) {
    const prefix = 'ng-' + (++svgSerial) + '-';
    content = content.replace(/(\bid="|href="#|url\(#)([\w:.-]+)/g, '$1' + prefix + '$2');
  }
  if (flipped || rotated) {
    const transforms = [
      item.hFlip && 'scale(-1 1)',
      item.vFlip && 'scale(1 -1)',
      rotated && 'rotate(' + rotated * 90 + ')'
    ].filter(Boolean).join(' ');
    content = '<g transform="translate(' + (width / 2) + ' ' + (height / 2) + ') ' + transforms +
              ' translate(' + (-width / 2) + ' ' + (-height / 2) + ')">' + content + '</g>';
  }
  const color = fill ? ' color="' + fill + '"' : '';
  return '<svg xmlns="http://www.w3.org/2000/svg" width="' + dimensions.width + '" height="' + dimensions.height +
    '" viewBox="0 0 ' + width + ' ' + height + '"' + color + '>' + content + '</svg>';
}

async function readPack(source, unicodeIndex) {
  const pack = await readCompressedJson('packs/' + source.id + '.json.gz');
  Object.assign(source, { license: source.id === 'simple-icons' ? 'Brand terms vary' : pack.info.license.title, licenseUrl: source.id === 'simple-icons' ? 'https://github.com/simple-icons/simple-icons/blob/develop/DISCLAIMER.md' : pack.info.license.url });
  const related = new Map();
  for (const [alias, data] of Object.entries(pack.aliases || {})) {
    if (!related.has(data.parent)) related.set(data.parent, []);
    related.get(data.parent).push(alias);
  }
  const characters = indexArtworkCharacters(pack, unicodeIndex);
  const category = new Map();
  for (const [name, names] of Object.entries(pack.categories || {})) {
    for (const item of names) category.set(item, name);
  }

  const featured = new Map((examples[source.id] || []).map((name, position) => [name, position]));
  return Object.entries(pack.icons).map(([name, icon]) => {
    const label = name.replaceAll('-', ' ');
    const aliases = related.get(name) || [];
    const standard = characters.get(name);
    const unicode = standard?.unicode || '';
    const key = source.id + ':' + name;
    return {
      key, name, label, source, unicode, standard, category: category.get(name) || standard?.category || 'Other', body: icon.body,
      width: icon.width || pack.width || 24, height: icon.height || pack.height || 24,
      flipped: icon.hFlip || icon.vFlip, hFlip: icon.hFlip, vFlip: icon.vFlip,
      rotated: icon.rotate || 0,
      featured: featured.has(name) ? featured.get(name) : 1000,
      searchable: clean([name, ...aliases, standard?.name || '', category.get(name) || '', source.name].join(' ')).replaceAll('-', ' ')
    };
  });
}

async function readAnimations() {
  const response = await fetch('packs/noto-animated.json');
  if (!response.ok) throw new Error('Could not read the Animated Noto catalog');
  const catalog = await response.json();
  return catalog.filter(([id]) => /^[0-9a-f]+(?:_[0-9a-f]+)*$/.test(id)).map(([id, label, category], index) => ({
    key: 'noto-animated:' + id, name: id, label, category, source: animatedNoto, gif: id,
    featured: index, searchable: clean(label + ' ' + category + ' animated gif noto')
  }));
}

async function readBlobStickers() {
  const response = await fetch('packs/blob-community.json');
  if (!response.ok) throw new Error('Could not read the Blob Emoji catalog');
  const catalog = await response.json();
  return catalog.filter(([key, , , format]) => /^[a-z0-9_-]+$/.test(key) && ['gif', 'webp'].includes(format))
    .map(([key, label, category, format]) => ({
      key: 'blob-community:' + format + ':' + key, name: key, label, category, source: communityBlob,
      gif: format === 'gif' ? 'blob-' + key : '',
      raster: format === 'webp' ? 'blob-stickers/' + key + '.webp' : '',
      featured: 1000, width: 128, height: 128,
      searchable: clean(key + ' ' + label + ' ' + category + ' reactions community blob ' + format)
    }));
}

function renderArtwork(container, item) {
  if (!item.gif && !item.raster) {
    container.innerHTML = svg(item);
    return;
  }
  const image = document.createElement('img');
  image.src = item.raster || 'animated/' + item.gif + '.gif';
  image.alt = '';
  image.loading = container.id === 'selected-art' ? 'eager' : 'lazy';
  container.replaceChildren(image);
}

function score(item, query, words) {
  if (!query) return 0;
  if (item.unicode && item.unicode.replace(/[\uFE0E\uFE0F]/g, '') === query.replace(/[\uFE0E\uFE0F]/g, '')) return 1000;
  if (!words.length) return -1;
  const phrase = words.join(' ');
  const test = item.searchable;
  let points = item.label === phrase ? 90 : item.label.startsWith(phrase) ? 50 : test.includes(phrase) ? 29 : 0;
  let matches = 0;
  for (const word of words) {
    const direct = test.indexOf(word);
    if (direct >= 0) {
      matches++;
      points += direct === 0 || test[direct - 1] === ' ' ? 18 : 8;
    } else if ((intent.get(word) || []).some(related => test.includes(related.replaceAll('-', ' ')))) {
      matches++;
      points += words.length > 1 && word === words[0] ? 23 : 6;
    }
  }
  return matches === 0 ? -1 : points + (matches === words.length ? 22 : 0);
}

function currentBrowse() {
  if (context === 'development' || (context === 'all' && type !== 'text')) return null;
  const key = context + ':' + type;
  if (!browse.has(key)) browse.set(key, { view: 'all', category: '' });
  return browse.get(key);
}

function hasSourceFilter() {
  return context === 'development' || (context === 'all' && (type === 'icons' || type === 'logos'));
}

function filterResults() {
  updateBrowseControls();
  if (!indexReady) return;
  const query = $('query').value.trim();
  const words = queryWords(query);
  const ranked = [];
  for (const item of library) {
    if (savedOnly && !favorites.has(item.key)) continue;
    if (!inContext(item, context, type, commonOnly)) continue;
    if (hasSourceFilter() && sourceFilter !== 'all' && sourceFilter !== item.source.id) continue;
    const points = score(item, query, words);
    if (points >= 0) ranked.push({ item, points });
  }
  const state = currentBrowse();
  if (state?.view === 'alphabet') ranked.sort((a, b) => a.item.label.localeCompare(b.item.label));
  else if (state?.view === 'categories') {
    const categories = [...new Set(ranked.map(result => result.item.category))].sort(compareCategories);
    displayCategories(categories);
    ranked.sort((a, b) => compareCategories(a.item.category, b.item.category) || a.item.label.localeCompare(b.item.label));
  } else if (query) ranked.sort((a, b) => b.points - a.points || a.item.featured - b.item.featured || a.item.name.length - b.item.name.length);
  filtered = ranked.filter(result => state?.view !== 'categories' || !state.category || result.item.category === state.category)
    .map(result => result.item);
  if (current && !filtered.includes(current)) select(null);
  $('tiles').replaceChildren();
  $('viewport').scrollTop = 0;
  rendered = 0;
  const unit = type === 'text' ? ' emoji' : type === 'gifs' ? (filtered.length === 1 ? ' GIF' : ' GIFs') :
    (type === 'stickers' || type === 'blob') ? (filtered.length === 1 ? ' sticker' : ' stickers') :
    (filtered.length === 1 ? ' result' : ' results');
  $('count').textContent = number.format(filtered.length) + unit;
  $('empty').hidden = filtered.length !== 0;
  $('empty').textContent = failedSources.length === sources.length ? 'The local icon packs could not be read.' :
    savedOnly && !query ? 'No saved items in this view. Use the star to save one.' : 'No matches in this view.';
  suggestDiscord(query, words);
  appendTiles();
}

function suggestDiscord(query, words) {
  const button = $('discord-suggestion');
  button.hidden = true;
  if (context !== 'all' || !query || savedOnly || !words.length) return;
  const requestedGif = words.some(word => ['gif', 'gifs', 'animated', 'animation'].includes(word));
  const requestedSticker = words.some(word => ['sticker', 'stickers', 'blob', 'blobmoji'].includes(word));
  let candidate;
  if (!filtered.length && !requestedGif && !requestedSticker) {
    candidate = library.find(item => item.source.mode === 'stickers' && score(item, query, words) >= 40);
  }
  if (!candidate && !requestedGif && !requestedSticker) return;
  suggestedType = requestedGif || candidate?.gif ? 'gifs' : words.includes('blob') ? 'blob' : 'stickers';
  button.textContent = 'Search Discord ' + (suggestedType === 'gifs' ? 'GIFs' : 'sticker images') + ' ↗';
  button.hidden = false;
}

function updateBrowseControls() {
  const state = currentBrowse();
  $('filter').hidden = !hasSourceFilter();
  $('view-toggle').hidden = !state;
  $('category-toggle').hidden = state?.view !== 'categories';
  if (state) {
    $('view-toggle').textContent = 'View: ' + viewNames[state.view];
    for (const option of $('view-menu').querySelectorAll('[data-view]')) {
      option.setAttribute('aria-pressed', option.dataset.view === state.view);
    }
  }
  $('emoji-range').hidden = type !== 'text';
  $('emoji-range').textContent = commonOnly ? 'Common emoji' : 'All Unicode';
  $('emoji-range').setAttribute('aria-pressed', !commonOnly);
  $('saved-only').setAttribute('aria-pressed', savedOnly);
}

function displayCategories(categories) {
  const state = currentBrowse();
  const choices = [...new Set([...categories, ...(state.category ? [state.category] : [])])].sort(compareCategories);
  $('category-toggle').textContent = state.category || 'All categories';
  $('category-menu').replaceChildren();
  for (const name of ['', ...choices]) {
    const button = document.createElement('button');
    button.type = 'button';
    button.dataset.category = name;
    button.textContent = name || 'All categories';
    button.setAttribute('aria-pressed', name === state.category);
    $('category-menu').append(button);
  }
}

function showBrowseMenu(name, open) {
  const menu = $(name + '-menu');
  menu.hidden = !open;
  $(name + '-toggle').setAttribute('aria-expanded', open);
  if (open) menu.querySelector('[aria-pressed="true"]')?.focus();
}

function appendTiles() {
  const page = filtered.slice(rendered, rendered + 108);
  if (!page.length) return;
  const fragment = document.createDocumentFragment();
  let lastCategory = filtered[rendered - 1]?.category;
  for (const item of page) {
    if (currentBrowse()?.view === 'categories' && item.category !== lastCategory) {
      const heading = document.createElement('h3');
      heading.className = 'category-heading';
      heading.textContent = item.category;
      fragment.append(heading);
      lastCategory = item.category;
    }
    const button = document.createElement('button');
    button.className = 'tile';
    button.dataset.key = item.key;
    button.dataset.saved = favorites.has(item.key);
    if (context === 'all' && type === 'any') button.dataset.kind = resultKind(item) === 'text' ? 'TEXT' : 'SVG';
    button.setAttribute('aria-pressed', item === current);
    button.setAttribute('aria-label', item.label + ', ' + item.source.name);
    renderArtwork(button, item);
    const label = document.createElement('span');
    label.textContent = item.label;
    button.append(label);
    fragment.append(button);
  }
  rendered += page.length;
  $('tiles').append(fragment);
}

function displaySources() {
  $('sources').replaceChildren();
  for (const source of [{ id: 'all', name: 'All sources', license: '' }, ...sources.filter(source => source.license && ['icons', 'logos'].includes(source.mode) && (type === 'any' || type === source.mode))]) {
    const button = document.createElement('button');
    button.type = 'button';
    button.dataset.source = source.id;
    button.textContent = source.name;
    button.setAttribute('aria-pressed', source.id === sourceFilter);
    if (source.license) {
      const label = document.createElement('small');
      label.textContent = source.license;
      button.append(label);
    }
    $('sources').append(button);
  }
}

function toggleSources(open) {
  $('sources').hidden = !open;
  $('filter').setAttribute('aria-expanded', open);
  if (open) $('sources').querySelector('[aria-pressed="true"]')?.focus();
}

function select(item) {
  current = item;
  $('inspector').hidden = !item;
  for (const tile of $('tiles').querySelectorAll('[aria-pressed="true"]')) tile.setAttribute('aria-pressed', 'false');
  if (!item) return;
  $('tiles').querySelector('[data-key="' + CSS.escape(item.key) + '"]')?.setAttribute('aria-pressed', 'true');
  renderArtwork($('selected-art'), item);
  $('glyph-name').textContent = item.label;
  const link = document.createElement('button');
  link.type = 'button';
  link.textContent = item.source.name;
  link.addEventListener('click', () => send('upstream', { url: item.source.site }));
  $('glyph-source').replaceChildren(link, ' · ' + item.source.license);
  const kind = resultKind(item);
  $('glyph-use').textContent = useLabel(kind);
  $('copy').textContent = { gif: 'Copy GIF', png: 'Copy PNG', text: 'Copy emoji', svg: 'Copy SVG' }[kind];
  $('save-svg').hidden = kind !== 'svg';
  $('save-png').hidden = !['svg', 'png'].includes(kind);
  $('copy-link').hidden = item.source.id !== 'noto-animated';
  $('copy-credit').hidden = kind !== 'gif';
  $('save-gif').hidden = kind !== 'gif';
  updateFavorite();
}

function updateFavorite() {
  const saved = favorites.has(current.key);
  $('favorite').textContent = saved ? '★' : '☆';
  $('favorite').setAttribute('aria-pressed', saved);
  $('favorite').setAttribute('aria-label', saved ? 'Remove from favorites' : 'Save to favorites');
  const tile = $('tiles').querySelector('[data-key="' + CSS.escape(current.key) + '"]');
  if (tile) tile.dataset.saved = saved;
}

function readLicense(source) {
  if (!licenseCache.has(source.id)) {
    licenseCache.set(source.id, fetch('licenses/' + source.id + '.txt').then(response => {
      if (!response.ok) throw new Error('License notice could not be read');
      return response.text();
    }).catch(error => {
      licenseCache.delete(source.id);
      throw error;
    }));
  }
  return licenseCache.get(source.id);
}

async function getCredits(item) {
  const { name, credit, site, license, licenseUrl } = item.source;
  return [
    item.label + ' — ' + name, 'Credit: ' + credit, 'Collection: ' + site, 'License: ' + license,
    'License terms: ' + licenseUrl,
    item.source === communityBlob
      ? (item.gif ? 'Changes: converted from WebP to GIF and resized.' : 'Changes: copied or exported as PNG from the original WebP.')
      : item.gif ? 'Changes: resized to fit within 160 by 160 pixels.' : 'Source index: https://github.com/iconify/icon-sets',
    item.source.id === 'simple-icons' ? 'Brand logos may be subject to trademark guidelines.' : ''
  ].filter(Boolean).join('\r\n') + '\r\n\r\n' + await readLicense(item.source);
}

function openIconExport(format) {
  const item = current;
  if (!item) return;
  const developmentAsset = resultKind(item) === 'svg';
  exportSession = { item, developmentAsset, format, selectedSize: format === 'svg' ? 'native' : '256',
    width: item.width, height: item.height, request: null };
  $('export-glyph').textContent = item.label;
  $('export-name').value = item.source.id + '-' + item.name.replace(/[^a-z0-9-]/g, '-');
  $('export-folder').value = developmentAsset ? exportFolder : '';
  $('export-custom').value = '';
  $('export-error').hidden = true;
  buildSizePresets();
  refreshExportForm();
  $('export-dialog').showModal();
  $('export-submit').focus();

  const preview = item.raster && $('selected-art').querySelector('img');
  if (preview) {
    const session = exportSession;
    preview.decode().then(() => {
      if (exportSession !== session) return;
      session.width = preview.naturalWidth;
      session.height = preview.naturalHeight;
      refreshExportForm();
    }).catch(() => {});
  }
}

function buildSizePresets() {
  $('export-sizes').replaceChildren();
  for (const size of [...presetSizes, 'custom']) {
    const button = document.createElement('button');
    button.type = 'button';
    button.dataset.size = size;
    button.textContent = size === 'native' ? 'Native' : size === 'custom' ? 'Custom' : size;
    $('export-sizes').append(button);
  }
}

function requestedExportSize() {
  return exportSession.selectedSize === 'custom' ? $('export-custom').value.trim() : exportSession.selectedSize;
}

function refreshExportForm() {
  if (!exportSession) return;
  const { format, selectedSize, width, height, developmentAsset, request } = exportSession;
  $('export-formats').querySelector('[data-export-format="svg"]').hidden = !developmentAsset;
  for (const button of $('export-formats').querySelectorAll('[data-export-format]')) {
    button.setAttribute('aria-pressed', button.dataset.exportFormat === format);
    button.disabled = Boolean(request);
  }
  for (const button of $('export-sizes').querySelectorAll('[data-size]')) {
    button.setAttribute('aria-pressed', button.dataset.size === selectedSize);
    button.disabled = Boolean(request);
  }
  const size = exportDimensions(width, height, requestedExportSize());
  $('export-dimensions').textContent = size ? size.width + ' × ' + size.height + ' px' : 'Enter 1–' + maximumEdge + ' px';
  $('export-extension').textContent = '.' + format;
  $('export-custom-field').hidden = selectedSize !== 'custom';
  for (const id of ['export-close', 'export-name', 'export-folder', 'export-custom', 'export-default']) {
    $(id).disabled = Boolean(request);
  }
  $('export-submit').disabled = Boolean(request) || !size || !$('export-name').value.trim();
  $('export-submit').textContent = request ? 'Saving…' : 'Save file';
}

function closeIconExport() {
  if (exportSession?.request) return;
  exportSession = null;
  $('export-dialog').close();
}

function exportError(message) {
  $('export-error').textContent = message;
  $('export-error').hidden = false;
}

async function saveIconExport(event) {
  event.preventDefault();
  const session = exportSession;
  if (!session || session.request || !bridge) return;
  const size = requestedExportSize();
  const dimensions = exportDimensions(session.width, session.height, size);
  if (!dimensions) return;
  const request = String(++exportSerial);
  const name = $('export-name').value.trim();
  const folder = $('export-folder').value.trim();
  session.request = request;
  $('export-error').hidden = true;
  refreshExportForm();
  try {
    const { item, format } = session;
    const credit = await getCredits(item);
    const content = format === 'svg' ? svg(item, '', dimensions) : await renderPng(item, '', size);
    send('export', { request, name, folder, format, content, credit });
  } catch (error) {
    session.request = null;
    refreshExportForm();
    exportError(error.message);
  }
}

async function renderPng(item, markup = '', size = 256) {
  const url = item.raster || URL.createObjectURL(new Blob([markup || svg(item, '#1d2638')], { type: 'image/svg+xml' }));
  try {
    const image = new Image();
    image.src = url;
    await image.decode();
    const canvas = document.createElement('canvas');
    const width = item.raster ? image.naturalWidth : item.width;
    const height = item.raster ? image.naturalHeight : item.height;
    const dimensions = exportDimensions(width, height, size);
    if (!dimensions) throw new Error('Choose a valid PNG size.');
    canvas.width = dimensions.width;
    canvas.height = dimensions.height;
    canvas.getContext('2d').drawImage(image, 0, 0, canvas.width, canvas.height);
    return canvas.toDataURL('image/png').split(',')[1];
  } finally {
    if (!item.raster) URL.revokeObjectURL(url);
  }
}

$('query').addEventListener('input', () => {
  $('clear').hidden = !$('query').value;
  $('shortcut').hidden = Boolean($('query').value);
  filterResults();
});
$('clear').addEventListener('click', () => {
  $('query').value = '';
  $('query').dispatchEvent(new Event('input'));
  $('query').focus();
});
function chooseContext(next, nextType) {
  context = next;
  const choices = contextTypes(context).filter(([key]) => context !== 'all' ||
    (key === 'text' ? installedPacks & 2 : key === 'icons' || key === 'logos' ? installedPacks & 1 : true));
  type = choices.some(([key]) => key === nextType) ? nextType : choices[0][0];
  sourceFilter = 'all';
  $('filter-label').textContent = 'All sources';
  $('query').placeholder = searchLabels[context];
  toggleSources(false);
  showBrowseMenu('view', false);
  showBrowseMenu('category', false);
  for (const button of $('contexts').querySelectorAll('[data-context]')) {
    button.setAttribute('aria-pressed', button.dataset.context === context);
  }
  $('types').replaceChildren();
  for (const [key, label] of choices) {
    const button = document.createElement('button');
    button.type = 'button';
    button.dataset.type = key;
    button.textContent = label;
    button.setAttribute('aria-pressed', key === type);
    $('types').append(button);
  }
  displaySources();
  filterResults();
}

$('contexts').addEventListener('click', event => {
  const choice = event.target.closest('[data-context]');
  if (choice && choice.dataset.context !== context) chooseContext(choice.dataset.context);
});
$('types').addEventListener('click', event => {
  const choice = event.target.closest('[data-type]');
  if (!choice || choice.dataset.type === type) return;
  const nextType = choice.dataset.type;
  chooseContext(context, nextType);
  $('types').querySelector('[aria-pressed="true"]')?.focus();
});
$('saved-only').addEventListener('click', () => {
  savedOnly = !savedOnly;
  filterResults();
});
$('discord-suggestion').addEventListener('click', () => {
  chooseContext('discord', suggestedType);
  $('query').focus();
});
for (const name of ['view', 'category']) {
  $(name + '-toggle').addEventListener('click', () => {
    showBrowseMenu(name === 'view' ? 'category' : 'view', false);
    showBrowseMenu(name, $(name + '-menu').hidden);
  });
}
$('view-menu').addEventListener('click', event => {
  const option = event.target.closest('[data-view]');
  if (!option) return;
  const state = currentBrowse();
  if (!state) return;
  state.view = option.dataset.view;
  state.category = '';
  showBrowseMenu('view', false);
  filterResults();
  $('view-toggle').focus();
});
$('category-menu').addEventListener('click', event => {
  const option = event.target.closest('[data-category]');
  if (!option) return;
  const state = currentBrowse();
  if (!state) return;
  state.category = option.dataset.category;
  showBrowseMenu('category', false);
  filterResults();
  $('category-toggle').focus();
});
$('emoji-range').addEventListener('click', () => {
  commonOnly = !commonOnly;
  filterResults();
});
$('filter').addEventListener('click', () => {
  toggleThemes(false);
  toggleSources($('sources').hidden);
});
$('theme').addEventListener('click', () => {
  toggleSources(false);
  toggleThemes($('themes').hidden);
});
$('themes').addEventListener('click', event => {
  const choice = event.target.closest('[data-theme-choice]');
  if (!choice) return;
  applyTheme(choice.dataset.themeChoice, true);
  toggleThemes(false);
  $('theme').focus();
});
$('sources').addEventListener('click', event => {
  const choice = event.target.closest('[data-source]');
  if (!choice) return;
  sourceFilter = choice.dataset.source;
  const source = sources.find(source => source.id === sourceFilter);
  $('filter-label').textContent = source?.name || 'All sources';
  displaySources();
  toggleSources(false);
  $('filter').focus();
  filterResults();
});
document.addEventListener('pointerdown', event => {
  if (!event.target.closest('#sources, #filter')) toggleSources(false);
  if (!event.target.closest('#themes, #theme')) toggleThemes(false);
  for (const name of ['view', 'category']) {
    if (!event.target.closest('#' + name + '-menu, #' + name + '-toggle')) showBrowseMenu(name, false);
  }
});
$('tiles').addEventListener('click', event => {
  const tile = event.target.closest('.tile');
  if (tile) select(byKey.get(tile.dataset.key));
});
$('tiles').addEventListener('contextmenu', event => {
  const tile = event.target.closest('.tile');
  if (!tile) return;
  event.preventDefault();
  const item = byKey.get(tile.dataset.key);
  if (item) {
    select(item);
    void copyAsset(item, true);
  }
});
$('viewport').addEventListener('scroll', () => {
  const view = $('viewport');
  if (view.scrollHeight - view.scrollTop - view.clientHeight < 300) appendTiles();
}, { passive: true });
$('dismiss').addEventListener('click', () => select(null));
$('favorite').addEventListener('click', () => {
  if (!current) return;
  if (favorites.has(current.key)) favorites.delete(current.key);
  else favorites.add(current.key);
  localStorage.setItem('nullglyph.saved', JSON.stringify([...favorites]));
  updateFavorite();
  if (savedOnly) filterResults();
});
$('copy').addEventListener('click', () => copyAsset(current));

async function copyAsset(item, quick = false) {
  if (!item || !inContext(item, context, type, commonOnly)) return;
  const kind = resultKind(item);
  if (kind === 'gif') {
    send('copyGif', { id: item.gif, quick });
    return;
  }
  if (kind === 'png') {
    await copyImage(item, quick);
    return;
  }
  const platform = platformNames[context];
  let text = kind === 'text' ? item.unicode : '';
  let credit;
  if (kind === 'svg') {
    try {
      credit = await getCredits(item);
      text = svg(item);
    } catch (error) {
      announce(error.message);
      return;
    }
  }
  if (bridge) send('copy', { text, credit, emoji: kind === 'text', platform, quick });
  else {
    try {
      if (kind === 'svg') {
        const comment = credit.replaceAll(/[\u0000-\u0008\u000B\u000C\u000E-\u001F\uD800-\uDFFF\uFFFE\uFFFF]/gu, '\uFFFD')
          .replaceAll('--', '—');
        text = '<!--\n' + comment + '\n-->\n' + text;
      }
      await navigator.clipboard.writeText(text);
      announce('Copied to clipboard');
      if (quick) showCopyToast(kind === 'text' ? 'Unicode emoji' : 'SVG', false);
    } catch {
      announce('Clipboard access is unavailable in this preview');
    }
  }
}

async function copyImage(item, quick) {
  if (!item) return;
  try {
    const content = await renderPng(item);
    if (bridge) send('copyImage', { content, platform: 'Discord', quick });
    else announce('Image copy is available in the Windows app');
  } catch {
    announce('This glyph could not be copied as PNG');
  }
}
$('copy-link').addEventListener('click', () => {
  if (current?.source !== animatedNoto) return;
  send('copyText', { text: 'https://fonts.gstatic.com/s/e/notoemoji/latest/' + current.gif + '/512.gif', kind: 'link' });
});
$('copy-credit').addEventListener('click', () => {
  if (!current?.gif) return;
  const item = current;
  const { name, credit, license, licenseUrl, site } = item.source;
  const changes = item.source === communityBlob ? 'converted from WebP and resized' : 'resized';
  send('copyText', {
    text: item.label + ' — ' + name + ' by ' + credit + ', ' + changes + '. ' + license + ' ' + licenseUrl + ' • ' + site,
    kind: 'credit'
  });
});
$('save-gif').addEventListener('click', async () => {
  const item = current;
  if (!item?.gif) return;
  try {
    const credit = await getCredits(item);
    send('exportGif', { id: item.gif, name: item.source.id + '-' + item.label.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/-$/, ''), credit });
  } catch (error) {
    announce(error.message);
  }
});
$('save-svg').addEventListener('click', () => openIconExport('svg'));
$('save-png').addEventListener('click', () => openIconExport('png'));
$('export-form').addEventListener('submit', saveIconExport);
$('export-close').addEventListener('click', closeIconExport);
$('export-dialog').addEventListener('cancel', event => {
  event.preventDefault();
  closeIconExport();
});
$('export-formats').addEventListener('click', event => {
  const button = event.target.closest('[data-export-format]');
  if (!button || !exportSession) return;
  exportSession.format = button.dataset.exportFormat;
  refreshExportForm();
});
$('export-sizes').addEventListener('click', event => {
  const button = event.target.closest('[data-size]');
  if (!button || !exportSession) return;
  exportSession.selectedSize = button.dataset.size;
  refreshExportForm();
  if (exportSession.selectedSize === 'custom') $('export-custom').focus();
});
for (const id of ['export-name', 'export-custom']) $(id).addEventListener('input', refreshExportForm);
$('export-default').addEventListener('click', () => { $('export-folder').value = ''; });
$('auto-paste').addEventListener('click', () => {
  autoPaste = !autoPaste;
  try { localStorage.setItem('nullglyph.autoPaste', String(autoPaste)); } catch {}
  updateAutoPasteToggle();
  announce(autoPaste ? 'Right-click text or SVG to arm one paste.' : 'Auto-paste off.');
});
$('exports').addEventListener('click', () => send('openExports', { folder: exportFolder }));
$('minimize').addEventListener('click', () => send('minimize'));
$('close').addEventListener('click', () => send('close'));
$('dragbar').addEventListener('pointerdown', event => { if (event.button === 0) send('dragWindow'); });
$('resize').addEventListener('pointerdown', event => { if (event.button === 0) send('resize'); });
document.addEventListener('keydown', event => {
  if ($('export-dialog').open) return;
  if (event.ctrlKey && event.key.toLowerCase() === 'k') {
    event.preventDefault();
    $('query').focus();
    $('query').select();
  }
  if (event.key === 'Escape') {
    send('cancelAutoPaste');
    $('copy-toast').hidden = true;
    const menu = ['category', 'view'].find(name => !$(name + '-menu').hidden);
    if (menu) {
      showBrowseMenu(menu, false);
      $(menu + '-toggle').focus();
    } else if (!$('themes').hidden) {
      toggleThemes(false);
      $('theme').focus();
    } else if (!$('sources').hidden) {
      toggleSources(false);
      $('filter').focus();
    } else if (current) select(null);
  }
});
$('update-install').addEventListener('click', () => send('installUpdate'));
$('update-later').addEventListener('click', () => {
  const banner = $('update-banner');
  dismissedUpdate = banner.dataset.version || '';
  banner.hidden = true;
});
bridge?.addEventListener('message', event => {
  if (event.data?.type === 'update') {
    const { version, status, busy, focus } = event.data;
    const banner = $('update-banner');
    if (focus) dismissedUpdate = '';
    banner.dataset.version = version;
    banner.hidden = version === dismissedUpdate;
    $('update-title').textContent = 'NullGlyph ' + version + ' is available';
    $('update-status').textContent = status || 'Install the latest version when you’re ready.';
    $('update-install').disabled = busy;
    $('update-later').disabled = busy;
    if (focus && !busy) $('update-install').focus();
  }
  if (event.data?.type === 'iconExport' && event.data.request === exportSession?.request) {
    exportSession.request = null;
    if (event.data.ok) {
      if (exportSession.developmentAsset) {
        exportFolder = event.data.folder || '';
        try { localStorage.setItem('nullglyph.exportFolder', exportFolder); } catch {}
      }
      closeIconExport();
    } else {
      refreshExportForm();
      exportError(event.data.message);
    }
  }
  if (typeof event.data?.message === 'string') announce(event.data.message);
  if (event.data?.quick && typeof event.data.format === 'string') {
    showCopyToast(event.data.format, Boolean(event.data.armed));
  }
});

async function start() {
  if (bridge) {
    try {
      const options = await (await fetch('install-options.json')).json();
      installedPacks = options.packs;
      $('export-folder').placeholder = options.exports;
    } catch {}
  }
  const hasIcons = Boolean(installedPacks & 1);
  const hasSharedEmoji = Boolean(installedPacks & 2);
  const hasDiscord = Boolean(installedPacks & 4);
  const available = { all: hasIcons || hasSharedEmoji, development: hasIcons, discord: hasDiscord,
    messenger: hasSharedEmoji, whatsapp: hasSharedEmoji };
  for (const tab of $('contexts').querySelectorAll('[data-context]')) {
    tab.hidden = !available[tab.dataset.context];
  }
  if (!available[context]) context = 'discord';
  const activeSources = sources.filter(source => source.id === 'openmoji' ? hasSharedEmoji :
    source.id === 'twemoji' || source.id === 'fluent-emoji-flat' ? hasDiscord : hasIcons);
  chooseContext(context, type);
  updateAutoPasteToggle();
  send('ready');
  let unicodeIndex;
  try {
    unicodeIndex = createEmojiIndex(hasSharedEmoji || hasDiscord ? await readCompressedJson('packs/unicode-emoji.json.gz') : {});
  } catch {
    unicodeIndex = createEmojiIndex({});
    announce('Unicode emoji data could not be read');
  }
  const [results, animations, blobs] = await Promise.all([
    Promise.allSettled(activeSources.map(source => readPack(source, unicodeIndex))),
    hasDiscord ? readAnimations().catch(() => {
      announce('Animated Noto GIFs could not be read');
      return [];
    }) : [],
    hasDiscord ? readBlobStickers().catch(() => {
      announce('Blob Emoji could not be read');
      return [];
    }) : []
  ]);
  failedSources = activeSources.filter((_, index) => results[index].status === 'rejected');
  library = [...results.flatMap(result => result.status === 'fulfilled' ? result.value : []), ...animations, ...blobs];
  library.sort((a, b) => a.featured - b.featured || a.name.localeCompare(b.name));
  for (const item of library) byKey.set(item.key, item);
  renderBrandTabs();
  indexReady = true;
  chooseContext(context, type);
  if (failedSources.length) announce('Unavailable: ' + failedSources.map(source => source.name).join(', '));
}

start();
