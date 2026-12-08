export const presetSizes = ['native', 16, 24, 32, 48, 64, 128, 256, 512, 1024];
export const maximumEdge = 2048;
export const maximumIcoEdge = 256;

export const formatsByKind = {
  svg: ['svg', 'png', 'ico'],
  png: ['png', 'ico'],
  text: ['txt'],
  gif: ['gif']
};

export function supportsExportSize(format, size, width, height) {
  if (size === 'any') return true;
  if (format === 'txt') return false;
  if (format === 'gif') return size === 'native';
  const dimensions = exportDimensions(width, height, size);
  return dimensions !== null && (format !== 'ico' || Math.max(dimensions.width, dimensions.height) <= maximumIcoEdge);
}

export function exportDimensions(width, height, size) {
  if (!Number.isFinite(width) || !Number.isFinite(height) || width <= 0 || height <= 0) return null;
  if (size === 'native') return { width, height };
  const pixels = typeof size === 'string' && !/^\d+$/.test(size) ? NaN : Number(size);
  if (!Number.isInteger(pixels) || pixels < 1 || pixels > maximumEdge) return null;
  const ratio = pixels / Math.max(width, height);
  return { width: Math.max(1, Math.round(width * ratio)), height: Math.max(1, Math.round(height * ratio)) };
}
