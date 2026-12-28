const fs = require('node:fs');
const path = require('node:path');
const { setTimeout: delay } = require('node:timers/promises');

const repository = 'Kofge1/Kofge-Clicker';
const root = path.resolve(__dirname, '..');

function releaseInfo(release) {
  const tag = release?.tag_name;
  const asset = Array.isArray(release?.assets) ? release.assets.find(item => item?.name === 'Kofge-Clicker.exe') : null;
  if (release?.draft || release?.prerelease || typeof tag !== 'string' ||
      !/^v?\d+\.\d+\.\d+(?:\.\d+)?$/.test(tag) ||
      asset?.state !== 'uploaded' || !Number.isSafeInteger(asset.size) || asset.size <= 0 ||
      !Number.isFinite(Date.parse(release.published_at))) {
    throw new Error('Latest stable release must contain an uploaded Kofge-Clicker.exe and valid metadata.');
  }
  const base = `https://github.com/${repository}/releases`;
  return {
    version: tag.startsWith('v') ? tag : `v${tag}`,
    releaseUrl: `${base}/tag/${tag}`,
    publishedAt: new Date(release.published_at).toISOString(),
    fileName: asset.name,
    size: asset.size,
    digest: /^sha256:[a-f\d]{64}$/i.test(asset.digest) ? asset.digest : null,
    downloadUrl: `${base}/download/${tag}/${asset.name}`
  };
}

function replaceRequired(html, pattern, replacement) {
  if (!pattern.test(html)) throw new Error(`Missing release marker: ${pattern}`);
  pattern.lastIndex = 0;
  return html.replace(pattern, replacement);
}

function updateHtml(html, info, language) {
  html = replaceRequired(html, /(<span data-release-version>)[^<]*(<\/span>)/g, `$1${info.version}$2`);
  html = replaceRequired(html, /(<span>)[^<]*( · Windows x64<\/span>)/g, `$1${info.version}$2`);
  html = replaceRequired(html, /(data-release-download href=")[^"]*(")/g, `$1${info.downloadUrl}$2`);
  html = replaceRequired(html, /(data-release-notes href=")[^"]*(")/g, `$1${info.releaseUrl}$2`);
  html = replaceRequired(html, /(name="appVersion"[^>]*placeholder=")[^"]*(")/g, `$1${info.version}$2`);
  const size = `≈ ${Math.round(info.size / 1024 / 1024)} ${language === 'ru' ? 'МБ' : 'MB'}`;
  html = replaceRequired(html, /(data-release-size>)[^<]*(<\/span>)/g, `$1${size}$2`);
  return replaceRequired(html, /(<script type="application\/ld\+json">\s*)([\s\S]*?)(\s*<\/script>)/, (_, open, json, close) => {
    const data = JSON.parse(json);
    data.softwareVersion = info.version.replace(/^v/, '');
    data.downloadUrl = info.downloadUrl;
    const indent = open.match(/\n([ \t]*)$/)?.[1] || '';
    return open + JSON.stringify(data, null, 2).replace(/\n/g, '\n' + indent) + close;
  });
}

async function githubRequest(endpoint, method = 'GET') {
  const token = process.env.GH_TOKEN;
  if (!token) throw new Error('GH_TOKEN is required for release synchronization.');
  for (let attempt = 0; attempt < 3; attempt++) {
    try {
      const response = await fetch(`https://api.github.com/repos/${repository}${endpoint}`, {
        method,
        headers: {
          Accept: 'application/vnd.github+json',
          Authorization: `Bearer ${token}`,
          'User-Agent': 'Kofge-Clicker-site-release',
          'X-GitHub-Api-Version': '2022-11-28'
        },
        signal: AbortSignal.timeout(15000)
      });
      if (!response.ok) {
        const error = new Error(`GitHub ${method} ${endpoint}: HTTP ${response.status}`);
        error.retryable = [408, 500, 502, 503, 504].includes(response.status);
        throw error;
      }
      return await response.json();
    } catch (error) {
      const retryable = error.retryable || ['TypeError', 'TimeoutError', 'AbortError'].includes(error.name);
      if (!retryable || attempt === 2) throw error;
      await delay(1000 * (attempt + 1));
    }
  }
}

async function updateSiteRelease() {
  const info = releaseInfo(await githubRequest('/releases/latest'));
  // Validate both pages before writing anything; a failed fetch keeps the last good release.
  const pages = [['docs/index.html', 'en'], ['docs/ru/index.html', 'ru']].map(([file, language]) => [
    path.join(root, file), updateHtml(fs.readFileSync(path.join(root, file), 'utf8'), info, language)
  ]);
  fs.writeFileSync(path.join(root, 'docs/latest-release.json'), JSON.stringify(info, null, 2) + '\n');
  for (const [file, html] of pages) fs.writeFileSync(file, html);
  console.log(`Website release synchronized: ${info.version}`);
}

if (require.main === module) {
  (process.argv.includes('--request-pages-build')
    ? githubRequest('/pages/builds', 'POST').then(() => console.log('GitHub Pages build requested.'))
    : updateSiteRelease()).catch(error => { console.error(error.message); process.exitCode = 1; });
}

module.exports = { releaseInfo, updateHtml, githubRequest };
