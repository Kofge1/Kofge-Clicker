const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const docs = path.resolve(__dirname, '../../docs');
const source = fs.readFileSync(path.join(docs, 'mobile-nav.js'), 'utf8');
const baseline = require('../../docs/latest-release.json');
const metadataUrl = 'https://kofge1.github.io/Kofge-Clicker/latest-release.json';

async function load(fetcher, { cached = null, storageBlocked = false, lang = 'ru' } = {}) {
  const download = { href: baseline.downloadUrl };
  const version = { textContent: baseline.version };
  const structured = { textContent: JSON.stringify({ softwareVersion: baseline.version.slice(1), downloadUrl: baseline.downloadUrl }) };
  const document = {
    documentElement: { lang }, currentScript: { src: 'https://kofge1.github.io/Kofge-Clicker/mobile-nav.js?v=release-manifest-v1' },
    querySelector(selector) {
      if (selector.startsWith('link[') || selector === '.skip-link') return {};
      if (selector === '[data-release-download]') return download;
      if (selector === '[data-release-version]') return version;
      if (selector === 'script[type="application/ld+json"]') return structured;
      return null;
    },
    querySelectorAll(selector) {
      if (selector === '[data-release-download]') return [download];
      if (selector === '[data-release-version]') return [version];
      return [];
    }
  };
  const requests = [];
  let storageReads = 0;
  vm.runInNewContext(source, {
    document, URL, window: { location: { origin: 'https://kofge1.github.io' } },
    fetch: (url, options) => {
      requests.push(String(url));
      assert.equal(String(url), metadataUrl, 'A visitor request must not depend on GitHub API');
      assert.equal(options.cache, 'no-store');
      return fetcher(url, options);
    },
    localStorage: {
      getItem() { storageReads++; if (storageBlocked) throw new Error('blocked'); return cached; },
      setItem() { if (storageBlocked) throw new Error('blocked'); }
    }
  });
  await new Promise(resolve => setImmediate(resolve));
  return { download, version, structured: JSON.parse(structured.textContent), requests, storageReads };
}

for (const status of [403, 404, 429, 502, 503]) {
  test(`metadata HTTP ${status} preserves the published version and EXE link`, async () => {
    const result = await load(async () => ({ ok: false, status }));
    assert.equal(result.download.href, baseline.downloadUrl);
    assert.equal(result.version.textContent, baseline.version);
    assert.equal(result.structured.downloadUrl, baseline.downloadUrl);
  });
}

test('network failure and blocked storage preserve the HTML fallback', async () => {
  const result = await load(async () => { throw new Error('network'); }, { storageBlocked: true });
  assert.equal(result.download.href, baseline.downloadUrl);
  assert.equal(result.version.textContent, baseline.version);
});

test('a pending metadata request does not block the displayed version or download', async () => {
  const result = await load(() => new Promise(() => {}));
  assert.equal(result.download.href, baseline.downloadUrl);
  assert.equal(result.version.textContent, baseline.version);
});

for (const lang of ['en', 'ru']) {
  test(`${lang} reads version metadata only from its own website`, async () => {
    const result = await load(async () => ({ ok: true, json: async () => baseline }), { lang });
    assert.deepEqual(result.requests, [metadataUrl]);
    assert.equal(result.version.textContent, baseline.version);
    assert.equal(result.structured.softwareVersion, baseline.version.slice(1));
    assert.doesNotMatch(source, /api\.github\.com|localStorage|kofge-latest-release/);
  });
}

test('a fresh old v1.0.9 localStorage entry cannot override published metadata', async () => {
  const cached = JSON.stringify({ savedAt: Date.now(), info: { version: 'v1.0.9', downloadUrl: 'old.exe' } });
  const result = await load(async () => ({ ok: true, json: async () => baseline }), { cached });
  assert.equal(result.version.textContent, baseline.version);
  assert.equal(result.download.href, baseline.downloadUrl);
  assert.equal(result.storageReads, 0);
});

test('a newer local manifest updates release information without using the API', async () => {
  const info = { ...baseline, version: 'v99.0.1', downloadUrl: baseline.downloadUrl.replace(/\/download\/[^/]+\//, '/download/v99.0.1/') };
  const result = await load(async () => ({ ok: true, json: async () => info }));
  assert.equal(result.version.textContent, info.version);
  assert.equal(result.download.href, info.downloadUrl);
});

for (const [label, info] of [['null', null], ['empty', {}], ['version', { ...baseline, version: 'old' }],
  ['size', { ...baseline, size: 0 }], ['digest', { ...baseline, digest: 'broken' }],
  ['release URL', { ...baseline, releaseUrl: 'https://example.com' }],
  ['download URL', { ...baseline, downloadUrl: 'javascript:alert(1)' }]]) {
  test(`invalid ${label} preserves static HTML`, async () => {
    const result = await load(async () => ({ ok: true, json: async () => info }));
    assert.equal(result.download.href, baseline.downloadUrl);
    assert.equal(result.version.textContent, baseline.version);
  });
}

test('invalid JSON preserves the fallback', async () => {
  const result = await load(async () => ({ ok: true, json: async () => { throw new SyntaxError('invalid JSON'); } }));
  assert.equal(result.version.textContent, baseline.version);
});

for (const file of ['index.html', 'ru/index.html']) {
  test(`${file} contains current release information without JavaScript`, () => {
    const html = fs.readFileSync(path.join(docs, file), 'utf8');
    const links = [...html.matchAll(/data-release-download href="([^"]+)"/g)];
    assert.equal(links.length, 3);
    for (const link of links) assert.equal(link[1], baseline.downloadUrl);
    assert.ok(html.includes(`data-release-version>${baseline.version}</span>`));
    assert.ok(html.includes(`${baseline.version} · Windows x64`));
    assert.match(html, /mobile-nav\.js\?v=release-manifest-v1/);
    const structured = JSON.parse(html.match(/<script type="application\/ld\+json">([\s\S]*?)<\/script>/)[1]);
    assert.equal(structured.softwareVersion, baseline.version.slice(1));
    assert.equal(structured.downloadUrl, baseline.downloadUrl);
  });
}
