// Keeps a copy of the newest releases with the website, for when GitHub does not answer a visitor.
import { writeFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";

const data = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../src/data");
const token = process.env.GITHUB_TOKEN;
const isDownload = ({ name }) => /\.(exe|zip|dmg|AppImage)$/i.test(name); // the rest are files for updates

async function ask(what) {
  const answer = await fetch(`https://api.github.com/repos/jasperdevs/odd-uninstaller${what}`, {
    headers: token ? { authorization: `Bearer ${token}` } : {}, signal: AbortSignal.timeout(20000),
  });
  if (!answer.ok) throw new Error(`GitHub said ${answer.status}`);
  return answer.json();
}

try {
  const all = (await ask("/releases?per_page=20")).filter((release) => !release.draft);
  const releases = all.filter((release) => !release.prerelease).slice(0, 6).map(({ id, tag_name, published_at, body, html_url, assets }) => ({
    id, tag_name, published_at, body, html_url,
    assets: assets.filter(isDownload).map(({ name, size, browser_download_url }) => ({ name, size, browser_download_url })),
  }));
  await writeFile(path.join(data, "releases.json"), `${JSON.stringify(releases, null, 1)}\n`);
} catch (error) {
  console.warn(`Kept what was saved about GitHub: ${error.message}`);
}
