import { useEffect, useRef, useState } from "react";
import { Link } from "react-router";
import { useReleases } from "../hooks/useReleases";
import Commands from "../components/Commands";
import Race from "../components/Race";
import Comparison, { Sources } from "../components/Comparison";
import FeatureBrowser from "../components/FeatureBrowser";
import FeaturePicture from "../components/FeaturePicture";
import HeroDemo from "../components/HeroDemo";
import { DownloadIcon, GitHubIcon, systemIcons } from "../components/Icons";
import { Name } from "../components/Logo";
import { BigLogo, FactPicture, OddOneOut, QuestionTiles, Swept, SweptLine } from "../components/Patterns";
import StickerPile from "../components/StickerPile";
import { featureText, highlights } from "../data/features";
import { here, isForThisProcessor, isProgram, systemOf, systems } from "../data/systems";
import { discord } from "../components/Layout";
import { linked, start, t } from "../i18n";

const facts = [1, 2, 3, 4, 5, 6] as const;
const questions = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12] as const;

function Help() {
  const [before, link, after] = linked("q.12.a");
  return <>{before}<a href={discord} target="_blank" rel="noopener noreferrer">{link}</a>{after}</>;
}

function GetButtons({ href, ready }: { href: string; ready: boolean }) {
  return (
    <>
      <div className="get">
        {ready && <a href={href} className="button primary"><DownloadIcon />{t("home.download")}</a>}
        <a href="https://github.com/jasperdevs/odd-uninstaller" target="_blank" rel="noopener noreferrer" className={ready ? "button" : "button primary"}><GitHubIcon />GitHub</a>
      </div>
      {!ready && <p className="soon">{t("home.soon")}</p>}
    </>
  );
}

export default function Home() {
  const releases = useReleases();
  // The page with the downloads is for everybody else: a Mac doesn't say which kind it is, and Linux needs a word of help.
  const installer = here === "Windows" && releases[0]?.assets.find((asset) => systemOf(asset.name) === here && isProgram(asset) && isForThisProcessor(asset.name));
  const download = installer ? installer.browser_download_url : `${start}downloads/`;

  const [question, setQuestion] = useState(0);
  const list = useRef<HTMLDivElement>(null);
  const choose = (n: number) => {
    list.current!.querySelectorAll("details").forEach((item, i) => { item.open = i === n - 1 && !item.open; });
    list.current!.children[n - 1].scrollIntoView({ block: "nearest", behavior: "smooth" });
  };

  // Something sweeps past each heading once, when it is well in view.
  useEffect(() => {
    const moves = matchMedia("(prefers-reduced-motion: no-preference)").matches;
    const letGo = (event: Event) => { (event.currentTarget as HTMLElement).style.width = ""; };
    const watch = new IntersectionObserver((entries) => {
      for (const { isIntersecting, target } of entries) {
        if (!isIntersecting) continue;
        // A heading in two lines is as wide as its column, so it gets the width of its text for that long.
        if (moves) {
          const text = document.createRange();
          text.selectNodeContents(target);
          (target as HTMLElement).style.width = `${Math.ceil(text.getBoundingClientRect().width) + 1}px`;
          target.addEventListener("animationend", letGo, { once: true });
        }
        target.classList.add("sweeping");
        watch.unobserve(target);
      }
    }, { rootMargin: "0px 0px -22% 0px", threshold: 1 });
    // Not before the letters are there, because the frame is as wide as they are.
    let gone = false;
    document.fonts.load("1em Oddface").catch(() => undefined).then(() => {
      if (!gone) document.querySelectorAll(".section > h2, .split h2, .about h2").forEach((heading) => watch.observe(heading));
    });
    return () => { gone = true; watch.disconnect(); };
  }, []);

  return (
    <>
      <HeroDemo>
        <div className="hero-name"><Name /></div>
        <h1>{t("home.tagline")}</h1>
        <p>{t("home.desc")}</p>
        <GetButtons href={download} ready={releases.length > 0} />
        <ul className="systems">
          {systems.map((system) => <li key={system}><Link to="/downloads/">{systemIcons[system]}{system}</Link></li>)}
        </ul>
      </HeroDemo>

      <section className="wrap highlights">
        {highlights.map((feature) => (
          <article key={feature.id}>
            <FeaturePicture feature={feature} />
            <div>
              <h2>{featureText(feature, "t")}</h2>
              <p>{featureText(feature, "d")}</p>
            </div>
          </article>
        ))}
        <BigLogo at="start" />
        <BigLogo at="into-features" />
      </section>

      <div className="band">
        <section className="wrap section">
          <h2>{t("home.everything")}</h2>
          <FeatureBrowser />
        </section>
      </div>

      <section className="wrap section">
        <BigLogo at="into-comparison" />
        <h2>{t("home.good")}</h2>
        <dl className="facts">
          {facts.map((n) => (
            <div key={n}>
              <FactPicture of={n} />
              <dt>{t(`fact.${n}.t`)}</dt>
              <dd>{t(`fact.${n}.d`)}</dd>
            </div>
          ))}
        </dl>
        <Race />
      </section>

      <section className="wrap section terminal">
        <div>
          <h2>{t("terminal.t")}</h2>
          <p>{t("terminal.d")}</p>
        </div>
        <Commands />
      </section>

      <SweptLine />

      <div className="band">
        <section className="wrap section">
          <BigLogo at="into-about" />
          <h2>{t("home.compare")}</h2>
          <Comparison />
          <p className="quiet">{t("home.compareNote")} {t("home.compareSizes")}</p>
          <Sources />
          <p className="more"><Link to="/blog/">{t("home.compareMore")}</Link></p>
        </section>
      </div>

      <section className="wrap section about">
        <div>
          <h2>{t("about.t")}</h2>
          <p>{t("about.1")}</p>
        </div>
        <OddOneOut />
      </section>

      <section className="wrap section split">
        <div>
          <h2>{t("home.questions")}</h2>
          <QuestionTiles open={question} choose={choose} />
        </div>
        <div ref={list} className="questions">
          {questions.map((n) => (
            <details key={n} onToggle={(e) => { const { open } = e.currentTarget; setQuestion((now) => (open ? n : now === n ? 0 : now)); }}>
              <summary>{t(`q.${n}.q`)}</summary>
              <p>{n === 12 ? <Help /> : t(`q.${n}.a`)}</p>
            </details>
          ))}
        </div>
      </section>

      <section className="last on-color">
        <Swept />
        <StickerPile />
        <div>
          <h2>{t("home.first")}</h2>
          <GetButtons href={download} ready={releases.length > 0} />
        </div>
      </section>
    </>
  );
}
