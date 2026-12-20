import { srcsetOf } from './image';

describe('srcsetOf', () => {
  it('offers the 400 and 800 copies of an uploaded image', () => {
    expect(srcsetOf('/media/products/2026/12/abc-1600.webp')).toBe(
      '/media/products/2026/12/abc-400.webp 400w, /media/products/2026/12/abc-800.webp 800w, /media/products/2026/12/abc-1600.webp 1600w',
    );
  });

  it('gives nothing for a small image or a link that is not an upload', () => {
    expect(srcsetOf('/media/products/abc-800.webp')).toBeNull();
    expect(srcsetOf('https://example.com/photo.jpg')).toBeNull();
    expect(srcsetOf(null)).toBeNull();
  });
});
