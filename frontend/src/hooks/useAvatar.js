import {useEffect, useState} from 'react';
import {api} from '../services/api.js';

// Кэш фото профилей: userId → {version, url}. Фото загружаются по защищённому адресу с токеном и показываются
// через object URL; при смене версии прежний URL освобождается. Пока экран заблокирован, используется кэш.
const cache = new Map();
const versions = new Map();
const listeners = new Set();
const notify = () => listeners.forEach(fn => fn());

export function setAvatarVersion(userId, version) {
  if (!userId) return;
  versions.set(userId, version || null);
  const cached = cache.get(userId);
  if (cached && cached.version !== version) { URL.revokeObjectURL(cached.url); cache.delete(userId); }
  notify();
}

export function useAvatarSrc(userId) {
  const [, force] = useState(0);
  useEffect(() => { const fn = () => force(x => x + 1); listeners.add(fn); return () => listeners.delete(fn); }, []);
  const version = versions.get(userId);
  const cached = cache.get(userId);
  useEffect(() => {
    if (!userId || !version || cache.get(userId)?.version === version) return;
    const controller = new AbortController();
    api('/users/' + userId + '/avatar?v=' + encodeURIComponent(version), {raw: true, signal: controller.signal, background: true})
      .then(blob => { const old = cache.get(userId); if (old) URL.revokeObjectURL(old.url); cache.set(userId, {version, url: URL.createObjectURL(blob)}); notify(); })
      .catch(() => {});
    return () => controller.abort();
  }, [userId, version]);
  return version && cached?.version === version ? cached.url : (version === undefined ? cached?.url ?? null : null);
}

// Квадратное фото 256×256 в WebP: центр кадра, метаданные исходного файла (EXIF, GPS) не переносятся.
export async function prepareAvatar(file) {
  if (!file || !/^image\/(png|jpeg|webp)$/.test(file.type)) throw new Error('type');
  if (file.size > 10 * 1024 * 1024) throw new Error('size');
  const bitmap = await createImageBitmap(file);
  try {
    const side = Math.min(bitmap.width, bitmap.height);
    if (side < 32) throw new Error('small');
    const canvas = document.createElement('canvas');
    canvas.width = canvas.height = 256;
    const context = canvas.getContext('2d');
    context.imageSmoothingQuality = 'high';
    context.drawImage(bitmap, (bitmap.width - side) / 2, (bitmap.height - side) / 2, side, side, 0, 0, 256, 256);
    const blob = await new Promise(resolve => canvas.toBlob(resolve, 'image/webp', 0.86));
    if (!blob || blob.type !== 'image/webp') throw new Error('encode');
    return blob;
  } finally { bitmap.close?.(); }
}
