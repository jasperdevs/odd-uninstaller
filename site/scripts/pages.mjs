// Gives every page its own address, like /downloads/, with its own title and description, so that links and search
// results open there. Also writes the text of the page into it, because search engines and AI assistants often do not
// run the script that draws the page, and 404.html, llms.txt and sitemap.xml.
import { mkdir, readdir, readFile, writeFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { base, checkPosts, dateText, questionsIn, readPosts } from "./blog.mjs";

const scriptDir = path.dirname(fileURLToPath(import.meta.url));
const docsDir = path.resolve(scriptDir, "../dist");
const site = `https://jasperdevs.github.io${base}`;
const en = JSON.parse(await readFile(path.resolve(scriptDir, "../src/i18n/en.json"), "utf8"));

const { apps, rows } = JSON.parse(await readFile(path.resolve(scriptDir, "../src/data/comparison.json"), "utf8"));
const repo = "https://github.com/jasperdevs/odd-uninstaller";
const posts = await readPosts();
await checkPosts(posts);
const newest = `${repo}/releases/latest/download/App-OddUninstaller-`;
const escape = (text) => text.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");

/** What the home page says, in the order it says it. */
function contents(s) {
  const pairs = (keys, first, second) => keys.map((key) => [s[key + first], s[key + second]]);
  const keysOf = (start, end) => Object.keys(en).filter((key) => key.startsWith(start) && key.endsWith(end)).map((key) => key.slice(0, -end.length));
  return {
    features: pairs(keysOf("f.", ".t"), ".t", ".d"),
    facts: pairs(keysOf("fact.", ".t"), ".t", ".d"),
    questions: pairs(keysOf("q.", ".q"), ".q", ".a"),
    comparison: rows.map(([feature, ...cells]) => [s[feature], ...cells.map(([mark, note]) => [mark && s[`c.${mark}`], note && (s[note] ?? note)].filter(Boolean).join(": "))]),
  };
}

function asHtml(s) {
  const { features, facts, questions, comparison } = contents(s);
  const list = (items) => `<dl>${items.map(([a, b]) => `<dt>${escape(a)}</dt><dd>${escape(b)}</dd>`).join("")}</dl>`;
  const row = (cells, tag) => `<tr>${cells.map((cell) => `<${tag}>${escape(cell)}</${tag}>`).join("")}</tr>`;
  return `<h1>OddUninstaller: ${escape(s["home.tagline"])}</h1><p>${escape(s["home.desc"])}</p>`
    + `<p>${released ? `<a href="${base}downloads/">${escape(s["home.download"])}</a>` : escape(s["home.soon"])} <a href="${repo}">GitHub</a></p>`
    + `<h2>${escape(s["home.everything"])}</h2>${list(features)}<h2>${escape(s["home.good"])}</h2>${list(facts)}`
    + `<h3>${escape(s["speed.what"])}</h3>${list(speed.runs.map(({ name, ms }) => [name, `${(ms / 1000).toFixed(1)} s`]))}<p>${escape(s["speed.more"])} ${escape(s["speed.how"])}</p>`
    + `<h2>${escape(s["terminal.t"])}</h2><p>${escape(s["terminal.d"])}</p>${list(commands.map((line, i) => [s[`terminal.${i + 1}`], `odduninstaller ${line}`]))}`
    + `<h2>${escape(s["home.compare"])}</h2><table>${row(["", ...apps], "th")}${comparison.map((cells) => row(cells, "td")).join("")}</table><p>${escape(s["home.compareNote"])} ${escape(s["home.compareSizes"])}</p>`
    + `<h2>${escape(s["home.questions"])}</h2>${list(questions)}`;
}

const speed = JSON.parse(await readFile(path.resolve(scriptDir, "../src/data/speed.json"), "utf8"));
const commands = JSON.parse(await readFile(path.resolve(scriptDir, "../src/data/commands.json"), "utf8"));
const releases = JSON.parse(await readFile(path.resolve(scriptDir, "../src/data/releases.json"), "utf8"));
const released = releases.length > 0;

/** Every page: its address, and what it says in a language. */
const paragraphs = (texts) => texts.map((text) => `<p>${escape(text.replace(/[[\]]/g, ""))}</p>`).join("");
const pages = [
  { path: "", title: (s) => s["meta.title"], about: (s) => s["meta.desc"], text: asHtml },
  {
    path: "downloads/", title: (s) => `${s["nav.downloads"]} - OddUninstaller`, about: (s) => `${s["dl.intro"]} ${s["meta.desc"]}`,
    text: (s) => `<h1>${escape(s["nav.downloads"])}</h1>${paragraphs([...(released ? [] : [s["dl.soon"], s["dl.soon.d"]]), s["dl.windows"], s["dl.dotnet"], s["dl.windowsWarn"], s["dl.mac"], s["dl.macWarn"], s["dl.linux"]])}`
      + (released ? `<ul>${releases[0].assets.map(({ name, browser_download_url }) => `<li><a href="${browser_download_url}">${name}</a></li>`).join("")}</ul>` : ""),
  },
  {
    path: "donate/", title: (s) => `${s["nav.donate"]} - OddUninstaller`, about: (s) => s["dn.intro"],
    text: (s) => `<h1>${escape(s["nav.donate"])}</h1>${paragraphs([s["dn.intro"], s["dn.kofi.d"], s["dn.paypal.d"], s["dn.star.d"]])}`,
  },
  {
    path: "privacy/", title: (s) => `${s["foot.privacy"]} - OddUninstaller`, about: (s) => s["pv.intro"],
    text: (s) => `<h1>${escape(s["foot.privacy"])}</h1>${paragraphs([s["pv.intro"]])}`
      + Object.keys(en).filter((key) => /^pv\.\w+\./.test(key)).map((key) => key.endsWith(".t") ? `<h2>${escape(s[key])}</h2>` : paragraphs([s[key]])).join(""),
  },
];

/** What the app is, in a form that search engines read. */
function structured() {
  const { features, questions } = contents(en);
  return {
    "@context": "https://schema.org",
    "@graph": [
      { "@type": "WebSite", "@id": `${site}#website`, name: "OddUninstaller", url: site, inLanguage: "en" },
      {
        "@type": "SoftwareApplication", "@id": `${site}#app`, name: "OddUninstaller", url: site, inLanguage: "en", description: en["meta.desc"],
        applicationCategory: "UtilitiesApplication", operatingSystem: "Windows 10, Windows 11, macOS 13, Linux",
        ...(released && { softwareVersion: releases[0].tag_name.replace(/^v/, ""), datePublished: releases[0].published_at.slice(0, 10), releaseNotes: releases[0].html_url }),
        downloadUrl: `${site}downloads/`, license: "https://www.gnu.org/licenses/gpl-3.0.html",
        isAccessibleForFree: true, offers: { "@type": "Offer", price: "0", priceCurrency: "USD" },
        image: `${site}assets/site/icon-512.png`, screenshot: ["apps", "leftovers", "history"].map((name) => `${site}assets/site/${name}-still.webp`),
        featureList: features.map(([name]) => name), sameAs: [repo], author: { "@type": "Person", name: "jasperdevs", url: "https://github.com/jasperdevs" },
      },
      { "@type": "FAQPage", "@id": `${site}#questions`, inLanguage: "en", mainEntity: questions.map(([name, text]) => ({ "@type": "Question", name, acceptedAnswer: { "@type": "Answer", text: text.replace(/[[\]]/g, "") } })) },
    ],
  };
}

const indexPath = path.join(docsDir, "index.html");
const html = (await readFile(indexPath, "utf8")).replace(/\r\n/g, "\n");
const swap = (text, from, to) => {
  if (!text.includes(from)) throw new Error(`The page has no ${from}`);
  return text.replaceAll(from, () => to);
};
const root = '<div id="root"></div>';
const canonical = `<link rel="canonical" href="${site}" />`;
const openGraphUrl = `<meta property="og:url" content="${site}" />`;
const attribute = (text) => escape(text).replace(/"/g, "&quot;");

// The files of the fonts are asked for right away, not after the styles have been read.
const built = await readdir(path.join(docsDir, "assets"));
const early = [/^onest-latin-wght-normal-.*\.woff2$/, /^Oddface-Regular-.*\.woff2$/].map((font) => {
  const file = built.find((name) => font.test(name));
  if (!file) throw new Error(`The site has no ${font}`);
  return `<link rel="preload" href="${base}assets/${file}" as="font" type="font/woff2" crossorigin />`;
}).join("\n    ");

function write({ path: page, title, about, text }) {
  let out = swap(html, canonical, `<link rel="canonical" href="${site}${page}" />\n    ${early}`);
  out = swap(out, openGraphUrl, `<meta property="og:url" content="${site}${page}" />`);
  out = swap(out, en["meta.title"], attribute(title(en)));
  out = swap(out, en["meta.desc"], attribute(about(en)));
  if (!page) out = swap(out, "</head>", `  <script type="application/ld+json">${JSON.stringify(structured()).replace(/</g, "\\u003c")}</script>\n  </head>`);
  return swap(out, root, `${root}\n    <noscript>${text(en)}</noscript>`);
}

const save = async (folder, text) => {
  await mkdir(path.join(docsDir, folder), { recursive: true });
  await writeFile(path.join(docsDir, folder, "index.html"), text);
};
for (const page of pages) await save(page.path, write(page));

// The text of the blog is in the page itself, where it can be read before the script has drawn the rest.
const blogAbout = "Guides and comparisons about removing apps on Windows, Mac, and Linux.";
const card = ({ about }) => `<article class="post-card"><img src="${base}assets/site/${about.picture}-still.webp" alt="" width="1200" height="800" loading="lazy" /><div><p class="kind">${about.group}</p><h2><a href="${base}blog/${about.slug}/">${escape(about.title)}</a></h2><p>${escape(about.description)}</p><p class="when">${dateText(about.updated)}</p></div></article>`;
function writeEnglish(page, title, about, structure, body) {
  let out = swap(html, canonical, [`<link rel="canonical" href="${site}${page}" />`, `<link rel="alternate" type="application/rss+xml" title="OddUninstaller" href="${site}blog/feed.xml" />`, early].join("\n    "));
  out = swap(out, openGraphUrl, `<meta property="og:url" content="${site}${page}" />`);
  out = swap(out, en["meta.title"], attribute(title));
  out = swap(out, en["meta.desc"], attribute(about));
  out = swap(out, "</head>", `  <script type="application/ld+json">${JSON.stringify({ "@context": "https://schema.org", "@graph": structure }).replace(/</g, "\\u003c")}</script>\n  </head>`);
  return swap(out, root, `<div id="root"><header class="nav"><div class="wrap"><a class="brand" href="${base}">OddUninstaller</a></div></header><main>${body}</main></div>`);
}
const crumbs = (...parts) => ({ "@type": "BreadcrumbList", itemListElement: parts.map(([name, page], i) => ({ "@type": "ListItem", position: i + 1, name, item: `${site}${page}` })) });
const publisher = { "@type": "Organization", name: "OddUninstaller", url: site, logo: `${site}assets/site/icon-512.png` };
await save("blog", writeEnglish("blog/", "Blog - OddUninstaller", blogAbout,
  [{ "@type": "Blog", name: "OddUninstaller blog", url: `${site}blog/`, description: blogAbout, publisher, blogPost: posts.map(({ about }) => ({ "@type": "BlogPosting", headline: about.title, url: `${site}blog/${about.slug}/`, datePublished: about.date })) }, crumbs(["OddUninstaller", ""], ["Blog", "blog/"])],
  `<div class="wrap blog"><header class="blog-header"><h1>Blog</h1><p>${blogAbout}</p></header><div class="posts">${posts.map(card).join("")}</div></div>`));
for (const { about, html: text } of posts) {
  const page = `blog/${about.slug}/`, asked = questionsIn(text);
  await save(`blog/${about.slug}`, writeEnglish(page, `${about.title} - OddUninstaller`, about.description, [
    { "@type": "BlogPosting", headline: about.title, description: about.description, url: `${site}${page}`, mainEntityOfPage: `${site}${page}`, datePublished: about.date, dateModified: about.updated, inLanguage: "en", image: `${site}assets/site/${about.picture}-still.webp`, author: publisher, publisher },
    crumbs(["OddUninstaller", ""], ["Blog", "blog/"], [about.title, page]),
    ...(asked.length ? [{ "@type": "FAQPage", mainEntity: asked.map(([name, answer]) => ({ "@type": "Question", name, acceptedAnswer: { "@type": "Answer", text: answer } })) }] : []),
  ], `<article class="wrap post"><header class="post-header"><p class="kind"><a href="${base}blog/">Blog</a> / ${about.group}</p><h1>${escape(about.title)}</h1><p class="intro">${escape(about.description)}</p><p class="by">OddUninstaller<span>${dateText(about.updated)}</span><span>${about.minutes} min read</span></p></header><div class="post-text">${text}</div></article>`));
}
await writeFile(path.join(docsDir, "blog/feed.xml"), `<?xml version="1.0" encoding="UTF-8"?>
<rss version="2.0" xmlns:atom="http://www.w3.org/2005/Atom"><channel>
<title>OddUninstaller blog</title><link>${site}blog/</link><description>${blogAbout}</description><language>en</language>
<atom:link href="${site}blog/feed.xml" rel="self" type="application/rss+xml" />
${posts.map(({ about }) => `<item><title>${escape(about.title)}</title><link>${site}blog/${about.slug}/</link><guid>${site}blog/${about.slug}/</guid><pubDate>${new Date(`${about.date}T12:00:00Z`).toUTCString()}</pubDate><description>${escape(about.description)}</description></item>`).join("\n")}
</channel></rss>
`);

// An address that does not exist: the site itself says so, and search engines leave it out.
const lost = swap(swap(html, canonical, '<meta name="robots" content="noindex" />'), en["meta.title"], "404 - OddUninstaller");
await writeFile(path.join(docsDir, "404.html"), swap(lost, root, `${root}\n    <noscript><p>${escape(en["nf.text"])} <a href="${base}">${escape(en["nf.back"])}</a></p></noscript>`));

const { features, facts, questions, comparison } = contents(en);
const items = (list) => list.map(([a, b]) => `- **${a}**: ${b}`).join("\n");
await writeFile(path.join(docsDir, "llms.txt"), `# OddUninstaller

> OddUninstaller is a free, open-source uninstaller for Windows 10 and 11, macOS, and Linux. ${en["home.desc"]}${released ? "" : " The first version is still being tested, so there is no download yet."}

- [Website](${site})
- [Downloads and what changed](${site}downloads/)
${released ? `- Newest version: [Windows](${newest}Setup-x64.exe), [Mac with Apple silicon](${newest}Mac-arm64.dmg), [Mac with Intel](${newest}Mac-x64.dmg), [Linux](${newest}Linux-x64.AppImage)\n` : ""}- [Privacy](${site}privacy/)
- [Blog](${site}blog/)
- [Source code, GPL-3.0](${repo})
- From the same maker: [OddSnap](https://getoddsnap.com/), a free screenshot tool

## Features

${items(features)}

## Good to know

${items(facts)}

## Compared with ${apps.slice(1).join(", ")} (December 2026)

| | ${apps.join(" | ")} |
|${" --- |".repeat(apps.length + 1)}
${comparison.map((cells) => `| ${cells.join(" | ")} |`).join("\n")}

## Guides and comparisons

${posts.map(({ about }) => `- [${about.title}](${site}blog/${about.slug}/): ${about.description}`).join("\n")}

## Questions

${questions.map(([q, a]) => `### ${q}\n\n${a}`).join("\n\n")}
`);
await writeFile(path.join(docsDir, "sitemap.xml"), `<?xml version="1.0" encoding="UTF-8"?>
<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">
${pages.map((page) => site + page.path).map((url) => `  <url><loc>${url}</loc></url>`).join("\n")}
  <url><loc>${site}blog/</loc></url>
${posts.map(({ about }) => `  <url><loc>${site}blog/${about.slug}/</loc><lastmod>${about.updated}</lastmod></url>`).join("\n")}
</urlset>
`);
