import { PageHeader } from "../components/Page";
import { discord, repo } from "../components/Layout";
import { language, linked, t, type Key } from "../i18n";

const updatedAt = new Date(2026, 11, 25);

const sections: [Key, Key[]][] = [
  ["pv.collect.t", ["pv.collect.1"]],
  ["pv.reads.t", ["pv.reads.1"]],
  ["pv.history.t", ["pv.history.1"]],
  ["pv.net.t", ["pv.net.1", "pv.net.2"]],
  ["pv.web.t", ["pv.web.1"]],
  ["pv.changes.t", ["pv.changes.1"]],
];

export default function Privacy() {
  const [beforeLink, link, afterLink] = linked("pv.contact.1");
  const [beforeDiscord, discordLink, afterDiscord] = linked("pv.contact.2");
  return (
    <div className="wrap prose">
      <PageHeader pattern="privacy" title={t("foot.privacy")}>{t("pv.intro")}</PageHeader>
      <p className="quiet">{t("pv.updated", { date: updatedAt.toLocaleDateString(language, { year: "numeric", month: "long", day: "numeric" }) })}</p>
      {sections.map(([title, paragraphs]) => (
        <section key={title}>
          <h2>{t(title)}</h2>
          {paragraphs.map((paragraph) => <p key={paragraph}>{t(paragraph)}</p>)}
        </section>
      ))}
      <section>
        <h2>{t("pv.contact.t")}</h2>
        <p>{beforeLink}<a href={`${repo}/issues`} target="_blank" rel="noopener noreferrer">{link}</a>{afterLink}</p>
        <p>{beforeDiscord}<a href={discord} target="_blank" rel="noopener noreferrer">{discordLink}</a>{afterDiscord}</p>
      </section>
    </div>
  );
}
