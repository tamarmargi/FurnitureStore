import { contentSecurityPolicy, newNonce, NONCE_PLACEHOLDER, upgradeInsecureFor, withNonce, withPolicy } from './csp';

describe('Content-Security-Policy (D79)', () => {
  it('lets scripts run only from the site, with the page nonce, and from the Cloudflare check', () => {
    const policy = contentSecurityPolicy('abc123');

    expect(policy).toContain("script-src 'self' 'nonce-abc123' https://challenges.cloudflare.com");
    expect(policy).not.toMatch(/script-src[^;]*'unsafe-inline'/);
    expect(policy).toContain("object-src 'none'");
    expect(policy).toContain("frame-ancestors 'none'");
  });

  it('allows frames only for Cloudflare and the Nedarim Plus payment window, and images from any https address', () => {
    const policy = contentSecurityPolicy('n');

    expect(policy).toContain('frame-src https://challenges.cloudflare.com https://www.matara.pro');
    expect(policy).toContain("img-src 'self' data: blob: https:");
  });

  it('tells browsers to load everything over https, except on a site that still runs on http', () => {
    expect(contentSecurityPolicy('n')).toContain('upgrade-insecure-requests');
    expect(contentSecurityPolicy('n', false)).not.toContain('upgrade-insecure-requests');
    expect(contentSecurityPolicy('n', false)).toContain("frame-ancestors 'none'");
  });

  it('upgrades requests unless the site address is http; a missing or broken address still upgrades', () => {
    expect(upgradeInsecureFor('https://finish.co.il')).toBe(true);
    expect(upgradeInsecureFor('HTTPS://finish.co.il/')).toBe(true);
    expect(upgradeInsecureFor('http://13.49.217.69')).toBe(false);
    expect(upgradeInsecureFor(undefined)).toBe(true);
    expect(upgradeInsecureFor('')).toBe(true);
    expect(upgradeInsecureFor('not a url')).toBe(true);
  });

  it('gives every page a new random nonce, and puts it wherever the placeholder is', () => {
    const a = newNonce();
    const b = newNonce();
    expect(a).not.toBe(b);
    expect(a).toMatch(/^[A-Za-z0-9+/]{22}==$/);

    const html = `<app-root ngCspNonce="${NONCE_PLACEHOLDER}"></app-root><script nonce="${NONCE_PLACEHOLDER}"></script>`;
    expect(withNonce(html, a)).toBe(`<app-root ngCspNonce="${a}"></app-root><script nonce="${a}"></script>`);
  });

  it('puts the nonce only in nonce attributes, never in the page text', () => {
    const html = `<script nonce="${NONCE_PLACEHOLDER}"></script><p>${NONCE_PLACEHOLDER}</p>`;
    expect(withNonce(html, 'n1')).toBe(`<script nonce="n1"></script><p>${NONCE_PLACEHOLDER}</p>`);
  });

  it('gives an HTML page its policy, a matching nonce and no-store, and keeps its status and other headers', async () => {
    const page = new Response(`<app-root ngcspnonce="${NONCE_PLACEHOLDER}"></app-root>`, {
      status: 404,
      headers: { 'content-type': 'text/html; charset=utf-8', 'content-length': '45', 'x-robots-tag': 'noindex' },
    });

    const result = await withPolicy(page);
    const nonce = /ngcspnonce="([^"]+)"/.exec(await result.text())![1];

    expect(result.status).toBe(404);
    expect(result.headers.get('content-security-policy')).toContain(`'nonce-${nonce}'`);
    expect(result.headers.get('cache-control')).toBe('private, no-store');
    expect(result.headers.get('content-length')).toBeNull();
    expect(result.headers.get('x-robots-tag')).toBe('noindex');
  });

  it('sends the upgrade directive in the page header by default, and leaves it out when asked', async () => {
    const page = () => new Response('<p></p>', { headers: { 'content-type': 'text/html' } });

    expect((await withPolicy(page())).headers.get('content-security-policy')).toContain('upgrade-insecure-requests');
    expect((await withPolicy(page(), false)).headers.get('content-security-policy')).not.toContain(
      'upgrade-insecure-requests',
    );
  });

  it('leaves anything that is not HTML as it is', async () => {
    const json = new Response('{}', { headers: { 'content-type': 'application/json' } });
    expect(await withPolicy(json)).toBe(json);
  });
});
