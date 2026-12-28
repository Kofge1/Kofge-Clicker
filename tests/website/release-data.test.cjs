const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { releaseInfo, updateHtml, githubRequest } = require('../../scripts/update-site-release.cjs');
const baseline = require('../../docs/latest-release.json');
const sample = () => ({ tag_name: 'v1.2.3', draft: false, prerelease: false,
  published_at: '2027-01-02T03:04:05Z', assets: [
    { name: 'Kofge-Clicker.exe', state: 'uploaded', size: 72000000, digest: `sha256:${'a'.repeat(64)}` }
  ] });

test('metadata comes from a stable release with an uploaded EXE', () => {
  const info = releaseInfo(sample());
  assert.equal(info.version, 'v1.2.3');
  assert.equal(info.fileName, 'Kofge-Clicker.exe');
  assert.equal(info.publishedAt, '2027-01-02T03:04:05.000Z');
  assert.equal(info.downloadUrl, 'https://github.com/Kofge1/Kofge-Clicker/releases/download/v1.2.3/Kofge-Clicker.exe');
});

for (const changes of [{ draft: true }, { prerelease: true }, { assets: [] }, { assets: {} },
  { tag_name: 'v1.2.3<script>' }, { published_at: 'invalid' }]) {
  test(`invalid/unpublished release is rejected: ${JSON.stringify(changes)}`, () => {
    assert.throws(() => releaseInfo({ ...sample(), ...changes }), /Latest stable release/);
  });
}

test('unfinished, empty or unrelated assets never replace the last good release', () => {
  for (const changes of [{ name: 'different.exe' }, { state: 'new' }, { size: 0 }, { size: -1 }, { size: 1.5 }]) {
    const release = sample();
    Object.assign(release.assets[0], changes);
    assert.throws(() => releaseInfo(release), /Latest stable release/);
  }
});

test('optional digests and non-v tags preserve their real download paths', () => {
  const release = sample();
  release.tag_name = '1.2.3';
  delete release.assets[0].digest;
  const info = releaseInfo(release);
  assert.equal(info.version, 'v1.2.3');
  assert.equal(info.digest, null);
  assert.ok(info.downloadUrl.includes('/download/1.2.3/'));
});

for (const [file, language] of [['index.html', 'en'], ['ru/index.html', 'ru']]) {
  test(`${file} generation is idempotent and updates every version field`, () => {
    const html = fs.readFileSync(path.resolve(__dirname, '../../docs', file), 'utf8');
    assert.equal(updateHtml(html, baseline, language), html);
    const next = releaseInfo(sample());
    const updated = updateHtml(html, next, language);
    assert.ok(updated.includes('data-release-version>v1.2.3</span>'));
    assert.ok(updated.includes('v1.2.3 · Windows x64'));
    assert.ok(updated.includes('placeholder="v1.2.3"'));
    assert.equal([...updated.matchAll(/data-release-download href="([^"]+)"/g)].filter(m => m[1] === next.downloadUrl).length, 3);
    const json = JSON.parse(updated.match(/<script type="application\/ld\+json">([\s\S]*?)<\/script>/)[1]);
    assert.equal(json.softwareVersion, '1.2.3');
    assert.equal(json.downloadUrl, next.downloadUrl);
    assert.ok(updated.includes('v1.1.0'), 'Screenshot captions must retain the version actually shown');
    assert.throws(() => updateHtml(updated.replace(/data-release-version/g, 'missing'), next, language), /Missing release marker/);
  });
}

test('backend uses private runner credentials and fails fast on authentication errors', async () => {
  const oldToken = process.env.GH_TOKEN;
  const oldFetch = global.fetch;
  try {
    process.env.GH_TOKEN = 'test-token';
    let calls = 0;
    global.fetch = async (url, options) => {
      calls++;
      assert.equal(options.headers.Authorization, 'Bearer test-token');
      assert.equal(String(url), 'https://api.github.com/repos/Kofge1/Kofge-Clicker/releases/latest');
      return { ok: true, json: async () => sample() };
    };
    assert.equal((await githubRequest('/releases/latest')).tag_name, 'v1.2.3');
    assert.equal(calls, 1);
    global.fetch = async () => { calls++; return { ok: false, status: 401 }; };
    await assert.rejects(() => githubRequest('/releases/latest'), /HTTP 401/);
    assert.equal(calls, 2);
    delete process.env.GH_TOKEN;
    await assert.rejects(() => githubRequest('/releases/latest'), /GH_TOKEN/);
  } finally {
    global.fetch = oldFetch;
    if (oldToken === undefined) delete process.env.GH_TOKEN; else process.env.GH_TOKEN = oldToken;
  }
});

test('temporary backend API errors are retried before publishing metadata', async () => {
  const oldToken = process.env.GH_TOKEN;
  const oldFetch = global.fetch;
  try {
    process.env.GH_TOKEN = 'test-token';
    let calls = 0;
    global.fetch = async () => ++calls < 3 ? { ok: false, status: 503 } : { ok: true, json: async () => sample() };
    await githubRequest('/releases/latest');
    assert.equal(calls, 3);
  } finally {
    global.fetch = oldFetch;
    if (oldToken === undefined) delete process.env.GH_TOKEN; else process.env.GH_TOKEN = oldToken;
  }
});
