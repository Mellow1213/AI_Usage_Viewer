import { useEffect, useRef, useState } from 'react';
import { animate, useMotionValue, useMotionValueEvent, useTransform } from 'motion/react';

const smooth = value => value * value * (3 - 2 * value);
const clamp = value => Math.max(0, Math.min(1, value));

async function capture(panel) {
  const widget = panel?.querySelector('.widget');
  const logo = panel?.querySelector('.preview-tray-restore .triangle');
  if (!widget || !logo) return null;

  const bounds = widget.getBoundingClientRect();
  const icon = logo.getBoundingClientRect();
  const width = Math.ceil(bounds.width);
  const height = Math.ceil(bounds.height);
  if (!width || !height) return null;
  const target = {
    x: Math.max(0, Math.min(width, icon.left + icon.width / 2 - bounds.left)),
    y: Math.max(height, icon.top + icon.height / 2 - bounds.top),
  };

  const wrapper = document.createElement('div');
  const styles = document.createElement('style');
  styles.textContent = [...document.styleSheets].flatMap(sheet => {
    try { return [...sheet.cssRules].map(rule => rule.cssText); }
    catch { return []; }
  }).join('\n');
  const clone = widget.cloneNode(true);
  Object.assign(clone.style, { width: width + 'px', margin: '0', transform: 'none', clipPath: 'none', opacity: '1', visibility: 'visible' });
  wrapper.append(styles, clone);
  const markup = new XMLSerializer().serializeToString(wrapper);
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${height}"><foreignObject width="100%" height="100%">${markup}</foreignObject></svg>`;
  const image = new Image();
  image.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svg);
  await image.decode();
  return { image, width, height, target };
}

function draw(canvas, snapshot, progress) {
  if (!canvas || !snapshot) return;
  const { image, width, height, target } = snapshot;
  const surfaceHeight = Math.ceil(target.y) + 1;
  if (canvas.width !== width || canvas.height !== surfaceHeight) {
    canvas.width = width;
    canvas.height = surfaceHeight;
  }
  const context = canvas.getContext('2d');
  if (!context) return;
  context.clearRect(0, 0, width, surfaceHeight);
  if (progress >= 1) return;
  context.globalAlpha = 1 - smooth(clamp((progress - .93) / .07));
  const mapRow = row => {
    const delay = .33 * (1 - row);
    const travel = smooth(clamp((progress - delay) / (1 - delay)));
    return {
      y: height * row + (target.y - height * row) * travel,
      center: width / 2 + (target.x - width / 2) * travel,
      width: 1 + (width - 1) * (1 - travel) ** (1 + 1.35 * row),
    };
  };
  const count = Math.min(height, 80);
  let last = mapRow(0);
  for (let slice = 0; slice < count; slice++) {
    const top = Math.floor(slice * height / count);
    const bottom = Math.floor((slice + 1) * height / count);
    const next = mapRow(bottom / height);
    const span = (last.width + next.width) / 2;
    const center = (last.center + next.center) / 2;
    if (next.y > last.y)
      context.drawImage(image, 0, top, width, bottom - top, center - span / 2, last.y, span, next.y - last.y + .25);
    last = next;
  }
}

export function usePreviewTrayMotion(enabled, stowed, reduced, panel) {
  const progress = useMotionValue(0);
  const canvas = useRef(null);
  const snapshot = useRef(null);
  const [warping, setWarping] = useState(false);
  const clip = useTransform(progress, value => {
    const edge = smooth(clamp((value - .84) / .16)) * 50;
    return `inset(${smooth(value) * 100}% ${edge}% 0% ${edge}%)`;
  });
  useMotionValueEvent(progress, 'change', value => draw(canvas.current, snapshot.current, value));

  useEffect(() => {
    if (!enabled) return;
    const target = stowed ? 1 : 0;
    if (progress.get() === target) { setWarping(false); return; }
    if (reduced) { progress.set(target); setWarping(false); return; }
    let cancelled = false;
    let animation;
    let timeout;
    async function run() {
      if (target === 1 && progress.get() === 0) {
        const previewImage = await Promise.race([
          capture(panel.current).catch(() => null),
          new Promise(resolve => { timeout = setTimeout(() => resolve(null), 120); }),
        ]);
        clearTimeout(timeout);
        if (cancelled) return;
        snapshot.current = previewImage;
      }
      draw(canvas.current, snapshot.current, progress.get());
      setWarping(Boolean(snapshot.current));
      animation = animate(progress, target, { duration: .68 * Math.abs(target - progress.get()), ease: 'linear' });
      await animation;
      if (cancelled) return;
      setWarping(false);
      if (target === 0) snapshot.current = null;
    }
    void run();
    return () => { cancelled = true; clearTimeout(timeout); animation?.stop(); };
  }, [enabled, stowed, reduced, panel, progress]);

  return { canvas, clip, warping };
}
