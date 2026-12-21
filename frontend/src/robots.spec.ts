import { robotsTxt } from './robots';

describe('robotsTxt', () => {
  it('closes the personal pages and gives the full sitemap address', () => {
    const text = robotsTxt('https://finish.co.il');

    expect(text).toContain('User-agent: *');
    for (const path of ['/account', '/admin', '/cart', '/checkout', '/order/', '/search', '/api/']) {
      expect(text).toContain(`Disallow: ${path}\n`);
    }
    expect(text).toContain('Sitemap: https://finish.co.il/sitemap.xml');
    expect(text).not.toMatch(/Disallow: \/\n/);
  });
});
