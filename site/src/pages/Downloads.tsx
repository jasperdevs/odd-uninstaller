import { useState } from "react";
import { PageHeader } from "../components/Page";
import { DiscordIcon, GitHubIcon, systemIcons } from "../components/Icons";
import { discord, repo } from "../components/Layout";
import ReleaseCard, { hints } from "../components/ReleaseCard";
import { isProgram, systems } from "../data/systems";
import { useReleases } from "../hooks/useReleases";
import { t } from "../i18n";

const PAGE_SIZE = 5;

/** What the page says until there is something to download. */
function Soon() {
  return (
    <article className="release">
      <h2>{t("dl.soon")}</h2>
      <p>{t("dl.soon.d")}</p>
      {systems.map((system) => (
        <section key={system}>
          <h3>{systemIcons[system]}{system}</h3>
          <p className="quiet">{t(hints[system][0])}</p>
        </section>
      ))}
      <p><a href={repo} target="_blank" rel="noopener noreferrer" className="button"><GitHubIcon />{t("dl.watch")}</a> <a href={discord} target="_blank" rel="noopener noreferrer" className="button"><DiscordIcon />{t("dl.discord")}</a></p>
    </article>
  );
}

export default function Downloads() {
  const releases = useReleases();
  const [shown, setShown] = useState(1);
  const withPrograms = releases.filter((release) => release.assets.some(isProgram));

  return (
    <div className="wrap">
      <PageHeader pattern="downloads" title={t("nav.downloads")}>{t("dl.intro")}</PageHeader>
      <img className="all-three" src={`${import.meta.env.BASE_URL}assets/site/all-three.webp`} alt={t("dl.three")} width={2400} height={1240} fetchPriority="high" decoding="async" />

      {withPrograms.length === 0 ? <Soon /> : withPrograms.slice(0, shown).map((release, i) => <ReleaseCard key={release.id} release={release} latest={i === 0} />)}

      {withPrograms.length > shown && (
        <button type="button" className="button" onClick={() => setShown((n) => n + PAGE_SIZE)}>{t(shown === 1 ? "dl.older" : "dl.more")}</button>
      )}
    </div>
  );
}
